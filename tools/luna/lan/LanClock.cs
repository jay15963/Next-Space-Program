using System;
using System.Diagnostics;

namespace LmpClient.Nsp
{
    // Each connection has a new epoch. The server stamps the envelope immediately
    // before serializing it. Neither the PC clock nor a public NTP server is needed
    // after the successful handshake. This does not advance the universe during pause.
    internal sealed class LanClock
    {
        internal static readonly LanClock Connection = new LanClock();
        private const long Ms = TimeSpan.TicksPerMillisecond;
        private readonly object gate = new object();
        private bool ready;
        private long origin, host, lastStamp, window, best, bestArrival, correction;

        internal static long Elapsed => (long)(Stopwatch.GetTimestamp() *
            ((double)TimeSpan.TicksPerSecond / Stopwatch.Frequency));

        internal void Reset()
        {
            lock (gate) ready = false;
        }

        internal DateTime UtcNow
        {
            get { lock (gate) return ready ? new DateTime(At(Elapsed), DateTimeKind.Utc) : DateTime.UtcNow; }
        }

        internal long At(long now)
        {
            lock (gate)
            {
                long delta = Math.Max(0, now - origin);
                return host + delta + correction * Math.Min(delta, TimeSpan.TicksPerSecond) / TimeSpan.TicksPerSecond;
            }
        }

        internal bool Observe(bool handshake, long sent, long arrival, double rttSeconds)
        {
            lock (gate)
            {
                if (sent < TimeSpan.TicksPerDay || sent > DateTime.MaxValue.Ticks - TimeSpan.TicksPerDay)
                    return false;

                // Lidgren sometimes has no RTT sample at handshake. Never treat a
                // retransmit or a single large RTT as a reason to skip ahead.
                long lead = rttSeconds > 0 && rttSeconds <= .4
                    ? (long)(rttSeconds * TimeSpan.TicksPerSecond / 2) : 0;
                if (!ready)
                {
                    if (!handshake) return false;
                    ready = true;
                    host = sent + lead;
                    correction = 0;
                    lastStamp = sent;
                    origin = window = arrival;
                    best = long.MinValue;
                    return true;
                }
                if (handshake || sent <= lastStamp || arrival < origin) return false;
                long error = sent + lead - At(arrival);
                if (Math.Abs(error) > 500 * Ms) return false;
                lastStamp = sent;

                // Keep the least delayed packet in a five-second window. Apply
                // bounded drift correction continuously, never rewind mapped time.
                if (error > best) { best = error; bestArrival = arrival; }
                if (arrival - window >= 5000 * Ms)
                {
                    if (arrival - bestArrival <= 5000 * Ms)
                    {
                        host = At(arrival);
                        origin = arrival;
                        correction = Math.Max(-10 * Ms, Math.Min(10 * Ms, best));
                    }
                    window = arrival;
                    best = long.MinValue;
                }
                return true;
            }
        }
    }
}
