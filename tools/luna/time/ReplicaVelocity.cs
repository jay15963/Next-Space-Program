namespace LmpClient.Nsp
{
    // Only called by the Luna positioner for a loaded part. A packed
    // non-robotic replica has no dynamic body for Unity to accelerate.
    // Keep its frame-relative part velocity ready for KSP's handoff.
    internal static class ReplicaVelocity
    {
        internal static void Refresh(Part part)
        {
            if (part.vessel == null || !part.vessel.packed || part.rb == null ||
                !part.rb.isKinematic || part.servoRb != null)
            {
                part.ResumeVelocity();
                return;
            }
            if (part.vessel.LandedOrSplashed)
            {
                part.vel = UnityEngine.Vector3.zero;
                return;
            }
            var orbit = part.orbit;
            var surface = orbit.referenceBody.inverseRotation
                ? orbit.referenceBody.getRFrmVel(part.partTransform.position)
                : Vector3d.zero;
            part.vel = (UnityEngine.Vector3)(orbit.GetVel() - surface - Krakensbane.GetFrameVelocity());
        }
    }
}
