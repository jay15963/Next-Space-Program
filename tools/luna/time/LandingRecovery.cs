using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using FuelState = global::Nsp.Time.FuelState;
using LandingState = global::Nsp.Time.LandingState;

namespace LmpClient.Nsp
{
    // An out-of-range observer has no physics for the descending stage.
    // Restore the last observed burn at the stopped UT. Never integrate the
    // two seconds of missing thrust as a ballistic fall or burn fuel twice.
    internal static class LandingRecovery
    {
        internal static LandingState Capture(Vessel v)
        {
            if (v == null || !v.loaded || v.packed || v.mainBody == null ||
                v.situation != Vessel.Situations.FLYING || v.verticalSpeed >= 0 ||
                !(v.radarAltitude > 0 && v.radarAltitude < 5000) ||
                v.ctrlState == null || !(v.ctrlState.mainThrottle > .001f)) return null;
            var engines = v.FindPartModulesImplementing<ModuleEngines>();
            if (engines.Count != 1) return null;
            var e = engines[0];
            if ((e.GetType() != typeof(ModuleEngines) && e.GetType() != typeof(ModuleEnginesFX)) ||
                e.part == null || e.throttleLocked || !e.EngineIgnited || e.engineShutdown ||
                e.flameout || !(e.finalThrust > 0)) return null;
            var body = v.mainBody;
            var inv = Quaternion.Inverse(body.bodyTransform.rotation);
            var speed = inv * (Vector3)v.srf_velocity;
            if (v.ReferenceTransform == null) return null;
            var spin = inv * (v.ReferenceTransform.rotation * (Vector3)v.angularVelocityD);
            var rotation = v.srfRelRotation;
            body.GetLatLonAlt(v.CoMD, out var lat, out var lon, out var alt);
            var state = new LandingState {
                Body = body.flightGlobalsIndex, EnginePart = e.part.flightID,
                Ignited = e.EngineIgnited, Shutdown = e.engineShutdown, Flameout = e.flameout,
                Throttle = v.ctrlState.mainThrottle, Lat = v.latitude, Lon = v.longitude,
                Alt = v.altitude, Hagl = v.radarAltitude, ComLat = lat, ComLon = lon, ComAlt = alt,
                Velocity = new double[] { speed.x, speed.y, speed.z },
                Angular = new double[] { spin.x, spin.y, spin.z },
                Rotation = new double[] { rotation.x, rotation.y, rotation.z, rotation.w }
            };
            return state.Valid() ? state : null;
        }

        private static bool Valid(FuelState f, Vessel v, double ut) =>
            f?.Landing != null && f.Transfer > 0 && f.Landing.Valid() &&
            f.Landing.Ignited && !f.Landing.Shutdown && !f.Landing.Flameout &&
            f.Landing.Throttle > .001 && f.Landing.Hagl > 0 && f.Landing.Hagl < 5000 &&
            f.Ut <= ut + .25 && ut - f.Ut <= 6 && v != null && v.id == f.Vessel &&
            v.mainBody != null && v.mainBody.flightGlobalsIndex == f.Landing.Body &&
            v.situation == Vessel.Situations.FLYING && !v.LandedOrSplashed &&
            v.orbit != null && v.orbit.referenceBody == v.mainBody;

        private static Vector3 Vector(double[] xyz) =>
            new Vector3((float)xyz[0], (float)xyz[1], (float)xyz[2]);

        private static Quaternion Rotation(double[] q) =>
            new Quaternion((float)q[0], (float)q[1], (float)q[2], (float)q[3]).normalized;

        private static bool Save(ProtoVessel proto, FuelState f, OrbitSnapshot orbit)
        {
            if (proto == null || proto.vesselID != f.Vessel || proto.protoPartSnapshots == null ||
                proto.situation != Vessel.Situations.FLYING) return false;
            var s = f.Landing;
            var parts = proto.protoPartSnapshots;
            if (parts.Any(p => p == null || p.flightID == 0) ||
                parts.Select(p => p.flightID).Distinct().Count() != parts.Count ||
                parts.Sum(p => p.modules?.Count(m => m.moduleName == "ModuleEngines" ||
                    m.moduleName == "ModuleEnginesFX") ?? 0) != 1) return false;
            var resources = parts.Where(p => p.resources != null).SelectMany(p => p.resources);
            if (resources.Count(r => FuelTanks.StockTank(r.resourceName) ||
                f.Tanks.Any(t => t.Name == r.resourceName)) != f.Tanks.Length) return false;
            var motor = parts.FirstOrDefault(p => p.flightID == s.EnginePart);
            var module = motor?.modules?.FirstOrDefault(m =>
                m.moduleName == "ModuleEngines" || m.moduleName == "ModuleEnginesFX");
            if (module?.moduleValues == null) return false;
            var dest = new ProtoPartResourceSnapshot[f.Tanks.Length];
            for (int i = 0; i < dest.Length; i++)
            {
                var t = f.Tanks[i];
                var part = proto.protoPartSnapshots.FirstOrDefault(p => p.flightID == t.Part);
                var target = part?.resources?.FirstOrDefault(r => r.resourceName == t.Name);
                if (target == null || target.maxAmount != t.Capacity) return false;
                dest[i] = target;
            }
            for (int i = 0; i < dest.Length; i++) dest[i].amount = f.Tanks[i].Amount;
            proto.latitude = s.Lat;
            proto.longitude = s.Lon;
            proto.altitude = s.Alt;
            proto.height = (float)s.Hagl;
            proto.rotation = Rotation(s.Rotation);
            proto.orbitSnapShot = orbit;
            module.moduleValues.SetValue("EngineIgnited", "True", true);
            module.moduleValues.SetValue("engineShutdown", "False", true);
            module.moduleValues.SetValue("flameout", "False", true);
            return true;
        }

        // Only packed craft. A loaded flying pilot always owns its live physics.
        internal static bool Apply(Vessel v, FuelState f, double ut, ProtoVessel forFlight = null)
        {
            if (f?.Landing == null) return true;
            if (!Valid(f, v, ut) || (v.loaded && !v.packed)) return false;
            var s = f.Landing;
            var body = v.mainBody;
            var com = body.GetWorldSurfacePosition(s.ComLat, s.ComLon, s.ComAlt);
            var root = body.GetWorldSurfacePosition(s.Lat, s.Lon, s.Alt);
            var rel = com - body.position;
            var surface = (Vector3d)(body.bodyTransform.rotation * Vector(s.Velocity));
            if (!((root-com).magnitude < 500 && Vector3d.Dot(rel,surface) < 0)) return false;
            var vel = surface + body.getRFrmVel(com);
            var check = new Orbit();
            check.UpdateFromStateVectors(rel.xzy,vel.xzy,body,ut);
            double alt = check.getRelativePositionAtUT(ut).magnitude - body.Radius;
            if (!(Math.Abs(alt - s.ComAlt) < .1)) return false;
            if (!Save(forFlight ?? v.protoVessel, f, new OrbitSnapshot(check))) return false;
            if (forFlight != null) return true;
            v.orbit.UpdateFromStateVectors(rel.xzy,vel.xzy,body,ut);
            v.latitude = s.Lat;
            v.longitude = s.Lon;
            v.altitude = s.Alt;
            v.srfRelRotation = Rotation(s.Rotation);
            v.heightFromTerrain = (float)s.Hagl;
            v.orbitDriver.pos = rel;
            v.orbitDriver.vel = vel;
            LunaLog.Log(FormattableString.Invariant($"NSP landing pose id={v.id:N} seq={f.Seq} sample={f.Ut:F6} ut={ut:F6} loaded={v.loaded} alt={s.Alt:F3} orbit={alt:F3} agl={s.Hagl:F3} speed={surface.magnitude:F3} throttle={s.Throttle:F5}"));
            return true;
        }

        // This cache is only for packed checkpoint poses. The short
        // post-resume HoldPhase below still belongs to one active ship.
        private sealed class HeldPose
        {
            internal Vessel Vessel;
            internal long Transfer, Session, Seq;
        }

        private static readonly Dictionary<Guid,HeldPose> held = new Dictionary<Guid,HeldPose>();

        internal static void ClearHolds() => held.Clear();

        internal static void Hold(FuelState f, double ut)
        {
            if (f?.Landing == null || !HighLogic.LoadedSceneIsGame) return;
            var v = FlightGlobals.FindVessel(f.Vessel);
            if (v == null || (v.loaded && !v.packed) ||
                (held.TryGetValue(f.Vessel,out var old) && old.Vessel == v &&
                old.Transfer == f.Transfer && old.Session == f.Session && old.Seq == f.Seq &&
                v.orbit != null && Math.Abs(v.orbit.epoch - ut) < .00001 &&
                Math.Abs(v.altitude-f.Landing.Alt)<.1)) return;
            if (Apply(v,f,ut))
                held[f.Vessel] = new HeldPose { Vessel=v, Transfer=f.Transfer, Session=f.Session, Seq=f.Seq };
        }

        internal static void Reset()
        {
            ForgetArrival();
            ClearHolds();
        }

        internal static bool Ready(Vessel v, FuelState f, double ut)
        {
            if (f?.Landing == null) return true;
            if (!Valid(f,v,ut) || !v.loaded || !v.packed || v.ctrlState == null ||
                FlightGlobals.ActiveVessel != v || !FlightChannel.Own(v.id) ||
                !LmpClient.Systems.Lock.LockSystem.LockQuery.UpdateLockBelongsToPlayer(v.id,
                    LmpClient.Systems.SettingsSys.SettingsSystem.CurrentSettings.PlayerName)) return false;
            var live = FuelTanks.Capture(v);
            if (live == null || live.Length != f.Tanks.Length) return false;
            for (int i = 0; i < live.Length; i++)
                if (live[i].Part != f.Tanks[i].Part || live[i].Name != f.Tanks[i].Name ||
                    live[i].Capacity != f.Tanks[i].Capacity || live[i].Amount != f.Tanks[i].Amount) return false;
            var s = f.Landing;
            var body = v.mainBody;
            var center = body.GetWorldSurfacePosition(s.ComLat, s.ComLon, s.ComAlt);
            var speed = v.orbit.getOrbitalVelocityAtUT(ut).xzy - body.getRFrmVel(center);
            if (!((speed - (Vector3d)(body.bodyTransform.rotation * Vector(s.Velocity))).magnitude < .5 &&
                (v.orbit.getRelativePositionAtUT(ut).xzy - (center - body.position)).magnitude < .5)) return false;
            var engines = v.FindPartModulesImplementing<ModuleEngines>();
            if (engines.Count != 1 || engines[0].part.flightID != f.Landing.EnginePart ||
                !engines[0].EngineIgnited || engines[0].flameout || engines[0].engineShutdown) return false;
            return Math.Abs(v.orbit.getRelativePositionAtUT(ut).magnitude - v.mainBody.Radius -
                   f.Landing.ComAlt) < .5 && Math.Abs(v.altitude - f.Landing.Alt) < .5;
        }

        internal static void Orient(Vessel v, FuelState f)
        {
            var rotation = v.mainBody.bodyTransform.rotation * Rotation(f.Landing.Rotation);
            v.SetRotation(rotation, false);
        }

        // KSP needs a few frames to warm up the new flight scene. Its stock
        // rails assume a ballistic coast during this interval. There can be
        // no real thrust or consumption until the pilot gains physics.
        // Keep just this returning stage at its last confirmed state on
        // the rotating body. Do not move the shared clock or unlock physics.
        private static Vessel arriving;
        private static LandingState pose;
        private static double resumeUt;
        private static long resumeSession;

        private static void ForgetArrival()
        {
            arriving = null;
            pose = null;
        }

        internal static void HoldPhase(OrbitDriver driver)
        {
            if (pose == null) return;
            if (arriving == null) { ForgetArrival(); return; }
            var v = arriving;
            if (driver.vessel != v) return;
            double now = Planetarium.GetUniversalTime();
            if (!v.packed || !v.loaded || FlightGlobals.ActiveVessel != v ||
                v.LandedOrSplashed || v.mainBody == null || v.mainBody.flightGlobalsIndex != pose.Body ||
                !ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Session != resumeSession ||
                ClockClient.Current.Rate != 1 || !SurfaceLead.Resuming(now,resumeUt) ||
                !FlightChannel.Own(v.id) || !LmpClient.Systems.Lock.LockSystem.LockQuery.UpdateLockBelongsToPlayer(
                    v.id,LmpClient.Systems.SettingsSys.SettingsSystem.CurrentSettings.PlayerName) ||
                v.orbit == null || v.orbit.referenceBody != v.mainBody || driver != v.orbitDriver)
            {
                LunaLog.Log(FormattableString.Invariant($"NSP landing phase finished dt={now-resumeUt:F4} packed={v.packed} alt={v.altitude:F3}"));
                ForgetArrival();
                return;
            }
            var body = v.mainBody;
            var com = body.GetWorldSurfacePosition(pose.ComLat,pose.ComLon,pose.ComAlt);
            var vel = (Vector3d)(body.bodyTransform.rotation * Vector(pose.Velocity)) + body.getRFrmVel(com);
            v.orbit.UpdateFromStateVectors((com-body.position).xzy,vel.xzy,body,now);
        }

        internal static void RestoreInput(Vessel v, FuelState f, double ut)
        {
            if (f?.Landing == null || !Ready(v,f,ut)) return;
            arriving = v;
            pose = f.Landing;
            resumeUt = ut;
            // The sample still identifies the lost connection. Bind the
            // short hold to the new pilot's current clock instead.
            resumeSession = ClockClient.Current.Session;
            float throttle = (float)f.Landing.Throttle;
            v.ctrlState.mainThrottle = throttle;
            FlightInputHandler.state.mainThrottle = throttle;
            LunaLog.Log(FormattableString.Invariant($"NSP landing control id={v.id:N} throttle={throttle:F6}"));
        }
    }
}
