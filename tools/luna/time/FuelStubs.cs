using System;
using System.Collections.Generic;
using Nsp.Time;

// Minimal test doubles for the inventory and hand-off tests. No game references.
internal sealed class Vessel
{
    public Guid id;
    public bool loaded = true, packed;
    public Vessel ctrlState => this;
    public float mainThrottle => 0;
    public readonly List<Part> parts = new List<Part>();
    public readonly ProtoVessel protoVessel = new ProtoVessel();
}

internal sealed class ProtoVessel
{
    public readonly List<ProtoPart> protoPartSnapshots = new List<ProtoPart>();
}

internal sealed class Part
{
    public uint flightID;
    public Vessel vessel;
    public readonly List<PartResource> Resources = new List<PartResource>();
    public readonly List<object> Modules = new List<object>();
}

internal sealed class ProtoPart
{
    public uint flightID;
    public readonly List<ProtoPartResourceSnapshot> resources = new List<ProtoPartResourceSnapshot>();
}

internal class PartResource
{
    public string resourceName;
    public double amount, maxAmount;
}

internal sealed class ProtoPartResourceSnapshot : PartResource { }

internal sealed class Propellant
{
    public string name => null;
}

internal sealed class ModuleEngines
{
    public List<Propellant> propellants => null;
}

internal sealed class ModuleRCS
{
    public List<Propellant> propellants => null;
}

internal static class LandingRecovery
{
    internal static LandingState Capture(Vessel v) => null;
}

internal static class FlightGlobals
{
    public static Vessel ActiveVessel;
    public static bool ready;
    public static readonly Dictionary<Guid, Vessel> Vessels = new Dictionary<Guid, Vessel>();
    public static Vessel FindVessel(Guid id) => Vessels.TryGetValue(id, out var v) ? v : null;
}

internal static class Planetarium
{
    public static double GetUniversalTime() => 133.969794;
}

internal static class HighLogic
{
    public static bool LoadedSceneIsFlight => true;
}

internal static class LunaLog
{
    public static string Last;
    public static void Log(string msg) { Last=msg; Console.WriteLine(msg); }
}

namespace LmpClient.Nsp
{
    internal static class ClockClient
    {
        public static Wire.Frame Current;
        public static double SecondsSinceFrame;
        public static bool HasClock => Current != null;
        public static bool Paused => HasClock && Current.Incident > 0;
    }
}

namespace LmpCommon.Time
{
    internal static class LunaNetworkTime
    {
        public static DateTime UtcNow;
    }
}

namespace LmpCommon.Message.Client
{
    internal sealed class ModCliMsg { }
}

namespace LmpCommon.Message.Data
{
    internal sealed class ModMsgData
    {
        public string ModName;
        public bool Relay, Reliable;
        public byte[] Data;
        public int NumBytes;
    }
}

namespace LmpClient.Network
{
    internal sealed class NetworkMain
    {
        public static NetworkMain CliMsgFactory => throw new InvalidOperationException("Unexpected send");
        public T CreateNewMessageData<T>() => throw new InvalidOperationException();
        public T CreateNew<T>(object msg) => throw new InvalidOperationException();
    }

    internal static class NetworkSender
    {
        public static void QueueOutgoingMessage(object msg) => throw new InvalidOperationException();
    }
}

namespace LmpClient.Systems.Lock
{
    internal sealed class LockSystem
    {
        public static readonly LockSystem LockQuery = new LockSystem();
        public bool ControlLockBelongsToPlayer(Guid id, string name) => true;
    }
}

namespace LmpClient.Systems.SettingsSys
{
    internal sealed class SettingsSystem
    {
        public static readonly SettingsSystem CurrentSettings = new SettingsSystem();
        public string PlayerName => "B";
    }
}

namespace LmpClient.Systems.VesselResourceSys
{
    internal sealed class VesselResourceSystem
    {
        public static readonly VesselResourceSystem Singleton = new VesselResourceSystem();
        public void RemoveVessel(Guid id) { }
    }
}

namespace LmpClient.VesselUtilities
{
    internal static class VesselCommon
    {
        public static bool IsSpectating;
    }
}

namespace UnityEngine
{
    internal static class Time
    {
        public static float realtimeSinceStartup => 1;
    }
}
