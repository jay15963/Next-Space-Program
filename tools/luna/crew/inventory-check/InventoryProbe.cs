using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using LmpCommon.Message.Client;
using LmpCommon.Locks;
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Context;
using Server.Message;
using Store = Server.System.VesselStoreSystem;
using CrewStore = Server.System.KerbalSystem;

// Synthetic slots exercise the actual readers, disk and reconnect queues.
// KSP serialization and the timing of Unity callbacks require a flight.
internal static class InventoryProbe
{
    static readonly Guid Id = Guid.NewGuid(), Suit = Guid.NewGuid();
    const string Crew = "Ana Kerman";
    static ClientStructure Peer(int port, bool register = true)
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var peer=(ClientStructure)FormatterServices.GetUninitializedObject(typeof(ClientStructure));
        var link=typeof(ClientStructure).GetField("<Connection>k__BackingField",flags);
        var cn=FormatterServices.GetUninitializedObject(link.FieldType);
        link.FieldType.GetField("m_remoteEndPoint",flags).SetValue(cn,new IPEndPoint(IPAddress.Loopback,port));
        link.SetValue(peer,cn);
        typeof(ClientStructure).GetField("<SendMessageQueue>k__BackingField",flags)
            .SetValue(peer,new ConcurrentQueue<IServerMessageBase>());
        peer.PlayerName="Test-"+port;
        peer.ConnectionStatus=LmpCommon.Enums.ConnectionStatus.Connected;
        if(register && !ServerContext.Clients.TryAdd(peer.Endpoint,peer)) throw new Exception();
        return peer;
    }

    static string Inventory(string type,int qty)
    {
        var item=qty==0 ? "" : "STOREDPART\n{\npartName = spotLight1\nslotIndex = 0\nquantity = "+qty+"\n}\n";
        return type+"\n{\nname = ModuleInventoryPart\nSTOREDPARTS\n{\n"+item+"}\n}\n";
    }
    static void Personal(ClientStructure p,int n,string state=null)
    {
        var m=ServerContext.ClientMessageFactory.CreateNewMessageData<KerbalProtoMsgData>();
        m.Kerbal.KerbalName=Crew;
        var status=state==null ? "" : "state = "+state+"\n";
        m.Kerbal.KerbalData=Encoding.UTF8.GetBytes("name = "+Crew+"\ntype = Crew\n"+status+
            (n<0 ? "" : Inventory("INVENTORY",n)));
        m.Kerbal.NumBytes=m.Kerbal.KerbalData.Length;
        new KerbalMsgReader().HandleMessage(p,ServerContext.ClientMessageFactory.CreateNew<KerbalCliMsg>(m));
    }

    static void Hold(ClientStructure p,int n,double t,bool external=false,bool suit=false,string reason=null)
    {
        var id=suit?Suit:Id;
        var text=new StringBuilder($"pid = {id:N}\nname = Test\ntype = {(suit?"EVA":"Ship")}\n");
        foreach(var group in new[]{"ORBIT","ACTIONGROUPS","DISCOVERY","FLIGHTPLAN","CTRLSTATE","VESSELMODULES"})
            text.Append(group+"\n{\n\tn = 1\n}\n");
        text.Append("PART\n{\n\tname = "+(suit?"kerbalEVA":"mk1pod.v2")+"\n\tuid = "+(suit?102:101)+"\n");
        if (!external || suit) text.Append("\tcrew = "+Crew+"\n");
        text.Append(Inventory("MODULE",n)+"}\n");
        var m=ServerContext.ClientMessageFactory.CreateNewMessageData<VesselProtoMsgData>();
        m.GameTime=t; m.VesselId=id; m.Reason=reason??(t==1?"Flight ready (launch)":"EVA inventory"); m.ForceReload=true;
        m.Data=Encoding.UTF8.GetBytes(text.ToString()); m.NumBytes=m.Data.Length;
        new VesselMsgReader().HandleMessage(p,ServerContext.ClientMessageFactory.CreateNew<VesselCliMsg>(m));
    }

    static int Qty(string text)
    {
        var f=Regex.Match(text,@"quantity\s*=\s*(\d+)");
        return f.Success ? int.Parse(f.Groups[1].Value) : 0;
    }

    static int Observe(string label)
    {
        Store.BackupVessels(); Store.CurrentVessels.Clear(); Store.LoadExistingVessels();
        var fresh=Peer(19999,false);
        var a=ServerContext.ClientMessageFactory.CreateNewMessageData<VesselSyncMsgData>();
        a.VesselsCount=0;
        new VesselMsgReader().HandleMessage(fresh,ServerContext.ClientMessageFactory.CreateNew<VesselCliMsg>(a));
        var b=ServerContext.ClientMessageFactory.CreateNewMessageData<KerbalsRequestMsgData>();
        new KerbalMsgReader().HandleMessage(fresh,ServerContext.ClientMessageFactory.CreateNew<KerbalCliMsg>(b));
        var msgs=fresh.SendMessageQueue.Select(m=>m.Data);
        var v=msgs.OfType<VesselProtoMsgData>().Single(m=>m.VesselId==Id);
        var suit=msgs.OfType<VesselProtoMsgData>().SingleOrDefault(m=>m.VesselId==Suit);
        var person=msgs.OfType<KerbalReplyMsgData>().Single().Kerbals.Single();
        int hold=Qty(Encoding.UTF8.GetString(v.Data,0,v.NumBytes));
        int personal=Qty(Encoding.UTF8.GetString(person.KerbalData,0,person.NumBytes));
        int diskv=Qty(File.ReadAllText(Path.Combine(Store.VesselsPath,Id+".txt")));
        int diskp=Qty(File.ReadAllText(Path.Combine(CrewStore.KerbalsPath,Crew+".txt")));
        if(hold!=diskv || personal!=diskp)throw new Exception("sync differs from disk");
        if(label.StartsWith("init-") && (hold!=2 || personal!=0)) throw new Exception("initial state");
        if(label.StartsWith("eva-"))
        {
            if(suit==null || Qty(Encoding.UTF8.GetString(suit.Data,0,suit.NumBytes))!=personal ||
                Qty(File.ReadAllText(Path.Combine(Store.VesselsPath,Suit+".txt")))!=personal)
                throw new Exception("suit mirror differs from personal inventory");
        }
        if(label=="normal" && (hold!=1 || personal!=1)) throw new Exception("transfer failed");
        Console.WriteLine($"T05 {label} cargo={hold} personal={personal} total={hold+personal} disk=same");
        return hold+personal;
    }

    static void Expect(int hold,int bag,bool eva=false)
    {
        if(Qty(Store.CurrentVessels[Id].ToString())!=hold ||
            Qty(File.ReadAllText(Path.Combine(CrewStore.KerbalsPath,Crew+".txt")))!=bag ||
            (eva && Qty(Store.CurrentVessels[Suit].ToString())!=bag))
            throw new Exception("premature or missing publication");
    }

    static void Eva(ClientStructure p,ClientStructure observer,string order)
    {
        Hold(p,2,2,true,false,"Crew modified");
        Hold(p,0,2.1,true,true,"Kerbal EVA");
        if(!Server.System.LockSystem.AcquireLock(new LockDefinition(LockType.Control,p.PlayerName,Suit),false,out _) ||
           !Server.System.LockSystem.AcquireLock(new LockDefinition(LockType.Update,p.PlayerName,Id),false,out _))
            throw new Exception("EVA authority");
        observer.SendMessageQueue.Clear();
        Expect(2,0,true);
        for(int i=0;i<order.Length;i++)
        {
            if(order[i]=='S') Hold(p,1,3,true,true);
            if(order[i]=='P') Personal(p,1);
            if(order[i]=='H') Hold(p,1,3,true);
            if(i<2)
            {
                Expect(2,0,true);
                if(!observer.SendMessageQueue.IsEmpty) throw new Exception("partial relay");
            }
        }
        if(order.Length<3)return;
        Expect(1,1,true);
        if(observer.SendMessageQueue.Count!=3) throw new Exception("EVA relay count");
        Hold(p,2,4,true); Personal(p,0); Expect(1,1,true);
        Hold(p,0,4,true,true); Expect(2,0,true);
    }

    public static int Main(string[] args)
    {
        var dir=AppContext.BaseDirectory;
        if(!File.Exists(Path.Combine(dir,"NSP-HookTest.flag"))) throw new Exception("scratch only");
        var trial=args.Single();
        var path=Path.Combine(dir,"Universe-Inv-"+Guid.NewGuid().ToString("N"));
        ServerContext.UniverseDirectory=path;
        Store.VesselsPath=Path.Combine(path,"Vessels");
        Directory.CreateDirectory(Store.VesselsPath);
        Directory.CreateDirectory(CrewStore.KerbalsPath);
        Server.Settings.Structures.GeneralSettings.SettingsStore.ModControl=false;
        Store.LoadExistingVessels();
        var p=Peer(19997);
        var observer=Peer(19998); // Another player remains after the sender disconnects.
        if(trial=="seed")
        {
            Personal(p,-1,"Available"); Hold(p,1,1); Personal(p,1,"Assigned"); Expect(1,1);
            Hold(p,2,2); Personal(p,0,"Assigned"); Expect(2,0);
            return Observe(trial)==2 ? 0 : 2;
        }
        Hold(p,2,1); Personal(p,0); Observe("init-"+trial);
        if(trial.StartsWith("eva-")) Eva(p,observer,trial.Substring(4));
        else if(trial=="redo")
        {
            var crewFile=Path.Combine(CrewStore.KerbalsPath,Crew+".txt");
            var previous=File.ReadAllBytes(crewFile);
            Personal(p,1); Hold(p,1,2); Expect(1,1);
            // Simulate interruption between replacing the vessel and replacing the personal file.
            var log=Path.Combine(path,"NSP-Crew.pending");
            var record=new {
                Vessels=new System.Collections.Generic.Dictionary<Guid,string> { [Id]=Store.CurrentVessels[Id].ToString() },
                Times=new System.Collections.Generic.Dictionary<Guid,double> { [Id]=2 },
                CrewName=Crew, Inventory=File.ReadAllBytes(crewFile)
            };
            File.WriteAllText(log,System.Text.Json.JsonSerializer.Serialize(record));
            File.WriteAllBytes(crewFile,previous);
            Store.CurrentVessels.Clear(); Store.LoadExistingVessels();
            if(File.Exists(log)) throw new Exception("redo incomplete");
            Expect(1,1);
        }
        else if(trial=="mismatch")
        {
            Personal(p,2); Hold(p,1,2); Expect(2,0);
            Personal(p,1); Expect(1,1);
            Hold(p,2,2); Personal(p,0); Expect(1,1);
            Hold(p,2,3); Expect(2,0);
        }
        else if(trial=="reverse")
        {
            Hold(p,1,2); Expect(2,0); Personal(p,1); Expect(1,1);
            Personal(p,0); Expect(1,1); Hold(p,2,3); Expect(2,0);
        }
        else if(trial=="cancel")
        {
            Personal(p,1); Personal(p,0); Hold(p,1,2); Expect(2,0);
            Hold(p,2,3); Personal(p,1); Expect(2,0);
        }
        else if(trial=="reconnect")
        {
            Personal(p,1); ClientConnectionHandler.DisconnectClient(p,"first half");
            var old=p;
            p=Peer(19997); Hold(p,1,2); Expect(2,0);
            Personal(old,1); Hold(old,1,2); Expect(2,0);
            Personal(p,1); Expect(1,1);
        }
        else
        {
            // Model delivery of just one channel, both, or a delayed previous value.
            if(trial!="hold-only") Personal(p,1);
            if(trial!="personal-only") Hold(p,1,2);
            if(trial=="replay-personal") Personal(p,0);
            if(trial=="replay-cargo") Hold(p,2,2);
            if(trial=="older-cargo") Hold(p,2,1.5);
        }
        ClientConnectionHandler.DisconnectClient(p,"simulated interruption");
        return Observe(trial)==2 ? 0 : 2;
    }
}
