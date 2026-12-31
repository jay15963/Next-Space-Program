using System;

namespace LmpClient.Nsp
{
    // Time until the local physics step, measured from the interpolated
    // packet, not the arrival time. Never integrate from the last prediction.
    internal static class SurfaceLead
    {
        private const double NormalSeconds = 0.5;
        private const double MaxSeconds = 1.5;

        internal static double Seconds(double now, double start, double end, double fraction,
            double clearance, double speed)
        {
            if (!(start >= 0 && end >= start && end - start <= MaxSeconds &&
                fraction >= 0 && fraction <= 1 && clearance > 3 && speed > 0) ||
                double.IsInfinity(now) || double.IsInfinity(clearance) || double.IsInfinity(speed))
                return 0;
            double elapsed = (now - start) - fraction * (end - start);
            if (!(elapsed > 0)) return 0;
            // A constant position after 500 ms lets a climbing local stage
            // fly through its remote sibling. Bridge short gaps at altitude.
            // Limit the extra horizon to 1/16 of the straight-line time to
            // terrain. Keep the original ground guard during approach.
            double timeToGround = (clearance - 3) / speed;
            double limit = Math.Min(MaxSeconds, Math.Max(NormalSeconds, timeToGround / 16));
            return Math.Min(elapsed, Math.Min(limit, timeToGround / 2));
        }
    }
}
