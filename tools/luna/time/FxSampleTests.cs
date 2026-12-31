using System;
using Nsp.Time;

public static class FxSampleTests
{
    private static void Check(bool ok)
    {
        if (!ok) throw new Exception("FX wire check failed");
    }

    public static int Main()
    {
        const long now = 30 * TimeSpan.TicksPerSecond;
        var fx = new FxSample { Session = 781, Seq = 21, Stamp = now, Vessel = Guid.NewGuid(), Part = 4000000001u };
        foreach (float p in new[] { 0f, 0.6789f, 4f })
        {
            fx.Power = p;
            byte[] bytes = fx.Encode();
            Check(bytes.Length == 48);
            Array.Resize(ref bytes, 64);
            var seen = FxSample.Parse(bytes, 48);
            Check(seen != null && seen.Power == p && seen.Part == fx.Part && seen.Vessel == fx.Vessel);
            Check(seen.Current(781, 20, now + 2 * TimeSpan.TicksPerSecond));
            Check(!seen.Current(781, 20, now + 111 * TimeSpan.TicksPerSecond));
            Check(seen.Lifetime(781, 20, now, .1) == .55);
            Check(seen.Lifetime(781, 20, now, .1, true) == (p > 0 ? .95 : .55));
            Check(seen.Lifetime(781, 20, now + TimeSpan.TicksPerSecond / 2, .25, true) == (p > 0 ? .5 : .25));
            Check(seen.Lifetime(781, 20, now + TimeSpan.TicksPerSecond, .1, true) == 0);
            Check(seen.Lifetime(781, 21, now, .1, true) == 0);
            Check(seen.Lifetime(782, 20, now, .1, true) == 0);
            Check(seen.Lifetime(781, 20, now - TimeSpan.TicksPerSecond / 4, .1) == .55);
            Check(seen.Lifetime(781, 20, now + TimeSpan.TicksPerSecond / 2, .25) == .25);
            Check(seen.Lifetime(781, 20, now - TimeSpan.TicksPerSecond, 0) == 0);
            Check(seen.Lifetime(781, 20, now, 1) == 0);
            Check(seen.Lifetime(781, 20, now, double.NaN) == 0);
            Check(seen.Lifetime(782, 20, now, .1) == 0 && seen.Lifetime(781, 21, now, .1) == 0);
            Check(!seen.Current(781, 20, now + 2 * TimeSpan.TicksPerSecond + 1));
            Check(!seen.Current(781, 20, now - 1) && !seen.Current(782, 20, now));
            Check(!seen.Current(781, 21, now) && !seen.Current(781, 22, now));
            Check(FxSample.Parse(bytes, 47) == null && FxSample.Parse(bytes, 49) == null);
        }
        Check(FxSample.Parse(null, 48) == null && FxSample.Parse(new byte[47], 48) == null);
        foreach (float p in new[] { -0.01f, 4.01f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            fx.Power = p;
            Check(FxSample.Parse(fx.Encode(), 48) == null);
        }
        fx.Power = 1;
        foreach (int offset in new[] { 0, 8, 16, 24, 40 })
        {
            byte[] bytes = fx.Encode();
            Array.Clear(bytes, offset, offset == 24 ? 16 : offset == 40 ? 4 : 8);
            Check(FxSample.Parse(bytes, 48) == null);
        }
        Console.WriteLine("PASS FX wire, stop, bounds, length, session, order and freshness");
        return 0;
    }
}
