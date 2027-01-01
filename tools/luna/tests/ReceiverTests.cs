// Exercise the production receiver on the Unity thread model. The loader
// replaces live objects before reporting a failure, as Luna can do.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.VesselUtilities;

namespace UnityEngine { static class Time { public static float realtimeSinceStartup => 10; } }
namespace LmpClient {
    static class LunaLog {
        public static void Log(string text) { }
        public static void LogWarning(string text) { }
        public static void LogError(string text) { }
    }
}
namespace LmpClient.Events {
    class VesselLoadEvent {
        public static int Count;
        public static VesselLoadEvent onLmpVesselLoaded = new VesselLoadEvent();
        public void Fire(Vessel v) { Count++; }
    }
    class VesselReloadEvent { public static VesselLoadEvent onLmpVesselReloaded = new VesselLoadEvent(); }
}
namespace LmpClient.Extensions {
    static class ProtoExtensions {
        public static bool Validate(this ProtoVessel p, bool verbose) => p.Valid;
        public static bool HasInvalidParts(this ProtoVessel p, bool verbose) => false;
    }
}
namespace LmpClient.Systems.VesselRemoveSys {
    class VesselRemoveSystem {
        public static VesselRemoveSystem Singleton = new VesselRemoveSystem();
        public static bool Block;
        public void KillVessel(Guid id, bool block, string reason) {
            if (!Block) FlightGlobals.Vessels.RemoveAll(v => v.id == id);
        }
    }
}
namespace LmpClient.VesselUtilities {
    enum VesselLoadOutcome { Failed, FreshlyLoaded, Reloaded }
    static class VesselLoader {
        public static Guid FailAfter;
        public static int Writes;
        public static bool UpdateProtoInPlace(Vessel v, ProtoVessel p) {
            v.protoVessel = p; p.vesselRef = v; Writes++; return true;
        }
        public static VesselLoadOutcome LoadVessel(ProtoVessel p, bool force) {
            var old = FlightGlobals.FindVessel(p.vesselID);
            FlightGlobals.Vessels.Remove(old);
            var next = new Vessel { protoVessel = p };
            p.vesselRef = next;
            FlightGlobals.Vessels.Add(next);
            if (old != null && old == FlightGlobals.ActiveVessel) FlightGlobals.ActiveVessel = next;
            Writes++;
            if (FailAfter == p.vesselID) { FailAfter = Guid.Empty; return VesselLoadOutcome.Failed; }
            return old == null ? VesselLoadOutcome.FreshlyLoaded : VesselLoadOutcome.Reloaded;
        }
    }
}
enum GameScenes { FLIGHT, SPACECENTER }
class Game { public enum Modes { SANDBOX, CAREER } public Modes Mode; }
static class KSPUtil { public static string ApplicationRootPath; }
static class HighLogic {
    public static Game CurrentGame = new Game();
    public static string SaveFolder => "LunaMultiplayer";
    public static GameScenes LoadedScene;
}
static class FlightGlobals {
    public static List<Vessel> Vessels = new List<Vessel>();
    public static Vessel ActiveVessel;
    public static Vessel FindVessel(Guid id) => Vessels.SingleOrDefault(v => v.id == id);
    public static void ForceSetActiveVessel(Vessel vessel) => ActiveVessel = vessel;
}
class ConfigNode { public ProtoVessel Value; public ConfigNode(string name) { } }
class Vessel {
    public Guid id => protoVessel.vesselID;
    public bool loaded => HighLogic.LoadedScene == GameScenes.FLIGHT;
    public ProtoVessel protoVessel;
    public List<Part> parts => protoVessel.protoPartSnapshots;
    public int GetCrewCount() => protoVessel.Crew.Count;
    public ProtoVessel BackupVessel() => protoVessel;
}
class Part { public uint flightID; }
class ProtoVessel {
    public Guid vesselID;
    public bool Valid = true;
    public int Fuel;
    public Vessel vesselRef;
    public List<Part> protoPartSnapshots;
    public List<int> Crew = new List<int>();
    public List<int> GetVesselCrew() => Crew;
    public ProtoVessel(Guid id, params uint[] ids) {
        vesselID = id;
        protoPartSnapshots = ids.Select(x => new Part { flightID = x }).ToList();
    }
    public ProtoVessel(ConfigNode node, Game game) : this(node.Value.vesselID,
        node.Value.protoPartSnapshots.Select(x => x.flightID).ToArray()) { Fuel = node.Value.Fuel; }
    public void Save(ConfigNode node) => node.Value = this;
}

public static class ReceiverTests {
    private static void Check(bool ok, string label) {
        if (!ok) throw new InvalidOperationException(label);
    }

    private static void Exercise(GameScenes scene) {
        NspReceiver.Reset();
        FlightGlobals.Vessels.Clear();
        HighLogic.LoadedScene = scene;
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var stranger = Guid.NewGuid();
        var external = new ProtoVessel(stranger, 800, 801);
        VesselLoader.LoadVessel(external, false);
        Check(!NspReceiver.Accept(external, 0, false), "foreign update blocked");
        ProtoVessel Full() => new ProtoVessel(a, 1, 2, 3, 4, 5, 6, 7, 8, 9) { Fuel = 91 };
        ProtoVessel Left() => new ProtoVessel(a, 1, 2) { Fuel = 31 };
        ProtoVessel Right() => new ProtoVessel(b, 3, 4, 5, 6, 7, 8, 9) { Fuel = 60 };
        bool Intact() => FlightGlobals.Vessels.Count == 2 && FlightGlobals.ActiveVessel.id == a &&
            FlightGlobals.FindVessel(a).parts.Count == 9 && FlightGlobals.FindVessel(a).protoVessel.Fuel == 91 &&
            FlightGlobals.FindVessel(stranger).protoVessel == external;
        HighLogic.CurrentGame.Mode = Game.Modes.CAREER;
        Check(!NspReceiver.Accept(Full(), 0, false), "unexpected career activation");
        HighLogic.CurrentGame.Mode = Game.Modes.SANDBOX;
        Check(NspReceiver.Accept(Full(), 0, false), "observer not armed");
        FlightGlobals.ActiveVessel = FlightGlobals.FindVessel(a);
        Check(Intact(), "bootstrap");
        var events = LmpClient.Events.VesselLoadEvent.Count;
        var writes = VesselLoader.Writes;
        NspReceiver.Accept(new ProtoVessel(stranger, 1,2), 1000, false);
        NspReceiver.Accept(Right(), 1, false);
        Check(Intact() && VesselLoader.Writes == writes, "foreign identity overwritten");

        var pending = Right();
        NspReceiver.Accept(pending, 2, false);
        pending.Valid = false;
        NspReceiver.Accept(Left(), 2, false);
        Check(Intact() && VesselLoader.Writes == writes, "invalid second output reached loader");
        VesselLoader.FailAfter = b;
        NspReceiver.Accept(Right(), 3, false);
        Check(VesselLoader.FailAfter == Guid.Empty && Intact() && LmpClient.Events.VesselLoadEvent.Count == events,
              "failure leaked a partial split, fuel change or event");
        NspReceiver.Accept(Right(), 3, false);
        Check(FlightGlobals.Vessels.Count == 3 && FlightGlobals.FindVessel(a).protoVessel.Fuel == 31 &&
              FlightGlobals.FindVessel(b).protoVessel.Fuel == 60, "split retry failed");
        events = LmpClient.Events.VesselLoadEvent.Count;
        NspReceiver.Accept(Right(), 3, false);
        NspReceiver.Accept(Full(), 1, false);
        Check(LmpClient.Events.VesselLoadEvent.Count == events, "stale split or merge");
        FlightGlobals.ActiveVessel = FlightGlobals.FindVessel(b);
        LmpClient.Systems.VesselRemoveSys.VesselRemoveSystem.Block = true;
        NspReceiver.Accept(Full(), 4, false);
        LmpClient.Systems.VesselRemoveSys.VesselRemoveSystem.Block = false;
        Check(FlightGlobals.Vessels.Count == 3 && FlightGlobals.ActiveVessel.id == b &&
              FlightGlobals.FindVessel(a).parts.Count == 2 && FlightGlobals.FindVessel(b).parts.Count == 7,
              "merge rollback lost the active child");
        NspReceiver.Accept(Full(), 4, false);
        Check(Intact(), "retry merge or restore active pilot");
        Check(!NspReceiver.Accept(external, 6, false), "retired unrelated vessel");
        NspReceiver.Accept(Right(), 6, false);
        Check(Intact(), "retired vessel resurrected");
        Console.WriteLine("PASS " + scene + " receiver 2+7, failed split/merge, retries, foreign vessel");
    }

    public static void Run(string output) {
        var dir = Path.Combine(output,"observer-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        KSPUtil.ApplicationRootPath = dir;
        File.WriteAllText(Path.Combine(dir, "NSP-Parts.txt"), "1.2.3.4.5.6.7.8.9");
        foreach (var scene in new[]{GameScenes.FLIGHT, GameScenes.SPACECENTER}) Exercise(scene);
    }
}
