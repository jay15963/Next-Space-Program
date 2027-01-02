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
        fx.Engine = 1;
        Check(FxSample.Parse(fx.Encode(), 50).Engine == 1);
        fx.Engine = FxSample.MaxEngines;
        Check(FxSample.Parse(fx.Encode(), 50) == null);
        fx.Engine = 0;
        fx.Jets = new byte[] { 0, 128, 255, 0 };
        Check(FxSample.Parse(fx.Encode(), 53) == null); // no mixed engine/RCS frame
        fx.Power = 0;
        var packet = fx.Encode();
        var rcs = FxSample.Parse(packet, packet.Length);
        Check(rcs.Lit && rcs.Jets.Length == 4 && rcs.Jets[1] == 128 && rcs.Jets[2] == 255);
        Check(rcs.Lifetime(781, 20, now, .1) == .3 && rcs.Lifetime(781, 20, now, .7) == 0);
        Check(FxSample.Parse(packet, 52) == null && FxSample.Parse(packet, 49) == null);
        Array.Clear(fx.Jets, 0, 4);
        Check(!FxSample.Parse(fx.Encode(), 53).Lit);
        fx.Jets = new byte[FxSample.MaxJets + 1];
        Check(FxSample.Parse(fx.Encode(), fx.Encode().Length) == null);
        Console.WriteLine("PASS FX wire, jets, engine mode, stop, bounds, length, session, order and freshness");
        return 0;
    }
}
