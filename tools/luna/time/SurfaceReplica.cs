using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselPositionSys;
using UnityEngine;

namespace LmpClient.Nsp
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    [DefaultExecutionOrder(-10000)]
    internal sealed class ReplicaFrame : MonoBehaviour
    {
        private void Update() => SurfaceReplica.RefreshCenters();
        private void OnDestroy() => SurfaceReplica.ClearCenters();
    }

    internal static class SurfaceReplica
    {
        // Only pair the spectator's just-separated stages, while the child
        // has never applied a position. Both queues belong to Luna.
        private static System.Guid parent, child;
        private static System.Guid splitUpper, splitLower;
        private static double splitAt, waitingAt;
        private static long session;

        private static System.Guid held;
        private static long heldSession;
        private static double heldUt, latitude, longitude, altitude, clearance;
        private static CelestialBody heldBody;
        private static Vector3 heldVelocity;
        private static bool heldCoasting;

        // The returning pilot and the existing observer use different paths.
        // Arm once per confirmed pause, for a single local/remote pair.
        private static System.Guid returning, companion;
        private static long returningSession;
        private static double returningUt, rampAt, lastStep;

        // Reference for the short gap before the returning pilot transmits.
        // Use the frozen root, never a previously extrapolated position.
        internal static void RememberPause(System.Guid id, double ut)
        {
            held = System.Guid.Empty;
            heldBody = null;
            heldCoasting = false;
            returning = companion = System.Guid.Empty;
            if (!ClockClient.HasClock || !HighLogic.LoadedSceneIsFlight ||
                !SurfaceLead.AtPause(ut, ClockClient.LastPauseUt)) return;
            var v = FlightGlobals.FindVessel(id);
            if (v != null && v.loaded && v.packed && v == FlightGlobals.ActiveVessel &&
                v.situation == Vessel.Situations.FLYING && !v.LandedOrSplashed)
            {
                returning = id;
                returningSession = ClockClient.Current.Session;
                returningUt = ut;
                return;
            }
            if (v == null || !v.loaded || v == FlightGlobals.ActiveVessel || !RemoteReplica(id) ||
                v.mainBody == null || v.situation != Vessel.Situations.FLYING ||
                !(v.altitude > 0 && v.heightFromTerrain > 1000)) return;
            heldSession = ClockClient.Current.Session;
            held = id;
            heldUt = ut;
            heldBody = v.mainBody;
            latitude = v.latitude;
            longitude = v.longitude;
            altitude = v.altitude;
            clearance = v.heightFromTerrain;
            heldVelocity = Quaternion.Inverse(heldBody.bodyTransform.rotation) * (Vector3)v.srf_velocity;
        }

        internal static bool Rebase(Vessel v, VesselPositionUpdate last, VesselPositionUpdate next) =>
            ClockClient.HasClock && !ClockClient.Paused && ClockClient.Current.Rate == 1 &&
            v != null && v.loaded && v.situation == Vessel.Situations.FLYING &&
            v.id == last.VesselId && v.id == next.VesselId && last.BodyIndex == next.BodyIndex &&
            last.SubspaceId == 0 && next.SubspaceId == 0 && v.mainBody == next.Body &&
            !last.Landed && !last.Splashed && !next.Landed && !next.Splashed &&
            SurfaceLead.CrossesPause(last.GameTimeStamp, next.GameTimeStamp, ClockClient.LastPauseUt) &&
            RemoteReplica(v.id);

        internal static void WatchSplit(Vessel upper, Vessel lower)
        {
            if (!ClockClient.HasClock || ClockClient.Paused || upper == null || lower == null ||
                upper != FlightGlobals.ActiveVessel || !LmpClient.VesselUtilities.VesselCommon.IsSpectating ||
                upper == lower || lower.id == System.Guid.Empty || upper.mainBody != lower.mainBody) return;
            splitUpper = upper.id;
            splitLower = lower.id;
            parent = upper.id;
            child = lower.id;
            session = ClockClient.Current.Session;
            splitAt = LmpClient.Systems.TimeSync.TimeSyncSystem.UniversalTime;
            waitingAt = -1;
        }

        // A solitary post-gap target can move one replica several metres
        // while the other still coasts. Keep extrapolating both on the old
        // timeline until the two targets can enter the same physics step.
        // Never dequeue, modify a packet or stall an authoritative vessel.
        internal static bool WaitForPair(VesselPositionUpdate current, double now)
        {
            if (parent == System.Guid.Empty || (current.VesselId != parent && current.VesselId != child))
                return false;
            if (!ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Session != session ||
                ClockClient.Current.Rate != 1 || !HighLogic.LoadedSceneIsFlight ||
                !LmpClient.VesselUtilities.VesselCommon.IsSpectating ||
                TimeWarp.fetch == null || TimeWarp.CurrentRate != 1 || TimeWarp.fetch.tgt_rate != 1 ||
                !(now >= splitAt && now - splitAt < 2) ||
                !VesselPositionSystem.CurrentVesselUpdate.TryGetValue(parent, out var upper) ||
                upper.Target == null || upper.Vessel == null || FlightGlobals.ActiveVessel != upper.Vessel ||
                upper.Vessel.id != parent || upper.Vessel.situation != Vessel.Situations.FLYING ||
                upper.Vessel.packed || upper.Target.SubspaceId != 0 || upper.Target.HeightFromTerrain <= 1000 ||
                upper.Target.Body != upper.Vessel.mainBody)
                return EndPair();
            var lower = FlightGlobals.FindVessel(child);
            if (lower == null || lower.packed || !lower.loaded || lower.mainBody != upper.Vessel.mainBody ||
                !RemoteReplica(parent) || !RemoteReplica(child) ||
                (VesselPositionSystem.CurrentVesselUpdate.TryGetValue(child, out var first) && first.Target != null))
                return EndPair();
            var next = upper.InterpolationFinished ? Pending(parent) : null;
            var booster = Pending(child);
            if (next == null && booster == null) return false;
            double age = now - upper.Target.GameTimeStamp;
            // A new child has no interpolation history. Its first target
            // would be used verbatim, even if its UT is still in the future.
            bool due = booster != null && SurfaceLead.Due(now, booster.GameTimeStamp);
            if (age < .55 && (booster == null || due)) return false;
            if (waitingAt < 0) waitingAt = now;
            if (!SurfaceLead.WaitForPeer(age, now - waitingAt, upper.Target.HeightFromTerrain,
                    upper.Target.Velocity.magnitude, booster != null && !due)) return EndPair();
            if (next != null && Late(upper.Vessel, upper.Target, next))
                return current.VesselId == child; // let Luna drain only the stale parent target
            if (next != null && due) return EndPair();
            return true;
        }

        // Luna sends in LateUpdate but consumes at most one queued target
        // per physics tick. A stopped clock can leave hundreds of updates
        // for the same instant. The main thread is the only consumer here.
        internal static void CollapsePause(PositionUpdateQueue queue, ref VesselPositionUpdate target)
        {
            double pause = ClockClient.LastPauseUt;
            if (!ClockClient.HasClock || target.SubspaceId != 0 ||
                !SurfaceLead.AtPause(target.GameTimeStamp, pause)) return;
            int skipped = 0, limit = queue.Count;
            while (skipped < limit && queue.TryPeek(out var next) &&
                next.VesselId == target.VesselId && next.BodyIndex == target.BodyIndex &&
                next.SubspaceId == 0 && next.Landed == target.Landed && next.Splashed == target.Splashed &&
                SurfaceLead.AtPause(next.GameTimeStamp, pause) && queue.TryDequeue(out var replacement))
            {
                queue.Recycle(target);
                target = replacement;
                skipped++;
            }
            if (skipped > 0) LunaLog.Log($"NSP paused positions merged={skipped} UT={pause:F6}");
        }

        private static VesselPositionUpdate Pending(System.Guid id) =>
            VesselPositionSystem.TargetVesselUpdateQueue.TryGetValue(id, out var q) && q.TryPeek(out var value)
                ? value : null;

        private static bool RemoteReplica(System.Guid id) =>
            !LockSystem.LockQuery.ControlLockBelongsToPlayer(id, SettingsSystem.CurrentSettings.PlayerName) &&
            !LockSystem.LockQuery.UpdateLockBelongsToPlayer(id, SettingsSystem.CurrentSettings.PlayerName);

        // Called only after Align verifies the remote locks, 1x atmospheric
        // flight, valid interpolation and the resume window. Never alter the
        // pilot or either velocity. Each offset starts from this packet.
        private static Vector3d PackedOffset(Vessel remote, Vector3d projected, double now,
            double targetUt, double terrain)
        {
            var pilot = FlightGlobals.ActiveVessel;
            if (returning == System.Guid.Empty || pilot == null || pilot.id != returning ||
                returningSession != ClockClient.Current.Session || returningUt != ClockClient.LastPauseUt ||
                !pilot.loaded || !pilot.packed || pilot.situation != Vessel.Situations.FLYING ||
                pilot.LandedOrSplashed || pilot.mainBody != remote.mainBody || pilot.rootPart == null ||
                remote == pilot || remote.LandedOrSplashed || remote.rootPart == null ||
                pilot.rootPart.rb == null || !pilot.rootPart.rb.isKinematic ||
                remote.rootPart.rb == null || !remote.rootPart.rb.isKinematic ||
                (companion != System.Guid.Empty && companion != remote.id) ||
                !(targetUt > returningUt && targetUt <= now && now - targetUt <= .5) ||
                LmpClient.VesselUtilities.VesselCommon.IsSpectating) return Vector3d.zero;
            var player = SettingsSystem.CurrentSettings.PlayerName;
            var owner = LockSystem.LockQuery.GetControlLockOwner(remote.id);
            if (!LockSystem.LockQuery.ControlLockBelongsToPlayer(pilot.id, player) ||
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(pilot.id, player) ||
                string.IsNullOrEmpty(owner) || owner == player ||
                owner != LockSystem.LockQuery.GetUpdateLockOwner(remote.id)) return Vector3d.zero;

            var delta = projected - (Vector3d)pilot.rootPart.transform.position;
            var velocity = remote.srf_velocity - pilot.srf_velocity;
            double distance = delta.magnitude;
            if (!(distance > 100)) return Vector3d.zero;
            double climb = System.Math.Min(Vector3d.Dot(pilot.srf_velocity, pilot.upAxis),
                Vector3d.Dot(remote.srf_velocity, pilot.upAxis));
            double seconds = SurfaceLead.PackedStep(now - returningUt,
                UnityEngine.Time.fixedDeltaTime, System.Math.Min(terrain, pilot.heightFromTerrain),
                climb, distance, Vector3d.Dot(velocity, delta) / distance, velocity.magnitude);
            if (!(seconds > 0)) return Vector3d.zero;
            if (companion == System.Guid.Empty || now < lastStep || now - lastStep > .05)
            {
                companion = remote.id;
                rampAt = System.Math.Max(now, returningUt + .5);
            }
            lastStep = now;
            return velocity * (seconds * SurfaceLead.StepWeight(now - rampAt));
        }

        private static bool EndPair()
        {
            parent = child = System.Guid.Empty;
            return false;
        }

        internal static bool Late(Vessel ship, VesselPositionUpdate last, VesselPositionUpdate next) =>
            last != null && next != null && last.VesselId == next.VesselId &&
            last.BodyIndex == next.BodyIndex && last.SubspaceId == 0 && next.SubspaceId == 0 &&
            !last.Landed && !last.Splashed && !next.Landed && !next.Splashed &&
            SurfaceLead.Late(last.GameTimeStamp, next.GameTimeStamp) &&
            ClockClient.HasClock && !ClockClient.Paused && ClockClient.Current.Rate == 1 &&
            ship != null && ship.loaded && !ship.packed && ship.situation == Vessel.Situations.FLYING &&
            ship.id == last.VesselId && ship.mainBody == last.Body;

        // Luna evaluates orbital positions at the local UT but normally renders
        // surface coordinates in the past. Keep its queue and control timing.
        internal static bool Align(Vessel vessel, VesselPositionUpdate from, VesselPositionUpdate to,
            CelestialBody body, float fraction, double now, ref Vector3d position)
        {
            bool split = vessel != null && ClockClient.HasClock && session == ClockClient.Current.Session &&
                (vessel.id == splitLower || vessel.id == splitUpper) && now >= splitAt && now-splitAt <= 45 &&
                from.VesselId == vessel.id && to.VesselId == vessel.id && from.BodyIndex == to.BodyIndex &&
                from.SubspaceId == 0 && to.SubspaceId == 0 && !from.Landed && !to.Landed &&
                !from.Splashed && !to.Splashed && !vessel.packed &&
                vessel.situation == Vessel.Situations.FLYING && vessel.mainBody == body &&
                from.HeightFromTerrain > 1000 && to.HeightFromTerrain > 1000;
            bool future = split && now - from.GameTimeStamp < fraction*(to.GameTimeStamp-from.GameTimeStamp);
            if (split) SplitSeat.SetAhead(vessel.id,future);

            // A vessel switch sends a 1x stop request even when both clocks are
            // already at 1x. Its pending acknowledgement must not rewind a replica.
            if (!ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Rate != 1 ||
                TimeWarp.fetch == null || TimeWarp.CurrentRate != 1 || TimeWarp.fetch.tgt_rate != 1 ||
                !HighLogic.LoadedSceneIsFlight || !vessel.loaded ||
                (vessel.packed && (vessel == FlightGlobals.ActiveVessel || to.HeightFromTerrain <= 1000 ||
                    !SurfaceLead.Resuming(now, ClockClient.LastPauseUt))) ||
                vessel.situation != Vessel.Situations.FLYING || vessel.mainBody != body ||
                ReferenceEquals(from, to) || from.BodyIndex != to.BodyIndex || from.SubspaceId != 0 || to.SubspaceId != 0 ||
                from.Landed || from.Splashed || to.Landed || to.Splashed ||
                // On a split the camera and spectator flag switch before the control
                // grant. The queue still drives that replica until the grant removes it.
                LockSystem.LockQuery.ControlLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName) ||
                LockSystem.LockQuery.UpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName))
                return false;

            // Inverse of VesselPositionMessageSender.SetVelocityVector. This is
            // surface velocity already, not orbital velocity in xzy axes.
            var velocity = (Vector3d)(body.bodyTransform.rotation *
                (Vector3)Vector3d.Lerp(from.Velocity, to.Velocity, fraction));
            double seconds = SurfaceLead.Seconds(now, from.GameTimeStamp, to.GameTimeStamp, fraction,
                System.Math.Min(from.HeightFromTerrain, to.HeightFromTerrain), velocity.magnitude);
            bool bridge = held == vessel.id && heldBody == body && heldSession == ClockClient.Current.Session &&
                heldUt == ClockClient.LastPauseUt && SurfaceLead.Resuming(now, heldUt) &&
                (SurfaceLead.CrossesPause(to.GameTimeStamp, now, heldUt) ||
                 SurfaceLead.StartupVelocity(from.GameTimeStamp, heldUt, from.Velocity.magnitude, heldVelocity.magnitude) ||
                 SurfaceLead.StartupVelocity(to.GameTimeStamp, heldUt, to.Velocity.magnitude, heldVelocity.magnitude));
            if (bridge)
            {
                if (heldVelocity.magnitude > 20 && heldVelocity.magnitude < float.PositiveInfinity)
                    velocity = (Vector3d)(body.bodyTransform.rotation * heldVelocity);
                seconds = SurfaceLead.Seconds(now, heldUt, heldUt, 1, clearance, velocity.magnitude);
            }
            if (future && !bridge)
            {
                double climb = Vector3d.Dot(velocity,(position - body.position).normalized);
                seconds = SurfaceLead.SplitTime(now,from.GameTimeStamp,to.GameTimeStamp,fraction,
                    System.Math.Min(from.HeightFromTerrain,to.HeightFromTerrain),velocity.magnitude,climb);
            }
            if (seconds == 0 && !bridge) return false;

            var origin = bridge ? body.GetWorldSurfacePosition(latitude, longitude, altitude) : position;
            var projected = origin + velocity * seconds;
            var delta = to.Velocity - from.Velocity;
            double factor = bridge ? 0 : SurfaceLead.VelocityDeltaFactor(to.GameTimeStamp - from.GameTimeStamp,
                fraction, seconds, System.Math.Min(from.HeightFromTerrain, to.HeightFromTerrain),
                velocity.magnitude, delta.magnitude);
            if (factor != 0)
                projected += (Vector3d)(body.bodyTransform.rotation * (Vector3)delta) * factor;
            else if (seconds < 0 && from.GameTimeStamp == to.GameTimeStamp)
            {
                // A single timestamp has no acceleration history.
                var radial = position - body.position;
                double g = body.gravParameter / radial.sqrMagnitude;
                if (g > 0 && g < 40) projected -= radial.normalized * (.5*g*seconds*seconds);
            }
            else if (held == vessel.id && heldBody == body && heldSession == ClockClient.Current.Session &&
                heldUt == ClockClient.LastPauseUt && SurfaceLead.Resuming(now, heldUt) &&
                (bridge || from.GameTimeStamp == to.GameTimeStamp))
            {
                // Only the returning replica with a measured velocity loss
                // close to free fall. A powered companion can be accelerating.
                var radial = origin - body.position;
                double g = body.gravParameter / radial.sqrMagnitude;
                double climb = Vector3d.Dot(velocity,radial.normalized);
                if (to.Velocity.magnitude > 20)
                    heldCoasting = SurfaceLead.Coasting(to.GameTimeStamp - heldUt,
                        to.Velocity.magnitude - heldVelocity.magnitude, g);
                if (heldCoasting && (bridge || to.Velocity.magnitude > 20))
                    projected -= radial.normalized * SurfaceLead.CoastDrop(seconds,climb,clearance,g);
            }
            if (vessel.packed && !bridge)
                projected += PackedOffset(vessel, projected, now, to.GameTimeStamp,
                    System.Math.Min(from.HeightFromTerrain, to.HeightFromTerrain));
            body.GetLatLonAlt(projected, out var lat, out var lon, out var alt);
            if (!(lat >= -90 && lat <= 90 && lon >= -360 && lon <= 360 &&
                alt > 0 && alt < body.atmosphereDepth)) return false;

            // Keep the same terrain elevation as the target sample. The proto
            // snapshot copies this field, too, before the next local raycast.
            double height = bridge ? clearance + (alt - altitude) :
                to.HeightFromTerrain + (alt - to.LatLonAlt[2]);
            if (!(height > 0 && height < float.MaxValue)) return false;
            vessel.heightFromTerrain = (float)height;
            vessel.latitude = lat;
            vessel.longitude = lon;
            vessel.altitude = alt;
            vessel.staticPressurekPa = FlightGlobals.getStaticPressure(alt, body);
            if (future && seconds < 0) SplitSeat.SetAhead(vessel.id,false);
            position = projected;
            return true;
        }

        // Luna has just moved the packed parts. KSP still exposes the
        // previous orbit tick's centre until it releases the rigid bodies.
        // Refresh only the two world-space caches. Never move a part here.
        private static readonly System.Collections.Generic.HashSet<Vessel> moved =
            new System.Collections.Generic.HashSet<Vessel>();

        internal static void ClearCenters()
        {
            moved.Clear();
            SplitSeat.ClearAhead();
            splitUpper = splitLower = phasePeer = System.Guid.Empty;
            returning = companion = System.Guid.Empty;
        }

        internal static void AfterPosition(Vessel v)
        {
            if (v.packed && v != FlightGlobals.ActiveVessel) moved.Add(v);
        }

        // Rigidbody.worldCenterOfMass reflects the new transforms only
        // after the fixed step. Drain once, before ordinary Update readers.
        internal static void RefreshCenters()
        {
            if (phasePeer != System.Guid.Empty) RestorePeerCenter();
            if (moved.Count == 0) return;
            if (ClockClient.HasClock && !ClockClient.Paused && ClockClient.Current.Rate == 1 &&
                HighLogic.LoadedSceneIsFlight && SurfaceLead.Resuming(Planetarium.GetUniversalTime(), ClockClient.LastPauseUt))
                foreach (var v in moved) RefreshPackedCenter(v);
            moved.Clear();
        }

        private static long phaseSession;
        private static double phaseUt, phaseC, phaseS;
        private static System.Guid phasePilot, phasePeer;
        private static bool phaseLogged;
        private const double PhaseWindow = 1.1;

        internal static void ConfirmedRotation(Vessel active, System.Guid witness, double ut, double c, double s)
        {
            phaseSession = ClockClient.Current.Session;
            phasePilot = active.id;
            phasePeer = witness;
            phaseLogged = false;
            phaseUt = ut;
            phaseC = c;
            phaseS = s;
        }

        // The companion orbit may still carry the same stale meridian as
        // the active pilot. Require a physical centroid that confirms it.
        private static bool MatchesRotation(Vessel v, Vector3d center)
        {
            var pilot = FlightGlobals.ActiveVessel;
            if (phasePeer != v.id || phaseSession != ClockClient.Current.Session || phaseUt != ClockClient.LastPauseUt ||
                pilot == null || pilot.id != phasePilot || pilot.mainBody != v.mainBody ||
                !v.packed || !pilot.packed || !v.rootPart.rb.isKinematic ||
                pilot.rootPart == null || (pilot.rootPart.rb != null && !pilot.rootPart.rb.isKinematic) ||
                v.situation != Vessel.Situations.FLYING || pilot.situation != Vessel.Situations.FLYING ||
                !(Planetarium.GetUniversalTime() - phaseUt >= 0 &&
                Planetarium.GetUniversalTime() - phaseUt <= PhaseWindow)) return false;
            var player = SettingsSystem.CurrentSettings.PlayerName;
            var owner = LockSystem.LockQuery.GetControlLockOwner(v.id);
            if (string.IsNullOrEmpty(owner) || owner == player ||
                owner != LockSystem.LockQuery.GetUpdateLockOwner(v.id) ||
                !LockSystem.LockQuery.ControlLockBelongsToPlayer(pilot.id, player) ||
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(pilot.id, player) ||
                (v.CoMD-center).magnitude < .3) return false;
            var r = v.CoMD - v.mainBody.position;
            var expected = new Vector3d(phaseC*r.x-phaseS*r.z,r.y,phaseS*r.x+phaseC*r.z);
            var residual = expected - (center-v.mainBody.position);
            var axis = r.normalized;
            double radial = Vector3d.Dot(residual, axis);
            var tangent = residual - axis * radial;
            return SurfaceLead.SamePhase(phaseLogged, Planetarium.GetUniversalTime()-phaseUt,
                    radial, tangent.magnitude) &&
                (center - (Vector3d)v.rootPart.transform.position).magnitude < 15 &&
                (center - pilot.CoMD).magnitude < 2000;
        }

        // Parts can already be visible before KSP has filled physicsMass.
        // Compare the saved offset with the independent orbital correction.
        private static void RestorePeerCenter()
        {
            if (!ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Rate != 1 ||
                ClockClient.Current.Session != phaseSession || !HighLogic.LoadedSceneIsFlight ||
                Planetarium.GetUniversalTime()-phaseUt > PhaseWindow)
            {
                phasePeer = System.Guid.Empty;
                return;
            }
            var v = FlightGlobals.FindVessel(phasePeer);
            if (v == null || !v.packed || !v.loaded || v.rootPart == null || v.rootPart.rb == null ||
                v.protoVessel == null || v.protoVessel.vesselID != phasePeer || !RemoteReplica(phasePeer) ||
                v.mainBody == null || v.situation != Vessel.Situations.FLYING) return;
            if (phaseLogged && v.parts.Count > 0)
            {
                RefreshPackedCenter(v);
                return;
            }
            var rotation = v.mainBody.bodyTransform.rotation * (Quaternion)v.protoVessel.rotation;
            var center = (Vector3d)v.rootPart.transform.position + (Vector3d)(rotation * (Vector3)v.protoVessel.CoM);
            if (!MatchesRotation(v,center)) return;
            v.CoMD = center;
            v.CoM = (Vector3)center;
            // KSP can derive the stale center again on each packed tick.
            // Keep the witness, never the offset. Require fresh agreement.
            if (!phaseLogged) LunaLog.Log("NSP peer center verified");
            phaseLogged = true;
        }

        private static void RefreshPackedCenter(Vessel v)
        {
            if (v == null || !v.loaded || v == FlightGlobals.ActiveVessel || !RemoteReplica(v.id) ||
                v.situation != Vessel.Situations.FLYING || v.heightFromTerrain <= 1000 ||
                v.rootPart == null || v.rootPart.rb == null || v.parts.Count == 0) return;
            double total = 0;
            var sum = Vector3d.zero;
            foreach (var part in v.parts)
            {
                if (part == null || part.vessel != v) return;
                if (part.physicsMass <= 0) continue;
                if (part.rb == null) return;
                sum += (Vector3d)part.rb.worldCenterOfMass * part.physicsMass;
                total += part.physicsMass;
            }
            if (!(total > 0 && total < double.PositiveInfinity)) return;
            var center = sum / total;
            if (!SurfaceLead.CoherentCenter((center - v.CoMD).magnitude, v.srf_velocity.magnitude) &&
                !MatchesRotation(v,center)) return;
            v.CoMD = center;
            v.CoM = (Vector3)center;
        }
    }
}
