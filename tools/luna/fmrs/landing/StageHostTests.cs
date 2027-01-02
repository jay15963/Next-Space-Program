using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using LmpCommon.Locks;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data;
using LmpCommon.Message.Data.Vessel;
using Nsp.Server;
using Nsp.Time;
using Server.Client;
using Server.Context;
using Server.Settings.Structures;
using Server.System;
using F = Nsp.Time.FmrsWire;
using L = Nsp.Time.LandingWire;
using Hull = Server.System.Vessel.Classes.Vessel;
using Store = Server.System.VesselStoreSystem;

// Actual compiled server plugin. The peer and already confirmed physical split
// are injected fixtures. No sockets, game process or restoration of a live save.
internal static class StageHostTests
{
    private static ClockPlugin plugin;
    private static ClientStructure host;
    private static Guid primary, stage;
    private static string initial, landed;
    private static readonly Dictionary<Guid,string> saved = new();
    private static long session, token = 1;
    private static int checks;

    private static void Check(bool ok,string label)
    {
        if (!ok) throw new Exception("T11 stage: "+label);
        checks++;
    }

    private static string Field(string text,string name) =>
        text.Split('\n').Single(s=>s.StartsWith(name+" = ",StringComparison.Ordinal)).Split(" = ",2)[1].Trim();

    private static string ReadHull(string path)
    {
        var text=File.ReadAllText(path).Trim();
        if (text.StartsWith("VESSEL",StringComparison.Ordinal) || text.StartsWith("{",StringComparison.Ordinal))
        {
            int brace=text.IndexOf('{');
            Check(brace>=0 && text.EndsWith("}",StringComparison.Ordinal),"incomplete wrapper");
            text=string.Join("\n",text[(brace+1)..^1].Split('\n').Select(s=>s.StartsWith("\t") ? s[1..] : s));
        }
        return new Hull(text).ToString();
    }

    private static void CompareIdentity(string before,string after)
    {
        foreach (var name in new[]{"pid","persistentId","uid"})
        {
            string[] Values(string text) => text.Split('\n').Select(s=>s.Trim())
                .Where(s=>s.StartsWith(name+" = ",StringComparison.Ordinal)).ToArray();
            Check(Values(before).Length>0 && Values(before).SequenceEqual(Values(after)),"changed "+name);
        }
    }

    private static void ReadImages(string mode,string folder)
    {
        if (mode=="flight")
        {
            var upper=ReadHull(Path.Combine(folder,"t11-primary.txt"));
            primary=Guid.Parse(Field(upper,"pid"));
            saved.Add(primary,upper);
            initial=ReadHull(Path.Combine(folder,"t11-stage.txt"));
            landed=ReadHull(Path.Combine(folder,"t11-wire.txt"));
            var returned=ReadHull(Path.Combine(folder,"t11-returned.txt"));
            var reloaded=ReadHull(Path.Combine(folder,"t11-final.txt"));
            CompareIdentity(upper,returned);
            CompareIdentity(initial,landed);
            CompareIdentity(landed,reloaded);
            Check(Field(returned,"sit")=="ORBITING" && Field(reloaded,"sit")=="LANDED","local scenes");
            stage=Guid.Parse(Field(initial,"pid"));
        }
        else
        {
            foreach(var file in Directory.GetFiles(folder,"*.txt"))
                saved.Add(Guid.Parse(Path.GetFileNameWithoutExtension(file)),ReadHull(file));
            primary=saved.Single(x=>Field(x.Value,"type")=="Probe" && Field(x.Value,"sit")=="ORBITING").Key;
            stage=saved.Single(x=>Field(x.Value,"type")=="Probe" && Field(x.Value,"sit")=="LANDED").Key;
            landed=saved[stage];
            // Legacy runs only recorded the endpoint. This baseline is NOT a flown split.
            initial=landed.Replace("sit = LANDED","sit = FLYING").Replace("landed = True","landed = False")
                .Replace("lastUT = "+Field(landed,"lastUT"),"lastUT = "+Field(landed,"lct"));
            saved.Remove(stage);
        }
        Check(primary!=stage && stage==Guid.Parse(Field(landed,"pid")),"identity");
        Check(Field(landed,"sit")=="LANDED" && Field(initial,"sit")!="LANDED","flight states");
    }

    private static void InstallTicket()
    {
        const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
        var split=typeof(SplitPublication);
        var gate=split.GetField("Gate",flags).GetValue(null);
        lock (gate)
        {
            var tickets=(IDictionary)split.GetField("Stages",flags).GetValue(null);
            var type=split.GetNestedType("SplitStage",BindingFlags.NonPublic);
            tickets.Add(stage,Activator.CreateInstance(type,new object[]{primary,host,initial}));
            Check(SplitPublication.RecoverySource(host,primary,stage)==initial,"split registration");
        }
    }

    private static ModMsgData Send(string name,byte[] bytes)
    {
        var before=host.SendMessageQueue.Count;
        var d=ServerContext.ClientMessageFactory.CreateNewMessageData<ModMsgData>();
        d.ModName=name; d.Reliable=true; d.Relay=false; d.Data=bytes; d.NumBytes=bytes.Length;
        var msg=ServerContext.ClientMessageFactory.CreateNew<ModCliMsg>(d);
        plugin.OnMessageReceived(host,msg);
        Check(msg.Handled,"unhandled "+name);
        return host.SendMessageQueue.Skip(before).Select(m=>m.Data).OfType<ModMsgData>()
            .LastOrDefault(m=>m.ModName==name);
    }

    private static void Reserve(byte op,byte response)
    {
        var reply=Send(F.Channel,F.Encode(op,session,token));
        Check(reply!=null && F.TryRead(reply.Data,reply.NumBytes,out var r,out var s,out var t) &&
            s==session && t==token && r==response,"FMRS op "+op+" expected "+response);
    }

    private static void Stage(byte op,byte response,string text=null,long? customSession=null)
    {
        var data=new L { Op=op,Primary=primary,Booster=stage,Session=customSession??session,Token=token,Vessel=text };
        var d=Send(L.Channel,data.Encode());
        var r=d==null ? null : L.Read(d.Data,d.NumBytes);
        Check(response==0 ? d==null : r!=null && r.Op==response && r.Primary==primary &&
            r.Booster==stage && r.Session==session && r.Token==token,
            "stage op "+op+" expected "+response+" got "+r?.Op);
    }

    private static void FilterHistoricalVessel()
    {
        // The original client is still connected while the local scene runs.
        // A late vessel proto or a death notification must stop at the plugin,
        // before the native reader is allowed to touch the primary.
        var factory=ServerContext.ClientMessageFactory;
        var packet=factory.CreateNewMessageData<VesselProtoMsgData>();
        packet.VesselId=primary;
        packet.Data=System.Text.Encoding.UTF8.GetBytes(initial);
        packet.NumBytes=packet.Data.Length;
        var proto=factory.CreateNew<VesselCliMsg>(packet);
        plugin.OnMessageReceived(host,proto);
        Check(proto.Handled,"historical vessel escaped");
        var removed=factory.CreateNewMessageData<VesselRemoveMsgData>();
        removed.VesselId=primary;
        removed.AddToKillList=true;
        var death=factory.CreateNew<VesselCliMsg>(removed);
        plugin.OnMessageReceived(host,death);
        Check(death.Handled,"historical vessel removal escaped");
    }

    private static void VerifyFleet(bool present)
    {
        var live=Store.CurrentVessels;
        Check(live.Count==saved.Count+(present?1:0),"unexpected vessel count");
        foreach(var p in saved)
            Check(live.TryGetValue(p.Key,out var v) && v.ToString()==p.Value,"unrelated vessel changed");
        if (present) Check(live[stage].ToString()==landed,"changed booster");
        else Check(!live.ContainsKey(stage),"landed before commit");
        Check(live.Values.SelectMany(v=>v.Parts.GetAllValues()).Select(p=>p.Fields.GetSingle("uid").Value)
            .GroupBy(x=>x).All(g=>g.Count()==1),"part duplication");
    }

    private static void Publish(bool disconnect)
    {
        var root=ServerContext.UniverseDirectory;
        Directory.CreateDirectory(Store.VesselsPath);
        var ut=double.Parse(Field(saved[primary],"lastUT"),CultureInfo.InvariantCulture);
        new UniverseClock(root,ut,0).Flush(0);
        foreach(var p in saved) Store.CurrentVessels[p.Key]=new Hull(p.Value);
        Store.BackupVessels();
        VesselContext.RemovedVessels.TryAdd(stage,0);
        plugin=new ClockPlugin();
        plugin.OnServerStart();
        host=TrialPeers.Connect(15701);
        host.PlayerName="PilotoA"; host.Authenticated=true;
        plugin.OnClientAuthenticated(host);
        var clock=(UniverseClock)typeof(ClockPlugin).GetField("clock",BindingFlags.Instance|BindingFlags.NonPublic)
            .GetValue(plugin);
        var frame=host.SendMessageQueue.Select(m=>m.Data).OfType<ModMsgData>().Last(d=>d.ModName==Wire.Channel);
        session=Wire.Frame.Parse(frame.Data,frame.NumBytes).Session;
        Send(Wire.Channel,new Wire.Command { Session=session, Revision=clock.Revision, Seq=1,
            Vessel=primary, Alarm=double.PositiveInfinity }.Encode());
        foreach(var kind in new[] { LockType.Control,LockType.Update })
            Check(LockSystem.AcquireLock(new LockDefinition(kind,host.PlayerName,primary),true,out _),"lock "+kind);
        Reserve(F.Reserve,F.Reserved); Reserve(F.Start,F.Active);
        Stage(L.Check,L.Denied);
        InstallTicket();
        Stage(L.Check,L.Eligible);
        Stage(L.Land,L.Denied,landed);
        Stage(L.Freeze,0);
        var frozen=clock.Ut;
        Check(frozen>=ut,"rewound at freeze");
        if (disconnect)
        {
            plugin.OnClientDisconnect(host);
            var stopped=clock.Ut;
            Stage(L.Land,0,landed);
            Thread.Sleep(65);
            plugin.OnUpdate();
            Check(clock.Ut==stopped && clock.Rate==0,"empty session advanced");
            VerifyFleet(false);
            var replacement=TrialPeers.Connect(15702);
            replacement.PlayerName="PilotoA"; replacement.Authenticated=true;
            plugin.OnClientAuthenticated(replacement);
            Check(!replacement.DisconnectClient && clock.Rate==1,"aborted replay blocked reconnect");
            Thread.Sleep(65);
            plugin.OnUpdate();
            Check(clock.Ut>stopped,"aborted replay kept clock frozen");
            VerifyFleet(false);
            plugin.OnServerStop();
            Console.WriteLine($"PASS T11 disconnect rejects late landing, empty pause and new session checks={checks}");
            return;
        }
        var control=new Wire.Command { Session=session, Revision=clock.Revision, Seq=2, Rate=5,
            Vessel=stage, Alarm=double.PositiveInfinity }.Encode();
        Check(Send(Wire.Channel,control)==null,"historical command escaped");
        FilterHistoricalVessel();
        // During the local flight the ordinary two-second pilot watchdog is
        // intentionally silent. Actual transport disconnects still arrive.
        Thread.Sleep(2160); plugin.OnUpdate();
        Check(clock.Ut==frozen && clock.Rate==1 && !clock.Paused,"clock not frozen");
        Reserve(F.Release,F.Refused);
        Stage(L.Land,0,landed,session+1);
        Stage(L.Land,L.Denied,landed.Replace("sit = LANDED","sit = ORBITING"));
        var timeField="lastUT = "+Field(landed,"lastUT");
        Stage(L.Land,L.Denied,landed.Replace(timeField,"lastUT = "+(frozen+20).ToString("R",CultureInfo.InvariantCulture)));
        Stage(L.Land,L.Denied,landed.Replace(timeField,"lastUT = 0"));
        VerifyFleet(false);
        Check(VesselContext.RemovedVessels.ContainsKey(stage),"premature tombstone removal");
        var file=Path.GetFullPath(Path.Combine(Store.VesselsPath,stage+".txt"));
        Check(Path.GetDirectoryName(file)==Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "Universe","Vessels")) && !File.Exists(file) && !Directory.Exists(file),"scratch path");
        // Force a failed publication in the disposable copy. A directory at
        // the expected filename makes replacement fail on Windows and Unix.
        Directory.CreateDirectory(file);
        try { Stage(L.Land,L.Denied,landed); }
        finally { Directory.Move(file,file+".blocker"); }
        VerifyFleet(false);
        Check(VesselContext.RemovedVessels.ContainsKey(stage) && clock.Ut==frozen,
            "failed write released the stage or clock");
        Check(!Directory.EnumerateFiles(Store.VesselsPath,stage+".txt.*.tmp").Any(),
            "failed write leaked temp file");
        Console.WriteLine("PASS T11 write refusal preserves fleet, tombstone, exclusive lock and UT");
        Stage(L.Land,L.Committed,landed);
        Check(!VesselContext.RemovedVessels.ContainsKey(stage),"tombstone after commit");
        VerifyFleet(true);
        var committed=Store.CurrentVessels[stage];
        Check(File.Exists(file) && File.ReadAllText(file)==landed,"missing durable commit");
        Stage(L.Land,L.Committed,landed);
        Stage(L.Land,L.Denied,landed.Replace("sit = LANDED","sit = FLYING"));
        Check(ReferenceEquals(committed,Store.CurrentVessels[stage]),"duplicate replay replaced booster");
        FilterHistoricalVessel();
        plugin.OnUpdate();
        Check(clock.Ut==frozen,"UT changed before release");
        Reserve(F.Release,F.Released);
        Thread.Sleep(65); plugin.OnUpdate();
        Check(clock.Ut>frozen && clock.Rate==1,"clock did not resume");
        // Do not treat the last pre-flight report as a fresh heartbeat.
        token++;
        Reserve(F.Reserve,F.Refused);
        Send(Wire.Channel,new Wire.Command { Session=session, Revision=clock.Revision, Seq=3,
            Vessel=primary, Alarm=double.PositiveInfinity }.Encode());
        token++;
        Reserve(F.Reserve,F.Reserved); Reserve(F.Start,F.Active);
        Stage(L.Check,L.Denied);
        Reserve(F.Release,F.Released);
        Check(LockSystem.LockQuery.ControlLockBelongsToPlayer(primary,host.PlayerName) &&
            LockSystem.LockQuery.UpdateLockBelongsToPlayer(primary,host.PlayerName),"lost primary locks");
        VerifyFleet(true);
        plugin.OnServerStop();
        File.WriteAllText("frozen.txt",frozen.ToString("R",CultureInfo.InvariantCulture));
        Console.WriteLine($"PASS T11 host freeze UT={frozen:R} resume UT={clock.Ut:R} vessels={Store.CurrentVessels.Count} checks={checks}");
    }

    public static void Main(string[] args)
    {
        Check(File.Exists("T11.fixture") && Path.GetFullPath(".")==AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar),"scratch only");
        ConnectionSettings.SettingsStore.ListenAddress="127.0.0.1";
        TimeContext.StartTime=DateTime.UtcNow;
        ReadImages(args[0],args[1]);
        if (args[2]!="reload") Publish(args[2]=="disconnect");
        else
        {
            Store.LoadExistingVessels();
            VerifyFleet(true);
            var clock=new UniverseClock(ServerContext.UniverseDirectory,0,0);
            Check(clock.Ut>double.Parse(File.ReadAllText("frozen.txt"),CultureInfo.InvariantCulture),"UT not persisted");
            Console.WriteLine($"PASS T11 clean reload mode={args[0]} primary={Field(saved[primary],"sit")} stage={Field(landed,"sit")} checks={checks}");
        }
    }
}
