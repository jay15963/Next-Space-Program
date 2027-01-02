using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Nsp.Time;
using Server.Client;
using Server.Context;
using W=Nsp.Editor.WorkshopWire;
using Pointer=Nsp.Editor.WorkshopPointer;

namespace Nsp.Editor.Tests
{
    internal static class WorkshopTests
    {
        private static readonly ClockPlugin Host=new ClockPlugin();
        private static int checks;
        private static void Check(bool condition,string name)
        {
            if (!condition) throw new Exception("Failed: "+name);
            ++checks;
        }

        private sealed class Peer
        {
            private readonly Action<double,long,bool,bool,bool,double> step;
            private readonly Func<byte[][]> drain;
            internal readonly Func<bool> Locked;
            internal readonly Func<int> Conflicts;
            internal readonly Func<string> View;
            internal readonly Func<bool,bool> CanLeave;
            internal readonly Action<string> Edit;
            internal readonly Action<int> Room;
            internal readonly Func<string> Cursor;
            internal long Visit;
            internal readonly Action<byte[]> Deliver;
            internal readonly ClientStructure Seat=new ClientStructure();
            internal long Session;
            internal bool Inside=true, Busy, Paused;
            internal double Age;
            internal byte[] LastEdit;
            internal int Submissions;
            internal Peer(long session)
            {
                // The production client is static, exactly as in each Unity process.
                // Only BCL value types, strings and packets cross the boundary.
                var ctx=new AssemblyLoadContext("player-"+session);
                var asm=ctx.LoadFromAssemblyPath(Assembly.GetExecutingAssembly().Location);
                var endpoint=asm.GetType("LmpClient.Nsp.Endpoint",true);
                T Bind<T>(string method) where T:Delegate => endpoint.GetMethod(method).CreateDelegate<T>();
                step=Bind<Action<double,long,bool,bool,bool,double>>("Step");
                drain=Bind<Func<byte[][]>>("Drain");
                Locked=Bind<Func<bool>>("Locked");
                Conflicts=Bind<Func<int>>("Conflicts");
                View=Bind<Func<string>>("View");
                CanLeave=Bind<Func<bool,bool>>("CanLeave");
                Edit=Bind<Action<string>>("Edit");
                Room=Bind<Action<int>>("Room");
                Cursor=Bind<Func<string>>("Cursor");
                Seat.PlayerName="Pilot"+session;
                Deliver=Bind<Action<byte[]>>("Deliver");
                Session=session;
                Host.Add(Seat,session);
            }

            internal void Tick(bool receive=true,double seconds=.5)
            {
                if (receive)
                {
                    foreach (var packet in Seat.Inbox) Deliver(packet);
                    Seat.Inbox.Clear();
                }
                step(seconds,Session,Inside,Busy,Paused,Age);
                foreach (var packet in drain())
                {
                    var wire=W.Read(packet,packet.Length);
                    if (wire.Op==W.Join) Visit=wire.Visit;
                    if (wire.Op==W.Edit) { LastEdit=packet; ++Submissions; }
                    Host.Receive(Seat,packet);
                }
            }
        }

        private static void Run(Peer a,Peer b,int rounds=5)
        {
            for(int i=0;i<rounds;i++) { a.Tick(); b.Tick(); }
        }

        private static void Synced(Peer a,Peer b,string label)
        {
            Check(a.View()==Host.Craft && b.View()==Host.Craft,label+" diverged");
            Check(!a.Locked() && !b.Locked() && a.CanLeave(true) && b.CanLeave(true),label+" blocked");
        }

        private const string Header="ship = One\nversion = 1.12.5\ndescription = shared\ntype = VAB\n";
        private static string Part(int n,string links="") =>
            "PART\n{\npart = tank_"+n+"\npos = 0,"+n+",0\nrot = 0,0,0,1\n"+links+"}\n";
        private static string Port(int n,string slot)=>
            "link = tank_"+n+"\nattN = "+slot+",tank_"+n+"_0|1|0\n";

        private static void Main(string[] args)
        {
            if (Directory.GetFileSystemEntries(args[0]).Length!=0) throw new InvalidOperationException("Empty scratch directory required");
            ServerContext.UniverseDirectory=args[0];
            var a=new Peer(1001);
            var b=new Peer(2002){Inside=false};
            var initial=Header+Part(1);
            b.Room(0);
            b.Inside=true;
            b.Tick();
            Check(b.Locked() && !b.CanLeave(true) && !Host.Editing(b.Seat),"explicit room choice first");
            b.Inside=false;
            b.Tick();
            b.Room(-1);
            b.Inside=true;
            b.Edit(initial);
            b.Tick();
            Check(!b.Locked() && b.CanLeave(true) && !Host.Editing(b.Seat),"private launch without subscription");
            b.Edit(initial.Replace("One","mine"));
            b.Tick();
            Check(b.Submissions==0 && b.View().Contains("mine") && Host.Revision==0,"private changes stay local");
            b.Inside=false;
            b.Tick();
            b.Room(1);
            a.Edit(Header.Replace("One","private")+Part(7));
            a.Tick();
            Check(a.Locked() && !a.CanLeave(true),"locked before join");
            var initialReply=a.Seat.Inbox.Single();
            a.Seat.Inbox.Clear(); // lost join, same visit retry
            a.Tick(seconds:1.6);
            Run(a,b);
            Check(!a.Locked() && Host.Editing(a.Seat) && a.View()=="" && Host.Craft=="","join discards private ship");
            a.Edit(initial);
            Check(!a.CanLeave(true) && !a.CanLeave(false),"dirty exit gate");
            a.Tick();
            Check(a.Submissions==1 && !a.CanLeave(true),"launch gated until reply");
            var delayed=a.Seat.Inbox.Last();
            var revision=Host.Revision;
            a.Seat.Inbox.Clear();
            a.Tick(seconds:1.6);
            Check(a.Submissions==2 && Host.Revision==revision,"retry did not duplicate revision");
            b.Inside=true;
            b.Edit(Header.Replace("VAB","SPH")+Part(99));
            Run(a,b);
            Synced(a,b,"late SPH entry");
            Check(b.View()==initial && b.Submissions==0,"late entrant did not publish stale local craft");
            var movement=new Pointer{Session=a.Session,Visit=a.Visit,Seq=1,Revision=Host.Revision,
                X=.2f,Y=.3f,Anchored=true,HitZ=2,
                Roots=new[]{new Pointer.Pose{Id=1,Part="tank",X=2,Y=1,Qw=1},
                            new Pointer.Pose{Id=2,Part="tank",X=-2,Y=1,Qy=1}}};
            var packet=movement.Encode();
            var stamp=Host.Revision;
            Host.Receive(a.Seat,packet);
            var received=b.Seat.Inbox.Single();
            var forwarded=Pointer.Read(received,received.Length);
            Check(forwarded.Author==a.Seat.PlayerName && forwarded.Session==b.Session && forwarded.Visit==b.Visit,
                "authenticated author and recipient scope");
            Check(forwarded.Roots.Length==2 && forwarded.Roots[1].X==-2 && forwarded.HitZ==2,
                "cursor and symmetric roots");
            b.Tick();
            Check(b.Cursor()==a.Seat.PlayerName && Host.Craft==initial && Host.Revision==stamp,"transient overlay only");
            Host.Receive(a.Seat,packet);
            movement.Seq++;
            movement.Author="fake";
            Host.Receive(a.Seat,movement.Encode());
            movement.Author="";
            movement.Visit+=10;
            Host.Receive(a.Seat,movement.Encode());
            movement.Visit-=10;
            movement.Revision--;
            Host.Receive(a.Seat,movement.Encode());
            Check(b.Seat.Inbox.Count==0,"no duplicates, impersonation, stale visits or stale revision");
            movement.Revision++;
            movement.X=float.NaN;
            Check(movement.Encode()==null && Pointer.Read(packet,packet.Length-1)==null,
                "invalid pointer rejected");
            movement.X=.5f;
            movement.Roots=Array.Empty<Pointer.Pose>();
            Host.Receive(a.Seat,movement.Encode());
            Check(Pointer.Read(b.Seat.Inbox.Single(),b.Seat.Inbox.Single().Length).Roots.Length==0,
                "release replaces preview");
            b.Tick();
            a.Deliver(delayed);
            a.Deliver(initialReply);
            Run(a,b);
            Synced(a,b,"duplicate and stale replies");

            var top=Header+Part(1,Port(2,"top"))+Part(2);
            var bottom=Header+Part(1,Port(3,"bottom"))+Part(3);
            a.Edit(top);
            b.Edit(bottom);
            a.Tick();
            b.Tick(false);
            Check(Host.Craft.Contains("part = tank_2") && Host.Craft.Contains("part = tank_3"),"two ports merged");
            // Deliver the newer merged response before the old broadcast.
            b.Seat.Inbox.Reverse();
            Run(a,b);
            Synced(a,b,"reordered acknowledgements");
            Check(a.Conflicts()==0 && b.Conflicts()==0,"no conflict on independent edits");
            revision=Host.Revision;
            int sent=a.Submissions+b.Submissions;
            Run(a,b,12);
            Check(Host.Revision==revision && a.Submissions+b.Submissions==sent,"polling does not echo");

            a.Edit(a.View().Replace("ship = One","ship = A"));
            b.Edit(b.View().Replace("ship = One","ship = B"));
            a.Tick();
            b.Tick(false);
            Run(a,b);
            Check(Host.Craft.Contains("ship = A\n") && b.Conflicts()==1,"same field conflict keeps winner and notifies peer");
            Synced(a,b,"conflict recovery");

            // New input after submission but before a merged response.
            a.Edit(a.View().Replace("ship = A","ship = C"));
            b.Edit(b.View().Replace("description = shared","description = guest"));
            a.Tick();
            b.Tick(false);
            b.Edit(b.View().Replace("pos = 0,3,0","pos = 0,5,0"));
            Run(a,b,9);
            Check(Host.Craft.Contains("ship = C\n") && Host.Craft.Contains("description = guest") &&
                  Host.Craft.Contains("pos = 0,5,0"),"edit during in-flight rebase");
            Synced(a,b,"rebase");

            b.Busy=true;
            var previous=b.View();
            a.Edit(a.View().Replace("ship = C","ship = D"));
            Run(a,b);
            Check(b.View()==previous && b.View()!=Host.Craft && !b.CanLeave(true),"no reload while dragging");
            b.Busy=false;
            Run(a,b);
            Synced(a,b,"drag ended");

            b.Paused=true;
            b.Tick();
            Check(b.Locked() && !b.CanLeave(true),"emergency pause");
            b.Paused=false;
            b.Age=5;
            b.Tick();
            Check(b.Locked() && !b.CanLeave(true),"stale clock");
            b.Age=0;
            Run(a,b);
            Synced(a,b,"clock restored");

            // Miss the first broadcast completely. The next Seen request
            // should repair the peer even with no newer user activity.
            a.Edit(a.View().Replace("ship = D","ship = E"));
            a.Tick();
            b.Seat.Inbox.Clear();
            Run(a,b,12);
            Synced(a,b,"heartbeat recovery");
            Check(b.View().Contains("ship = E\n"),"latest revision recovered");

            // A newer broadcast is not an acknowledgement of a pending
            // edit. While waiting for that ack another local edit arrives.
            b.Edit(b.View().Replace("ship = E","ship = F"));
            b.Tick();
            var ack=b.Seat.Inbox.Last();
            b.Seat.Inbox.Clear();
            a.Edit(a.View().Replace("description = guest","description = remote"));
            a.Tick();
            var newer=b.Seat.Inbox.Last();
            b.Seat.Inbox.Clear();
            b.Deliver(newer);
            b.Edit(b.View().Replace("pos = 0,5,0","pos = 0,6,0"));
            sent=b.Submissions;
            b.Tick(seconds:.1);
            Check(!b.CanLeave(true) && b.Submissions==sent,"broadcast cannot acknowledge pending edit");
            b.Deliver(ack);
            Run(a,b,9);
            Synced(a,b,"new state before older acknowledgement");
            Check(Host.Craft.Contains("ship = F\n") && Host.Craft.Contains("description = remote") &&
                  Host.Craft.Contains("pos = 0,6,0"),"both edits retained across stale acknowledgement");

            // A delayed conflict must not replace a later successful state.
            a.Edit(a.View().Replace("ship = F","ship = G"));
            b.Edit(b.View().Replace("ship = F","ship = H"));
            a.Tick();
            b.Tick(false);
            var conflict=b.Seat.Inbox.Last();
            b.Seat.Inbox.Clear();
            a.Tick();
            a.Edit(a.View().Replace("ship = G","ship = I"));
            a.Tick();
            b.Deliver(b.Seat.Inbox.Last());
            b.Seat.Inbox.Clear();
            b.Deliver(conflict);
            Run(a,b);
            Synced(a,b,"delayed conflict");
            Check(b.Conflicts()==2 && b.View().Contains("ship = I\n"),"conflict kept latest authoritative edit");

            var oldEdit=b.LastEdit;
            var old=W.Read(oldEdit,oldEdit.Length);
            b.Inside=false;
            b.Tick();
            Check(!Host.Editing(b.Seat) && !b.Locked() && b.Cursor()==null,"exit releases locks and subscription");
            b.Room(-1);
            b.Inside=true;
            b.Edit(initial);
            b.Tick();
            b.Deliver(received);
            movement.Seq++;
            movement.Revision=Host.Revision;
            Host.Receive(a.Seat,movement.Encode());
            Check(!Host.Editing(b.Seat) && b.Cursor()==null && b.Seat.Inbox.Count==0 && b.CanLeave(true),
                "individual editing receives neither old nor live pointers");
            b.Inside=false;
            b.Tick();
            b.Room(1);
            a.Edit("");
            Run(a,b);
            Check(Host.Craft=="" && b.Seat.Inbox.Count==0,"clear while peer away");
            b.Inside=true;
            Run(a,b);
            Synced(a,b,"reentry");
            var stale=new W(W.State,old.Session,old.Visit,0,Host.Revision+10,initial).Encode();
            b.Deliver(stale);
            Host.Receive(b.Seat,oldEdit);
            Run(a,b);
            Check(b.View()=="" && Host.Craft=="","previous visit cannot replace active design");

            b.Session=3003;
            Host.Add(b.Seat,b.Session);
            b.Tick();
            var reply=b.Seat.Inbox.Last();
            var join=W.Read(reply,reply.Length);
            b.Deliver(new W(W.State,old.Session,join.Visit,0,join.Revision+10,initial).Encode());
            Run(a,b);
            Synced(a,b,"new session ignores old response");
            Check(new WorkshopStore(args[0]).Current==Host.Craft,"host persisted final result");
            a.Inside=b.Inside=false;
            Run(a,b,1);
            Check(!a.Locked() && !b.Locked() && !Host.Editing(a.Seat) && !Host.Editing(b.Seat),"both left");
            Console.WriteLine($"PASS WorkshopClient, two isolated clients and real host, checks={checks}, revision={Host.Revision}");
        }
    }
}
