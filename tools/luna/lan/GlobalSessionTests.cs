using System;
using P = Nsp.Time.ManeuverWire;
using F = Nsp.Time.FmrsWire;
using Nsp.Career;
using C = Nsp.Career.CareerWire;
using LmpCommon.Locks;
using System.Linq;
using System.Net;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Collections.Concurrent;
using System.Threading;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data;
using Nsp.Time;
using Nsp.Server;
using Server.Client;
using Server.Context;
using Server.System;
using Server.Settings.Structures;
using Hull=Server.System.Vessel.Classes.Vessel;
using W=Nsp.Editor.WorkshopWire;

internal class GlobalSessionTests
{
    static ClockPlugin plugin;
    static bool career;
    static readonly Guid ship = new Guid("aaaaaaaa-eeee-1111-2222-dddddddddddd");
    static string root => ServerContext.UniverseDirectory;
    static void Check(bool b,string label) { if (!b) throw new Exception(label); }
    static ClientStructure Peer(string name,int port)
    {
        var peer=(ClientStructure)FormatterServices.GetUninitializedObject(typeof(ClientStructure));
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var link=typeof(ClientStructure).GetField("<Connection>k__BackingField",flags);
        var cn=FormatterServices.GetUninitializedObject(link.FieldType);
        var ip=port==15701 ? IPAddress.Loopback : IPAddress.Parse("127.0.0.2");
        link.FieldType.GetField("m_remoteEndPoint",flags).SetValue(cn,new IPEndPoint(ip,port));
        link.SetValue(peer,cn);
        typeof(ClientStructure).GetField("<SendMessageQueue>k__BackingField",flags)
            .SetValue(peer,new ConcurrentQueue<IServerMessageBase>());
        peer.PlayerName=name; peer.Authenticated=true; peer.ConnectionStatus=LmpCommon.Enums.ConnectionStatus.Connected;
        plugin.OnClientAuthenticated(peer);
        return peer;
    }

    static Wire.Frame Frame(ClientStructure c)
    {
        var data=c.SendMessageQueue.Select(m=>m.Data).OfType<ModMsgData>().Last(m=>m.ModName==Wire.Channel);
        return Wire.Frame.Parse(data.Data,data.NumBytes) ?? throw new Exception("clock");
    }

    static void Send(ClientStructure c,string name,byte[] bytes)
    {
        var d=ServerContext.ClientMessageFactory.CreateNewMessageData<ModMsgData>();
        d.ModName=name; d.Reliable=true; d.Relay=false; d.Data=bytes; d.NumBytes=bytes.Length;
        var msg=ServerContext.ClientMessageFactory.CreateNew<ModCliMsg>(d);
        plugin.OnMessageReceived(c,msg);
        Check(msg.Handled,"unhandled "+name);
    }
    static void Join(ClientStructure c)
    {
        var f=Frame(c);
        Send(c,Wire.Channel,new Wire.Command{Session=f.Session,Revision=f.Revision,Seq=1,Alarm=double.PositiveInfinity,
            Warning=f.Warning}.Encode());
    }
    static void Say(ClientStructure c,byte op,long t) =>
        Send(c,QuickWire.Channel,QuickWire.Encode(op,Frame(c).Session,t));

    static void Expect(ClientStructure c,byte opcode,long t)
    {
        var d=c.SendMessageQueue.Select(m=>m.Data).OfType<ModMsgData>().Last(m=>m.ModName==QuickWire.Channel);
        Check(QuickWire.TryRead(d.Data,d.NumBytes,out var op,out var id,out var token) &&
            id==Frame(c).Session && token==t && opcode==op,"expected "+opcode+" got "+d.Data[0]);
    }

    // Exercise the installed plugin's real mod-message handler and send queues,
    // including the unsolicited updates sent to the other editor.
    sealed class Editor
    {
        readonly ClientStructure client;
        int received;
        long visit;
        public Editor(ClientStructure c) { client=c; }
        public void Enter(long id)
        {
            visit=id;
            Send(client,W.Channel,new W(W.Join,Frame(client).Session,id,0,0).Encode());
        }
        public void Leave() => Send(client,W.Channel,new W(W.Leave,Frame(client).Session,visit,0,0).Encode());
        public void Edit(long seq,long revision,string text) =>
            Send(client,W.Channel,new W(W.Edit,Frame(client).Session,visit,seq,revision,text).Encode());
        public void Read(long seq,long revision,string text,byte op=W.State)
        {
            var packets=client.SendMessageQueue.Select(m=>m.Data).OfType<ModMsgData>().Where(d=>d.ModName==W.Channel).ToArray();
            string label=client.PlayerName+" workshop visit "+visit+" seq "+seq+" rev "+revision;
            Check(packets.Length==received+1,label+" response count");
            var data=packets[received++];
            var msg=W.Read(data.Data,data.NumBytes);
            Check(msg!=null && msg.Session==Frame(client).Session && msg.Visit==visit &&
                msg.Op==op && msg.Seq==seq && msg.Revision==revision && msg.Craft==text,label+" payload");
        }
    }

    static string Design(int top,int bottom) =>
        "ship = Projeto comum\ntype = VAB\nPART\n{\npart = pod_1\npos = 0,1,0\nrot = 0,0,0,1\n"+
        "RESOURCE\n{\nname = ElectricCharge\namount = "+top+"\n}\nlink = tank_2\nattN = bottom,tank_2\n}\n"+
        "PART\n{\npart = tank_2\npos = 0,0,0\nrot = 0,0,0,1\nRESOURCE\n{\nname = LiquidFuel\namount = "+bottom+
        "\n}\nattN = top,pod_1\n}\n";

    static void SharedBuild(Editor x,Editor y)
    {
        x.Enter(1); x.Read(0,1,"");
        x.Edit(1,1,Design(10,20)); x.Read(1,2,Design(10,20));
        y.Enter(7); y.Read(0,2,Design(10,20));
        // Both participants edited revision 2 before receiving each other's work.
        x.Edit(2,2,Design(11,20)); x.Read(2,3,Design(11,20)); y.Read(0,3,Design(11,20));
        y.Edit(1,2,Design(10,21)); y.Read(1,4,Design(11,21)); x.Read(0,4,Design(11,21));
        x.Edit(3,4,Design(12,21)); x.Read(3,5,Design(12,21)); y.Read(0,5,Design(12,21));
        y.Edit(2,4,Design(13,21)); y.Read(2,5,Design(12,21),W.Conflict);
        y.Leave(); y.Enter(8); y.Read(0,5,Design(12,21));
        x.Leave(); y.Leave();
        Console.WriteLine("PASS T08 guest merge, conflict and editor re-entry");
    }

    static string Craft(int uid) =>
        "pid = "+ship.ToString("N")+"\nname = Trial\n"+string.Concat(new[]{"ORBIT","ACTIONGROUPS","DISCOVERY","FLIGHTPLAN","CTRLSTATE","VESSELMODULES"}
        .Select(k=>k+"\n{\n\tn = 1\n}\n"))+"PART\n{\n\tname = unit\n\tuid = "+uid+"\n\tcrew = Test\n\tRESOURCE\n\t{\n\t\tname = LiquidFuel\n\t\tamount = 25\n\t}\n}\n";

    static void PlanFocus(ClientStructure c)
    {
        var f=Frame(c);
        Send(c,Wire.Channel,new Wire.Command{Session=f.Session,Revision=f.Revision,Seq=2,
            Vessel=ship,Alarm=double.PositiveInfinity,Warning=f.Warning}.Encode());
        Send(c,P.Channel,new P {Session=f.Session, Visit=1, Vessel=ship, Op=P.Open}.Encode());
    }

    static P PlanLast(ClientStructure c)
    {
        var d=c.SendMessageQueue.Select(m=>m.Data).OfType<ModMsgData>().Last(m=>m.ModName==P.Channel);
        return P.Read(d.Data,d.NumBytes);
    }

    static void PlanWrite(ClientStructure c,int seq,int rev,int x)
    {
        Send(c,P.Channel,new P {Vessel=ship,Session=Frame(c).Session,Visit=1,Op=P.Set,Seq=seq,
            Revision=rev, Nodes=new[]{new P.Node(3000,x,2,3)},Target=1,Patches=6}.Encode());
    }

    static void CheckPlans(ClientStructure a,ClientStructure b,bool save)
    {
        PlanFocus(a); PlanFocus(b);
        if(!save)
        {
            Check(PlanLast(a).Nodes.Single().X==5 && PlanLast(b).Nodes.Single().X==5,"plan F9 restore");
            Console.WriteLine("PASS T10 both solvers receive saved maneuver after F9");
            return;
        }
        Check(LockSystem.AcquireLock(new LockDefinition(LockType.Control,a.PlayerName,ship),true,out _),"A control");
        PlanWrite(a,1,0,4);
        Check(PlanLast(b).Revision==1 && PlanLast(b).Nodes.Single().X==4,"A -> B");
        PlanWrite(b,1,1,7);
        Check(PlanLast(b).Op==P.Refused,"B spectator");
        Check(LockSystem.AcquireLock(new LockDefinition(LockType.Control,b.PlayerName,ship),true,out _),"B control");
        PlanWrite(b,2,1,5);
        Check(PlanLast(a).Revision==2 && PlanLast(a).Nodes.Single().X==5,"B -> A");
        Console.WriteLine("PASS T03 maneuver control and handoff");
    }

    static void Fmrs(ClientStructure c,byte op,long t,byte expected)
    {
        long id=Frame(c).Session;
        var old=c.SendMessageQueue.Count;
        Send(c,F.Channel,F.Encode(op,id,t));
        var msg=c.SendMessageQueue.Skip(old).Select(m=>m.Data).OfType<ModMsgData>().Single(m=>m.ModName==F.Channel);
        Check(F.TryRead(msg.Data,msg.NumBytes,out var command,out var session,out var token) &&
            session==id && token==t && command==expected,"FMRS "+op+" expected "+expected+" got "+msg.Data[0]);
    }

    static void Solo(ClientStructure a)
    {
        var handler=typeof(Server.Plugin.LmpPlugin).Assembly.GetType("Server.Plugin.LmpPluginHandler");
        var plugins=(System.Collections.IList)handler.GetProperty("LoadedPlugins",
            BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        plugins.Add(plugin);
        GeneralSettings.SettingsStore.ModControl=false;
        GeneralSettings.SettingsStore.MaxPlayers=5;
        // Pause the guest exactly between plugin approval and the native handshake reader.
        var pending=TrialPeers.Connect(15703);
        var attempt=TrialPeers.Request("PilotoB");
        plugin.OnMessageReceived(pending,attempt);
        Check(!attempt.Handled,"unexpected refusal");
        Fmrs(a,F.Reserve,1,F.Refused);
        ClientConnectionHandler.DisconnectClient(pending);
        Fmrs(a,F.Reserve,1,F.Refused);
        int n=a.SendMessageQueue.Count;
        Send(a,F.Channel,F.Encode(F.Reserve,Frame(a).Session-1,1));
        Send(a,F.Channel,new byte[16]);
        Send(a,F.Channel,F.Encode(F.Active,Frame(a).Session,1));
        Check(n==a.SendMessageQueue.Count,"FMRS stale session, truncated or server-only op");
        Fmrs(a,F.Reserve,2,F.Reserved);
        Fmrs(a,F.Reserve,2,F.Reserved);
        Say(a,QuickWire.Save,1); Expect(a,QuickWire.Busy,1);
        Fmrs(a,F.Release,2,F.Released);
        Fmrs(a,F.Reserve,2,F.Refused);
        Fmrs(a,F.Reserve,3,F.Reserved);
        var expiry=typeof(ClockPlugin).GetField("fmrsExpiry",BindingFlags.Instance|BindingFlags.NonPublic);
        expiry.SetValue(plugin,-1d);
        Fmrs(a,F.Start,3,F.Refused);
        Fmrs(a,F.Reserve,4,F.Reserved);
        Fmrs(a,F.Start,4,F.Active);
        var denied=TrialPeers.Connect(15703);
        TrialPeers.Send(denied,"PilotoB");
        Check(!denied.Authenticated && denied.DisconnectClient && denied.SendMessageQueue.IsEmpty &&
            Frame(a).Players==1,"active recovery leaked join");
        expiry.SetValue(plugin,-1d);
        Fmrs(a,F.Start,4,F.Active);
        Fmrs(a,F.Release,2,F.Refused);
        Say(a,QuickWire.Load,2); Expect(a,QuickWire.Busy,2);
        if (career) Transfer(a,"B",10,0,C.Busy);
        Fmrs(a,F.Release,4,F.Released);
        Fmrs(a,F.Start,4,F.Refused);
        Check(!denied.Authenticated && !ServerContext.Clients.ContainsKey(denied.Endpoint),"automatic retry");
        Console.WriteLine("PASS T11 pending handshake wins, active recovery refuses guest before admission");
        Console.WriteLine("PASS T11 solo, stale, replay, reservation expiry, active lock, F5/F9");
    }

    static C Balance(ClientStructure c)
    {
        var d=c.SendMessageQueue.Select(m=>m.Data).OfType<ModMsgData>().Last(m=>m.ModName==C.Channel);
        var balance=C.Read(d.Data,d.NumBytes);
        Check(balance!=null && balance.Session==Frame(c).Session,"wrong balance session");
        return balance;
    }

    static C Transfer(ClientStructure c,string dest,decimal funds,decimal science,byte result,
        Guid? id=null,Guid? generation=null,int? revision=null)
    {
        var account=Balance(c);
        var request=new C { Op=C.Transfer, Session=account.Session, Id=id??Guid.NewGuid(),
            Generation=generation??account.Generation, Revision=revision??account.Revision,
            Agency=dest, Funds=funds, Science=science };
        int count=c.SendMessageQueue.Count;
        Send(c,C.Channel,request.Encode());
        var response=Balance(c);
        Check(c.SendMessageQueue.Count>count && response.Id==request.Id && response.Op==result,
            "transfer expected "+result+" got "+response.Op);
        return response;
    }

    static void Accounts(bool save,ClientStructure a,ClientStructure b)
    {
        string old=Path.Combine(AppContext.BaseDirectory,"ledger-generation");
        Check(Balance(a).Agency=="A" && Balance(b).Agency=="B","wrong agency");
        if(save)
        {
            var initial=Balance(a);
            var n=a.SendMessageQueue.Count;
            Send(a,C.Channel,initial.Encode());
            Send(a,C.Channel,new byte[9]);
            Check(a.SendMessageQueue.Count==n,"accepted balance from client");
            Transfer(b,"A",1,0,C.Refused);
            Transfer(a,"A",1,1,C.Refused);
            Transfer(a,"B",125,10,C.Applied,ship);
            Transfer(b,"A",1,0,C.Refused,revision:0);
            Transfer(a,"B",125,11,C.Refused,ship);
            File.WriteAllText(old,initial.Generation.ToString());
        }
        else
        {
            var previous=Guid.Parse(File.ReadAllText(old));
            Check(Balance(a).Generation!=previous,"career generation retained");
            Transfer(a,"B",1,1,C.Refused,generation:previous);
        }
        var receipt=Transfer(a,"B",125,10,C.Duplicate,ship,revision:0);
        Check(receipt.Funds==375 && Balance(b).Funds==125 && receipt.Science==40 &&
            Balance(b).Science==10 && receipt.Revision==1,"career not restored");
        Console.WriteLine("PASS T06 agency identity, stale requests, transfers, replay "+(save ? "before F5" : "after F9"));
    }

    static void Main(string[] args)
    {
        string dir=AppContext.BaseDirectory;
        Check(File.Exists(Path.Combine(dir,"T10.fixture")),"scratch only");
        bool save=args[0]=="save";
        career=args[1]=="career";
        ConnectionSettings.SettingsStore.ListenAddress="127.0.0.1";
        TimeContext.StartTime=DateTime.UtcNow;
        GlobalBoot.Prepare();
        if(save) foreach(var sub in new[]{"Vessels","Scenarios","Kerbals","Crafts"}) Directory.CreateDirectory(Path.Combine(root,sub));
        string crew=Path.Combine(root,"Kerbals","Test.txt"), old=Path.Combine(dir,"old");
        if (save && career)
        {
            using var seed=CareerLedger.Create(root,
                new Agency("A",new[]{"PilotoA"},500,50,new[]{"start"}),
                new Agency("B",new[]{"PilotoB"},0,0,new[]{"start"}));
        }
        plugin=new ClockPlugin(); plugin.OnServerStart();
        var a=Peer("PilotoA",15701);
        Join(a);
        if(!save)
        {
            var before=File.ReadAllLines(old);
            Check(Frame(a).Session!=long.Parse(before[0]) && Frame(a).Rate==0,"fresh generation and hold");
            Check(Math.Abs(Frame(a).Ut-double.Parse(before[1]))<0.01,"clock drift");
            Check(File.ReadAllText(crew)=="seated" && File.ReadAllText(Path.Combine(root,"Vessels",ship+".txt")).Contains("uid = 31"),"lost state");
            Check(!File.Exists(Path.Combine(root,"late.txt")),"post-save file survived");
            Send(a,QuickWire.Channel,QuickWire.Encode(QuickWire.Load,long.Parse(before[0]),199));
            Check(!a.SendMessageQueue.Any(m=>m.Data is ModMsgData d && d.ModName==QuickWire.Channel),"old session accepted");
        }
        if (save) Solo(a);
        else Fmrs(a,F.Reserve,1,F.Refused);
        var b=save ? TrialPeers.Connect(15703) : Peer("PilotoB",15702);
        if(save)
        {
            TrialPeers.Send(b,"PilotoB");
            Check(b.Authenticated && Frame(b).Players==2,"manual rejoin failed");
            Console.WriteLine("PASS T11 manual rejoin after release");
        }
        Join(b); plugin.OnUpdate();
        Fmrs(a,F.Reserve,5,F.Refused);
        Fmrs(b,F.Reserve,1,F.Refused);
        if (career) Accounts(save,a,b);
        else
        {
            var mock=new C { Op=C.Transfer, Session=Frame(a).Session, Id=ship,
                Generation=Guid.NewGuid(), Agency="B", Funds=10 };
            Send(a,C.Channel,mock.Encode());
            Check(!File.Exists(Path.Combine(root,CareerLedger.FileName)) &&
                !a.SendMessageQueue.Concat(b.SendMessageQueue).Any(m=>m.Data is ModMsgData d &&
                d.ModName==C.Channel),"unexpected economy in sandbox");
            Console.WriteLine("PASS T06 Sandbox without ledger or balance "+(save?"before F5":"after F9"));
        }
        Console.WriteLine("PASS T11 co-op reservations refused");
        var x=new Editor(a); var y=new Editor(b);
        CheckPlans(a,b,save);
        if(!save)
        {
            Check(Frame(a).Rate==1 && Frame(b).Rate==1 && Frame(a).Ut==Frame(b).Ut,"rejoin");
            Check(!GlobalSlots.HasPending(root),"stale restart");
            y.Enter(1); y.Read(0,5,Design(12,21));
            x.Enter(1); x.Read(0,5,Design(12,21));
            Console.WriteLine("PASS T08 both editors recovered the F5 design after F9");
            Console.WriteLine("PASS T10 restore, crew, clock, stale session, both players ready");
            return;
        }
        SharedBuild(x,y);
        File.WriteAllText(crew,"seated");
        VesselStoreSystem.CurrentVessels[ship]=new Hull(Craft(31));
        Say(b,QuickWire.Save,1); Expect(b,QuickWire.Denied,1);
        b.PlayerName="PilotoA"; Say(b,QuickWire.Load,2); Expect(b,QuickWire.Denied,2); b.PlayerName="PilotoB";
        Say(a,QuickWire.Save,3); Say(b,QuickWire.Refuse,3); Expect(a,QuickWire.Failed,3);
        Say(a,QuickWire.Load,4); Say(a,QuickWire.Ready,4); Say(b,QuickWire.Ready,4); Expect(a,QuickWire.Failed,4);
        Say(a,QuickWire.Save,5); Expect(b,QuickWire.PrepareSave,5);
        if (career) Transfer(b,"A",10,0,C.Busy);
        Say(a,QuickWire.Ready,5); Say(a,QuickWire.Ready,5); Say(b,QuickWire.Ready,4);
        Expect(a,QuickWire.PrepareSave,5);
        Say(b,QuickWire.Ready,5); Expect(a,QuickWire.Saved,5); Expect(b,QuickWire.Saved,5);
        File.WriteAllLines(old,new[]{Frame(a).Session.ToString(),Frame(a).Ut.ToString("R")});
        if (career)
        {
            Transfer(b,"A",100,5,C.Applied);
            Check(Transfer(a,"B",125,10,C.Duplicate,ship).Funds==475,"reply used historical balance");
        }
        y.Enter(9); y.Read(0,5,Design(12,21));
        y.Edit(1,5,Design(12,22)); y.Read(1,6,Design(12,22));
        x.Enter(2); x.Read(0,6,Design(12,22));
        x.Leave(); y.Leave();
        PlanWrite(b,3,2,10);
        Check(PlanLast(a).Nodes.Single().X==10,"plan after F5");
        File.WriteAllText(crew,"gone"); File.WriteAllText(Path.Combine(root,"late.txt"),"late");
        VesselStoreSystem.CurrentVessels[ship]=new Hull(Craft(47)); VesselStoreSystem.BackupVessels();
        Say(a,QuickWire.Load,6); Say(b,QuickWire.Ready,6); Say(a,QuickWire.Ready,6);
        Expect(a,QuickWire.Loading,6); Expect(b,QuickWire.Loading,6);
        Check(GlobalSlots.HasPending(root),"no restart");
        Console.WriteLine("PASS T10 identity, guest, editor, missing F5, duplicate, save and handoff");
        Thread.Sleep(3000);
        Check(Environment.ExitCode==59,"restart code");
    }
}
