using System;

namespace LmpClient.Nsp
{
    // The physical position and the position of the departing body can be
    // sampled one fixed step apart on a frame change. A slow outward crossing
    // then looks like a brief inbound encounter. Let KSP perform all actual
    // transitions and keep tracking the rigid body during that discrepancy.
    internal static partial class SoiBoundary
    {
        private static OrbitDriver pilot;
        private static CelestialBody departed;
        private static double exitUt, exitStep, initialRadial, initialClearance;
        private static bool reported;

        internal static bool Check(OrbitDriver driver, Vector3d position)
        {
            if (driver.vessel != FlightGlobals.ActiveVessel || driver.vessel.packed ||
                driver.updateMode != OrbitDriver.UpdateMode.TRACK_Phys)
                return driver.CheckDominantBody(position);

            var before = driver.referenceBody;
            double ut = Planetarium.GetUniversalTime();
            double age = ut - exitUt;
            if (pilot != driver || departed == null || departed.orbit == null ||
                departed.orbit.referenceBody != before || age < 0 || age > 3)
            {
                pilot = null;
                departed = null;
            }
            else
            {
                Vector3d radius = position - departed.position;
                double distance = radius.magnitude;
                double depth = departed.sphereOfInfluence - distance;
                if (depth > 0 && distance > 0 && FlightGlobals.getMainBody(position) == departed)
                {
                    Vector3d normal = radius / distance;
                    Vector3d drift = departed.orbit.GetRelativeVel();
                    double radial = Vector3d.Dot(normal, driver.orbit.GetRelativeVel() - drift);
                    double slip = -Vector3d.Dot(normal, drift) * exitStep;
                    if (OneStepSlip(age, depth, radial, slip, exitStep, initialRadial, initialClearance))
                    {
                        if (!reported) UnityEngine.Debug.Log("[NSP] SOI: retained outbound frame during one-step discrepancy");
                        reported = true;
                        return false;
                    }
                }
            }

            bool changed = driver.CheckDominantBody(position);
            var after = driver.referenceBody;
            if (before != after)
            {
                pilot = null;
                departed = null;
                if (before != null && before.orbit != null && before.orbit.referenceBody == after)
                {
                    var r = position - before.position;
                    double speed = Vector3d.Dot(r.normalized, driver.orbit.GetRelativeVel() - before.orbit.GetRelativeVel());
                    if (speed > 0)
                    {
                        pilot = driver;
                        departed = before;
                        exitUt = ut;
                        exitStep = TimeWarp.fixedDeltaTime;
                        initialClearance = r.magnitude - before.sphereOfInfluence;
                        initialRadial = speed;
                        reported = false;
                    }
                }
            }
            return changed;
        }
    }
}
