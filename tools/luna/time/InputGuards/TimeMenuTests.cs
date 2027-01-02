// Standalone client fixture. Test-TimeMenu.ps1 inserts the production menu,
// editor clock and deadline methods between these frame and game doubles.
using System;

public static class TimeMenuTests
{
    private enum GameScenes { FLIGHT, EDITOR }
    private enum ClientState { Running, Loading }
    private enum ControlTypes { TIMEWARP }
    private static class HighLogic { public static GameScenes LoadedScene; }
    private static class MainSystem { public static ClientState NetworkState = ClientState.Running; }
    private static class PauseMenu { public static bool exists, isOpen; }
    private static class InputLockManager { public static bool IsLocked(ControlTypes type) => locked; }
    private static class LunaLog { public static void Log(string message) { } }
    private sealed class TimeWarp
    {
        public static TimeWarp fetch;
        public bool setAutoWarp;
        public double warpToUT;
    }
    private sealed class AlarmClockScenario
    {
        public static AlarmClockScenario Instance;
        public object alarms;
    }
    private static class AlarmBridge { public static double Next(double ut) => alarmUt; }
    private static class Planetarium
    {
        public static object fetch;
        public static double GetUniversalTime() => ut;
    }
    private sealed class TimeSyncSystem
    {
        public static readonly TimeSyncSystem Singleton = new TimeSyncSystem();
        public void SetGameTime(double value) => ut = value;
    }
    private sealed class Frame { public int Rate; }
    private static readonly Frame frame = new Frame { Rate = 1 };
    private static readonly System.Reflection.FieldInfo AutoWarpEngaged = null;
    private static bool HasClock = true, Paused, lost, reported, sentAtmosphere, locked;
    private static bool Playable => HighLogic.LoadedScene == GameScenes.FLIGHT;
    private static int pending, applied, sent = -1, changes;
    private static int? lastMode;
    private static double Now = 1, Target = 100, ut, loadingUntil, reportAt, announced = 110, alarmUt, SecondsSinceFrame;
    private static void ResetMeter() { }
    private static void Apply(int rate) { ++changes; }
    private static void Send(int rate, int reason, double alarm, bool localWarp = true)
    {
        Check(reason == 0 && (rate == 0 || !localWarp), "input applied before confirmation");
        sent = rate;
        announced = alarm;
        reported = true;
        reportAt = Now + .4;
    }
    //TIME-MENU
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
    public static void Run()
    {
        for (int i = 0; i < Steps.Length; ++i)
        {
            Check(MenuRate(Steps[i],0) == 1, "1x step");
            Check(MenuRate(Steps[i],1) == Steps[Math.Min(i+1,Steps.Length-1)], "increase step");
            Check(MenuRate(Steps[i],-1) == Steps[Math.Max(0,i-1)], "decrease step");
        }
        Check(MenuRate(1,1) == 2 && MenuRate(4,1) == 5, "missing physics warp");
        HighLogic.LoadedScene = GameScenes.EDITOR;
        loadingUntil = 2;
        MenuWarp(1);
        Check(sent == -1 && !InEditor, "editor accelerated while loading");
        loadingUntil = 0;
        TickEditor(Now);
        Check(sent == 0 && announced == 110 && ut == 0, "lost alarm or heartbeat without stock clock");
        sent = -1;
        Planetarium.fetch = new object();
        TickEditor(Now);
        Check(sent == -1 && ut == Target && applied == 1 && !lastMode.HasValue, "editor drift or duplicate heartbeat");
        AlarmClockScenario.Instance = new AlarmClockScenario { alarms = new object() };
        alarmUt = 105;
        TickEditor(Now);
        Check(sent == 0 && announced == 105, "editor missed earlier alarm");
        sent = -1;
        Now += .5;
        TickEditor(Now);
        Check(sent == 0, "editor heartbeat stopped");
        MenuWarp(1);
        Check(sent == 2, "no editor increase");
        pending = 3;
        MenuWarp(0);
        Check(sent == 1 && changes == 0, "editor failed to stop pending increase");
        pending = 0;
        sent = -1;
        HighLogic.LoadedScene = GameScenes.FLIGHT;
        frame.Rate = 4;
        locked = true;
        MenuWarp(1);
        Check(sent == -1, "ignored another mod's lock");
        locked = false;
        Paused = true;
        MenuWarp(0);
        Check(sent == -1, "bypassed emergency");
        Paused = false;
        MenuWarp(-1);
        Check(sent == 3 && changes == 0, "guest could not request reduction");
        pending = 4;
        MenuWarp(0);
        Check(sent == 1 && changes == 1, "urgent flight stop failed");
        Console.WriteLine("PASS client menu, editor readiness and alarms, physical steps, pending stop and emergency");
    }
}
