using System;
using HarmonyLib;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using UnityEngine;

namespace LmpClient.Nsp
{
    // KSP may replace the active instance even when the parent GUID survives.
    // Keep the view tied to that GUID, never to an index in the vessel list.
    internal static class FlightFocus
    {
        private static Guid parent, target, viewer;
        private static uint portId;
        private static long session;
        private static string pilot;
        private static float until, targetUntil, zoom, yaw, pitch;
        private static int frame;
        private static bool repair;
        private static bool Here => ClockClient.HasClock && HighLogic.LoadedSceneIsFlight &&
            ClockClient.Current.Session == session;

        internal static void Cancel()
        {
            parent = target = Guid.Empty;
            repair = false;
        }

        internal static void BeforeReload(Vessel old)
        {
            if (!HighLogic.LoadedSceneIsFlight || !ClockClient.HasClock || old == null) return;
            DockingContact.Reload(old);
            if (old == FlightGlobals.ActiveVessel) { BeforeSplit(old); return; }
            if (FlightGlobals.fetch == null || FlightGlobals.ActiveVessel == null) return;
            var previous = FlightGlobals.fetch.VesselTarget;
            var node = previous as ModuleDockingNode;
            if (previous as Vessel != old && (node == null || node.part == null || node.part.vessel != old)) return;
            if (!Here) Cancel();
            session = ClockClient.Current.Session;
            target = old.id;
            viewer = FlightGlobals.ActiveVessel.id;
            portId = node == null ? 0 : node.part.flightID;
            targetUntil = Time.realtimeSinceStartup + 2;
        }

        internal static void BeforeSplit(Vessel v)
        {
            if (!HighLogic.LoadedSceneIsFlight || !ClockClient.HasClock || !VesselCommon.IsSpectating ||
                v == null || v != FlightGlobals.ActiveVessel || v.isEVA || v.id == Guid.Empty) return;
            string owner = LockSystem.LockQuery.GetControlLockOwner(v.id);
            if (string.IsNullOrEmpty(owner) || owner == SettingsSystem.CurrentSettings.PlayerName) return;
            if (!Here) Cancel();
            session = ClockClient.Current.Session;
            parent = v.id;
            pilot = owner;
            frame = Time.frameCount;
            until = Time.realtimeSinceStartup + 1.5f;
            var camera = FlightCamera.fetch;
            repair = camera != null && !MapView.MapIsEnabled;
            if (repair)
            {
                zoom = camera.Distance;
                yaw = camera.camHdg;
                pitch = camera.camPitch;
            }
        }

        // A native split can briefly focus the new child before it receives
        // its network ID. Never request its controls on that transient event.
        internal static bool Transient(Vessel v) => parent != Guid.Empty && Here &&
            VesselCommon.IsSpectating && Time.frameCount == frame &&
            v != null && v.id != parent && !v.isEVA &&
            LockSystem.LockQuery.GetControlLockOwner(parent) == pilot;

        internal static void Tick()
        {
            if (parent == Guid.Empty && target == Guid.Empty) return;
            if (!Here || ClockClient.Paused) { Cancel(); return; }
            if (target != Guid.Empty) RestoreTarget();
            if (parent == Guid.Empty || Time.frameCount == frame) return;
            if (Time.realtimeSinceStartup > until || !VesselCommon.IsSpectating ||
                LockSystem.LockQuery.GetControlLockOwner(parent) != pilot)
            { parent = Guid.Empty; return; }

            var v = FlightGlobals.FindVessel(parent);
            if (v == null || !v.loaded || v.vesselSpawning || v.state == Vessel.State.DEAD ||
                v.parts == null || v.parts.Count == 0) return;
            if (FlightGlobals.ActiveVessel != v)
            {
                if (FlightGlobals.ActiveVessel != null && FlightGlobals.ActiveVessel.isEVA)
                { parent = Guid.Empty; return; }
                FlightGlobals.ForceSetActiveVessel(v);
                return;
            }
            if (!FlightGlobals.ready || v.packed) return;
            if (repair && !MapView.MapIsEnabled)
            {
                var camera = FlightCamera.fetch;
                if (camera == null) return;
                FlightCamera.SetTarget(v);
                camera.SetDistanceImmediate(zoom);
                camera.camHdg = yaw;
                camera.camPitch = pitch;
            }
            LunaLog.Log("NSP spectator focus restored after structural change");
            parent = Guid.Empty;
        }

        private static void RestoreTarget()
        {
            var active = FlightGlobals.ActiveVessel;
            if (Time.realtimeSinceStartup > targetUntil || active == null || active.id != viewer)
            { target = Guid.Empty; return; }
            if (!FlightGlobals.ready || FlightGlobals.fetch == null) return;
            var v = FlightGlobals.FindVessel(target);
            if (v == null || v == active || !v.loaded || v.vesselSpawning || v.packed ||
                v.state == Vessel.State.DEAD || v.parts == null || v.parts.Count == 0) return;
            var current = FlightGlobals.fetch.VesselTarget;
            // Another selection takes precedence. A destroyed Unity object
            // may still be non-null when boxed as ITargetable.
            if (current != null && (!(current is UnityEngine.Object unity) || unity != null))
            {
                var selected = current as ModuleDockingNode;
                bool samePort = selected != null && selected.part != null && selected.part.vessel != null &&
                    selected.part.vessel.id == target && selected.part.flightID == portId;
                if (!samePort && (!(current is Vessel other) || other.id != target))
                { target = Guid.Empty; return; }
            }
            target = Guid.Empty;
            if (portId == 0) { FlightGlobals.fetch.SetVesselTarget(v); return; }
            foreach (var p in v.parts)
            {
                if (p == null || p.flightID != portId) continue;
                var port = p.FindModuleImplementing<ModuleDockingNode>();
                if (port != null) { FlightGlobals.fetch.SetVesselTarget(port); return; }
            }
            LunaLog.LogWarning("NSP navigation: targeted docking port missing after reload");
        }
    }

    // Deliberate focus changes always supersede camera repair. Use the
    // player's own KSP key bindings and the normal seat handoff for a booster.
    [HarmonyPatch(typeof(VesselSwitching), "Update")]
    internal static class SpectatorSwitch
    {
        [HarmonyPrefix]
        private static bool Prefix()
        {
            if (!ClockClient.HasClock || !HighLogic.LoadedSceneIsFlight || !VesselCommon.IsSpectating ||
                MapView.MapIsEnabled || FlightDriver.Pause || InputLockManager.IsLocked(ControlTypes.VESSEL_SWITCHING))
                return true;
            bool previous = GameSettings.FOCUS_PREV_VESSEL.GetKeyDown(false);
            if (!previous && !GameSettings.FOCUS_NEXT_VESSEL.GetKeyDown(false)) return true;
            if (ClockClient.Paused || !FlightGlobals.ready) return false;
            FlightFocus.Cancel();
            if (HighLogic.CurrentGame?.Parameters?.Flight?.CanSwitchVesselsNear != true ||
                GameSettings.MODIFIER_KEY.GetKey(false)) return true;
            return !CockpitMenu.Cycle(previous ? -1 : 1);
        }
    }
}
