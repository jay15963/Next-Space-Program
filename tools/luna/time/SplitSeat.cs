using System;
using LmpClient.Extensions;
using System.Collections.Generic;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;

namespace LmpClient.Nsp
{
    // Only allow a copilot to switch to a controlled-capable, free subset
    // of the vehicle they actually shared. Luna still arbitrates ownership.
    internal sealed class SplitSeat
    {
        // A queued future pose is not safe to turn into local physics.
        private static readonly HashSet<Guid> ahead = new HashSet<Guid>();
        internal static void SetAhead(Guid id, bool value)
        {
            if (value) ahead.Add(id);
            else ahead.Remove(id);
        }
        internal static void ClearAhead()
        {
            ahead.Clear();
            parentWait = null;
        }

        private readonly HashSet<uint> before = new HashSet<uint>();
        private Guid parent, taking;
        private long takingSession;
        private float until, deadline;
        private double earliest;
        internal bool Waiting => taking != Guid.Empty;

        // A full child snapshot can reach the Unity queue before the reliable
        // split event. Loading it here would duplicate the very same parts when
        // Luna calls Part.decouple. Leave the packet queued until they separate.
        internal static bool WaitForSplit(LmpClient.Systems.VesselProtoSys.VesselProto incoming)
        {
            if (!ClockClient.HasClock || !HighLogic.LoadedSceneIsFlight ||
                !FlightGlobals.ready || !VesselCommon.IsSpectating) return false;
            var v = FlightGlobals.ActiveVessel;
            if (v == null || !v.loaded || incoming.VesselId == v.id) return false;
            var node = incoming.RawData.DeserializeToConfigNode(incoming.NumBytes);
            if (node == null) return false;
            var list = node.GetNodes("PART");
            if (list.Length == 0 || list.Length >= v.parts.Count) return false;
            var local = new HashSet<uint>();
            foreach (var p in v.parts)
                if (p != null && p.flightID != 0) local.Add(p.flightID);
            foreach (var p in list)
                if (!uint.TryParse(p.GetValue("uid"),out var id) || !local.Remove(id)) return false;
            return true;
        }

        // A count-drift proto and the decouple event can both become due
        // before the same Update. Replacing the parent first deletes the
        // decoupler that the event needs. Keep the FIFO head in Luna for a
        // bounded grace period. Never synthesize a split or grant a seat.
        private sealed class ParentWait
        {
            internal Guid Id;
            internal long Session, Revision;
            internal double Stamp;
            internal float Started;
            internal string Owner;
            internal uint Root;
            internal int Parts;
        }
        private static ParentWait parentWait;

        internal static bool WaitForParentSplit(Vessel v,
            LmpClient.Systems.VesselProtoSys.VesselProto incoming)
        {
            if (incoming == null || incoming.ForceReload || incoming.RawData == null ||
                incoming.NumBytes <= 0 || incoming.NumBytes > incoming.RawData.Length ||
                (incoming.SplitReason != "Part count drift (active vessel)" &&
                 incoming.SplitReason != "Part decoupled" && incoming.SplitReason != "Part undocked") ||
                !ClockClient.HasClock || ClockClient.Paused || ClockClient.Warping ||
                ClockClient.Current.Session <= 0 || ClockClient.Current.Rate != 1 ||
                !(ClockClient.SecondsSinceFrame >= 0 && ClockClient.SecondsSinceFrame < 1) ||
                !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || !VesselCommon.IsSpectating ||
                v == null || !ReferenceEquals(v,FlightGlobals.ActiveVessel) || !v.loaded || v.packed ||
                v.isEVA || v.state == Vessel.State.DEAD ||
                (v.situation != Vessel.Situations.FLYING && v.situation != Vessel.Situations.ORBITING &&
                 v.situation != Vessel.Situations.SUB_ORBITAL && v.situation != Vessel.Situations.ESCAPING) ||
                v.id == Guid.Empty || v.id != incoming.VesselId || FlightKeys.Joined != v.id ||
                FlightKeys.Crew < 2 || v.rootPart == null || v.parts == null || v.parts.Count < 2)
                return false;

            double age = Planetarium.GetUniversalTime() - incoming.GameTime;
            if (!(incoming.GameTime > 0 && age >= 0 && age < 1)) return false;
            var owner = LockSystem.LockQuery.GetControlLockOwner(v.id);
            if (string.IsNullOrEmpty(owner) ||
                owner == LmpClient.Systems.SettingsSys.SettingsSystem.CurrentSettings.PlayerName ||
                owner != LockSystem.LockQuery.GetUpdateLockOwner(v.id)) return false;
            float now = UnityEngine.Time.realtimeSinceStartup;
            var previous = parentWait;
            var clock = ClockClient.Current;
            bool same = previous != null && previous.Id == v.id && previous.Stamp == incoming.GameTime &&
                previous.Session == clock.Session;
            if (same && (!(now >= previous.Started && now - previous.Started < .25f) ||
                previous.Owner != owner || previous.Revision != clock.Revision ||
                previous.Root != v.rootPart.flightID || previous.Parts != v.parts.Count)) return false;

            // Recheck the live partition. Only a strict subset containing
            // the root can be the surviving parent. Keep no pooled data.
            var node = incoming.RawData.DeserializeToConfigNode(incoming.NumBytes);
            var list = node?.GetNodes("PART");
            if (list == null || list.Length == 0 || list.Length >= v.parts.Count) return false;
            var local = new HashSet<uint>();
            foreach (var p in v.parts)
                if (p == null || p.vessel != v || p.flightID == 0 || !local.Add(p.flightID)) return false;
            bool root = false;
            foreach (var part in list)
            {
                if (part == null || !uint.TryParse(part.GetValue("uid"),out var uid) ||
                    !local.Remove(uid)) return false;
                if (uid == v.rootPart.flightID) root = true;
            }
            if (!root) return false;
            if (!same)
            {
                parentWait = new ParentWait { Id=v.id, Stamp=incoming.GameTime, Started=now,
                    Session=clock.Session, Revision=clock.Revision, Owner=owner,
                    Root=v.rootPart.flightID, Parts=v.parts.Count };
                LunaLog.Log($"NSP waiting for split before parent reload {v.parts.Count}->{list.Length}");
            }
            return true;
        }

        // Part.decouple initializes the new vessel but the surviving vessel
        // can still report the centre of mass of the full stack until physics
        // runs again. Recompute from the remaining rigid bodies, without
        // moving parts, adding an impulse or waiting for a position packet.
        internal static void RefreshLocalParent(Vessel parent, Vessel child)
        {
            if (child == null || child == parent || VesselCommon.IsSpectating) return;
            RefreshParent(parent, true);
        }

        internal static void RefreshRemoteParent(Vessel parent) => RefreshParent(parent, false);

        private static void RefreshParent(Vessel parent, bool local)
        {
            if (!ClockClient.HasClock || ClockClient.Paused || !HighLogic.LoadedSceneIsFlight ||
                !FlightGlobals.ready || parent == null || !parent.loaded || parent.packed ||
                parent.situation != Vessel.Situations.FLYING || parent.state == Vessel.State.DEAD ||
                parent.precalc == null || parent.ReferenceTransform == null ||
                parent.rootPart == null || parent.rootPart.rb == null || parent.parts.Count == 0)
                return;

            var player = LmpClient.Systems.SettingsSys.SettingsSystem.CurrentSettings.PlayerName;
            bool update = LockSystem.LockQuery.UpdateLockBelongsToPlayer(parent.id, player);
            if (local != update || (!local && LockSystem.LockQuery.ControlLockBelongsToPlayer(parent.id, player)))
                return;

            parent.precalc.CalculatePhysicsStats();
        }

        internal string Tick(float now)
        {
            var v = HighLogic.LoadedSceneIsFlight && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
            SpentDecoupler.Expire();
            if (Waiting)
            {
                StageHandoff.Poll();
                EngineWitness.Poll();
                // Control and Update are separate Luna grants. A partial grant
                // must neither confirm ownership nor look like a competing pilot.
                var player = LmpClient.Systems.SettingsSys.SettingsSystem.CurrentSettings.PlayerName;
                bool mine = LockSystem.LockQuery.ControlLockBelongsToPlayer(taking, player);
                bool expired = now > deadline || !ClockClient.HasClock ||
                    ClockClient.Current.Session != takingSession;
                if (!expired && mine && v != null && v.id == taking && FlightChannel.Own(taking) &&
                    LockSystem.LockQuery.UpdateLockBelongsToPlayer(taking, player))
                {
                    StageHandoff.Reset();
                    EngineWitness.Grant(v);
                    taking = Guid.Empty;
                    return "Controle do estágio confirmado.";
                }
                if (expired || (!mine && LockSystem.LockQuery.ControlLockExists(taking)))
                {
                    StageHandoff.Reset();
                    EngineWitness.Clear();
                    taking = Guid.Empty;
                    return "Controle não confirmado. Confira quem assumiu o estágio.";
                }
                return null;
            }
            if (v == null || !VesselCommon.IsSpectating || FlightKeys.Joined != v.id)
            {
                before.Clear();
                parent = Guid.Empty;
                return null;
            }
            if (ClockClient.Paused || !v.loaded || v.packed || FlightKeys.Crew < 2) return null;
            if (parent == v.id && v.parts.Count < before.Count && now < until) return null;
            if (parent != v.id || before.Count != v.parts.Count)
            {
                parent = v.id;
                before.Clear();
                foreach (var p in v.parts)
                    if (p != null && p.flightID != 0) before.Add(p.flightID);
            }
            until = now + 45;
            // Wait for the child pose to separate from the remote engine bell
            // before Luna restores collisions and hands physics to this player.
            earliest = Planetarium.GetUniversalTime() + 1.5;
            return null;
        }

        internal bool Eligible(Vessel child)
        {
            if (Waiting || parent == Guid.Empty || FlightKeys.Joined != parent || !VesselCommon.IsSpectating ||
                !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || !ClockClient.HasClock ||
                ClockClient.Paused || ClockClient.Warping || Planetarium.GetUniversalTime() < earliest ||
                UnityEngine.Time.realtimeSinceStartup > until ||
                child == null || child.id == Guid.Empty || child.id == parent || !child.loaded || child.packed ||
                child.isEVA || child.state == Vessel.State.DEAD || child.parts.Count == 0 ||
                LockSystem.LockQuery.ControlLockExists(child.id) ||
                string.IsNullOrEmpty(LockSystem.LockQuery.GetUpdateLockOwner(child.id))) return false;
            var active = FlightGlobals.ActiveVessel;
            if (active == null || active.id != parent || active.packed ||
                ahead.Contains(parent) || ahead.Contains(child.id) || !SplitOrbit.Ready(child) ||
                active.parts.Count + child.parts.Count > before.Count) return false;
            bool command = false;
            foreach (var p in child.parts)
            {
                if (p == null || p.vessel != child || !before.Contains(p.flightID)) return false;
                foreach (var a in active.parts)
                    if (a == null || a.flightID == p.flightID ||
                        (a.transform.position - p.transform.position).sqrMagnitude < 4f) return false;
                if (p.FindModuleImplementing<ModuleCommand>() != null) command = true;
            }
            return command;
        }

        internal bool Take(Guid id)
        {
            var child = FlightGlobals.FindVessel(id);
            if (!Eligible(child)) return false;
            StageHandoff.Reset();
            EngineWitness.Clear();
            SpentDecoupler.TryApply(child,before,true);
            taking = id;
            takingSession = ClockClient.Current.Session;
            deadline = UnityEngine.Time.realtimeSinceStartup + 5;
            FlightKeys.Joined = Guid.Empty;
            FlightKeys.Reset();
            before.Clear();
            parent = Guid.Empty;
            FlightInputHandler.state.mainThrottle = child.ctrlState.mainThrottle = 0f;
            FlightInputHandler.state.wheelThrottle = child.ctrlState.wheelThrottle = 0f;
            // Use the same focus switch as Luna for a live flight. This
            // fires onVesselChange, which requests the ordinary control lock.
            FlightGlobals.ForceSetActiveVessel(child);
            return true;
        }
    }
}
