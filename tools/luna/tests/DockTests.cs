// Compile only this file and NspDocking.cs into a standalone console executable.
using System;
using System.Collections;
using System.Collections.Generic;
using LmpClient;
using LmpClient.Systems.Lock;
using LmpClient.Systems.VesselProtoSys;
using UnityEngine;

public static class DockTests
{
    private enum Scenario { Complete, LostLock, LeftFlight, Split }
    private static uint nextPartId;
    private static readonly MainSystem Scheduler = MainSystem.Singleton;
    private static readonly List<Vessel> Sent = VesselProtoSystem.Singleton.MessageSender.Sent;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static Part AddPart(Vessel ship, bool port)
    {
        var part = new Part { vessel = ship, flightID = ++nextPartId };
        if (port) part.Node = new ModuleDockingNode { part = part, state = "Acquire" };
        ship.parts.Add(part);
        return part;
    }

    private static Vessel Setup()
    {
        Sent.Clear();
        HighLogic.LoadedSceneIsFlight = true;
        FlightGlobals.Ships.Clear();
        var ship = new Vessel();
        FlightGlobals.Ships.Add(ship);
        LockSystem.LockQuery.Owned = ship.id;
        return ship;
    }

    private static void OrdinaryParts()
    {
        var ship = Setup();
        Check(!NspDocking.Defer(AddPart(ship, false), AddPart(ship, false)), "Ordinary coupling deferred");
        Check(!NspDocking.Pending(ship) && Scheduler.Idle && Sent.Count == 0, "Unexpected work for ordinary parts");
        Console.WriteLine("PASS OrdinaryParts");
    }

    private static void Run(Scenario scenario)
    {
        var ship = Setup();
        var from = AddPart(ship, true);
        var to = AddPart(ship, true);
        to.Node.state = "Acquire (dockee)";
        from.Node.otherNode = to.Node;
        to.Node.otherNode = from.Node;
        Check(NspDocking.Defer(from, to), scenario + ": docking was not deferred");
        Check(Sent.Count == 0, scenario + ": sent synchronously in Acquire");
        for (int tick = 1; tick <= 3; ++tick)
        {
            Scheduler.Tick();
            Check(Sent.Count == 0, scenario + ": sent in Acquire on tick " + tick);
            Check(NspDocking.Pending(ship), scenario + ": lost pending state on tick " + tick);
        }

        if (scenario == Scenario.LostLock) LockSystem.LockQuery.Owned = Guid.Empty;
        if (scenario == Scenario.LeftFlight) HighLogic.LoadedSceneIsFlight = false;
        if (scenario == Scenario.Split)
        {
            ship.parts.Remove(to);
            to.vessel = new Vessel();
            to.vessel.parts.Add(to);
            FlightGlobals.Ships.Add(to.vessel);
        }
        // Even stale port flags must not authorize a send after a split.
        from.Node.state = "Docked (docker)";
        to.Node.state = "Docked (dockee)";
        for (int tick = 4; tick <= 200 && !Scheduler.Idle; ++tick) Scheduler.Tick();
        Check(Scheduler.Idle, scenario + ": coroutine still active after 200 ticks");
        Check(!NspDocking.Pending(ship), scenario + ": pending flag leaked");
        int expected = scenario == Scenario.Complete ? 1 : 0;
        Check(Sent.Count == expected, scenario + ": expected " + expected + " sends, got " + Sent.Count);
        if (expected == 1) Check(Sent[0] == ship, "Sent the wrong vessel");
        Console.WriteLine("PASS " + scenario);
    }

    private static void Remote()
    {
        var ship = Setup();
        var from = AddPart(ship, true);
        var to = AddPart(ship, true);
        from.Node.otherNode = to.Node;
        to.Node.otherNode = from.Node;
        from.Node.state = "Docked (docker)";
        to.Node.state = "Docked (dockee)";
        Guid id = Guid.NewGuid();
        var info = new DockedVesselInfo();
        Check(!NspDocking.RemoteSplit(from, ship, ship.id, info), "Reused original id");
        Check(NspDocking.RemoteSplit(from, ship, id, info), "No split");
        Check(!NspDocking.RemoteSplit(from, ship, id, info), "Repeated split");
        Check(from.Node.PortCalls == 1 && from.GenericCalls == 0, "Duplicate impulses");
        var generic = AddPart(ship, false);
        Check(NspDocking.RemoteSplit(generic, ship, id, info) && generic.GenericCalls == 1, "Missing fallback");
        Console.WriteLine("PASS Remote");
    }

    public static int Main()
    {
        try
        {
            OrdinaryParts();
            Remote();
            Run(Scenario.Complete);
            Run(Scenario.LostLock);
            Run(Scenario.LeftFlight);
            Run(Scenario.Split);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL " + ex);
            return 1;
        }
    }
}

public class DockedVesselInfo { }

public class Part
{
    public int GenericCalls;
    public void Undock(DockedVesselInfo info) { GenericCalls++; vessel = new Vessel(); }
    public uint flightID;
    public Vessel vessel;
    public ModuleDockingNode Node;
    public T FindModuleImplementing<T>() where T : class { return Node as T; }
}

public class ModuleDockingNode
{
    public Part part;
    public string state;
    public ModuleDockingNode otherNode;
    public int PortCalls;
    public void Undock() { PortCalls++; part.vessel = new Vessel(); }
}

public class Vessel
{
    public enum State { ALIVE, DEAD }
    public Guid id = Guid.NewGuid();
    public List<Part> parts = new List<Part>();
    public bool packed, loaded = true;
    public State state;
    public OrbitDriver orbitDriver = new OrbitDriver();
    public List<T> FindPartModulesImplementing<T>() where T : class
    {
        var result = new List<T>();
        foreach (var part in parts)
        {
            var item = part.FindModuleImplementing<T>();
            if (item != null) result.Add(item);
        }
        return result;
    }
}

public class OrbitDriver { }

namespace LmpClient.Extensions
{
    public static class OrbitDriverExtensions
    {
        public static bool Ready(this OrbitDriver driver) { return driver != null; }
    }
}

public static class HighLogic { public static bool LoadedSceneIsFlight; }
public static class FlightGlobals
{
    public static readonly List<Vessel> Ships = new List<Vessel>();
    public static Vessel FindVessel(Guid id) { return Ships.Find(v => v.id == id); }
}

namespace UnityEngine
{
    public static class Time { public static float realtimeSinceStartup, fixedTime; }
    public class WaitForFixedUpdate { }
}

namespace LmpClient
{
    public class MainSystem
    {
        public static readonly MainSystem Singleton = new MainSystem();
        private readonly List<IEnumerator> routines = new List<IEnumerator>();
        public bool Idle { get { return routines.Count == 0; } }
        public void StartCoroutine(IEnumerator routine) { routines.Add(routine); }

        public void Tick()
        {
            Time.realtimeSinceStartup += 0.05f;
            Time.fixedTime += 0.05f;
            for (int i = routines.Count - 1; i >= 0; --i)
                if (!routines[i].MoveNext()) routines.RemoveAt(i);
        }
    }

    public static class LunaLog
    {
        public static void Log(string message) { }
        public static void LogWarning(string message) { }
    }
}

namespace LmpClient.Systems.Lock
{
    public static class LockSystem
    {
        public static readonly Query LockQuery = new Query();
        public class Query
        {
            public Guid Owned;
            public bool UpdateLockBelongsToPlayer(Guid id, string player)
            {
                return id != Guid.Empty && id == Owned && player == "Pilot";
            }
        }
    }
}

namespace LmpClient.Systems.SettingsSys
{
    public class SettingsSystem
    {
        public static readonly SettingsSystem CurrentSettings = new SettingsSystem();
        public string PlayerName = "Pilot";
    }
}

namespace LmpClient.VesselUtilities
{
    public static class VesselCommon { public static bool IsSpectating; }
}

namespace LmpClient.Systems.VesselProtoSys
{
    public class VesselProtoSystem
    {
        public static readonly VesselProtoSystem Singleton = new VesselProtoSystem();
        public readonly VesselProtoMessageSender MessageSender = new VesselProtoMessageSender();
    }

    public class VesselProtoMessageSender
    {
        public readonly List<Vessel> Sent = new List<Vessel>();
        public void SendVesselMessage(Vessel vessel, bool forceReload = false, string reason = null)
        {
            Sent.Add(vessel);
        }
    }
}
