using System;

namespace LmpClient.Nsp
{
    internal static partial class SoiBoundary
    {
        internal static bool OneStepSlip(double age, double depth, double radial, double slip,
            double step, double outbound, double clearance)
        {
            if (!(age > 0 && age <= 3 && step > 0 && step <= 0.03 && radial > 0 &&
                  outbound > 0 && depth > 0 && clearance >= 0 && slip > 0 && depth <= slip)) return false;
            // Require the measured penetration plus the expected travel to
            // agree with a single projected frame displacement. An actual
            // approach or a new encounter always falls through to KSP.
            double missing = depth + clearance + age * (outbound + radial) * 0.5;
            return Math.Abs(missing - slip) <= Math.Max(2, 3 * step * outbound);
        }
    }
}
