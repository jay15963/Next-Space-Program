// Test methods only. Never invoke the server entry point or initialize networking.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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

    // Exercise actual proto/couple/undock handlers and persistence, without a
    // socket. Each run has its own scratch universe. The port location changes
    // on undock, so the old input sizes are not a prediction of the outputs.
    private static void VariableCycle(string parent, int left, int right, int keep, bool inspectWindow = false)
    {
        string universe = Path.Combine(parent,$"pair-{left}-{right}");
        string folder = Path.Combine(universe,"Vessels");
        ServerContext.UniverseDirectory=universe;
        VesselStoreSystem.VesselsPath=folder;
        VesselStoreSystem.CurrentVessels.Clear();
        Directory.CreateDirectory(folder);
        var a=Guid.NewGuid(); var b=Guid.NewGuid(); var c=Guid.NewGuid(); var other=Guid.NewGuid();
        var session=Guid.NewGuid();
        var all=Enumerable.Range(1,left+right).Select(n=>n*7+4000).ToArray();
        var first=all.Take(left).ToArray(); var second=all.Skip(left).ToArray();
        var main=all.Take(keep).ToArray(); var child=all.Skip(keep).ToArray();
        string payload(Guid id,int[] parts) => Craft(id,parts)
            .Replace("uid = "+all[0]+"\n","uid = "+all[0]+"\n\tcrew = Test Pilot\n")
            .Replace("uid = "+all.Last()+"\n","uid = "+all.Last()+"\n\tRESOURCE\n\t{\n\t\tname = ElectricCharge\n\t\tamount = 11.25\n\t\tmaxAmount = 15\n\t}\n");
        var peer=LocalPeer();
        var reader=new VesselMsgReader();
        var factory=ServerContext.ClientMessageFactory;
        void Send(VesselBaseMsgData data) => reader.HandleMessage(peer,factory.CreateNew<VesselCliMsg>(data));
        void CheckExact(Guid id,int[] ids)
        {
            var text=VesselStoreSystem.GetVesselInConfigNodeFormat(id);
            var expected=new Server.System.Vessel.Classes.Vessel(payload(id,ids)).ToString();
            Check(text==expected && (!ids.Contains(all[0]) || text.Contains("Test Pilot")) &&
                (!ids.Contains(all.Last()) || text.Contains("11.25")),"payload lost during restore");
        }
        void Proto(Guid id,int[] ids,double time)
        {
            var p=factory.CreateNewMessageData<VesselProtoMsgData>();
            p.GameTime=time; p.VesselId=id;
            p.Data=Encoding.UTF8.GetBytes(payload(id,ids));
            p.NumBytes=p.Data.Length;
            Send(p);
            Check(SpinWait.SpinUntil(()=>VesselStoreSystem.CurrentVessels.TryGetValue(id,out var v) &&
                v.Parts.GetAllValues().Count()==ids.Length,5000),"waiting for variable proto");
        }
        void Reload()
        {
            VesselStoreSystem.CurrentVessels.Clear();
            VesselStoreSystem.LoadExistingVessels();
        }
        File.WriteAllText(Path.Combine(universe,"NSP-Parts.txt"),string.Join(".",all.Reverse()));
        File.WriteAllText(Path.Combine(universe,"NSP-Fleet.shadow"),"");
        VesselStoreSystem.LoadExistingVessels();
        Proto(other,new[]{9},1);
        Proto(a,first,1);
        Proto(b,second,1);
        VesselStoreSystem.BackupVessels();
        Bridge.ImportFleet(session,1);
        string checkpoint=Path.Combine(universe,"NSP-Checkpoint.bin");
        var before=File.ReadAllBytes(checkpoint);
        var merge=Guid.NewGuid();
        var target=new Parts {{a,all.Select(i=>(uint)i).ToArray()}};
        var inputs=new Inputs {{a,0},{b,0}};
        bool Both(Guid id,long rev) => (id==a||id==b) && rev==0;
        long Join() => Bridge.ConfirmFleet(session,1,merge,inputs,target,Both);
        var couple=factory.CreateNewMessageData<VesselCoupleMsgData>();
        couple.GameTime=2;couple.VesselId=a;couple.CoupledVesselId=b;
        couple.PartFlightId=(uint)first.Last();couple.CoupledPartFlightId=(uint)second.First();
        Send(couple);
        Check(SpinWait.SpinUntil(()=>!File.Exists(Path.Combine(folder,b+".txt")),5000),"removal not settled");
        Check(Join()==0 && File.ReadAllBytes(checkpoint).SequenceEqual(before),"early couple published");
        Proto(a,all,3);
        Bridge.Capture();
        Check(Join()==1 && Join()==1,"variable merge not committed once");
        Reload();
        CheckExact(a,all); CheckExact(other,new[]{9});
        Check(!VesselStoreSystem.VesselExists(b),"absorbed ship reappeared");
        var merged=File.ReadAllBytes(checkpoint);
        var split=factory.CreateNewMessageData<VesselUndockMsgData>();
        split.GameTime=4;split.VesselId=a;split.NewVesselId=c;split.PartFlightId=(uint)child.First();
        Send(split);
        Proto(c,child,5);
        Bridge.Capture();
        Check(File.ReadAllBytes(checkpoint).SequenceEqual(merged),"published overlapping child");
        if (inspectWindow)
        {
            // A joining player may sync after the child proto and before the parent.
            // Preserve the evidence even if the final half of the pair never arrives.
            var ids = new List<string>();
            foreach (var id in new[] { a, c })
                if (VesselStoreSystem.CurrentVessels.TryGetValue(id,out var vessel))
                    ids.AddRange(vessel.Parts.GetAllValues().Select(p => p.Fields.GetSingle("uid").Value));
            int unique = ids.Distinct().Count();
            Console.WriteLine($"T04 split window parts={ids.Count} unique={unique} duplicates={ids.Count-unique} checkpoint=unchanged");
            if (ids.Count != all.Length || !new HashSet<string>(ids).SetEquals(all.Select(i => i.ToString())))
                Environment.ExitCode = 4;
            return;
        }
        Proto(a,main,5.5);
        Bridge.Capture();
        var plan=new Parts {{a,main.Select(i=>(uint)i).ToArray()},{c,child.Select(i=>(uint)i).ToArray()}};
        Check(Bridge.ConfirmFleet(session,1,Guid.NewGuid(),new Inputs {{a,1}},plan,
            (v,rev)=>v==a && rev==1)==2,"variable split failed");
        Reload();
        Check(VesselStoreSystem.CurrentVessels.Count==3,"unexpected hull count");
        CheckExact(a,main); CheckExact(c,child); CheckExact(other,new[]{9});
        var saved=File.ReadAllBytes(checkpoint);
        var ledger=Path.Combine(universe,"NSP-Fleet.bin");
        var file=File.ReadAllBytes(ledger);
        Array.Reverse(target[a]);
        Check(Join()==1 && Bridge.ConfirmFleet(session,1,merge,inputs,target,(id,rev)=>id==a)==0,
            "historical retry bypassed authority or lost receipt");
        target[a][0]=9;
        Check(Join()==0 && File.ReadAllBytes(checkpoint).SequenceEqual(saved) &&
            File.ReadAllBytes(ledger).SequenceEqual(file),"replay rewrote a later state");
        Console.WriteLine($"PASS Luna {left}+{right} -> {all.Length} -> {keep}+{child.Length}, reload, detached ship and late receipt");
    }

    public static void Main(string[] args)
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
        if (args.Contains("--check-split-window"))
        {
            VariableCycle(universe,5,12,5,true);
            return;
        }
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
        Check(Separate(0)==0 && Separate(1)==2 && Separate(1)==2 && Confirm(Allow)==1,
            "split receipt, stale replay or revision mismatch");
        Console.WriteLine("PASS durable 3+3 -> 6 -> 3+3 with explicit host approval and reload");
        VariableCycle(universe,1,1,1);
        VariableCycle(universe,4,2,5);
        VariableCycle(universe,5,12,14);
        VariableCycle(universe,127,1031,23);
    }
}
