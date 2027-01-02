using LmpClient.Events;
using LmpClient.Extensions;
using System.Collections.Generic;
using System.Globalization;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.VesselUtilities;
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.VesselProtoSys
{
    // Lab only: explicitly registered, uncrewed parts in a sandbox.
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
                if (new FileInfo(path).Length > NspFleet<ProtoVessel>.MaxParts * 11L + 8) return false;
                var ids = File.ReadAllText(path).Trim().Split('.').Select(s => uint.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture));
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
            return group.ValidSubset(ids);
        }

        internal static bool HoldRemoval(Guid id, string reason) =>
            reason != null && reason.StartsWith("Coupled/Docked", StringComparison.Ordinal) &&
            Enabled() && Tracked(FlightGlobals.FindVessel(id));

        internal static bool HoldCouple(uint first, uint second) =>
            Enabled() && group.Contains(first) && group.Contains(second);

        internal static bool StaleSplit(uint part, double time, Guid child) =>
            Enabled() && group.Contains(part) && (child == Guid.Empty ||
                FlightGlobals.FindVessel(child) != null || group.OldSplit(time, child));

        // Preserve old state before Luna can destructively reload the first
        // output. Never retain a live Vessel as the only rollback image.
        private static ProtoVessel Copy(ProtoVessel proto)
        {
            var node = new ConfigNode("VESSEL");
            proto.Save(node);
            return new ProtoVessel(node, HighLogic.CurrentGame);
        }

        private static bool Matches(ProtoVessel proto, Guid id, uint[] parts) =>
            proto != null && proto.vesselID == id && proto.GetVesselCrew().Count == 0 &&
            NspFleet<ProtoVessel>.Same(parts, proto.protoPartSnapshots.Select(p => p.flightID).ToArray()) &&
            proto.Validate(false) && !proto.HasInvalidParts(false);

        private static void Restore(Dictionary<Guid, ProtoVessel> backups, List<Guid> touched, Guid active)
        {
            // First undo newly created children so their IDs cannot collide
            // with the parts on the restored parent.
            foreach (var id in touched.Distinct().OrderBy(id => backups.ContainsKey(id)))
            {
                try
                {
                    if (backups.TryGetValue(id, out var old))
                    {
                        if (VesselLoader.LoadVessel(old, true) == VesselLoadOutcome.Failed ||
                            !NspFleet<ProtoVessel>.Same(old.protoPartSnapshots.Select(p => p.flightID).ToArray(),
                                Ids(FlightGlobals.FindVessel(id))))
                            LunaLog.LogError("NSP rollback reload failed " + id);
                    }
                    else if (FlightGlobals.FindVessel(id) != null)
                    {
                        VesselRemoveSystem.Singleton.KillVessel(id, false, "NSP cancelled output");
                        if (FlightGlobals.FindVessel(id) != null)
                            LunaLog.LogError("NSP rollback removal failed " + id);
                    }
                }
                catch (Exception e) { LunaLog.LogError("NSP rollback failed " + e.GetType().Name); }
            }
            if (active != Guid.Empty && backups.ContainsKey(active))
            {
                var restored = FlightGlobals.FindVessel(active);
                if (restored != null && restored != FlightGlobals.ActiveVessel)
                    FlightGlobals.ForceSetActiveVessel(restored);
            }
        }

        internal static bool Accept(ProtoVessel proto, double sourceTime, bool forceReload)
        {
            if (!Enabled()) return false;
            var ids = proto.protoPartSnapshots.Select(p => p.flightID).ToArray();
            var existing = FlightGlobals.FindVessel(proto.vesselID);
            if (!ids.Any(group.Contains))
                return group.Protected(proto.vesselID) || Tracked(existing);
            // A conflicting ID must never occupy a pending slot, advance the
            // group timestamp or retire an unrelated live vessel on commit.
            if ((existing != null && !Tracked(existing)) ||
                proto.GetVesselCrew().Count != 0 || !group.ValidSubset(ids))
            {
                LunaLog.LogWarning("NSP incompatible protected group");
                return true;
            }

            var batch = group.Stage(proto.vesselID, ids, sourceTime, proto, forceReload);
            if (batch == null) return true;
            var before = FlightGlobals.Vessels.Where(v => v != null && Ids(v).Any(group.Contains)).ToArray();
            var stale = before.Where(v => !batch.Any(s => s.Id == v.id)).ToArray();
            if (before.Length > 2 || stale.Length > 1 || (stale.Length > 0 && batch.Length != 1) ||
                before.Any(v => !Tracked(v) || v.GetCrewCount() != 0) ||
                before.Select(v => v.id).Distinct().Count() != before.Length ||
                batch.Any(s => FlightGlobals.FindVessel(s.Id) != null && !before.Any(v => v.id == s.Id)))
            {
                LunaLog.LogWarning("NSP unexpected group, holding snapshot");
                return true;
            }

            var backups = new Dictionary<Guid, ProtoVessel>();
            var touched = new List<Guid>();
            var active = FlightGlobals.ActiveVessel == null ? Guid.Empty : FlightGlobals.ActiveVessel.id;
            var events = new List<Action>();
            try
            {
                // Recheck the held payload as well as the newly arrived one.
                // A pending proto may have outlived the scene that created it.
                var writes = batch.Where(s => group.Changed(s) || FlightGlobals.FindVessel(s.Id) == null)
                    .OrderByDescending(s => before.Any(v => v.id == s.Id)).ToArray();
                foreach (var s in writes)
                    if (!Matches(s.Payload, s.Id, s.Parts)) throw new InvalidDataException("invalid output");
                foreach (var v in before)
                {
                    if (!writes.Any(s => s.Id == v.id) && !stale.Contains(v)) continue;
                    var copy = Copy(v.loaded ? v.BackupVessel() : v.protoVessel);
                    if (!Matches(copy, v.id, Ids(v))) throw new InvalidDataException("invalid recovery image");
                    backups.Add(v.id, copy);
                }

                // No physics tick or load notification between complementary outputs.
                foreach (var s in writes)
                {
                    var current = FlightGlobals.FindVessel(s.Id);
                    var value = s.Payload;
                    touched.Add(s.Id);
                    if (current != null && !s.ForceReload && HighLogic.LoadedScene == GameScenes.SPACECENTER &&
                        VesselLoader.UpdateProtoInPlace(current, value)) continue;
                    bool changed = current != null && !NspFleet<ProtoVessel>.Same(s.Parts, Ids(current));
                    var outcome = VesselLoader.LoadVessel(value, s.ForceReload || changed);
                    if (outcome == VesselLoadOutcome.Failed) throw new InvalidDataException("load failed");
                    if (outcome == VesselLoadOutcome.FreshlyLoaded)
                        events.Add(() => VesselLoadEvent.onLmpVesselLoaded.Fire(value.vesselRef));
                    if (outcome == VesselLoadOutcome.Reloaded)
                        events.Add(() => VesselReloadEvent.onLmpVesselReloaded.Fire(value.vesselRef));
                }
                if (batch.Any(s => !NspFleet<ProtoVessel>.Same(s.Parts, Ids(FlightGlobals.FindVessel(s.Id)))))
                    throw new InvalidDataException("incomplete batch");

                foreach (var other in stale)
                {
                    touched.Add(other.id);
                    if (other == FlightGlobals.ActiveVessel)
                        FlightGlobals.ForceSetActiveVessel(FlightGlobals.FindVessel(batch[0].Id));
                    VesselRemoveSystem.Singleton.KillVessel(other.id, false, "NSP validated merge");
                    if (FlightGlobals.FindVessel(other.id) != null) throw new InvalidDataException("merge removal failed");
                }
                group.Commit(batch);
            }
            catch (Exception e)
            {
                LunaLog.LogError("NSP group not committed " + e.GetType().Name);
                Restore(backups, touched, active);
                return true;
            }
            foreach (var notify in events) notify();
            LunaLog.Log("NSP observer committed " + batch.Length + " vessel(s)");
            return true;
        }
    }
}
