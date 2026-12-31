using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselPositionSys;
using UnityEngine;

namespace LmpClient.Nsp
{
    internal static class SurfaceReplica
    {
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
        internal static void Align(Vessel vessel, VesselPositionUpdate from, VesselPositionUpdate to,
            CelestialBody body, float fraction, double now, ref Vector3d position)
        {
            // A vessel switch sends a 1x stop request even when both clocks are
            // already at 1x. Its pending acknowledgement must not rewind a replica.
            if (!ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Rate != 1 ||
                TimeWarp.fetch == null || TimeWarp.CurrentRate != 1 || TimeWarp.fetch.tgt_rate != 1 ||
                !HighLogic.LoadedSceneIsFlight || !vessel.loaded || vessel.packed ||
                vessel.situation != Vessel.Situations.FLYING || vessel.mainBody != body ||
                ReferenceEquals(from, to) || from.BodyIndex != to.BodyIndex || from.SubspaceId != 0 || to.SubspaceId != 0 ||
                from.Landed || from.Splashed || to.Landed || to.Splashed ||
                // On a split the camera and spectator flag switch before the control
                // grant. The queue still drives that replica until the grant removes it.
                LockSystem.LockQuery.ControlLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName) ||
                LockSystem.LockQuery.UpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName))
                return;

            // Inverse of VesselPositionMessageSender.SetVelocityVector. This is
            // surface velocity already, not orbital velocity in xzy axes.
            var velocity = (Vector3d)(body.bodyTransform.rotation *
                (Vector3)Vector3d.Lerp(from.Velocity, to.Velocity, fraction));
            double seconds = SurfaceLead.Seconds(now, from.GameTimeStamp, to.GameTimeStamp, fraction,
                System.Math.Min(from.HeightFromTerrain, to.HeightFromTerrain), velocity.magnitude);
            if (seconds <= 0) return;

            var projected = position + velocity * seconds;
            var delta = to.Velocity - from.Velocity;
            double factor = SurfaceLead.VelocityDeltaFactor(to.GameTimeStamp - from.GameTimeStamp,
                fraction, seconds, System.Math.Min(from.HeightFromTerrain, to.HeightFromTerrain),
                velocity.magnitude, delta.magnitude);
            if (factor != 0)
                projected += (Vector3d)(body.bodyTransform.rotation * (Vector3)delta) * factor;
            body.GetLatLonAlt(projected, out var lat, out var lon, out var alt);
            if (!(lat >= -90 && lat <= 90 && lon >= -360 && lon <= 360 &&
                alt > 0 && alt < body.atmosphereDepth)) return;

            // Keep the same terrain elevation as the target sample. The proto
            // snapshot copies this field, too, before the next local raycast.
            double height = to.HeightFromTerrain + (alt - to.LatLonAlt[2]);
            if (!(height > 0 && height < float.MaxValue)) return;
            vessel.heightFromTerrain = (float)height;
            vessel.latitude = lat;
            vessel.longitude = lon;
            vessel.altitude = alt;
            vessel.staticPressurekPa = FlightGlobals.getStaticPressure(alt, body);
            position = projected;
        }
    }
}
