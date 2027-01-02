using System;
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

internal class GlobalSessionTests
{
    static ClockPlugin plugin;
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

    static string Craft(int uid) =>
        "pid = "+ship.ToString("N")+"\nname = Trial\n"+string.Concat(new[]{"ORBIT","ACTIONGROUPS","DISCOVERY","FLIGHTPLAN","CTRLSTATE","VESSELMODULES"}
        .Select(k=>k+"\n{\n\tn = 1\n}\n"))+"PART\n{\n\tname = unit\n\tuid = "+uid+"\n\tcrew = Test\n\tRESOURCE\n\t{\n\t\tname = LiquidFuel\n\t\tamount = 25\n\t}\n}\n";

    static void Main(string[] args)
    {
        string dir=AppContext.BaseDirectory;
        Check(File.Exists(Path.Combine(dir,"T10.fixture")),"scratch only");
        bool save=args.Single()=="save";
        ConnectionSettings.SettingsStore.ListenAddress="127.0.0.1";
        TimeContext.StartTime=DateTime.UtcNow;
        GlobalBoot.Prepare();
        if(save) foreach(var sub in new[]{"Vessels","Scenarios","Kerbals","Crafts"}) Directory.CreateDirectory(Path.Combine(root,sub));
        string crew=Path.Combine(root,"Kerbals","Test.txt"), old=Path.Combine(dir,"old");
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
        var b=Peer("PilotoB",15702); Join(b); plugin.OnUpdate();
        if(!save)
        {
            Check(Frame(a).Rate==1 && Frame(b).Rate==1 && Frame(a).Ut==Frame(b).Ut,"rejoin");
            Check(!GlobalSlots.HasPending(root),"stale restart");
            Console.WriteLine("PASS T10 restore, crew, clock, stale session, both players ready");
            return;
        }
        File.WriteAllText(crew,"seated");
        VesselStoreSystem.CurrentVessels[ship]=new Hull(Craft(31));
        Say(b,QuickWire.Save,1); Expect(b,QuickWire.Denied,1);
        b.PlayerName="PilotoA"; Say(b,QuickWire.Load,2); Expect(b,QuickWire.Denied,2); b.PlayerName="PilotoB";
        Say(a,QuickWire.Save,3); Say(b,QuickWire.Refuse,3); Expect(a,QuickWire.Failed,3);
        Say(a,QuickWire.Load,4); Say(a,QuickWire.Ready,4); Say(b,QuickWire.Ready,4); Expect(a,QuickWire.Failed,4);
        Say(a,QuickWire.Save,5); Expect(b,QuickWire.PrepareSave,5);
        Say(a,QuickWire.Ready,5); Say(a,QuickWire.Ready,5); Say(b,QuickWire.Ready,4);
        Expect(a,QuickWire.PrepareSave,5);
        Say(b,QuickWire.Ready,5); Expect(a,QuickWire.Saved,5); Expect(b,QuickWire.Saved,5);
        File.WriteAllLines(old,new[]{Frame(a).Session.ToString(),Frame(a).Ut.ToString("R")});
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
