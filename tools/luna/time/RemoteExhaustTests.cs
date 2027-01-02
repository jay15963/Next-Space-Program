using System;
using System.Collections.Generic;
using System.Reflection;
using LmpClient.Network;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Data;
using Nsp.Time;

// FX-only doubles deliberately have no input, physics, fuel or ignition methods.
namespace HarmonyLib
{
    public class HarmonyPatch : Attribute { public HarmonyPatch() {} public HarmonyPatch(Type type, string name) {} }
    public class HarmonyPrefix : Attribute {}
    public class HarmonyTargetMethods : Attribute {}
    public static class AccessTools { public static MethodBase Method(Type t, string name) => null; }
}
namespace UnityEngine
{
    public static class Mathf
    {
        public static float Clamp(float v, float a, float b) => Math.Max(a, Math.Min(b, v));
        public static float Clamp01(float v) => Clamp(v, 0, 1);
        public static float Min(float a, float b) => Math.Min(a, b);
    }
}
public class PartModule { public Part part; public Vessel vessel => part.vessel; }
public class ModuleRCSFX : PartModule
{
    public string runningEffectName = "running";
    public List<int> thrusterTransforms = new List<int> { 0, 1, 2, 3 };
}
public class FXGroup { public float Power; }
public class ModuleEngines : PartModule
{
    public float maxThrust = 100, finalThrust, currentThrottle;
    public bool EngineIgnited, flameout, visible;
    public FXGroup runningGroup = new FXGroup();
    public List<FXGroup> runningGroups = new List<FXGroup> { new FXGroup() };
    public void ActivateRunningFX() => visible = true;
    public void DeactivateRunningFX() => visible = false;
}
public class ModuleEnginesFX : ModuleEngines
{
    public string runningEffectName = "running", powerEffectName = "power";
}
public class Part
{
    public List<PartModule> Modules = new List<PartModule>();
    public Vessel vessel;
    public uint flightID;
    public string name;
    public float[] output = new float[4];
    public void Effect(string group, float value, int id)
    {
        if (id >= 0) output[id] = value;
        else for (int i = 0; i < output.Length; ++i) output[i] = value;
    }
}
public class Vessel
{
    public Guid id = Guid.NewGuid();
    public bool loaded = true, packed, isEVA;
    public enum State { Alive, DEAD }
    public State state;
    public List<Part> parts = new List<Part>();
    public T Add<T>(string name) where T : PartModule, new()
    {
        var p = new Part { vessel = this, flightID = (uint)parts.Count + 1, name = name };
        var m = new T { part = p };
        p.Modules.Add(m); parts.Add(p);
        return m;
    }
}
public static class HighLogic { public static bool LoadedSceneIsFlight = true; }
public static class FlightGlobals
{
    public static bool ready = true;
    public static Vessel ActiveVessel;
    public static Vessel FindVessel(Guid id) => ActiveVessel.id == id ? ActiveVessel : null;
}
namespace LmpCommon.Message.Data { public class ModMsgData { public bool Relay, Reliable; public string ModName; public byte[] Data; public int NumBytes; } }
namespace LmpCommon.Message.Client { public class ModCliMsg {} }
namespace LmpClient.Network
{
    public class Factory
    {
        public T CreateNewMessageData<T>() where T : new() => new T();
        public ModMsgData CreateNew<T>(ModMsgData data) => data;
    }
    public static class NetworkMain { public static Factory CliMsgFactory = new Factory(); }
    public static class NetworkSender
    {
        public static List<ModMsgData> Outbox = new List<ModMsgData>();
        public static void QueueOutgoingMessage(ModMsgData data) => Outbox.Add(data);
    }
}
namespace LmpClient.Systems.Lock
{
    public class Query
    {
        public string Owner = "A";
        public string GetControlLockOwner(Guid id) => Owner;
        public bool ControlLockBelongsToPlayer(Guid id, string me) => Owner == me;
        public bool UpdateLockBelongsToPlayer(Guid id, string me) => Owner == me;
    }
    public static class LockSystem { public static Query LockQuery = new Query(); }
}
namespace LmpClient.Systems.SettingsSys
{
    public class SettingsSystem { public static SettingsSystem CurrentSettings = new SettingsSystem(); public string PlayerName = "A"; }
}
namespace LmpClient.VesselUtilities { public static class VesselCommon { public static bool IsSpectating; } }
namespace LmpClient.Nsp
{
    public class ClockClient
    {
        public static bool HasClock = true, Paused;
        public static double SecondsSinceFrame;
        public static ClockClient Current = new ClockClient();
        public long Rate = 1, Session = 781, Ticks = 10000000;
    }
}

public static class RemoteExhaustTests
{
    static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }
    static void Emit(ModuleRCSFX block, int nozzle, float power)
    {
        bool active = true;
        Check(RemoteExhaust.RcsPower.Prefix(block, ref active, nozzle, power) && active, "local pulse suppressed");
    }

    public static void Run()
    {
        var v = FlightGlobals.ActiveVessel = new Vessel();
        var motor = v.Add<ModuleEngines>("liquidEngine2-2.v2");
        var block = v.Add<ModuleRCSFX>("RCSBlock.v2");
        var fx = v.Add<ModuleEnginesFX>("stock");
        var sent = NetworkSender.Outbox;
        motor.EngineIgnited = fx.EngineIgnited = true;
        motor.finalThrust = fx.finalThrust = 25;
        fx.currentThrottle = .6f;
        Emit(block, 1, .5f);
        Emit(block, 3, 1f);
        RemoteExhaust.Tick();
        Check(sent.Count == 3 && !motor.visible, "missing samples or local effect overridden");
        motor.flameout = true;
        fx.finalThrust = 0;
        typeof(RemoteExhaust).GetField("next", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0d);
        RemoteExhaust.Tick();
        Check(sent.Count == 6, "missing stop");
        RemoteExhaust.Clear(true);
        LockSystem.LockQuery.Owner = "B";
        VesselCommon.IsSpectating = true;
        motor.EngineIgnited = fx.EngineIgnited = false;
        motor.finalThrust = 0;
        bool stale = true;
        Check(RemoteExhaust.RcsPower.Prefix(block, ref stale, 1, 1f) && !stale, "stuck local jet");
        foreach (var data in sent.GetRange(0, 3)) RemoteExhaust.Receive(data);
        var jets = block.part.output;
        Check(motor.visible && motor.runningGroups[0].Power == .5f && fx.part.output[0] == .6f, "stock plumes");
        Check(jets[0] == 0 && jets[1] > .49f && jets[1] < .51f && jets[2] == 0 && jets[3] == 1, "wrong nozzle");
        Check(!RemoteExhaust.RcsPower.Prefix(block, ref stale, 1, 0f), "stock zero killed active jet");
        Check(!motor.EngineIgnited && motor.finalThrust == 0 && !fx.EngineIgnited, "physical state changed");
        foreach (var data in sent.GetRange(3, 3)) RemoteExhaust.Receive(data);
        RemoteExhaust.Receive(sent[1]);
        Check(!motor.visible && fx.part.output[0] == 0 && jets[1] == 0 && jets[3] == 0, "stop/replay");
        RemoteExhaust.Clear(true);
        RemoteExhaust.Receive(sent[1]);
        Check(jets[3] == 1, "fresh jet");
        System.Threading.Thread.Sleep(330);
        RemoteExhaust.Tick();
        Check(jets[3] == 0 && sent.Count == 6, "missing cutoff or spectator echoes");
        RemoteExhaust.Clear(true);
        RemoteExhaust.Receive(sent[1]);
        ClockClient.Paused = true;
        RemoteExhaust.Tick();
        Check(jets[3] == 0, "pause");
        ClockClient.Paused = false;
        RemoteExhaust.Clear(true);
        RemoteExhaust.Receive(sent[1]);
        VesselCommon.IsSpectating = false;
        LockSystem.LockQuery.Owner = "A";
        RemoteExhaust.Tick();
        Check(jets[3] == 0, "handoff");
        Emit(block, 1, 1f);
        Console.WriteLine("PASS Poodle, ModuleEnginesFX, RV-105, pulse, idle, stop, replay, timeout, pause, handoff");
    }
}
