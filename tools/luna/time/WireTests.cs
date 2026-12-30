using System;
using Nsp.Time;

public static class WireTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static Wire.Command Command() => new Wire.Command {
        Session = 637123456789012345, Seq = 4294967301, Revision = 13,
        Rate = 50, Reason = 0, Alarm = 124.125
    };

    private static Wire.Frame Frame() => new Wire.Frame {
        Session = 637123456789012345, Serial = 4294967302, Revision = 17,
        Ack = 4294967301, Ticks = 638123456789012345, Ut = 122.875,
        Alarm = 124.125, LastStop = 120.25, Rate = 50, Players = 2
    };

    // Luna may reuse a larger array. Only NumBytes belongs to the packet.
    private static void Lengths<T>(byte[] packet, int size, Func<byte[], int, T> parse,
                                   Func<T, bool> matches) where T : class
    {
        string name = typeof(T).Name;
        Check(packet.Length == size, name + " wire layout changed");
        var pooled = new byte[size + 64];
        Array.Copy(packet, pooled, size);
        for (int i = size; i < pooled.Length; ++i) pooled[i] = 0xff;
        Check(parse(null, size) == null, name + " accepted null");
        foreach (int n in new[] { int.MinValue, -1, size + 1, pooled.Length, int.MaxValue })
            Check(parse(pooled, n) == null, name + " accepted invalid NumBytes " + n);
        for (int i = 0; i < size; ++i)
        {
            var shortBuffer = new byte[i];
            Array.Copy(packet, shortBuffer, i);
            Check(parse(shortBuffer, size) == null, name + " read past buffer " + i);
            Check(parse(pooled, i) == null, name + " read past NumBytes " + i);
        }
        foreach (var buffer in new[] { packet, pooled })
        {
            var got = parse(buffer, size);
            Check(got != null && matches(got), name + " failed round trip");
        }
    }

    private static void RoundTrip()
    {
        var c = Command();
        Lengths<Wire.Command>(c.Encode(), 40, Wire.Command.Parse, x =>
            x.Session == c.Session && x.Seq == c.Seq && x.Revision == c.Revision &&
            x.Rate == c.Rate && x.Reason == c.Reason && x.Alarm == c.Alarm);
        var f = Frame();
        Lengths<Wire.Frame>(f.Encode(), 72, Wire.Frame.Parse, x =>
            x.Session == f.Session && x.Serial == f.Serial && x.Revision == f.Revision &&
            x.Ack == f.Ack && x.Ticks == f.Ticks && x.Ut == f.Ut && x.Alarm == f.Alarm &&
            x.LastStop == f.LastStop && x.Rate == f.Rate && x.Players == f.Players);
        Check(Wire.Command.Parse(f.Encode(), 72) == null && Wire.Frame.Parse(c.Encode(), 40) == null,
              "Accepted a packet in the opposite direction");
    }

    private static void CheckCommand(Action<Wire.Command> edit, bool valid, string label)
    {
        var c = Command();
        edit(c);
        Check((Wire.Command.Parse(c.Encode(), Wire.CommandBytes) != null) == valid, "Command " + label);
    }

    private static void CheckFrame(Action<Wire.Frame> edit, bool valid, string label)
    {
        var f = Frame();
        edit(f);
        Check((Wire.Frame.Parse(f.Encode(), Wire.FrameBytes) != null) == valid, "Frame " + label);
    }

    private static void IntegerLimits()
    {
        CheckCommand(c => { c.Session = c.Seq = 1; c.Revision = 0; }, true, "minimum");
        CheckFrame(f => { f.Session = f.Serial = f.Ticks = 1; f.Revision = f.Ack = 0; f.Players = 1; },
                   true, "minimum");
        CheckCommand(c => c.Session = c.Seq = c.Revision = long.MaxValue, true, "64-bit counters");
        CheckFrame(f => f.Session = f.Serial = f.Revision = f.Ack = long.MaxValue, true, "64-bit counters");
        foreach (long n in new[] { long.MinValue, -1L, 0L })
        {
            CheckCommand(c => c.Session = n, false, "session " + n);
            CheckCommand(c => c.Seq = n, false, "sequence " + n);
            CheckCommand(c => c.Revision = n, n == 0, "revision " + n);
            CheckFrame(f => f.Session = n, false, "session " + n);
            CheckFrame(f => f.Serial = n, false, "serial " + n);
            CheckFrame(f => f.Revision = n, n == 0, "revision " + n);
            CheckFrame(f => f.Ack = n, n == 0, "ack " + n);
            CheckFrame(f => f.Ticks = n, false, "ticks " + n);
        }
        CheckFrame(f => f.Players = 0, false, "empty host has no recipients");
        CheckFrame(f => f.Players = int.MinValue, false, "negative players");
        for (int n = -1; n <= 6; n++)
            CheckCommand(c => c.Reason = n, n >= 0 && n <= 5, "reason " + n);
        foreach (int n in new[] { 1, 2, 3, 4, 5, 10, 50, 100, 1000, 10000, 100000, 1000000 })
        {
            CheckCommand(c => c.Rate = n, true, "rate " + n);
            CheckFrame(f => f.Rate = n, true, "rate " + n);
        }
        foreach (int n in new[] { int.MinValue, -1, 0, 6, 9, 11, 999999, 1000001, int.MaxValue })
        {
            CheckCommand(c => c.Rate = n, n == 0, "report or invalid rate " + n);
            CheckFrame(f => f.Rate = n, false, "invalid rate " + n);
        }
    }

    private static void Times()
    {
        // Infinity clears an alarm. NaN is reserved for a clock that has never stopped.
        var f = Frame();
        f.LastStop = double.NaN;
        f.Alarm = double.PositiveInfinity;
        f.Ut = 0;
        var got = Wire.Frame.Parse(f.Encode(), Wire.FrameBytes);
        Check(got != null && double.IsNaN(got.LastStop) && double.IsPositiveInfinity(got.Alarm),
              "Lost initial clock sentinels");
        foreach (double n in new[] { double.NegativeInfinity, -double.Epsilon, double.NaN, 0,
                                     double.Epsilon, double.MaxValue, double.PositiveInfinity })
        {
            CheckCommand(c => c.Alarm = n, n >= 0, "alarm " + n);
            CheckFrame(x => x.Alarm = n, n >= 0, "alarm " + n);
            CheckFrame(x => { x.LastStop = double.NaN; x.Ut = n; },
                       n >= 0 && !double.IsInfinity(n), "UT " + n);
            CheckFrame(x => x.LastStop = n, double.IsNaN(n) || (n >= 0 && n <= Frame().Ut),
                       "last stop " + n);
        }
        CheckFrame(x => x.LastStop = x.Ut, true, "current stop");
        CheckFrame(x => x.LastStop = x.Ut + 0.125, false, "future stop");
    }

    public static int Main()
    {
        RoundTrip();
        IntegerLimits();
        Times();
        Console.WriteLine("PASS Wire round trips, lengths, counters, rates and clock sentinels");
        return 0;
    }
}
