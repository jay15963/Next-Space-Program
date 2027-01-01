// Test methods only. Never invoke the server entry point or initialize networking.
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Client;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Context;
using Server.Message;
using Server.System;
using Server.System.Vessel;
using Bridge = Nsp.Server.CheckpointBridge;
using Parts = System.Collections.Generic.Dictionary<System.Guid, uint[]>;
using Inputs = System.Collections.Generic.Dictionary<System.Guid, long>;

internal static class HostHookTests
{
    private static string Craft(Guid id, params int[] parts)
    {
        var s = new StringBuilder("pid = " + id.ToString("N") + "\nname = Test\n");
        foreach (var group in new[] { "ORBIT", "ACTIONGROUPS", "DISCOVERY", "FLIGHTPLAN", "CTRLSTATE", "VESSELMODULES" })
            s.Append(group + "\n{\n\tn = 1\n}\n");
        foreach (int part in parts)
            s.Append("PART\n{\n\tname = unit\n\tuid = " + part + "\n}\n");
        return s.ToString();
    }

    private static void Check(bool ok, string error)
    {
        if (!ok) throw new Exception(error);
    }

    private static ClientStructure LocalPeer()
    {
        // Do not run ClientStructure's constructor: it starts a send worker.
        // The real sync handler only enqueues messages on this in-memory peer.
        var peer = (ClientStructure)FormatterServices.GetUninitializedObject(typeof(ClientStructure));
        peer.PlayerName = "LocalSyncFixture";
        typeof(ClientStructure).GetField("<SendMessageQueue>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(peer, new ConcurrentQueue<IServerMessageBase>());
        return peer;
    }

    private static void CheckVesselSyncBytes()
    {
        var peer = LocalPeer();
        var queue = peer.SendMessageQueue;
        var sync = typeof(VesselMsgReader).GetMethod("HandleVesselsSync", BindingFlags.NonPublic | BindingFlags.Static);
        var request = (VesselSyncMsgData)Activator.CreateInstance(typeof(VesselSyncMsgData), true);
        var utf8 = new UTF8Encoding(false, true);
        Check(VesselStoreSystem.CurrentVessels.IsEmpty, "Sync fixture requires an empty vessel store");
        var id = Guid.NewGuid();
        try
        {
            foreach (string name in new[] { "Orbital", "Estação São João 🚀" })
            {
                string craft = Craft(id, 91).Replace("name = Test", "name = " + name);
                VesselStoreSystem.CurrentVessels[id] = new Server.System.Vessel.Classes.Vessel(craft);
                string expected = VesselStoreSystem.GetVesselInConfigNodeFormat(id);
                Check(expected.Contains(name), "Vessel text lost the fixture name before sync");
                sync.Invoke(null, new object[] { peer, request });
                Check(queue.TryDequeue(out var message) && queue.IsEmpty, "Expected one vessel sync reply");
                var proto = (VesselProtoMsgData)message.Data;
                Check(proto.VesselId == id && proto.NumBytes == utf8.GetByteCount(expected) &&
                      proto.Data.Length == proto.NumBytes &&
                      utf8.GetString(proto.Data, 0, proto.NumBytes) == expected,
                      "Truncated vessel sync reply: declared " + proto.NumBytes + ", encoded " + utf8.GetByteCount(expected));
            }
        }
        finally { VesselStoreSystem.CurrentVessels.TryRemove(id, out _); }
        Console.WriteLine("PASS sync queue: ASCII, accented names and supplementary Unicode");
    }

    private static void CheckShadow(string universe)
    {
        var marker = Path.Combine(universe,"NSP-Fleet.shadow");
        var output = new StringWriter();
        var console = Console.Out;
        var reader = new VesselMsgReader();
        var peer = LocalPeer();
        var factory = ServerContext.ClientMessageFactory;
        var main = Guid.NewGuid();
        var child = Guid.NewGuid();
        void Send(VesselBaseMsgData data) =>
            reader.HandleMessage(peer,factory.CreateNew<VesselCliMsg>(data));
        void Split()
        {
            var d = factory.CreateNewMessageData<VesselDecoupleMsgData>();
            d.GameTime=10; d.VesselId=main; d.NewVesselId=child; d.PartFlightId=6;
            Send(d);
        }
        void Proto(Guid id,int first,int count,double at=11)
        {
            var p = factory.CreateNewMessageData<VesselProtoMsgData>();
            p.GameTime=at; p.VesselId=id;
            p.Data=Encoding.UTF8.GetBytes(Craft(id,Enumerable.Range(first,count).ToArray()));
            p.NumBytes=p.Data.Length;
            Send(p);
        }
        try
        {
            Console.SetOut(output);
            Split();
            Check(!output.ToString().Contains("[NSP.Fleet]"),"Observer active without marker");
            VesselStoreSystem.CurrentVessels[main] = new Server.System.Vessel.Classes.Vessel(
                Craft(main,Enumerable.Range(1,17).ToArray()));
            var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
            VesselStoreSystem.CurrentVessels[a] = new Server.System.Vessel.Classes.Vessel(Craft(a,21,22,23));
            VesselStoreSystem.CurrentVessels[b] = new Server.System.Vessel.Classes.Vessel(Craft(b,24,25,26));
            File.WriteAllText(marker,"");
            VesselStoreSystem.LoadExistingVessels();
            Proto(child,6,12); // child arrives before structural notification
            Split();
            Split();
            Proto(main,1,5);
            Check(SpinWait.SpinUntil(() => VesselStoreSystem.VesselExists(child) &&
                !VesselStoreSystem.GetVesselInConfigNodeFormat(main).Contains("uid = 6"),5000),
                "Observer blocked Luna's stock proto handling");
            var couple=factory.CreateNewMessageData<VesselCoupleMsgData>();
            couple.GameTime=12; couple.VesselId=a; couple.CoupledVesselId=b;
            couple.PartFlightId=23; couple.CoupledPartFlightId=24;
            Send(couple);
            Proto(a,21,6,13);
            Check(SpinWait.SpinUntil(() => !VesselStoreSystem.VesselExists(b) &&
                VesselStoreSystem.GetVesselInConfigNodeFormat(a).Contains("uid = 26"),5000),
                "Observer changed stock coupling");
            var undock=factory.CreateNewMessageData<VesselUndockMsgData>();
            undock.GameTime=14; undock.VesselId=a; undock.NewVesselId=c; undock.PartFlightId=24;
            Send(undock);
            Proto(c,24,3,15);
            Proto(a,21,3,15.5);
            Check(SpinWait.SpinUntil(() => VesselStoreSystem.VesselExists(c) &&
                !VesselStoreSystem.GetVesselInConfigNodeFormat(a).Contains("uid = 26"),5000),
                "Observer changed stock undocking");
            var trace = output.ToString().Split('\n').Where(s=>s.StartsWith("[NSP.Fleet]")).ToArray();
            Check(trace.Length==7 && trace[0].Contains("observer ready") && trace[1].Contains("intent kind=Decouple")
                && trace[2].Contains("observed kind=Decouple group=1 revision=1 parts=17->5+12")
                && trace[4].Contains("observed kind=Couple group=2 revision=1 parts=3+3->6")
                && trace[6].Contains("observed kind=Undock group=2 revision=2 parts=6->3+3"),
                "Unexpected observer result: "+string.Join(" | ",trace));
            Check(!File.Exists(Path.Combine(universe,"NSP-Checkpoint.bin")), "Observer wrote a checkpoint");
        }
        finally
        {
            Console.SetOut(console);
            File.Delete(marker);
            VesselStoreSystem.CurrentVessels.Clear();
            VesselStoreSystem.LoadExistingVessels();
        }
        Console.WriteLine("PASS Luna message reader: 5+12, inverted delivery, duplicate, independent couple and undock");
    }

    public static void Main()
    {
        string universe = ServerContext.UniverseDirectory;
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "NSP-HookTest.flag")) ||
            Directory.GetFileSystemEntries(universe).Length != 0)
            throw new Exception("A new, explicitly marked test folder is required");
        string snapshot = Path.Combine(universe, "NSP-Checkpoint.bin");
        string vessels = Path.Combine(universe, "Vessels");
        Directory.CreateDirectory(vessels);

        // No settings or parts catalog are loaded in this isolated method test.
        Server.Settings.Structures.GeneralSettings.SettingsStore.ModControl = false;
        VesselStoreSystem.LoadExistingVessels();
        CheckVesselSyncBytes();
        CheckShadow(universe);
        File.WriteAllText(Path.Combine(universe, "NSP-Parts.txt"), "1.2.3.4.5.6");
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        string small = Path.Combine(vessels, b + ".txt");
        VesselDataUpdater.RawConfigNodeInsertOrUpdate(a, Craft(a, 1, 2, 3));
        VesselDataUpdater.RawConfigNodeInsertOrUpdate(b, Craft(b, 4, 5, 6));
        Check(SpinWait.SpinUntil(() => File.Exists(snapshot), 5000), "No checkpoint for 3+3");
        VesselStoreSystem.BackupVessels();
        Check(File.Exists(small), "Missing projection");
        Console.WriteLine("PASS 3+3 at proto insertion and backup");

        var session = Guid.NewGuid();
        var merge = Guid.NewGuid();
        var inputs = new Inputs { { a,0 }, { b,0 } };
        Bridge.ImportFleet(session,1);
        var target = new Parts { { a,new uint[]{1,2,3,4,5,6} } };
        long Confirm(Func<Guid,long,bool> allowed) => Bridge.ConfirmFleet(session,1,merge,inputs,target,allowed);
        bool Allow(Guid id,long rev) => (id==a || id==b) && rev==0;
        Check(Confirm(Allow)==0, "old composition confirmed a future merge");

        // Force inverted arrival: the new vessel appears before the other is removed.
        VesselDataUpdater.RawConfigNodeInsertOrUpdate(a, Craft(a, 1, 2, 3, 4, 5, 6));
        Check(SpinWait.SpinUntil(() => VesselStoreSystem.GetVesselInConfigNodeFormat(a).Contains("uid = 6"), 5000),
              "New proto missing");
        Check(Confirm(Allow)==0,"overlapping vessels confirmed");
        VesselStoreSystem.RemoveVessel(b);
        Check(SpinWait.SpinUntil(() => !File.Exists(small), 5000), "File removal failed");

        // No backup in between, just reload the authoritative group from disk.
        VesselStoreSystem.CurrentVessels.Clear();
        VesselStoreSystem.LoadExistingVessels();
        Check(VesselStoreSystem.CurrentVessels.Count == 1 &&
              VesselStoreSystem.GetVesselInConfigNodeFormat(a).Contains("uid = 6"), "Stale projection");
        Console.WriteLine("PASS 6 before removal, reload without next backup");
        string fleet = Path.Combine(universe,"NSP-Fleet.bin");
        var before = File.ReadAllBytes(fleet);
        Check(Confirm((id,rev)=>id==a)==0 && File.ReadAllBytes(fleet).SequenceEqual(before),
            "one missing approval changed the ledger");
        Check(Confirm(Allow)==1 && Confirm(Allow)==1, "merge not committed exactly once");

        // Recover the last complete assembly when an interrupted split loses
        // half of the active store before a regular Luna backup.
        VesselStoreSystem.CurrentVessels[a] = new Server.System.Vessel.Classes.Vessel(Craft(a, 1, 2, 3));
        VesselStoreSystem.BackupVessels();
        VesselStoreSystem.CurrentVessels.Clear();
        VesselStoreSystem.LoadExistingVessels();
        Check(VesselStoreSystem.GetVesselInConfigNodeFormat(a).Contains("uid = 6"), "Partial image committed");
        Console.WriteLine("PASS interrupted split retained last complete assembly");

        // Reverse order: remove one file while the remaining proto still has 3 parts.
        VesselStoreSystem.CurrentVessels[a] = new Server.System.Vessel.Classes.Vessel(Craft(a, 1, 2, 3));
        VesselStoreSystem.CurrentVessels[b] = new Server.System.Vessel.Classes.Vessel(Craft(b, 4, 5, 6));
        VesselStoreSystem.BackupVessels();
        VesselStoreSystem.RemoveVessel(b);
        Check(SpinWait.SpinUntil(() => !File.Exists(small), 5000), "File removal failed");
        VesselStoreSystem.CurrentVessels.Clear();
        VesselStoreSystem.LoadExistingVessels();
        Check(VesselStoreSystem.CurrentVessels.Count == 2 &&
              VesselStoreSystem.GetVesselInConfigNodeFormat(b).Contains("uid = 6"), "Missing second ship");
        Console.WriteLine("PASS removal before merged proto retained 3+3");
        var split = Guid.NewGuid();
        var divided = new Parts { { a,new uint[]{1,2,3} }, { b,new uint[]{4,5,6} } };
        long Separate(long version) => Bridge.ConfirmFleet(session,1,split,new Inputs {{a,version}},divided,
            (id,rev)=>id==a);
        divided[b][2]=5;
        Check(Separate(1)==0,"confirmed an unexpected output roster");
        divided[b][2]=6;
        Check(Separate(0)==0 && Separate(1)==2 && Separate(1)==2 && Confirm(Allow)==0,
            "split receipt, stale replay or revision mismatch");
        Console.WriteLine("PASS durable 3+3 -> 6 -> 3+3 with explicit host approval and reload");
    }
}
