using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Nsp.Time;
using Server.Client;
using Server.Context;
using Query=Server.System.LockSystem.LockQuery;
using P=Nsp.Time.ManeuverWire;

internal static class ManeuverTests
{
    private static int checks;
    private static readonly ClockPlugin Host=new ClockPlugin();
    private static readonly Guid Ship=Guid.NewGuid(), Other=Guid.NewGuid();

    private static void Check(bool v,string msg)
    {
        if(!v) throw new Exception("Failed "+msg);
        ++checks;
    }

    private sealed class Peer
    {
        internal readonly ClientStructure Seat=new ClientStructure();
        internal readonly Action<long,Guid> Enter;
        internal readonly Action<byte[]> Receive;
        internal readonly Action<double[]> Edit;
        internal readonly Func<double[]> View;
        internal readonly Func<bool> Ready,Projection;
        private readonly Func<bool,byte[][]> step;
        internal byte[] Last;
        internal int Writes;

        internal Peer(string name,long id,Guid ship)
        {
            var assembly=new AssemblyLoadContext(name).LoadFromAssemblyPath(Assembly.GetExecutingAssembly().Location);
            var t=assembly.GetType("LmpClient.Nsp.Endpoint",true);
            T Bind<T>(string method) where T:Delegate=>t.GetMethod(method).CreateDelegate<T>();
            Seat.PlayerName=name;
            Enter=Bind<Action<long,Guid>>("Enter");
            Receive=Bind<Action<byte[]>>("Receive");
            Edit=Bind<Action<double[]>>("Edit");
            View=Bind<Func<double[]>>("View");
            Ready=Bind<Func<bool>>("Ready");
            Projection=Bind<Func<bool>>("Projection");
            step=Bind<Func<bool,byte[][]>>("Tick");
            Host.Init(Seat,id,ship);
            Enter(id,ship);
        }
        internal void Tick(bool receive=true)
        {
            if(receive)
            {
                foreach(var packet in Seat.Queue) Receive(packet);
                Seat.Queue.Clear();
            }
            foreach(var bytes in step(Query.Name==Seat.PlayerName))
            {
                var packet=P.Read(bytes,bytes.Length);
                if(packet.Op==P.Set) { Last=bytes; ++Writes; }
                Host.Send(Seat,bytes);
            }
        }
    }

    private static void Run(Peer a,Peer b,int steps=4)
    {
        for(int i=0;i<steps;i++) { a.Tick(); b.Tick(); }
    }

    private static void Main(string[] args)
    {
        ServerContext.UniverseDirectory=args.Single();
        var first=new double[]{1000,12,5,-2};
        var second=new double[]{1001,15,6,-3,1200,-3.125,20,30};
        var third=new double[]{900,-2.25,1,9};
        var empty=Array.Empty<double>();
        Query.Id=Ship;
        Query.Name="A";
        var a=new Peer("A",11,Ship);
        var b=new Peer("B",22,Ship);
        Run(a,b);
        Check(a.Ready() && a.Writes==0 && b.Writes==0,"empty ship");
        a.Edit(first);
        Check(!a.Ready(),"prevent F5 before plan is sent");
        a.Tick();
        Check(!a.Ready(),"prevent F5 while in flight");
        var old=a.Seat.Queue.Single();
        var oldB=b.Seat.Queue.Single();
        b.Tick();
        Check(b.View().SequenceEqual(first) && b.Projection(),"spectator node and SOI solver");
        a.Edit(second);
        Run(a,b);
        Check(a.Ready() && b.View().SequenceEqual(second),"in-flight edit survives ACK");
        Check(Host.ReadPlanForTest(Ship).Revision==2,"revision advanced");
        a.Receive(old); b.Receive(oldB);
        Run(a,b);
        Check(b.View().SequenceEqual(second) && a.View().SequenceEqual(second),"old incoming states");
        Host.Send(a.Seat,a.Last);
        Run(a,b);
        Check(Host.ReadPlanForTest(Ship).Revision==2 && a.Writes==2,"repeated edit");
        b.Edit(third);
        Run(a,b);
        Check(b.View().SequenceEqual(second) && b.Writes==0,"observer local drag reset");
        var bad=P.Read(a.Last,a.Last.Length);
        bad.Session=22;
        bad.Revision=2;
        bad.Seq=9;
        bad.Nodes[0].X=300;
        Host.Send(b.Seat,bad.Encode());
        Check(P.Read(b.Seat.Queue.Single(),b.Seat.Queue[0].Length).Op==P.Refused,"nonpilot denied");
        b.Seat.Queue.Clear();
        bad.Session=11;
        Host.Send(a.Seat,bad.Encode(),true);
        Check(Host.ReadPlanForTest(Ship).Revision==2,"client relay denied");
        bad.Session=12;
        Host.Send(a.Seat,bad.Encode());
        Check(Host.ReadPlanForTest(Ship).Revision==2,"wrong session denied");
        bad.Session=11;
        bad.Vessel=Other;
        Host.Send(a.Seat,bad.Encode());
        Check(Host.ReadPlanForTest(Other).Revision==0,"wrong active vessel denied");
        bad.Vessel=Ship;
        bad.Revision=1;
        Host.Send(a.Seat,bad.Encode());
        Check(Host.ReadPlanForTest(Ship).Revision==2,"stale base denied");
        a.Seat.Queue.Clear();

        // A yields the ship. B's solver is rebuilt with no local FLIGHTPLAN.
        Host.Reopen();
        b.Enter(22,Ship);
        Query.Name="B";
        Run(a,b);
        Check(b.View().SequenceEqual(second) && b.Ready() && b.Projection(),"durable takeover");
        bad.Seq=10;
        bad.Revision=2;
        Host.Send(a.Seat,bad.Encode());
        Check(Host.ReadPlanForTest(Ship).Revision==2,"late former pilot refused");
        b.Edit(third);
        b.Tick();
        Check(a.Seat.Queue.Count>0,"broadcast queued");
        a.Seat.Queue.Clear();
        b.Seat.Queue.Clear();
        Run(a,b,22);
        Check(a.View().SequenceEqual(third) && b.Ready(),"missing broadcast and ACK repaired");
        Check(Host.ReadPlanForTest(Ship).Revision==3,"retry idempotent");
        a.Receive(old); b.Receive(oldB);
        Run(a,b);
        Check(a.View().SequenceEqual(third) && b.View().SequenceEqual(third),"prior role replies ignored");
        b.Enter(22,Other);
        Query.Id=Other;
        Host.Switch(b.Seat,Other);
        Run(a,b);
        Check(b.View().Length==0,"other vessel empty");
        b.Edit(first);
        Run(a,b);
        Check(Host.ReadPlanForTest(Other).Revision==1 && a.View().SequenceEqual(third),"ship isolation");
        b.Enter(22,Ship);
        Query.Id=Ship;
        Host.Switch(b.Seat,Ship);
        Run(a,b);
        Check(b.View().SequenceEqual(third),"return to first vessel");
        b.Edit(empty);
        Run(a,b);
        Check(a.View().Length==0 && Host.ReadPlanForTest(Ship).Revision==4,"delete sync");
        Host.Reopen();
        Check(Host.ReadPlanForTest(Ship).Nodes.Length==0 && Host.ReadPlanForTest(Other).Nodes.Length==1,"delete durable");
        Check(P.Read(a.Last,a.Last.Length-1)==null,"truncated");
        var poisoned=(byte[])a.Last.Clone();
        Buffer.BlockCopy(BitConverter.GetBytes(double.NaN),0,poisoned,poisoned.Length-8,8);
        Check(P.Read(poisoned,poisoned.Length)==null,"NaN denied");
        var file=Path.Combine(args[0],"NSP-Plan-"+Ship.ToString("N")+".bin");
        var bytes=File.ReadAllBytes(file);
        bytes[0]^=1;
        File.WriteAllBytes(file,bytes);
        Host.Reopen();
        bool invalid=false;
        try { Host.ReadPlanForTest(Ship); } catch(InvalidDataException) { invalid=true; }
        Check(invalid,"corrupt plan refused");
        Console.WriteLine("PASS maneuver transfer, 2 clients with KSP doubles, checks="+checks);
    }
}
