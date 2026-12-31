using System;

namespace LmpClient.Nsp
{
    // Time until the local physics step, measured from the interpolated
    // packet, not the arrival time. Never integrate from the last prediction.
    internal static class SurfaceLead
    {
        // A paused orbit can overwrite the same stale center for several
        // ticks. Require a strict 3D match before allowing the two trajectories
        // to diverge radially. The horizontal check is never relaxed.
        internal static bool SamePhase(bool confirmed, double elapsed, double radial, double tangent)
        {
            if (!(elapsed >= 0 && elapsed <= 1.1 && tangent >= 0 && tangent < .3)) return false;
            if (!confirmed) return elapsed <= .25 && radial * radial + tangent * tangent < .09;
            return Math.Abs(radial) < .3 + Math.Min(6, 10 * elapsed * elapsed);
        }

        internal static bool Coasting(double dt, double deltaSpeed, double gravity) =>
            Math.Abs(dt) >= .08 && Math.Abs(dt) <= 2.5 && gravity > 0 && gravity < 40 &&
            Math.Abs(deltaSpeed / dt + gravity) < .2 * gravity;

        internal static double CoastDrop(double lead, double climb, double height, double gravity) =>
            lead > 0 && lead <= MaxSeconds && climb > 100 && climb < 4000 &&
            height > 5000 && height < double.PositiveInfinity && gravity > 0 && gravity < 40
                ? Math.Min(.05 * climb * lead, .5 * gravity * lead * lead) : 0;

        private const double NormalSeconds = 0.5;
        private const double MaxSeconds = 1.5;

        // Four missed 250 ms server heartbeats leave a margin for packet
        // latency and render scheduling before a fast replica stops moving.
        internal static bool HoldFlight(double silence, int players, int rate) =>
            players > 1 && rate == 1 && silence >= MaxSeconds - .5;

        // Wait at most nine fixed steps, never beyond the projection horizon.
        internal static bool WaitForPeer(double age, double wait, double clearance, double speed, bool future) =>
            age >= 0 && (age >= .55 || future) && age < MaxSeconds && wait >= 0 && wait < .18 &&
            speed > 0 && clearance > 3 + 16 * MaxSeconds * speed;

        internal static bool AtPause(double time, double pause) =>
            pause >= 0 && time >= 0 && Math.Abs(time - pause) <= .000001;

        // The clock can rewind slightly when the server stops it. Only
        // bridge a confirmed pause once, within the normal horizon.
        internal static bool Resuming(double now, double pause) => Recent(now, pause);

        internal static bool Recent(double now, double sample) =>
            sample >= 0 && now >= sample && now - sample <= MaxSeconds;

        internal static bool CrossesPause(double previous, double incoming, double pause) =>
            previous >= 0 && previous < pause - .000001 &&
            (AtPause(incoming, pause) || Resuming(incoming, pause));

        // The first packet of a newly loaded KSP vessel can have a valid
        // position but srf_velocity == 0 until its first physics update.
        internal static bool StartupVelocity(double sample, double pause, double speed, double heldSpeed) =>
            heldSpeed > 20 && heldSpeed < double.PositiveInfinity && speed == 0 &&
            sample >= pause - .000001 && pause >= 0 && sample - pause <= .15;

        // Only repair a finite, short discrepancy consistent with a
        // physics tick. A packed surface velocity may still be zero.
        internal static bool CoherentCenter(double offset, double speed) =>
            speed >= 0 && speed < double.PositiveInfinity && offset > .0001 &&
            offset <= Math.Min(100, Math.Max(12, speed * .05));

        internal static bool Due(double now, double target) => target > 0 && target <= now;

        // Packed replicas stop after position placement. The first dynamic
        // frame also integrates relative motion before Update. Ease in at
        // most one such step, never a full absolute-velocity extrapolation.
        internal static double PackedStep(double elapsed, double step, double clearance,
            double climb, double separation, double opening, double relativeSpeed)
        {
            if (!(elapsed > 0 && elapsed <= MaxSeconds && step > 0 && step <= .04 &&
                clearance > 1000 && clearance < double.PositiveInfinity &&
                climb > 20 && climb < double.PositiveInfinity &&
                separation > 100 && separation < 1500 &&
                relativeSpeed > 20 && relativeSpeed <= 100 && opening >= .75 * relativeSpeed &&
                opening <= relativeSpeed + .0001)) return 0;
            double bound = Math.Min(1.5, separation * .01) / relativeSpeed;
            return Math.Min(step, bound);
        }

        // The 105 pair opened by 110 m/s. At 20 ms the first dynamic
        // placement was integrated another 2.20 m by the game. Only a
        // distant, already separating pair may opt into this frame.
        internal static bool DistantRelease(double elapsed, double gap, double clearance,
            double opening, double speed) =>
            elapsed >= 0 && elapsed <= MaxSeconds && gap >= 500 && gap <= 1400 &&
            clearance > 5000 && clearance < double.PositiveInfinity &&
            speed > 20 && speed < 200 && opening >= .9 * speed && opening <= speed + .0001;

        // The network pose describes the end of this tick. An unpacked
        // replica still integrates one relative step even 20 s after a pause.
        // The live pair is validated separately on every placement. Keep
        // the near/terrain/tangential fades and bound any displacement by
        // both 20 m and 1% of the smaller clearance. A 20 ms step at the
        // last observed loaded speed (~900 m/s) needs 18 m.
        internal static double DynamicStep(double dt, double age, double gap,
            double clearance, double opening, double speed)
        {
            if (!(dt > 0 && dt <= .020001 && age >= 0 && age < double.PositiveInfinity &&
                gap > 300 && gap < double.PositiveInfinity && clearance > 1000 && clearance < double.PositiveInfinity &&
                speed > 0 && speed < 1200 && opening > 0 && opening <= speed + .0001)) return 0;
            double w = Math.Min(1, Math.Min((gap - 300) / 200, (clearance - 1000) / 2000));
            w = Math.Min(w, Math.Min(opening / (.75 * speed), (1200 - speed) / 200));
            double limit = Math.Min(20, .01 * Math.Min(gap, clearance));
            return Math.Min(dt, limit / speed) * w;
        }

        internal static double StepWeight(double elapsed)
        {
            if (!(elapsed > 0 && elapsed <= MaxSeconds)) return 0;
            double t = Math.Min(1, elapsed / .5);
            return t * t * (3 - 2 * t);
        }

        // A packet arriving just after its successor cannot start a new
        // interpolation. A clock reset outside the short window is different.
        internal static bool Late(double current, double incoming) =>
            incoming >= 0 && incoming < current && current - incoming <= MaxSeconds;

        // The input is a linear interpolation of positions and velocities.
        // For constant acceleration remove the interpolation bias before
        // projecting. The caller multiplies by (v1 - v0), not acceleration.
        internal static double VelocityDeltaFactor(double span, double fraction,
            double seconds, double clearance, double speed, double deltaSpeed)
        {
            if (!(span >= .015 && span <= MaxSeconds && fraction >= 0 && fraction <= 1 &&
                seconds != 0 && Math.Abs(seconds) <= MaxSeconds && clearance > 1000 && speed > 20 &&
                deltaSpeed > 0 && deltaSpeed <= 40 * span)) return 0;
            double factor = .5 * (seconds * seconds / span - fraction * (1 - fraction) * span);
            // Bound a correction even if the sender changed thrust or direction.
            // A future interpolation can cross the present near mid-chord.
            // Its curvature error persists even for a tiny time difference.
            double limit = .1 * speed * Math.Abs(seconds);
            if (seconds < 0) limit = Math.Max(limit,
                Math.Min(1.5, .5*deltaSpeed*fraction*(1-fraction)*span));
            double bound = Math.Min(limit, .05 * (clearance - 3)) / deltaSpeed;
            return Math.Max(-bound, Math.Min(bound, factor));
        }

        // During a split Luna can finish a lerp before the local clock
        // reaches the endpoint. Only back-project a high, rising stage.
        internal static double SplitTime(double now, double start, double end, double fraction,
            double clearance, double speed, double climb)
        {
            if (!(now >= 0 && start >= 0 && end >= start && end-start <= MaxSeconds &&
                fraction >= 0 && fraction <= 1 && clearance > 1000 && clearance < double.PositiveInfinity &&
                speed > 20 && speed < 4000 && climb > 20 && climb <= speed+.001)) return 0;
            double dt = now - start - fraction*(end-start);
            return dt < 0 && dt >= -MaxSeconds && -dt * speed < (clearance-3)/16 ? dt : 0;
        }

        internal static bool FirstPair(double now, double split, double baseline, double start,
            double end, double fraction, double clearance, double v0, double v1, double change)
        {
            double span = end-start;
            if (!(split >= 0 && baseline >= split && start >= baseline && end <= now &&
                span >= .015 && span <= .5 && fraction >= 0 && fraction <= 1 &&
                clearance > 1000 && clearance < double.PositiveInfinity &&
                v0 > 20 && v0 < 4000 && v1 > 20 && v1 < 4000 &&
                change >= 0 && change <= 40 * span)) return false;
            double age = now-start-fraction*span;
            return age >= 0 && age <= MaxSeconds &&
                age * Math.Max(v0,v1) * 16 < clearance - 3 &&
                (age <= .1 || change > 0);
        }

        internal static bool Exact(double now, double start, double end, double fraction,
            double clearance, double speed) =>
            now > 0 && now < double.PositiveInfinity && start >= 0 && end >= start &&
            end <= now && end - start <= MaxSeconds && fraction >= 0 && fraction <= 1 &&
            (now - start) == fraction * (end - start) && clearance > 3 &&
            clearance < double.PositiveInfinity && speed > 0 && speed < double.PositiveInfinity;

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
