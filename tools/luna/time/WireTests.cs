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
        Rate = 50, Reason = 0, Alarm = 124.125, Vessel = Guid.NewGuid(), InAtmosphere = true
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
        Lengths<Wire.Command>(c.Encode(), 57, Wire.Command.Parse, x =>
            x.Session == c.Session && x.Seq == c.Seq && x.Revision == c.Revision &&
            x.Vessel == c.Vessel && x.InAtmosphere && x.Rate == c.Rate && x.Reason == c.Reason && x.Alarm == c.Alarm);
        var f = Frame();
        Lengths<Wire.Frame>(f.Encode(), 161, Wire.Frame.Parse, x =>
            x.Session == f.Session && x.Serial == f.Serial && x.Revision == f.Revision &&
            x.Ack == f.Ack && x.Ticks == f.Ticks && x.Ut == f.Ut && x.Alarm == f.Alarm &&
            x.LastStop == f.LastStop && x.Rate == f.Rate && x.Players == f.Players &&
            x.Incident == 0 && x.Vessel == Guid.Empty && !x.Returned && x.Missing == "");
        Check(Wire.Command.Parse(f.Encode(), Wire.FrameBytes) == null && Wire.Frame.Parse(c.Encode(), 57) == null,
              "Accepted a packet in the opposite direction");
        Check(Wire.Frame.Parse(new byte[72], 72) == null, "Accepted v1 clock frame");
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
        for (int n = -1; n <= 8; n++)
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

    private static void EmergencyCommands()
    {
        Check(Wire.Channel == "NSP.Clock.2" && Wire.Leaving == 6 && Wire.Resume == 7,
              "Unexpected emergency protocol identifiers");
        foreach (int reason in new[] { Wire.Leaving, Wire.Resume })
        {
            var c = Command();
            c.Reason = reason;
            c.Rate = 1;
            c.Revision = 4294967305;
            c.Alarm = double.PositiveInfinity;
            Lengths<Wire.Command>(c.Encode(), 57, Wire.Command.Parse, x =>
                x.Reason == reason && x.Rate == 1 && x.Revision == c.Revision &&
                x.Session == c.Session && x.Seq == c.Seq && double.IsPositiveInfinity(x.Alarm));
            foreach (int rate in new[] { 0, 2, 100, 1000000 })
                CheckCommand(x => { x.Reason = reason; x.Rate = rate; }, false, "invalid emergency rate");
        }
        CheckCommand(x => { x.Reason = Wire.Resume; x.Rate = 1; x.Revision = 0; }, false, "missing incident");
        CheckCommand(x => { x.Reason = 8; x.Rate = 1; }, false, "unknown emergency command");
    }

    private static void EmergencyFrames()
    {
        var f = Frame();
        f.Rate = 0;
        f.Incident = 4294967305;
        f.Revision = f.Incident + 2;
        f.Vessel = new Guid("12345678-90ab-cdef-1234-567890abcdef");
        f.Missing = "Sônia 02";
        foreach (bool returned in new[] { false, true })
        {
            f.Returned = returned;
            Lengths<Wire.Frame>(f.Encode(), 161, Wire.Frame.Parse, x =>
                x.Incident == f.Incident && x.Revision == f.Revision && x.Rate == 0 &&
                x.Returned == returned && x.Missing == f.Missing && x.Vessel == f.Vessel &&
                x.Ut == f.Ut && x.Alarm == f.Alarm && x.LastStop == f.LastStop);
        }
        f.Missing = new string('Z', 64);
        var truncated = Wire.Frame.Parse(f.Encode(), Wire.FrameBytes);
        Check(truncated != null && truncated.Missing == new string('Z', 32), "Unbounded missing name");
        CheckFrame(x => { x.Incident = x.Revision; x.Rate = 0; }, true, "incident without a vessel");
        CheckFrame(x => { x.Incident = -1; x.Rate = 0; }, false, "negative incident");
        CheckFrame(x => { x.Incident = x.Revision + 1; x.Rate = 0; }, false, "future incident");
        CheckFrame(x => { x.Incident = 1; x.Rate = 1; }, false, "incident at normal speed");
        CheckFrame(x => x.Incident = 1, false, "incident during warp");
        CheckFrame(x => x.Rate = 0, false, "pause without an incident");
    }

    public static int Main()
    {
        RoundTrip();
        IntegerLimits();
        Times();
        EmergencyCommands();
        EmergencyFrames();
        Console.WriteLine("PASS Wire round trips, lengths, counters, rates, sentinels and emergency messages");
        return 0;
    }
}
