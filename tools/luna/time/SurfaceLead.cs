using System;

namespace LmpClient.Nsp
{
    // Time until the local physics step, measured from the interpolated
    // packet, not the arrival time. Never integrate from the last prediction.
    internal static class SurfaceLead
    {
        internal const double MaxSeconds = 0.5;

        internal static double Seconds(double now, double start, double end, double fraction,
            double clearance, double speed)
        {
            if (!(start >= 0 && end >= start && end - start <= MaxSeconds &&
                fraction >= 0 && fraction <= 1 && clearance > 3 && speed > 0) ||
                double.IsInfinity(now) || double.IsInfinity(clearance) || double.IsInfinity(speed))
                return 0;
            double elapsed = (now - start) - fraction * (end - start);
            if (!(elapsed > 0)) return 0;
            // Even straight down, spend at most half the remaining clearance.
            return Math.Min(Math.Min(MaxSeconds, elapsed), (clearance - 3) / (2 * speed));
        }
    }
}
