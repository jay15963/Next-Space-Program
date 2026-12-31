using System;
using System.IO;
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
        Lengths<Wire.Command>(c.Encode(), 73, Wire.Command.Parse, x =>
            x.Session == c.Session && x.Seq == c.Seq && x.Revision == c.Revision &&
            x.Vessel == c.Vessel && x.InAtmosphere && x.Rate == c.Rate && x.Reason == c.Reason && x.Alarm == c.Alarm);
        var f = Frame();
        Lengths<Wire.Frame>(f.Encode(), 93, Wire.Frame.Parse, x =>
            x.Session == f.Session && x.Serial == f.Serial && x.Revision == f.Revision &&
            x.Ack == f.Ack && x.Ticks == f.Ticks && x.Ut == f.Ut && x.Alarm == f.Alarm &&
            x.LastStop == f.LastStop && x.Rate == f.Rate && x.Players == f.Players &&
            x.Incident == 0 && x.Warning == 0 && x.Total == 0 && x.Losses.Length == 0);
        Check(Wire.Command.Parse(f.Encode(), Wire.FrameBytes) == null && Wire.Frame.Parse(c.Encode(), 73) == null,
              "Accepted a packet in the opposite direction");
        Check(Wire.Frame.Parse(new byte[72], 72) == null, "Accepted v1 clock frame");
        Check(Wire.Frame.Parse(new byte[161], 161) == null &&
            Wire.Command.Parse(c.Encode(),57)==null, "Accepted v2 wire lengths");
    }

    private static void CheckCommand(Action<Wire.Command> edit, bool valid, string label)
    {
        var c = Command();
        edit(c);
        try { Check((Wire.Command.Parse(c.Encode(), Wire.CommandBytes) != null) == valid, "Command " + label); }
        catch (InvalidDataException) { Check(!valid,"Command " + label); }
    }

    private static void CheckFrame(Action<Wire.Frame> edit, bool valid, string label)
    {
        var f = Frame();
        edit(f);
        try { Check((Wire.Frame.Parse(f.Encode(), Wire.FrameBytes) != null) == valid, "Frame " + label); }
        catch (InvalidDataException) { Check(!valid,"Frame " + label); }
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
        Check(Wire.Channel == "NSP.Clock.3" && Wire.Leaving == 6 && Wire.Resume == 7,
              "Unexpected emergency protocol identifiers");
        foreach (int reason in new[] { Wire.Leaving, Wire.Resume })
        {
            var c = Command();
            c.Reason = reason;
            if (reason == Wire.Resume) c.Warning = 42;
            c.Rate = 1;
            c.Revision = 4294967305;
            c.Alarm = double.PositiveInfinity;
            Lengths<Wire.Command>(c.Encode(), 73, Wire.Command.Parse, x =>
                x.Reason == reason && x.Rate == 1 && x.Revision == c.Revision &&
                x.Session == c.Session && x.Seq == c.Seq && double.IsPositiveInfinity(x.Alarm));
            foreach (int rate in new[] { 0, 2, 100, 1000000 })
                CheckCommand(x => { x.Reason = reason; x.Rate = rate; }, false, "invalid emergency rate");
        }
        CheckCommand(x => { x.Reason = Wire.Resume; x.Rate = 1; x.Revision = 0; }, false, "missing incident");
        CheckCommand(x => { x.Reason = 8; x.Rate = 1; }, false, "unknown emergency command");
        var beat = Command();
        beat.Rate = 0; beat.Warning = 29; beat.ReadyTransfer = 9;
        Lengths<Wire.Command>(beat.Encode(), 73, Wire.Command.Parse, x =>
            x.ReadyTransfer == 9 && x.Warning == 29 && x.Vessel == beat.Vessel);
        var b = beat.Encode();
        b[56] = 2;
        Check(Wire.Command.Parse(b,b.Length) == null, "noncanonical atmosphere flag");
        b = beat.Encode(); b[65] = 14;
        Check(Wire.Command.Parse(b,b.Length) == null, "ready from a future transfer");
        b = beat.Encode(); b[57] = 0;
        Check(Wire.Command.Parse(b,b.Length) == null, "ready without warning");
        CheckCommand(c => { c.Rate=1; c.Reason=Wire.Resume; },false,"resume without warning");
        CheckCommand(c => { c.Warning=3; c.ReadyTransfer=1; },false,"ready while warping");
        CheckCommand(c => { c.Warning=3; c.ReadyTransfer=1; c.Rate=0; c.Vessel=Guid.Empty; },false,"no vessel");
        CheckCommand(c => { c.Warning=3; c.ReadyTransfer=1; c.Rate=1; c.Reason=Wire.Resume; },false,"ready on resume");
    }

    private static Wire.Frame Pause(int count=2)
    {
        var f = Frame();
        f.Incident = 4294967305;
        f.Revision = f.Incident + 2;
        f.Rate = 0; f.Warning = 29; f.Total = count;
        f.Losses = new Wire.Loss[Math.Min(count, Wire.MaxLosses)];
        for (int i=0; i<f.Losses.Length; ++i)
            f.Losses[i] = new Wire.Loss { Transfer=7+i, Vessel=Guid.NewGuid(), SourceSession=100+i,
                SourceSeq=50, Missing="Piloto 🚀", HasSample=true, HasLanding=i==1, Ready=i==1, Returned=i==0 };
        return f;
    }

    private static void Reject(Func<byte[]> encode, string label)
    {
        try { encode(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("encoded " + label);
    }

    private static void EmergencyFrames()
    {
        var f = Pause();
        Lengths<Wire.Frame>(f.Encode(), 303, Wire.Frame.Parse, x =>
            x.Incident == f.Incident && x.Revision == f.Revision && x.Warning == f.Warning &&
            x.Total == 2 && x.Losses.Length == 2 && x.Rate == 0 &&
            x.Losses[0].Returned && !x.Losses[0].Ready && x.Losses[0].Missing == "Piloto 🚀" &&
            !x.Losses[1].Returned && x.Losses[1].Ready && x.Losses[1].HasLanding &&
            x.Find(f.Losses[1].Vessel)?.SourceSeq == 50 && x.Losses[1].SourceSession == 101);
        var many = Pause(11);
        Lengths<Wire.Frame>(many.Encode(), 933, Wire.Frame.Parse, x =>
            x.Total == 11 && x.Losses.Length == 8 && x.Losses[7].Transfer == 14);
        many.Total = 7;
        Reject(many.Encode,"inconsistent count");
        f.Losses[0] = new Wire.Loss { Transfer=5, Missing=new string('Z',31)+"🚀" };
        var got = Wire.Frame.Parse(f.Encode(),303);
        Check(got != null && got.Find(Guid.Empty) == null && got.Losses[0].Missing == new string('Z',31),
            "unknown ship or split surrogate");
        f.Losses[0].Missing = "A\nB" + new string('C',40);
        Check(Wire.Frame.Parse(f.Encode(),303).Losses[0].Missing == "A B"+new string('C',29),"unsafe name");
        f.Losses[0].Ready = true;
        Reject(f.Encode,"unknown ship reported ready");
        f = Pause();
        f.Losses[0].Vessel=f.Losses[1].Vessel;
        Reject(f.Encode,"repeated ship");
        f = Pause(); f.Losses[0].Transfer=9;
        Reject(f.Encode,"reordered loss");
        f = Pause(); f.Warning=0;
        Reject(f.Encode,"no warning");
        f = Pause(); f.Incident=f.Revision+1;
        Reject(f.Encode,"future incident");
        f = Pause(); f.Rate=1;
        Reject(f.Encode,"active incident at 1x");
        CheckFrame(x=>x.Rate=0,false,"pause without an incident");
        CheckFrame(x=>x.Warning=1,false,"warning outside a pause");
        void Invalid(int offset,byte value,string label)
        {
            var b=Pause().Encode();
            b[offset]=value;
            Check(Wire.Frame.Parse(b,b.Length)==null,label);
        }
        Invalid(92,3,"incorrect count");
        Invalid(88,3,"truncated roster");
        Invalid(80,0,"missing warning");
        Invalid(93,8,"duplicate transfer");
        Invalid(93+24,101,"duplicate source");
        Invalid(93+40,16,"unknown flags");
        Invalid(93+40,4,"landing without sample");
        Invalid(93+41,0,"internal NUL");
        Invalid(93+42,0xd8,"invalid UTF-16");
        Invalid(93+41,9,"control character");
    }

    private static Wire.Recovery Delivery(Wire.Frame f)
    {
        var x=f.Losses[0];
        return new Wire.Recovery { Session=f.Session, State=new FuelState {
            Transfer=x.Transfer, Vessel=x.Vessel, Session=x.SourceSession, Seq=x.SourceSeq,
            Revision=5, Released=f.Ticks, Ut=f.Ut-1,
            Tanks=new[]{new FuelState.Tank { Part=4, Name="LiquidFuel", Capacity=80, Amount=19.25 }}
        }};
    }

    private static void Deliveries()
    {
        var frame=Pause();
        var d=Delivery(frame);
        var body=d.State.Encode();
        var bytes=d.Encode();
        Lengths<Wire.Recovery>(bytes,8+body.Length,Wire.Recovery.Parse,x=>
            x.Session==frame.Session && x.State.Total("LiquidFuel")==19.25 && x.Matches(frame));
        for(int i=0;i<body.Length;i++) Check(bytes[8+i]==body[i],"source bytes changed");
        bytes[8+40]=2;
        Check(Wire.Recovery.Parse(bytes,bytes.Length)==null,"noncanonical Final flag");
        bytes=d.Encode(); bytes[8+24]=0;
        Check(Wire.Recovery.Parse(bytes,bytes.Length)==null,"missing transfer");
        bytes=d.Encode(); Array.Clear(bytes,0,8);
        Check(Wire.Recovery.Parse(bytes,bytes.Length)==null,"missing recipient");
        frame.Session++;
        Check(!d.Matches(frame),"old recipient accepted");
        frame.Session--;
        var x=frame.Losses[0];
        x.SourceSession++; Check(!d.Matches(frame),"wrong source"); x.SourceSession--;
        x.SourceSeq++; Check(!d.Matches(frame),"wrong sequence"); x.SourceSeq--;
        x.Transfer--; Check(!d.Matches(frame),"wrong transfer"); x.Transfer++;
        x.HasLanding=true; Check(!d.Matches(frame),"missing landing");
        d.State.Landing=new LandingState { EnginePart=5, Ignited=true, Throttle=.5, Alt=567, Hagl=510,
            ComAlt=561, Velocity=new[]{0d,-100d,0d}, Angular=new double[3], Rotation=new[]{0d,0d,0d,1d} };
        bytes=d.Encode();
        Check(Wire.Recovery.Parse(bytes,bytes.Length).Matches(frame),"matching landing rejected");
        d.State.Ut=frame.Ut-6;
        Check(d.Matches(frame),"oldest valid landing");
        d.State.Ut-=.001;
        Check(!d.Matches(frame),"old landing");
        d.State.Ut=frame.Ut+.25;
        Check(d.Matches(frame),"newest valid landing");
        d.State.Ut+=.001;
        Check(!d.Matches(frame),"future landing");
        d.State.Ut=frame.Ut;
        Check(!d.Matches(Frame()),"retired delivery");
        var running=Frame(); running.Session=frame.Session;
        Check(!d.Matches(running),"accepted sample after resume");
        x.Vessel=Guid.NewGuid(); Check(!d.Matches(frame),"another vessel");
        d.State.Landing.Rotation=null;
        Reject(d.Encode,"missing orientation");
        d.State.Landing=null;
        var tank=d.State.Tanks[0]; d.State.Tanks[0]=null;
        Reject(d.Encode,"null tank");
        d.State.Tanks[0]=tank;
        d.State.Final=true; d.State.Transfer=-1;
        Reject(d.Encode,"voluntary transfer on recovery channel");
    }

    private static void PairNotices()
    {
        var p = Pause(1);
        var lost = p.Losses[0];
        lost.Transfer = p.Incident;
        lost.Ready = true;
        var r = Frame();
        r.Serial = p.Serial + 1; r.Revision = p.Revision + 1; r.Rate = 1;
        var notice = new Wire.PairNotice {
            Session = p.Session, SourceSession = lost.SourceSession, OtherSession = p.Session,
            Incident = p.Incident, Warning = p.Warning, Transfer = lost.Transfer, SourceSeq = lost.SourceSeq,
            Serial = r.Serial, Revision = r.Revision, Vessel = lost.Vessel, Other = Guid.NewGuid(), Ut = p.Ut
        };
        var raw = notice.Encode();
        Lengths<Wire.PairNotice>(raw,112,Wire.PairNotice.Parse,x => x.Permits(p,r) &&
            x.OtherSession == p.Session && x.Other == notice.Other);
        foreach (var i in new[]{0,8,16,24,32,40,48,56,64,72,80,96})
        {
            var bad = (byte[])raw.Clone();
            Array.Clear(bad,i,i>=80 ? 16 : 8);
            Check(Wire.PairNotice.Parse(bad,bad.Length)==null,"zero pair field "+i);
        }
        foreach (var n in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity,-1d})
        {
            var bad = (byte[])raw.Clone();
            BitConverter.GetBytes(n).CopyTo(bad,72);
            Check(Wire.PairNotice.Parse(bad,bad.Length)==null,"invalid pair UT");
        }
        var pausedBytes = p.Encode();
        Wire.Frame Copy(Wire.Frame x) { var bytes=x.Encode(); return Wire.Frame.Parse(bytes,bytes.Length); }
        foreach (var change in new Action<Wire.Frame>[] {
            x=>x.Session++, x=>x.Warning++, x=>x.Serial--, x=>x.Revision=r.Revision, x=>x.Ut+=.02,
            x=>x.Players++, x=>x.Total++, x=>x.Losses[0].Vessel=notice.Other,
            x=>x.Losses[0].HasLanding=true, x=>x.Losses[0].HasSample=false,
            x=>x.Losses[0].SourceSession++, x=>x.Losses[0].SourceSeq++, x=>x.Losses[0].Transfer--,
            x=>x.Losses[0].Ready=false, x=>x.Losses[0].Returned=false })
        {
            var x=Copy(p);change(x);
            Check(!notice.Permits(x,r),"stale paused pair");
        }
        foreach(var change in new Action<Wire.Frame>[] {
            x=>x.Session++,x=>x.Serial++,x=>x.Revision++,x=>x.Ut+=.02,x=>x.Rate=2,
            x=>x.Players=3,x=>x.Incident++,x=>x.Warning++,x=>x.Total++ })
        {
            var x=Copy(r);change(x);var held=Copy(p);
            held.OfferPair(notice);
            Check(held.TakePair(x)==null && held.TakePair(r)==null,"late or replayed resume pair");
        }
        // Last displayed pause, final frozen manifest, notice and the
        // immediate running frame. A receipt belongs to these objects only.
        void Batch(string mode, Action<Wire.Frame> edit, bool accepted=false)
        {
            var display=Copy(p); display.Serial--; display.Ticks--; display.Ack--;
            edit(display);
            var last=Copy(p);
            last.AfterReceive(display);
            Check(last.OfferPair(notice),"final receipt "+mode);
            if(mode=="duplicate") Check(!last.OfferPair(notice),"duplicate pair");
            var active=Copy(r);
            active.AfterReceive(last);
            if(mode=="later") { var next=Copy(active); next.Serial++; next.AfterReceive(active); active=next; }
            if(mode=="clone") display=Copy(display);
            if(mode=="hold") display=last;
            if(mode=="null") display=null;
            if(mode=="changed") last.Serial--;
            if(mode=="revision") active.Revision++;
            if(mode=="encoded") active=Copy(active);
            Check(active.ClaimPair(display)==(accepted ? notice : null),"batch "+mode);
            Check(active.ClaimPair(last)==null,"batch replay "+mode);
        }
        Batch("hold",x=>{},true);
        Batch("drained",x=>{},true);
        foreach (string mode in new[]{"later","clone","null","duplicate","changed","revision","encoded"})
            Batch(mode,x=>{});
        foreach (var change in new Action<Wire.Frame>[] {
            x=>x.Session++,x=>x.Serial--,x=>x.Serial++,x=>x.Incident++,x=>x.Revision--,
            x=>x.Warning++,x=>x.Rate=1,x=>x.Alarm++,x=>x.LastStop=double.NaN,x=>x.Ut+=.02,
            x=>x.Players++,x=>x.Total++,x=>x.Losses[0].Vessel=notice.Other,
            x=>x.Losses[0].HasSample=false,x=>x.Losses[0].Ready=false,x=>x.Losses[0].Returned=false,
            x=>x.Losses[0].SourceSession++,x=>x.Losses[0].Transfer++,x=>x.Losses[0].SourceSeq++,
            x=>x.Losses[0].HasLanding=true,x=>x.Losses[0].Missing+="!",
            x=>x.OfferPair(null) })
            Batch("changed prior manifest",change);
        var duplicate=Copy(p);
        duplicate.OfferPair(notice);duplicate.OfferPair(notice);
        Check(duplicate.TakePair(r)==null,"conflicting offers");
        p.OfferPair(notice);
        Check(Convert.ToBase64String(p.Encode())==Convert.ToBase64String(pausedBytes) &&
            Copy(p).TakePair(r)==null,"pair entered clock channel");
        Check(p.TakePair(r)==notice && p.TakePair(r)==null,"host pair once");
        p.OfferPair(notice);
        Check(p.TakePair(r)==null,"repeated offer");
        var guest=Copy(p);guest.Session=r.Session=notice.Session=notice.SourceSession;
        guest.OfferPair(notice);
        Check(guest.TakePair(r)==notice,"guest pair once");
        notice.Other=notice.Vessel;Reject(notice.Encode,"duplicate ships");
        notice.Other=Guid.NewGuid();notice.OtherSession=notice.SourceSession;
        Reject(notice.Encode,"duplicate sessions");
    }

    private static void MaximumDelivery()
    {
        var d=Delivery(Pause());
        var tanks=d.State.Tanks=new FuelState.Tank[512];
        // 69-byte header, 512 tanks of 117 bytes, plus 57*97+34 UTF-8 bytes.
        for(int i=0;i<tanks.Length;i++)
        {
            int accents=i<57?96:i==57?33:0;
            tanks[i]=new FuelState.Tank { Part=(uint)(i+1), Capacity=1,
                Name=new string('é',accents)+new string('x',96-accents) };
        }
        var b=d.Encode();
        Check(b.Length==65544 && Wire.Recovery.Parse(b,b.Length)?.State.Tanks.Length==512,
            "full server sample lost");
        Array.Resize(ref b,b.Length+1);
        Check(Wire.Recovery.Parse(b,b.Length)==null,"oversized payload");
        tanks[57].Name=new string('é',34)+new string('x',62);
        Reject(d.Encode,"65537-byte sample");
    }

    public static int Main()
    {
        RoundTrip(); IntegerLimits(); Times(); EmergencyCommands(); EmergencyFrames();
        Deliveries(); MaximumDelivery(); PairNotices();
        Console.WriteLine("PASS clock v3, loss roster, warnings, recovery binding and 65536-byte source");
        return 0;
    }
}
