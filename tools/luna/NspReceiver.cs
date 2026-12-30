using LmpClient.Events;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.VesselUtilities;
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.VesselProtoSys
{
    // Lab only: six explicitly registered, uncrewed parts in a sandbox.
    // All calls below run on the Unity thread, after Luna's validation.
    internal static class NspReceiver
    {
        private static NspFleet<ProtoVessel> group;
        private static float nextRead;

        internal static void Reset()
        {
            group = null;
            nextRead = 0;
        }

        private static bool Enabled()
        {
            if (HighLogic.CurrentGame?.Mode != Game.Modes.SANDBOX ||
                HighLogic.SaveFolder != "LunaMultiplayer") return false;
            if (group != null) return true;
            if (Time.realtimeSinceStartup < nextRead) return false;
            nextRead = Time.realtimeSinceStartup + 0.5f;
            var path = Path.Combine(KSPUtil.ApplicationRootPath, "NSP-Parts.txt");
            if (!File.Exists(path)) return false;
            try
            {
                var ids = File.ReadAllText(path).Trim().Split('.').Select(uint.Parse);
                group = new NspFleet<ProtoVessel>(ids);
                LunaLog.Log("NSP observer baseline armed");
                return true;
            }
            catch (Exception e)
            {
                LunaLog.LogWarning("NSP invalid observer baseline " + e.GetType().Name);
                return false;
            }
        }

        private static uint[] Ids(Vessel v)
        {
            if (v == null) return Array.Empty<uint>();
            return v.loaded && v.parts.Count > 0 ? v.parts.Select(p => p.flightID).ToArray() :
                v.protoVessel?.protoPartSnapshots?.Select(p => p.flightID).ToArray() ?? Array.Empty<uint>();
        }

        private static bool Tracked(Vessel v)
        {
            var ids = Ids(v);
            return (ids.Length == 3 || ids.Length == 6) && ids.All(group.Contains);
        }

        internal static bool HoldRemoval(Guid id, string reason) =>
            reason != null && reason.StartsWith("Coupled/Docked", StringComparison.Ordinal) &&
            Enabled() && Tracked(FlightGlobals.FindVessel(id));

        internal static bool HoldCouple(uint first, uint second) =>
            Enabled() && group.Contains(first) && group.Contains(second);

        internal static bool StaleSplit(uint part, double time, Guid child) =>
            Enabled() && group.Contains(part) && (child == Guid.Empty ||
                FlightGlobals.FindVessel(child) != null || group.OldSplit(time, child));

        internal static bool Accept(ProtoVessel proto, double sourceTime, bool forceReload)
        {
            if (!Enabled()) return false;
            var ids = proto.protoPartSnapshots.Select(p => p.flightID).ToArray();
            if (!ids.Any(group.Contains)) return false;
            if (proto.GetVesselCrew().Count != 0 || !ids.All(group.Contains))
            {
                LunaLog.LogWarning("NSP incompatible protected group");
                return true;
            }

            var batch = group.Stage(proto.vesselID, ids, sourceTime, proto);
            if (batch == null) return true;
            var before = FlightGlobals.Vessels.Where(v => v != null && Tracked(v)).ToArray();
            var stale = before.Where(v => !batch.Any(s => s.Id == v.id)).ToArray();
            if (stale.Length > 1 || (stale.Length > 0 && batch.Length != 1) ||
                before.Any(v => v.GetCrewCount() != 0))
            {
                LunaLog.LogWarning("NSP unexpected group, holding snapshot");
                return true;
            }
            // The new child is installed last. Do not let a full scene update,
            // network drain or physics tick run between complementary payloads.
            var events = new System.Collections.Generic.List<Action>();
            foreach (var s in batch.OrderByDescending(x => before.Any(v => v.id == x.Id)))
            {
                var current = FlightGlobals.FindVessel(s.Id);
                if (!group.Changed(s) && current != null) continue;
                var value = s.Payload;
                bool force = forceReload && value == proto;
                if (current != null && !force && HighLogic.LoadedScene == GameScenes.SPACECENTER &&
                    VesselLoader.UpdateProtoInPlace(current, value)) continue;

                var outcome = VesselLoader.LoadVessel(value, force);
                if (outcome == VesselLoadOutcome.Failed)
                {
                    LunaLog.LogError("NSP group load failed, no secondary removal");
                    return true;
                }
                if (outcome == VesselLoadOutcome.FreshlyLoaded)
                    events.Add(() => VesselLoadEvent.onLmpVesselLoaded.Fire(value.vesselRef));
                if (outcome == VesselLoadOutcome.Reloaded)
                    events.Add(() => VesselReloadEvent.onLmpVesselReloaded.Fire(value.vesselRef));
            }
            if (batch.Any(s => !Ids(FlightGlobals.FindVessel(s.Id)).OrderBy(n => n).SequenceEqual(s.Parts.OrderBy(n => n))))
            {
                LunaLog.LogError("NSP incomplete batch, retaining secondary");
                return true;
            }
            foreach (var other in stale)
            {
                var combined = FlightGlobals.FindVessel(batch[0].Id);
                if (other == FlightGlobals.ActiveVessel)
                    FlightGlobals.ForceSetActiveVessel(combined);
                VesselRemoveSystem.Singleton.KillVessel(other.id, false, "NSP validated merge");
            }
            group.Commit(batch);
            foreach (var notify in events) notify();
            LunaLog.Log("NSP observer committed " + batch.Length + " vessel(s)");
            return true;
        }
    }
}
