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
        internal static void ClearAhead() => ahead.Clear();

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
