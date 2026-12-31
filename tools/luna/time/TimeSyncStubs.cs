// Limited harness for the generated Luna TimeSyncSystem. No client, socket or game.
using System;
using UnityEngine;
namespace LmpClient.Base {
    public abstract class System<T> {
        public bool Enabled = true;
        public abstract string SystemName { get; }
        protected virtual void OnEnabled() {}
        protected virtual void OnDisabled() {}
    }
}
namespace LmpClient.Events {
    static class SpectateEvent { public static Listener onStartSpectating = new Listener(); }
    class Listener { public void Add(Action a){} public void Remove(Action a){} }
}
namespace LmpClient.Extensions { }
namespace LmpClient.Systems.TimeSync { public class TimeSyncEvents { public void OnStartSpectating(){} } }
namespace LmpClient.Systems.SettingsSys {
    static class SettingsSystem { internal static Local CurrentSettings = new Local(); }
    class Local { internal string PlayerName = "lab"; }
}
namespace LmpClient.Systems.Lock {
    static class LockSystem {
        public static class LockQuery {
            public static bool Own;
            public static bool ControlLockBelongsToPlayer(Guid id,string name) => Own;
            public static Seat[] GetAllUnloadedUpdateLocks(string name) => new[]{new Seat()};
        }
    }
    class Seat { public Guid VesselId = Guid.Empty; }
}
namespace LmpCommon.Time {
    static class TimeUtil {
        public static double TicksToSeconds(long t) => t/10000000d;
        public static double SecondsToMilliseconds(double t) => t*1000;
    }
    static class LunaNetworkTime { public static DateTime UtcNow => DateTime.MinValue; }
}
namespace LmpCommon.Enums { enum ClientState { Loading, Running } }
namespace LmpClient.Systems.Warp {
    class WarpSystem {
        public static WarpSystem Singleton = new WarpSystem();
        public double CurrentSubspaceTime;
        public int CurrentSubspace;
        public bool WaitingSubspaceIdFromServer;
    }
}
namespace LmpClient.Nsp {
    static class ClockClient {
        public static bool HasClock, Warping;
        public static Frame Current = new Frame();
    }
    class Frame { public int Rate; }
}
namespace LmpClient.VesselUtilities { static class VesselCommon { public static bool IsSpectating; } }
namespace UniLinq {
    static class StubLinq {
        public static U[] Select<T,U>(this T[] src, Func<T,U> selector) => Array.ConvertAll(src,x=>selector(x));
        public static T[] Where<T>(this T[] src, Func<T,bool> pred) => Array.FindAll(src,x=>pred(x));
    }
}
static class MainSystem { public static bool IsUnityThread = true; public static LmpCommon.Enums.ClientState NetworkState; }
static class LunaLog { public static void LogWarning(string message){} }
static class TimingManager {
    public enum TimingStage { Precalc }
    public static void FixedUpdateAdd(TimingStage x,Action f){}
    public static void FixedUpdateRemove(TimingStage x,Action f){}
}
namespace UnityEngine.Profiling { static class Profiler { public static void BeginSample(string s){} public static void EndSample(){} } }
namespace UnityEngine {
    static class Time { public static float timeScale; }
    static class Mathf { public static float Clamp(float x,float min,float max)=>Math.Max(min,Math.Min(max,x)); }
}
class TimeWarp { public static TimeWarp fetch; public float tgt_rate=1; public static float CurrentRate; }
enum GameScenes { FLIGHT, TRACKSTATION, SPACECENTER, EDITOR, LOADING }
static class HighLogic {
    public static GameScenes LoadedScene;
    public static bool LoadedSceneIsFlight => LoadedScene==GameScenes.FLIGHT;
}
class Vessel {
    public bool loaded=true,packed=false;
    public Guid id=Guid.NewGuid();
    public int advances;
    public void AdvanceShipPosition(double x){advances++;}
}
static class FlightGlobals {
    public static bool ready;
    public static Vessel ActiveVessel,Remote;
    public static Vessel FindVessel(Guid id)=>Remote;
}
static class FlightDriver { public static bool Pause; }
static class PauseMenu { public static bool isOpen; }
static class Planetarium {
    public static double Now;
    public static int Steps;
    public static double GetUniversalTime()=>Now;
    public static void SetUniversalTime(double ut){Now=ut;Steps++;}
}
