using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LmpClient.Systems.Lock;
using UnityEngine;

namespace LmpClient.Nsp
{
    // Stock applies forces to BOTH rigid bodies during acquisition. Replacing
    // the other body's pose and resuming its orbital velocity each network
    // frame can undo that impulse. Keep consuming orbit updates, but leave a
    // short, bounded physical contact to the two live Clamp-O-Trons.
    internal static class DockingContact
    {
        private sealed class Window
        {
            internal ModuleDockingNode Local, Remote;
            internal long Session;
            internal float Since;
            internal bool Held, Spent;
        }
        private static readonly ConditionalWeakTable<Vessel,Window> Contacts =
            new ConditionalWeakTable<Vessel,Window>();

        private static bool Flying(Vessel v) => v != null && v.loaded && !v.packed &&
            !v.vesselSpawning && v.state != Vessel.State.DEAD && !v.isEVA && v.rootPart != null &&
            v.rootPart.rb != null && v.situation > Vessel.Situations.FLYING;

        private static bool Pair(ModuleDockingNode a, ModuleDockingNode b) =>
            a.otherNode == b && b.otherNode == a &&
            ((a.state == "Acquire" && b.state == "Acquire (dockee)") ||
             (b.state == "Acquire" && a.state == "Acquire (dockee)"));

        private static bool Finish(Vessel v)
        {
            if (Contacts.TryGetValue(v,out var prior))
            {
                if (prior.Held) LunaLog.Log("NSP docking: normal positioning resumed");
                Contacts.Remove(v);
            }
            return false;
        }

        internal static void Reload(Vessel v)
        {
            if (v.dockingPorts != null)
                foreach (var mod in v.dockingPorts)
                    if (mod is ModuleDockingNode p && p != null && p.part != null)
                        LunaLog.Log($"NSP docking: reload before port={p.part.flightID} state={p.state} parts={v.parts.Count}");
            Finish(v);
        }

        internal static bool Hold(Vessel v,Vector3d expectedCenter)
        {
            if (v == null) return false;
            if (!ClockClient.HasClock || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready ||
                ClockClient.Warping || ClockClient.Paused || ClockClient.SecondsSinceFrame > .8 ||
                !Flying(v) || v.dockingPorts == null || v.dockingPorts.Count == 0) return Finish(v);
            var local = FlightGlobals.ActiveVessel;
            if (v == local || !Flying(local) || !FlightChannel.Own(local.id) ||
                !LockSystem.LockQuery.ControlLockExists(v.id) || FlightChannel.Own(v.id) ||
                local.mainBody != v.mainBody || local.dockingPorts == null ||
                (local.CoMD - v.CoMD).sqrMagnitude > 250000) return Finish(v);

            foreach (var left in local.dockingPorts)
            {
                if (!(left is ModuleDockingNode a) || a == null || a.nodeTransform == null ||
                    a.part == null || a.part.vessel != local || a.part.RigidBodyPart == null) continue;
                foreach (var right in v.dockingPorts)
                {
                    if (!(right is ModuleDockingNode b) || b == null || b.nodeTransform == null ||
                        b.part == null || b.part.vessel != v || b.part.RigidBodyPart == null) continue;
                    float distance = Vector3.Distance(a.nodeTransform.position,b.nodeTransform.position);
                    if (!(distance <= 1.5f)) continue;
                    if (!Contacts.TryGetValue(v,out var w) || w.Local != a || w.Remote != b ||
                        w.Session != ClockClient.Current.Session)
                    {
                        Contacts.Remove(v);
                        w = new Window { Local = a, Remote = b, Session = ClockClient.Current.Session };
                        Contacts.Add(v,w);
                        LunaLog.Log($"NSP docking: approach ports={a.part.flightID}/{b.part.flightID} distance={distance:F3} states={a.state}/{b.state}");
                    }
                    if (!Pair(a,b))
                    {
                        if (w.Held) LunaLog.Log($"NSP docking: release states={a.state}/{b.state} distance={distance:F3}");
                        w.Held = false;
                        if (a.state == "Ready" && b.state == "Ready") w.Spent = false;
                        continue;
                    }
                    if (w.Spent) return false;
                    float now = UnityEngine.Time.realtimeSinceStartup;
                    double error = (v.CoMD - expectedCenter).magnitude;
                    if (!(error <= .30 && distance <= Math.Max(a.acquireRange,b.acquireRange) + .05f) ||
                        (w.Held && now - w.Since >= 2.5f))
                    {
                        w.Spent = true;
                        w.Held = false;
                        LunaLog.Log($"NSP docking: correction resumed distance={distance:F3} error={error:F3}");
                        return false;
                    }
                    if (!w.Held)
                    {
                        w.Held = true;
                        w.Since = now;
                        LunaLog.Log($"NSP docking: native acquisition ports={a.part.flightID}/{b.part.flightID} distance={distance:F3} error={error:F3}");
                    }
                    return true;
                }
            }
            return Finish(v);
        }
    }

    // The captured flight emitted eleven Part.AddForceAtPosition exceptions
    // from ModuleRCS on the first physics step after a scene change.
    [HarmonyPatch(typeof(ModuleRCS), "FixedUpdate")]
    internal static class RcsReady
    {
        [HarmonyPrefix]
        private static bool Prefix(ModuleRCS __instance) =>
            !ClockClient.Active || !HighLogic.LoadedSceneIsFlight ||
            (__instance.part != null && __instance.part.RigidBodyPart != null);
    }
}
