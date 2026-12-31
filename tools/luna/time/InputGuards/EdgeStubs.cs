using System;

namespace InputFixture
{
    public static class Monotonic
    {
        public const long Frequency = TimeSpan.TicksPerSecond;
        public static long Ticks;
        public static long GetTimestamp() => Ticks;
    }
}

namespace LmpCommon.Time
{
    public static class LunaNetworkTime
    {
        public static DateTime UtcNow { get; set; }
    }
}

namespace UnityEngine
{
    public static class Time { public static int frameCount; }
}

namespace Nsp.Time
{
    internal static class Wire
    {
        internal sealed class Frame
        {
            internal long Session, Serial, Revision, Ack, Ticks, Incident, Warning;
            internal double Ut, Alarm, LastStop;
            internal int Rate=1, Players, Total;
        }
    }
}

public static class HighLogic { public static bool LoadedSceneIsFlight=true; }
public static class FlightGlobals { public static bool ready=true; public static Vessel ActiveVessel; }
public sealed class Vessel { public Guid id=Guid.NewGuid(); public bool isEVA, packed, loaded=true; }

namespace LmpClient.VesselUtilities
{
    internal static class VesselCommon { internal static bool IsSpectating; }
}
namespace LmpClient.Systems.SettingsSys
{
    internal sealed class SettingsSystem
    {
        internal static SettingsSystem CurrentSettings = new SettingsSystem();
        internal string PlayerName="pilot";
    }
}
namespace LmpClient.Systems.Lock
{
    internal class LockSystem
    {
        internal static LockSystem LockQuery=new LockSystem();
        internal bool ControlLockBelongsToPlayer(Guid id,string name) =>
            id==FlightGlobals.ActiveVessel?.id && name=="pilot" && !VesselUtilities.VesselCommon.IsSpectating;
    }
}
namespace LmpCommon.Message.Data
{
    public sealed class ModMsgData
    {
        public string ModName;
        public bool Relay, Reliable;
        public byte[] Data;
        public int NumBytes;
    }
}
namespace LmpCommon.Message.Client
{
    public sealed class ModCliMsg {}
}
namespace LmpClient.Network
{
    using LmpCommon.Message.Data;
    internal sealed class NetworkMain
    {
        internal static NetworkMain CliMsgFactory = new NetworkMain();
        internal T CreateNewMessageData<T>() where T:new() => new T();
        internal ModMsgData CreateNew<T>(ModMsgData data) => data;
    }
    internal static class NetworkSender
    {
        internal static global::Nsp.Time.KeySample Last;
        internal static void QueueOutgoingMessage(ModMsgData msg)
        {
            Last = global::Nsp.Time.KeySample.Parse(msg.Data,msg.NumBytes,false);
            if (Last == null || !msg.Reliable || msg.Relay)
                throw new InvalidOperationException("Invalid keyboard packet");
        }
    }
}

namespace LmpClient.Nsp
{
    internal static class ClockClient
    {
        internal static bool HasClock=true,Paused;
        internal static global::Nsp.Time.Wire.Frame Current;
    }
    internal static class EngineHandoff { internal static void Refresh(Vessel v,int crew,double now) {} }
    internal static class FlightBindings
    {
        internal static ulong Local;
        internal static void Disarm() {}
        internal static ulong Read(bool copilot) => Local;
    }
}
