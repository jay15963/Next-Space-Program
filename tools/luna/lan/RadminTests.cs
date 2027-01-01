using System;
using System.Net;
using LmpClient.Nsp;

public static class RadminTests
{
    private const long Ms = TimeSpan.TicksPerMillisecond;
    private static int checks;

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        checks++;
    }

    public static int Run()
    {
        // Independent host UTC and arbitrary per-PC stopwatch epochs. No system
        // clock adjustment, network socket or dependency on a real adapter.
        long host = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;
        var a = new LanClock();
        var b = new LanClock();
        long ea = 10 * Ms, eb = TimeSpan.TicksPerDay;
        Check(!b.Observe(false,host,eb,.08), "data before handshake");
        Check(!b.Observe(true,0,eb,.08), "zero stamp");
        Check(a.Observe(true,host,ea,0), "local handshake");
        Check(b.Observe(true,host,eb+40*Ms,.08), "guest handshake");
        Check(!b.Observe(true,host+100*Ms,eb+200*Ms,.08), "duplicate handshake");
        for (int i = 1; i <= 600; i++)
        {
            long t = i*100*Ms;
            if (i%9 == 0) continue;
            long delay = (40+i%5)*Ms;
            Check(b.Observe(false,host+t,eb+t+delay,.08), "valid stamp");
            Check(b.At(eb+t+delay) == a.At(ea+t+delay), "jitter or missing packet shifted UTC");
        }
        long now = eb + 61000*Ms;
        Check(!b.Observe(false,host+50000*Ms,now,.08), "old packet");
        Check(!b.Observe(false,host+70000*Ms,now,.08), "outlier");
        Check(b.At(now) == host + 61000*Ms, "clock during silence");
        Check(b.At(now) - (host+60499*Ms) > 500*Ms, "501 ms still stale");

        // Simulate a residual 5 ms bias in either direction over one window.
        foreach (int bias in new[] { 5, -5 })
        {
            b.Reset();
            Check(!b.Observe(false,host,eb,.08), "reconnect before handshake");
            Check(b.Observe(true,host+bias*Ms,eb,0), "reconnect");
            for (int i=1; i<50; ++i)
                Check(b.Observe(false,host+i*100*Ms,eb+i*100*Ms,0), "drift sample");
            long last = b.At(eb+4999*Ms);
            Check(b.Observe(false,host+5000*Ms,eb+5000*Ms,0), "close drift window");
            for (int i=5000; i<=6000; ++i)
            {
                long mapped = b.At(eb+i*Ms);
                Check(mapped > last && mapped-last <= 2*Ms, "clock reversed or stepped");
                last = mapped;
            }
            Check(last == host+6000*Ms, "did not converge");
        }
        b.Reset();
        Check(b.Observe(true,host-TimeSpan.TicksPerDay,eb,double.NaN), "new host, no ping");
        Check(b.At(eb) == host-TimeSpan.TicksPerDay, "previous epoch leaked");

        var target = LanTarget.Parse("26.0.0.2");
        var local = LanTarget.Parse("26.0.0.3");
        var peer = new IPEndPoint(target,8800);
        foreach (var bad in new[] { null, "localhost", "::1", "::ffff:26.0.0.2",
            "127.0.0.1", "0.0.0.0", "26.2", "26.0.0.0", "26.255.255.255", "26.0.0.02" })
            Check(LanTarget.Parse(bad)==null,"ambiguous route");
        Check(LanTarget.Match(target,local,local,new[]{ peer }), "guest");
        Check(LanTarget.Match(target,target,target,new[]{ peer }), "host playing");
        Check(!LanTarget.Match(target,local,null,new[]{ peer }), "offline");
        Check(!LanTarget.Match(target,local,target,new[]{ peer }), "adapter changed");
        Check(!LanTarget.Match(null,local,local,new[]{ peer }), "pin missing");
        Check(!LanTarget.Match(target,local,local,new[]{ new IPEndPoint(target,8801) }), "port");
        Check(!LanTarget.Match(target,local,local,new[]{ new IPEndPoint(local,8800) }), "destination");
        Check(!LanTarget.Match(target,local,local,new[]{ peer,peer }), "alternate route");
        return checks;
    }
}
