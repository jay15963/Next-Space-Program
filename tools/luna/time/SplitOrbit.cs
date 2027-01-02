using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.VesselUtilities;

namespace LmpClient.Nsp
{
    // A queued position is not evidence of an orbit applied to the new object.
    // While waiting, use KSP's normal rigid-body branch for the physical split.
    // Do not touch the clock, suppress events, choose an SOI or set any velocity.
    internal static class SplitOrbit
    {
        private sealed class Watch
        {
            internal Guid Id, Parent;
            internal string Owner;
            internal long Session;
            internal uint Root;
            internal double Split;
            internal bool Physical, Queued, Seed, BadCenter, BadSpeed, BadPacket, Lost, Applied;
        }

        private static readonly ConditionalWeakTable<Vessel, Watch> pending =
            new ConditionalWeakTable<Vessel, Watch>();
        private static readonly HashSet<Guid> assisted = new HashSet<Guid>();
        private static long session;

        private static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
        private static bool Finite(Vector3d v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

        private static bool Mine(Guid id)
        {
            var name = SettingsSystem.CurrentSettings.PlayerName;
            return string.IsNullOrEmpty(name) ||
                LockSystem.LockQuery.ControlLockBelongsToPlayer(id,name) ||
                LockSystem.LockQuery.UpdateLockBelongsToPlayer(id,name);
        }

        private static void Trace(Watch w,string detail)
        {
            UnityEngine.Debug.Log($"[NSP] split-orbit vessel={w.Id:N} ut={Planetarium.GetUniversalTime():F6} {detail}");
        }

        // Called after assigning the wire GUID, before ForceUpdateVesselPosition.
        internal static void Begin(Vessel upper,Vessel child,double split)
        {
            if (!ClockClient.HasClock || !HighLogic.LoadedSceneIsFlight ||
                upper == null || child == null || upper == child || upper != FlightGlobals.ActiveVessel ||
                !VesselCommon.IsSpectating || child.id == Guid.Empty || child.id == upper.id ||
                (upper.situation != Vessel.Situations.FLYING && child.situation != Vessel.Situations.FLYING)) return;

            if (session != ClockClient.Current.Session) { session = ClockClient.Current.Session; assisted.Clear(); }
            assisted.Add(child.id);
            var w = new Watch { Id=child.id, Parent=upper.id, Root=child.rootPart?.flightID ?? 0,
                Session=session, Split=split, Owner=LockSystem.LockQuery.GetControlLockOwner(upper.id) };
            w.Lost = ClockClient.Paused || w.Root == 0 || child.mainBody == null ||
                child.mainBody != upper.mainBody || !Finite(split) || split <= 0 || Mine(child.id) ||
                string.IsNullOrEmpty(w.Owner);
            pending.Remove(child);
            pending.Add(child,w);
            Trace(w,$"begin split={split:F6} root={w.Root} center={Finite(child.CoMD)} lost={w.Lost}");
        }

        private static Watch Find(Vessel v)
        {
            if (v == null || !pending.TryGetValue(v,out var w) || w.Lost) return null;
            var upper = FlightGlobals.ActiveVessel;
            var updating = LockSystem.LockQuery.GetUpdateLockOwner(w.Id);
            if (ClockClient.HasClock && ClockClient.Current.Session == w.Session &&
                HighLogic.LoadedSceneIsFlight && v.loaded && !v.packed &&
                v.id == w.Id && v.rootPart != null && v.rootPart.flightID == w.Root &&
                upper != null && upper.id == w.Parent && VesselCommon.IsSpectating &&
                LockSystem.LockQuery.GetControlLockOwner(w.Parent) == w.Owner &&
                LockSystem.LockQuery.GetUpdateLockOwner(w.Parent) == w.Owner &&
                (string.IsNullOrEmpty(updating) || updating == w.Owner) &&
                !LockSystem.LockQuery.ControlLockExists(w.Id) && !Mine(w.Id)) return w;
            w.Lost=true;
            Trace(w,"lost context");
            return null;
        }

        // Seat permission is explicit. Losing a marker must not certify an
        // atmospheric split. Preserve the independent legacy orbital path.
        internal static bool Ready(Vessel v)
        {
            if (v == null) return false;
            if (!pending.TryGetValue(v,out var w))
                return v.situation != Vessel.Situations.FLYING &&
                    !(ClockClient.HasClock && session == ClockClient.Current.Session && assisted.Contains(v.id));
            return Find(v) == w && w.Applied && !ClockClient.Paused &&
                LockSystem.LockQuery.GetUpdateLockOwner(v.id) == w.Owner;
        }

        // Losing a seat proof cannot make an uninitialized conic valid.
        // A matching, still-remote physical object must continue tracking
        // its actual center until Luna has applied a usable position.
        private static Watch PendingOrbit(Vessel v)
        {
            if (v == null || !pending.TryGetValue(v,out var w) || w.Applied) return null;
            if (Find(v) != null) return w;
            return HighLogic.LoadedSceneIsFlight && v.loaded && !v.packed &&
                v != FlightGlobals.ActiveVessel && v.id == w.Id &&
                v.rootPart != null && v.rootPart.flightID == w.Root && !Mine(w.Id) ? w : null;
        }

        internal static bool Physical(OrbitDriver driver,bool queued)
        {
            if (driver.updateMode != OrbitDriver.UpdateMode.TRACK_Phys) return false;
            var v = driver.vessel;
            var w = PendingOrbit(v);
            if (w == null) return false;
            if (!w.Physical || (queued && !w.Queued))
            {
                w.Physical = true;
                w.Queued |= queued;
                var orbit = driver.orbit;
                Trace(w,$"physical queued={queued} center={Finite(v.CoMD)} kinematic={v.rootPart.rb?.isKinematic} " +
                    $"pos={driver.pos.magnitude:R} vel={driver.vel.magnitude:R} vD={v.velocityD.magnitude:R} " +
                    $"sma={orbit?.semiMajorAxis:R} ecc={orbit?.eccentricity:R} body={driver.referenceBody?.flightGlobalsIndex}");
            }
            return true;
        }

        // This is the actual current position used by KSP for physical SOI
        // transitions. Never turn NaN into an encounter with the first planet.
        internal static bool Center(Vessel v)
        {
            if (Finite(v.CoMD)) return true;
            if (v.precalc != null) v.precalc.CalculatePhysicsStats();
            if (Finite(v.CoMD)) return true;
            if (pending.TryGetValue(v,out var w) && !w.BadCenter)
            {
                w.BadCenter=true;
                Trace(w,"invalid physical center");
            }
            return false;
        }

        // Called in Luna's TrackRigidbody AFTER it computes position and
        // inertial velocity in orbital axes. This includes OrbitDriver.Start.
        // Luna restores world axes only on the path that rewrites the conic.
        // Its early return must leave the same axes in the live driver, even
        // when a packet arrives or the queue drains between physics steps.
        internal static bool Defer(OrbitDriver driver,CelestialBody body,double ut,bool queued)
        {
            if (driver.updateMode != OrbitDriver.UpdateMode.TRACK_Phys) return queued;
            var w = PendingOrbit(driver.vessel);
            bool defer = w == null ? queued : DeferSeed(w,driver,body,ut,queued);
            if (defer && driver.vessel?.rootPart?.rb != null)
            {
                driver.pos.Swizzle();
                driver.vel.Swizzle();
            }
            return defer;
        }

        private static bool DeferSeed(Watch w,OrbitDriver driver,CelestialBody body,double ut,bool queued)
        {
            if (driver.vessel.rootPart.rb != null && body != null && Finite(ut) &&
                Finite(driver.pos) && Finite(driver.vel) && Vector3d.Cross(driver.pos,driver.vel).sqrMagnitude > 0)
            {
                if (!w.Seed || (queued && !w.Queued))
                    Trace(w,$"seed queued={queued} r={driver.pos.magnitude:R} speed={driver.vel.magnitude:R}");
                w.Seed=true;
                w.Queued |= queued;
                return false;
            }
            if (!w.BadSpeed)
            {
                w.BadSpeed=true;
                Trace(w,"invalid rigid-body input");
            }
            return true;
        }

        // getPositionAtUT locates the center of mass. Part.orgPos is relative
        // to the root. Use the same origin as KSP's updateFromParameters, with
        // the rotation of this packet. Surface coordinates already locate the root.
        internal static Vector3d Origin(Vessel vessel,UnityEngine.Quaternion rotation,Vector3d position)
        {
            if (!ClockClient.HasClock || !vessel.loaded || vessel.situation <= Vessel.Situations.FLYING ||
                vessel.Landed || vessel.Splashed || Mine(vessel.id)) return position;
            var offset = (Vector3d)(rotation * vessel.localCoM);
            return Finite(offset) ? position - offset : position;
        }

        // No acknowledgement for a discarded or unpropagatable first packet.
        // The probe orbit is independent of the live KSP orbit.
        internal static bool Allow(Vessel v, VesselPositionUpdate target, CelestialBody body,
                                   Vector3d position,Vector3d velocity,double ut)
        {
            // A message can pass DoVesselChecks on the network thread just
            // before Control clears the queue. Recheck at the actual write.
            if (ClockClient.HasClock && v == FlightGlobals.ActiveVessel &&
                v.situation > Vessel.Situations.FLYING &&
                LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id,SettingsSystem.CurrentSettings.PlayerName))
                return false;

            var w = PendingOrbit(v);
            if (w == null) return true;
            if (body != null && target != null && target.VesselId == w.Id && target.Body == body &&
                Finite(target.GameTimeStamp) && target.GameTimeStamp + .000001 >= w.Split &&
                Finite(ut) && Finite(position) && Finite(velocity) && position.sqrMagnitude > 0 &&
                Vector3d.Cross(position,velocity).sqrMagnitude > 0)
            {
                var check = new Orbit();
                check.UpdateFromStateVectors(position,velocity,body,ut);
                if (Finite(check.getRelativePositionAtUT(ut)) &&
                    Finite(check.getOrbitalVelocityAtUT(ut))) return true;
            }
            if (!w.BadPacket)
            {
                w.BadPacket=true;
                Trace(w,$"invalid target source={target?.GameTimeStamp:F6}");
            }
            return false;
        }

        // Invoked only once the normal orbit and pose writes have succeeded.
        internal static void Applied(Vessel v,VesselPositionUpdate target)
        {
            var w = PendingOrbit(v);
            if (w == null || target == null || target.VesselId != w.Id ||
                !Finite(target.GameTimeStamp) || target.GameTimeStamp + .000001 < w.Split ||
                v.orbit == null || v.orbit.referenceBody != target.Body ||
                !Finite(v.orbit.pos) || !Finite(v.orbit.vel)) return;
            w.Applied=true;
            Trace(w,$"applied source={target.GameTimeStamp:F6} queuedFirst={w.Queued} lost={w.Lost}");
        }
    }
}
