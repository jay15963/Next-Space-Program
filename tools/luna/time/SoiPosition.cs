using System;

namespace LmpClient.Nsp
{
    internal static partial class SoiBoundary
    {
        private static double lastDeferredUt = double.NaN;

        // Do not broadcast osculating elements that put an outbound probe
        // back inside the body it just left. Query both conics at one UT,
        // in the same parent's orbital axes. Never rewrite the orbit or epoch.
        internal static bool DeferPosition(Vessel vessel)
        {
            if (pilot == null || vessel == null || vessel != pilot.vessel ||
                vessel != FlightGlobals.ActiveVessel || vessel.packed ||
                departed == null || departed.orbit == null || vessel.orbit == null ||
                vessel.orbit.referenceBody != departed.orbit.referenceBody ||
                !(exitStep > 0 && exitStep <= 0.03)) return false;

            double now = Planetarium.GetUniversalTime();
            double age = now - exitUt;
            if (!(age >= 0 && age <= 3)) return false;

            var body = departed.orbit;
            var orbit = vessel.orbit;
            var radius = orbit.getRelativePositionAtUT(now) - body.getRelativePositionAtUT(now);
            double depth = departed.sphereOfInfluence - radius.magnitude;
            if (!(depth > 0)) return false;
            var n = radius.normalized;
            var bodyVelocity = body.getOrbitalVelocityAtUT(now);
            double slip = -Vector3d.Dot(n, bodyVelocity) * exitStep;
            double radial = Vector3d.Dot(n, orbit.getOrbitalVelocityAtUT(now) - bodyVelocity);
            // TRACK_Phys can also timestamp the relative position one
            // physics step before the current tick. Bound both offsets.
            if (!(slip > 0 && radial > 0 && depth <= 2 * slip + 2)) return false;
            if (lastDeferredUt != exitUt)
            {
                lastDeferredUt = exitUt;
                UnityEngine.Debug.Log("[NSP] SOI: deferred inconsistent orbital elements");
            }
            return true;
        }

        // Luna repeats the last two position messages even with an empty
        // queue. A packed vessel that KSP already moved to the parent must
        // not be put back into the departing body's frame by an old packet.
        internal static bool StaleFrame(Vessel vessel, Orbit packet, double packetUt)
        {
            if (!vessel.packed || packet == null || packet.referenceBody == null ||
                vessel.orbit == null || vessel.orbit.referenceBody == packet.referenceBody)
                return false;
            var old = packet.referenceBody;
            if (old.orbit == null || old.orbit.referenceBody != vessel.orbit.referenceBody ||
                !(old.sphereOfInfluence > 0)) return false;
            double now = Planetarium.GetUniversalTime();
            if (!(now >= packetUt)) return false;
            var r = packet.getRelativePositionAtUT(now);
            return r.sqrMagnitude >= old.sphereOfInfluence * old.sphereOfInfluence &&
                Vector3d.Dot(r, packet.getOrbitalVelocityAtUT(now)) > 0;
        }
    }
}
