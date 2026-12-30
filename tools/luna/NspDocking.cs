using System;
using System.Collections;
using System.Collections.Generic;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using LmpClient.Extensions;
using UnityEngine;

namespace LmpClient.Systems.VesselProtoSys
{
    // Runs only on Unity's main thread. Never repeat the structural event.
    internal static class NspDocking
    {
        private static readonly Dictionary<Guid, object> Jobs = new Dictionary<Guid, object>();

        internal static bool Pending(Vessel vessel) => vessel != null && Jobs.ContainsKey(vessel.id);

        internal static bool Defer(Part from, Part to)
        {
            var a = from?.FindModuleImplementing<ModuleDockingNode>();
            var b = to?.FindModuleImplementing<ModuleDockingNode>();
            if (a == null || b == null || from.vessel == null || from.vessel != to.vessel ||
                from == to || from.flightID == 0 || to.flightID == 0) return false;

            // A port can also be attached by its back or via a construction tool.
            if (!Capturing(a) && !Capturing(b) && !Linked(a, b)) return false;
            Schedule(from.vessel, a, b);
            return true;
        }

        // Part.Undock alone separates the parts but can leave the local
        // docker FSM attached. Replay the native port action exactly once.
        internal static bool RemoteSplit(Part part, Vessel original, Guid newId, DockedVesselInfo info)
        {
            if (part == null || original == null || part.vessel != original ||
                newId == Guid.Empty || original.id == newId || FlightGlobals.FindVessel(newId) != null)
                return false;
            var node = part.FindModuleImplementing<ModuleDockingNode>();
            if (node != null && node.state == "Docked (docker)" && node.otherNode != null &&
                node.otherNode.state == "Docked (dockee)" && Linked(node, node.otherNode) &&
                node.otherNode.part != null && node.otherNode.part.vessel == original)
            {
                node.Undock();
                LunaLog.Log("NSP remote port undock " + part.flightID);
            }
            else
            {
                part.Undock(info);
            }
            return part.vessel != null && part.vessel != original && part.vessel.id != original.id;
        }

        internal static void AfterSplit(Part part, Vessel original)
        {
            var node = part?.FindModuleImplementing<ModuleDockingNode>();
            if (node == null || original == null || part.vessel == null || original == part.vessel) return;
            // Keep the initial messages for both halves, then refresh the port
            // after the separation impulse. Never synthesize an undock event.
            Schedule(part.vessel, node, null);
            var other = node.otherNode;
            if (other != null && other.part != null && other.part.vessel == original)
                Schedule(original, other, null);
            else
                foreach (var candidate in original.FindPartModulesImplementing<ModuleDockingNode>())
                    if (candidate.state == "Disengage") { Schedule(original, candidate, null); break; }
        }

        private static bool Capturing(ModuleDockingNode n) =>
            n.state == "Acquire" || n.state == "Acquire (dockee)";

        private static bool Linked(ModuleDockingNode a, ModuleDockingNode b) =>
            a.otherNode == b && b.otherNode == a;

        private static bool Settled(ModuleDockingNode a, ModuleDockingNode b)
        {
            if (b == null) return a.state == "Ready";
            return Linked(a, b) &&
                ((a.state == "Docked (docker)" && b.state == "Docked (dockee)") ||
                 (b.state == "Docked (docker)" && a.state == "Docked (dockee)"));
        }

        private static void Schedule(Vessel vessel, ModuleDockingNode a, ModuleDockingNode b)
        {
            var token = new object();
            Jobs[vessel.id] = token;
            MainSystem.Singleton.StartCoroutine(Wait(vessel, vessel.id, a, b, token));
        }

        private static bool Owns(Guid id) =>
            LockSystem.LockQuery.UpdateLockBelongsToPlayer(id, SettingsSystem.CurrentSettings.PlayerName);

        private static IEnumerator Wait(Vessel vessel, Guid id, ModuleDockingNode a,
                                        ModuleDockingNode b, object token)
        {
            bool joining = b != null;
            int count = vessel.parts.Count;
            uint first = a.part.flightID, second = joining ? b.part.flightID : 0;
            float start = Time.realtimeSinceStartup;
            float lastTick = Time.fixedTime;
            int stable = 0;
            bool held = Owns(id);
            try
            {
                while (Time.realtimeSinceStartup - start < 5f)
                {
                    yield return null;
                    if (!Jobs.TryGetValue(id, out var current) || current != token) yield break;
                    if (!HighLogic.LoadedSceneIsFlight || VesselCommon.IsSpectating || vessel == null ||
                        vessel.state == Vessel.State.DEAD || !vessel.loaded || vessel.packed ||
                        vessel.id != id || FlightGlobals.FindVessel(id) != vessel || vessel.parts.Count != count ||
                        a == null || a.part == null || a.part.flightID != first || a.part.vessel != vessel ||
                        (joining && (b == null || b.part == null || b.part.flightID != second ||
                                     b.part.vessel != vessel))) yield break;
                    if (!Owns(id))
                    {
                        if (held) yield break;
                        continue;
                    }
                    held = true;
                    if (Time.fixedTime == lastTick) continue;
                    lastTick = Time.fixedTime;
                    stable = Settled(a, b) ? stable + 1 : 0;
                    if (stable < 2 || Time.realtimeSinceStartup - start < (joining ? 0.12f : 0.85f) ||
                        vessel.orbitDriver == null || !vessel.orbitDriver.Ready()) continue;

                    string reason = joining ? "NSP docking settled" : "NSP separation settled";
                    VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(vessel, false, reason);
                    LunaLog.Log(reason + " " + first + "/" + second + " " + a.state +
                                (joining ? " / " + b.state : ""));
                    yield break;
                }
                LunaLog.LogWarning("NSP docking snapshot timed out " + first + "/" + second);
            }
            finally
            {
                if (Jobs.TryGetValue(id, out var current) && current == token) Jobs.Remove(id);
            }
        }
    }
}
