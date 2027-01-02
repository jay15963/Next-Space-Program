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
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Context;
using Server.Message;
using Store = Server.System.VesselStoreSystem;
using CrewStore = Server.System.KerbalSystem;

// The host treats the personal record as opaque bytes. These synthetic records
// model the slot counts, not KSP serialization or event order on a live connection.
internal static class InventoryProbe
{
    static readonly Guid Id = Guid.NewGuid();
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
    static void Personal(ClientStructure p,int n)
    {
        var m=ServerContext.ClientMessageFactory.CreateNewMessageData<KerbalProtoMsgData>();
        m.Kerbal.KerbalName=Crew;
        m.Kerbal.KerbalData=Encoding.UTF8.GetBytes("name = "+Crew+"\ntype = Crew\n"+Inventory("INVENTORY",n));
        m.Kerbal.NumBytes=m.Kerbal.KerbalData.Length;
        new KerbalMsgReader().HandleMessage(p,ServerContext.ClientMessageFactory.CreateNew<KerbalCliMsg>(m));
    }

    static void Hold(ClientStructure p,int n,double t)
    {
        var text=new StringBuilder($"pid = {Id:N}\nname = Test\ntype = Ship\n");
        foreach(var group in new[]{"ORBIT","ACTIONGROUPS","DISCOVERY","FLIGHTPLAN","CTRLSTATE","VESSELMODULES"})
            text.Append(group+"\n{\n\tn = 1\n}\n");
        text.Append("PART\n{\n\tname = mk1pod.v2\n\tuid = 101\n\tcrew = "+Crew+"\n"+Inventory("MODULE",n)+"}\n");
        var m=ServerContext.ClientMessageFactory.CreateNewMessageData<VesselProtoMsgData>();
        m.GameTime=t; m.VesselId=Id; m.Reason=t==1?"Flight ready (launch)":"EVA inventory"; m.ForceReload=true;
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
        var v=msgs.OfType<VesselProtoMsgData>().Single();
        var person=msgs.OfType<KerbalReplyMsgData>().Single().Kerbals.Single();
        int hold=Qty(Encoding.UTF8.GetString(v.Data,0,v.NumBytes));
        int personal=Qty(Encoding.UTF8.GetString(person.KerbalData,0,person.NumBytes));
        int diskv=Qty(File.ReadAllText(Path.Combine(Store.VesselsPath,Id+".txt")));
        int diskp=Qty(File.ReadAllText(Path.Combine(CrewStore.KerbalsPath,Crew+".txt")));
        if(hold!=diskv || personal!=diskp)throw new Exception("sync differs from disk");
        if(label.StartsWith("init-") && (hold!=2 || personal!=0)) throw new Exception("initial state");
        if(label=="normal" && (hold!=1 || personal!=1)) throw new Exception("transfer failed");
        Console.WriteLine($"T05 {label} cargo={hold} personal={personal} total={hold+personal} disk=same");
        return hold+personal;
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
        Peer(19998); // Another player remains after the sender disconnects.
        Hold(p,2,1); Personal(p,0); Observe("init-"+trial);
        // Model delivery of just one channel, both, or a delayed previous value.
        if(trial!="hold-only") Personal(p,1);
        if(trial!="personal-only") Hold(p,1,2);
        if(trial=="replay-personal") Personal(p,0);
        if(trial=="replay-cargo") Hold(p,2,2);
        if(trial=="older-cargo") Hold(p,2,1.5);
        ClientConnectionHandler.DisconnectClient(p,"simulated interruption");
        return Observe(trial)==2 ? 0 : 2;
    }
}
