using System;
using LmpClient.Nsp;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Data;
using LmpCommon.Time;
using Nsp.Time;

public static class FuelTests
{
    private const double Probe = 14.975655125001728;
    private const double Saved = 998.3770083333907;
    private const double Replica = 998.3606583333907;

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void Reset()
    {
        FuelTransfer.Reset();
        FlightGlobals.ActiveVessel = null;
        FlightGlobals.Vessels.Clear();
        FlightGlobals.ready = true;
        ClockClient.Current = null;
        ClockClient.SecondsSinceFrame = 0;
        VesselCommon.IsSpectating = false;
        LunaNetworkTime.UtcNow = new DateTime(638123456789012345, DateTimeKind.Utc);
    }

    private static Vessel Ship(Guid id, double battery)
    {
        var v = new Vessel { id = id };
        for (uint n = 1; n <= 2; n++)
        {
            var part = new Part { flightID = n, vessel = v };
            var saved = new ProtoPart { flightID = n };
            void Resource(string name, double amount, double capacity)
            {
                part.Resources.Add(new PartResource {
                    resourceName = name, amount = amount, maxAmount = capacity
                });
                saved.resources.Add(new ProtoPartResourceSnapshot {
                    resourceName = name, amount = amount, maxAmount = capacity
                });
            }
            Resource("LiquidFuel", 1, 360);
            Resource("ElectricCharge", n == 1 ? Probe : battery, n == 1 ? 15 : 1000);
            Resource("IntakeAir", 1, 1);
            v.parts.Add(part);
            v.protoVessel.protoPartSnapshots.Add(saved);
        }
        return v;
    }

    private static ModMsgData Packet(FuelState delivery)
    {
        var bytes = delivery.Encode();
        return new ModMsgData { ModName = FuelState.Channel, Data = bytes, NumBytes = bytes.Length, Reliable = true };
    }

    private static ModMsgData Recovery(FuelState state, long destination = 40)
    {
        var bytes = new Wire.Recovery { Session = destination, State = state }.Encode();
        return new ModMsgData { ModName = Wire.Recovery.Channel, Data = bytes, NumBytes = bytes.Length, Reliable = true };
    }

    private static FuelState Frozen(long transfer, long session, Guid vessel, double battery = 945) =>
        new FuelState {
            Session = session, Seq = 3, Vessel = vessel, Ut = Planetarium.GetUniversalTime(), Revision = transfer - 1,
            Transfer = transfer, Released = LunaNetworkTime.UtcNow.Ticks,
            Tanks = FuelTanks.Capture(Ship(vessel, battery)),
            Landing = new LandingState {
                Body = 1, EnginePart = 2, Ignited = true, Throttle = .58,
                Alt = 578, Hagl = 513, ComAlt = 572, Rotation = new[] { 0d, 0d, 0d, 1d },
                Velocity = new[] { 0d, -129d, 0d }, Angular = new double[3]
            }
        };

    private static Wire.Frame Pause(long incident, params FuelState[] samples)
    {
        var losses = Array.ConvertAll(samples, f => new Wire.Loss {
            Transfer = f.Transfer, Vessel = f.Vessel, SourceSeq = f.Seq, SourceSession = f.Session,
            HasSample = true, HasLanding = f.Landing != null
        });
        var bytes = new Wire.Frame {
            Session = 40, Serial = incident, Revision = incident + 1, Players = 3,
            Ticks = LunaNetworkTime.UtcNow.Ticks, Ut = Planetarium.GetUniversalTime(),
            Incident = incident, Warning = incident + 20, Total = losses.Length, Losses = losses
        }.Encode();
        return Wire.Frame.Parse(bytes, bytes.Length);
    }

    private static void Emergency(bool packed)
    {
        Reset();
        Guid id = Guid.NewGuid();
        FlightGlobals.ActiveVessel = Ship(id, Saved);
        var bytes = FuelTransfer.Sample(10, 5, false);
        var delivery = FuelState.Parse(bytes, bytes.Length, false);
        Check(delivery.Tanks.Length == 4 && delivery.Total("ElectricCharge") == Probe + Saved,
            "capture both batteries and propellants, exclude air");
        delivery.Transfer = 7;
        delivery.Released = LunaNetworkTime.UtcNow.Ticks;
        var msg = Recovery(delivery);

        Reset();
        var v = FlightGlobals.Vessels[id] = Ship(id, Replica);
        FlightGlobals.ActiveVessel = packed ? v : Ship(Guid.NewGuid(), 970);
        FlightGlobals.ready = !packed;
        v.packed = packed;
        var ec = v.parts[1].Resources[1];
        var proto = v.protoVessel.protoPartSnapshots[1].resources[1];
        var frame = Pause(7,delivery);
        frame.Losses[0].Vessel = Guid.NewGuid();
        ClockClient.Current = frame;
        FuelTransfer.ReceiveRecovery(msg);
        FuelTransfer.Tick(frame);
        Check(ec.amount == Replica, "wrong incident vessel");

        frame = ClockClient.Current = Pause(8,delivery);
        FuelTransfer.ReceiveRecovery(msg);
        proto.maxAmount = 995;
        v.parts[0].Resources[0].amount = 0;
        FuelTransfer.Tick(frame);
        Check(ec.amount == Replica && v.parts[0].Resources[0].amount == 0, "partial write");
        proto.maxAmount = 1000;
        FuelTransfer.Tick(frame);
        Check(ec.amount == Saved && ec.amount == proto.amount, "apply exact battery amount");
        Check(v.parts[0].Resources[0].amount == 1, "restore missing fuel");
        Check(FuelTransfer.Checkpoint(id,7) == null, "tank-only freeze became a landing");
        if (!packed) Check(FlightGlobals.ActiveVessel.parts[1].Resources[1].amount == 970, "wrong stage");
        ec.amount = 900;
        FuelTransfer.ReceiveRecovery(msg);
        FuelTransfer.Tick(frame);
        Check(ec.amount == 900, "duplicate frozen sample");
    }

    private static ModMsgData Departure(Guid id, long session)
    {
        return Packet(new FuelState {
            Session = session, Seq = 3, Vessel = id, Ut = 133.969794, Revision = 5,
            Final = true, Transfer = -1, Released = LunaNetworkTime.UtcNow.AddMilliseconds(-10).Ticks,
            Tanks = FuelTanks.Capture(Ship(id, 945))
        });
    }

    private static void Voluntary(bool switchFocus, bool acquire)
    {
        Reset();
        ClockClient.Current = new Wire.Frame { Session = 20, Revision = 7, Rate = 1, Ticks = LunaNetworkTime.UtcNow.Ticks };
        VesselCommon.IsSpectating = true;
        var id = Guid.NewGuid();
        var v = FlightGlobals.Vessels[id] = Ship(id, 970);
        var other = Ship(Guid.NewGuid(), 960);
        FlightGlobals.ActiveVessel = v;
        var battery = v.parts[1].Resources[1];
        var msg = Departure(id, 10); // Sender and recipient have different sessions.
        FuelTransfer.Receive(msg);
        FuelTransfer.Receive(msg);
        Check(battery.amount == 970, "voluntary sample applied before acquisition");

        if (switchFocus) FlightGlobals.ActiveVessel = other;
        FuelTransfer.Control(id, acquire);
        Check(battery.amount == (acquire ? 945 : 970), "first owner decision");

        // The new pilot spent 35 EC. Re-focus the original vessel as spectator
        // before the 2 s expiry and replay the same hand-off on a new lock.
        battery.amount = 910;
        v.protoVessel.protoPartSnapshots[1].resources[1].amount = 910;
        LunaNetworkTime.UtcNow = LunaNetworkTime.UtcNow.AddMilliseconds(100);
        ClockClient.SecondsSinceFrame += .1;
        FlightGlobals.ActiveVessel = v;
        FuelTransfer.Receive(msg);
        FuelTransfer.Control(id, true);
        Check(battery.amount == 910 && v.protoVessel.protoPartSnapshots[1].resources[1].amount == 910,
            $"duplicate restored battery after focus change={switchFocus}, first owner={acquire}: {battery.amount}");

        LunaNetworkTime.UtcNow = LunaNetworkTime.UtcNow.AddMilliseconds(100);
        ClockClient.SecondsSinceFrame += .1;
        FuelTransfer.Receive(Departure(id, 11));
        FuelTransfer.Control(id, true);
        Check(battery.amount == 945, "legitimate new delivery blocked");
    }

    private static void DelayedCheckpoint()
    {
        Reset();
        var id = Guid.NewGuid();
        var other = Guid.NewGuid();
        var v = FlightGlobals.ActiveVessel = FlightGlobals.Vessels[id] = Ship(id, 910);
        var battery = v.parts[1].Resources[1];
        var current = Frozen(9,30,id);
        var delayed = Frozen(7,10,other);
        var msg = Recovery(current);
        FuelTransfer.ReceiveRecovery(msg);
        FuelTransfer.ReceiveRecovery(Recovery(delayed));
        Check(FuelTransfer.Checkpoint(id,9) == null && battery.amount == 910, "unbound delivery before first frame");

        // A running frame and a delayed voluntary handoff may arrive in the gap.
        VesselCommon.IsSpectating = true;
        ClockClient.Current = new Wire.Frame { Session = 40, Revision = 8, Rate = 1 };
        FuelTransfer.Receive(Departure(id,12));
        FuelTransfer.Tick(ClockClient.Current);
        Check(FuelTransfer.Checkpoint(id,9) == null && battery.amount == 910, "exposed before pause list");
        VesselCommon.IsSpectating = false;
        var frame = ClockClient.Current = Pause(9,current);
        FuelTransfer.ReceiveRecovery(Recovery(Frozen(9,20,other)));
        FuelTransfer.ReceiveRecovery(Recovery(delayed));
        FuelTransfer.Tick(frame);
        Check(LunaLog.Last.EndsWith(" applied=True",StringComparison.Ordinal),"first tank assignment not recorded");
        FuelTransfer.Control(id,true);
        Check(LunaLog.Last.Contains("acquired=True") && LunaLog.Last.EndsWith(" applied=False",StringComparison.Ordinal),
            "control confirmation rewrote resources");
        var saved = FuelTransfer.Checkpoint(id,9);
        Check(saved != null && saved.Session == 30 && battery.amount == 945,
            "pre-list checkpoint displaced by wrong ship, late exit or old incident");
        FuelTransfer.ReceiveRecovery(Recovery(Frozen(9,11,id,811)));
        FuelTransfer.Tick(frame);
        Check(FuelTransfer.Checkpoint(id,9) == saved && battery.amount == 945, "wrong source replaced checkpoint");

        var next = Frozen(13,41,other);
        FuelTransfer.ReceiveRecovery(Recovery(next));
        FuelTransfer.ReceiveRecovery(msg);
        Check(FuelTransfer.Checkpoint(other,13) == null && FuelTransfer.Checkpoint(id,9) == saved,
            "future delivery displaced the current list");
        frame = ClockClient.Current = Pause(13,next);
        FuelTransfer.Tick(frame);
        Check(FuelTransfer.Checkpoint(other,13) != null && FuelTransfer.Checkpoint(id,9) == null,
            "next incident lost or attributed to previous vessel");
        frame = ClockClient.Current = new Wire.Frame { Session = 40, Revision = 15, Rate = 1 };
        VesselCommon.IsSpectating = true;
        FuelTransfer.Tick(frame);
        FuelTransfer.ReceiveRecovery(msg);
        FuelTransfer.ReceiveRecovery(Recovery(next));
        FuelTransfer.Tick(frame);
        Check(FuelTransfer.Checkpoint(id,9) == null && FuelTransfer.Checkpoint(other,13) == null,
            "retired incident resurrected after resume");
        Console.WriteLine("PASS ordered checkpoints, delayed delivery and resume");
    }

    private static void MultipleLosses()
    {
        Reset();
        var u = Guid.NewGuid();
        var v = Guid.NewGuid();
        var a = FlightGlobals.Vessels[u] = Ship(u,900);
        var b = FlightGlobals.Vessels[v] = Ship(v,901);
        var stay = FlightGlobals.ActiveVessel = Ship(Guid.NewGuid(),970);
        var ecA = a.parts[1].Resources[1];
        var ecB = b.parts[1].Resources[1];
        var first = Frozen(7,10,u,940);
        var second = Frozen(9,20,v,950); // Same source sequence, different issuer.
        var frame = ClockClient.Current = Pause(7,first);
        FuelTransfer.ReceiveRecovery(Recovery(first));
        FuelTransfer.Tick(frame);
        var saved = FuelTransfer.Checkpoint(u,7);
        Check(saved != null && ecA.amount == 940 && ecB.amount == 901, "wrong first inventory");

        FuelTransfer.ReceiveRecovery(Recovery(second));
        FuelTransfer.Tick(frame);
        Check(FuelTransfer.Checkpoint(v,9) == null && ecB.amount == 901, "early second delivery applied");
        ecA.amount = 930;
        frame = ClockClient.Current = Pause(9,first,second);
        FuelTransfer.Tick(frame);
        var savedB = FuelTransfer.Checkpoint(v,9);
        Check(savedB != null && FuelTransfer.Checkpoint(u,7) == saved && ecA.amount == 930 &&
            ecB.amount == 950 && b.protoVessel.protoPartSnapshots[1].resources[1].amount == 950,
            "adding a vessel discarded or reapplied its peer");
        Check(FuelTransfer.Checkpoint(u,9) == null && FuelTransfer.Checkpoint(v,7) == null,
            "transfer not bound to vessel");

        // Changing the warning after a new takeover preserves both source transfers.
        frame = ClockClient.Current = Pause(12,first,second);
        ecB.amount = 925;
        FuelTransfer.ReceiveRecovery(Recovery(second));
        FuelTransfer.ReceiveRecovery(Recovery(first));
        FuelTransfer.Tick(frame);
        Check(ecA.amount == 930 && ecB.amount == 925 && stay.parts[1].Resources[1].amount == 970 &&
            FuelTransfer.Checkpoint(u,7) == saved && FuelTransfer.Checkpoint(v,9) == savedB,
            "replay or warning change reapplied frozen resources");

        // The other client can receive the complete pair before its first list.
        Reset();
        FlightGlobals.ActiveVessel = Ship(Guid.NewGuid(),971);
        a = FlightGlobals.Vessels[u] = Ship(u,900);
        b = FlightGlobals.Vessels[v] = Ship(v,901);
        FuelTransfer.ReceiveRecovery(Recovery(second));
        FuelTransfer.ReceiveRecovery(Recovery(first));
        Check(FuelTransfer.Checkpoint(u,7) == null && FuelTransfer.Checkpoint(v,9) == null &&
            a.parts[1].Resources[1].amount == 900 && b.parts[1].Resources[1].amount == 901,
            "early pair exposed before session");
        frame = ClockClient.Current = Pause(12,first,second);
        FuelTransfer.Tick(frame);
        Check(a.parts[1].Resources[1].amount == 940 && b.parts[1].Resources[1].amount == 950 &&
            FuelTransfer.Checkpoint(u,7)?.Session == 10 && FuelTransfer.Checkpoint(v,9)?.Session == 20,
            "inverted pair not recovered independently");
        Console.WriteLine("PASS independent vessels, equal sequence, inverted order and repeated warning");
    }

    private static void WrongSession()
    {
        Reset();
        var id = Guid.NewGuid();
        var v = FlightGlobals.ActiveVessel = FlightGlobals.Vessels[id] = Ship(id,910);
        var f = Frozen(7,10,id);
        var ec = v.parts[1].Resources[1];
        FuelTransfer.ReceiveRecovery(Recovery(f,39));
        var frame = ClockClient.Current = Pause(7,f);
        FuelTransfer.Tick(frame);
        Check(ec.amount == 910 && FuelTransfer.Checkpoint(id,7) == null, "wrong early recipient");

        FuelTransfer.ReceiveRecovery(Recovery(f,41));
        FuelTransfer.Receive(Packet(f)); // Raw positive Transfer on the voluntary channel.
        var relay = Recovery(f); relay.Relay = true;
        var unreliable = Recovery(f); unreliable.Reliable = false;
        FuelTransfer.ReceiveRecovery(relay);
        FuelTransfer.ReceiveRecovery(unreliable);
        var old = Frozen(7,10,id); old.Seq--;
        FuelTransfer.ReceiveRecovery(Recovery(old));
        FuelTransfer.Tick(frame);
        Check(ec.amount == 910 && FuelTransfer.Checkpoint(id,7) == null, "unauthorized delivery accepted");
        FuelTransfer.ReceiveRecovery(Recovery(f));
        FuelTransfer.Tick(frame);
        Check(ec.amount == 945 && FuelTransfer.Checkpoint(id,7)?.Seq == 3, "valid delivery blocked");

        Reset();
        var replacement = FlightGlobals.ActiveVessel = FlightGlobals.Vessels[id] = Ship(id,990);
        frame.Session = 41;
        ClockClient.Current = frame;
        FuelTransfer.ReceiveRecovery(Recovery(f,40));
        FuelTransfer.Tick(frame);
        Check(replacement.parts[1].Resources[1].amount == 990 && FuelTransfer.Checkpoint(id,7) == null,
            "previous recipient leaked through reconnect");
        FuelTransfer.ReceiveRecovery(Recovery(f,41));
        FuelTransfer.Tick(frame);
        Check(replacement.parts[1].Resources[1].amount == 945, "reissued transfer not accepted after reset");
        Console.WriteLine("PASS recovery audience, channel, reliability and reconnect");
    }

    private static void IndependentReconciliation()
    {
        Reset();
        var u = Guid.NewGuid();
        var v = Guid.NewGuid();
        var first = Frozen(7,11,u,940);
        var second = Frozen(9,12,v,950);
        var frame = ClockClient.Current = Pause(10,first,second);
        var a = FlightGlobals.Vessels[u] = Ship(u,900);
        var b = FlightGlobals.Vessels[v] = Ship(v,901);
        FlightGlobals.ActiveVessel = a;
        var ec = a.parts[1].Resources[1];
        var proto = a.protoVessel.protoPartSnapshots[1].resources[1];
        proto.maxAmount = 999;
        Check(FuelTransfer.Frozen(u) && !FuelTransfer.Reconciled(a,7), "pending delivery marked ready");
        FuelTransfer.ReceiveRecovery(Recovery(first));
        FuelTransfer.ReceiveRecovery(Recovery(second));
        FuelTransfer.Tick(frame);
        Check(ec.amount == 900 && !FuelTransfer.Reconciled(a,7) &&
            FuelTransfer.Reconciled(b,9) && !FuelTransfer.Reconciled(b,7),
            "invalid layout affected another ship");
        proto.maxAmount = 1000;
        FuelTransfer.Control(u,true);
        Check(FuelTransfer.Reconciled(a,7) && ec.amount == 940 && proto.amount == 940,"lock reconciliation");
        ec.amount = 934;
        FuelTransfer.Control(u,true);
        FuelTransfer.Tick(frame);
        Check(!FuelTransfer.Reconciled(a,7) && ec.amount == 934, "repeated lock concealed drift");
        var replacement = FlightGlobals.ActiveVessel = FlightGlobals.Vessels[u] = Ship(u,800);
        FuelTransfer.Tick(frame);
        Check(FuelTransfer.Reconciled(replacement,7) && !FuelTransfer.Reconciled(a,7) &&
            FuelTransfer.Reconciled(b,9), "reloaded vessel or stale instance");
        Console.WriteLine("PASS per-vessel reconciliation, duplicate lock and replacement");
    }

    private static void ResumeWindow()
    {
        Reset();
        var id = Guid.NewGuid();
        var v = FlightGlobals.ActiveVessel = FlightGlobals.Vessels[id] = Ship(id,910);
        var sample = Frozen(7,10,id);
        var msg = Recovery(sample);
        var paused = ClockClient.Current = Pause(10,sample);
        FuelTransfer.ReceiveRecovery(msg);
        FuelTransfer.Tick(paused);
        var checkpoint = FuelTransfer.Checkpoint(id,7);
        Check(checkpoint != null && FuelTransfer.Reconciled(v,7), "missing paused checkpoint");
        VesselCommon.IsSpectating = true;
        var running = ClockClient.Current = new Wire.Frame { Session=40, Revision=12, Rate=1 };
        FuelTransfer.ReceiveRecovery(msg);
        Check(FuelTransfer.Checkpoint(id,7) == null && !FuelTransfer.Frozen(id) &&
            !FuelTransfer.Reconciled(v,7) && FuelTransfer.Checkpoint(id,7,Pause(10,sample)) == null &&
            FuelTransfer.Checkpoint(id,7,paused) == checkpoint, "release did not isolate its final paused frame");
        running.Session++;
        Check(FuelTransfer.Checkpoint(id,7,paused) == null, "release crossed sessions");
        running.Session--;
        FuelTransfer.Tick(running);
        Check(FuelTransfer.Checkpoint(id,7,paused) == null, "release window leaked");
        v.parts[1].Resources[1].amount = 930;
        FuelTransfer.ReceiveRecovery(msg);
        FuelTransfer.Receive(Departure(id,22));
        FuelTransfer.Control(id,true);
        Check(v.parts[1].Resources[1].amount == 930, "old voluntary or frozen sample applied after resume");
        var later = Frozen(14,11,id,920);
        ClockClient.Current = Pause(14,later);
        FuelTransfer.Tick(ClockClient.Current);
        Check(FuelTransfer.Checkpoint(id,7) == null && FuelTransfer.Checkpoint(id,14) == null,
            "old sample inherited by next pause");
        FuelTransfer.ReceiveRecovery(Recovery(later));
        FuelTransfer.Tick(ClockClient.Current);
        Check(v.parts[1].Resources[1].amount == 920 && FuelTransfer.Reconciled(v,14),
            "fresh sample blocked by earlier pause");
        Console.WriteLine("PASS release window, retirement and later pause");
    }

    private static void PromotionAndLimit()
    {
        Reset();
        var id = Guid.NewGuid();
        var v = FlightGlobals.ActiveVessel = FlightGlobals.Vessels[id] = Ship(id,910);
        var first = Frozen(7,10,id,940);
        var waiting = ClockClient.Current = Pause(7,first);
        waiting.Losses[0] = new Wire.Loss { Transfer = 7, Vessel = id };
        FuelTransfer.ReceiveRecovery(Recovery(first));
        FuelTransfer.Tick(waiting);
        Check(!FuelTransfer.Frozen(id) && FuelTransfer.Checkpoint(id,7)==null &&
            v.parts[1].Resources[1].amount==910,"unauthorized reserve applied");
        var promoted = ClockClient.Current = Pause(9,first);
        FuelTransfer.Tick(promoted);
        Check(FuelTransfer.Reconciled(v,7), "newly authorized reserve not promoted");
        var roster = new FuelState[Wire.MaxLosses];
        roster[0] = first;
        for (int i=1; i<=3*Wire.MaxLosses; ++i)
        {
            var ship = Guid.NewGuid();
            var state = Frozen(10+i,100+i,ship);
            FuelTransfer.ReceiveRecovery(Recovery(state));
            int index = i - 2*Wire.MaxLosses;
            if (index > 0 && index < roster.Length) roster[index] = state;
        }
        Check(FuelTransfer.Reconciled(v,7) && FuelTransfer.Checkpoint(roster[1].Vessel,roster[1].Transfer)==null,
            "future queue displaced active state or exposed unlisted delivery");
        var full = ClockClient.Current = Pause(50,roster);
        FuelTransfer.Tick(full);
        foreach(var f in roster)
            Check(FuelTransfer.Checkpoint(f.Vessel,f.Transfer)?.Session == f.Session,
                "missing authorized transfer in full roster");
        Console.WriteLine("PASS later promotion, bounded early queue and eight active transfers");
    }

    private static void IndependentVessels()
    {
        Reset();
        ClockClient.Current = new Wire.Frame { Session = 20, Revision = 7, Rate = 1, Ticks = LunaNetworkTime.UtcNow.Ticks };
        VesselCommon.IsSpectating = true;
        var v = Ship(Guid.NewGuid(), 970);
        FlightGlobals.Vessels[v.id] = v;
        var msg = Departure(v.id, 10);
        FlightGlobals.ActiveVessel = Ship(Guid.NewGuid(), 960);
        FuelTransfer.Control(FlightGlobals.ActiveVessel.id, false);
        FlightGlobals.ActiveVessel = v;
        FuelTransfer.Receive(msg);
        FuelTransfer.Control(v.id, true);
        Check(v.parts[1].Resources[1].amount == 945, "other vessel blocked valid hand-off");
    }

    private static void SkewedHandoff(int aheadMs, bool accepted, bool acquire)
    {
        Reset();
        ClockClient.Current = new Wire.Frame { Session = 20, Revision = 7, Rate = 1, Ticks = LunaNetworkTime.UtcNow.Ticks };
        VesselCommon.IsSpectating = true;
        var id = Guid.NewGuid();
        var v = FlightGlobals.ActiveVessel = FlightGlobals.Vessels[id] = Ship(id, 970);
        var live = v.parts[1].Resources[1];
        var saved = v.protoVessel.protoPartSnapshots[1].resources[1];
        var msg = Departure(id, 10); // stamped ten milliseconds before the fixture clock
        // Test the host time boundaries independently of the spectator wall clock.
        ClockClient.Current.Ticks = LunaNetworkTime.UtcNow.AddMilliseconds(-10 - aheadMs).Ticks;
        FuelTransfer.Receive(msg);
        Check(live.amount == 970, "a spectator wrote tank contents");
        FuelTransfer.Control(id, acquire);
        Check(live.amount == (accepted && acquire ? 945 : 970), $"handoff at {aheadMs} ms");

        // The same packet must not restore EC even before the receiver clock
        // reaches its release stamp, across an intervening lock for another pilot.
        live.amount = saved.amount = 910;
        FuelTransfer.Control(id, false);
        FuelTransfer.Receive(msg);
        FuelTransfer.Control(id, true);
        Check(live.amount == 910 && saved.amount == 910, $"handoff replay at {aheadMs} ms");
    }

    public static int Main()
    {
        try
        {
            Emergency(false);
            Emergency(true);
            Voluntary(false, true);
            Voluntary(true, true);
            Voluntary(true, false);
            SkewedHandoff(5, true, true);
            SkewedHandoff(5, true, false);
            SkewedHandoff(10, true, true);
            SkewedHandoff(11, false, true);
            SkewedHandoff(-1999, true, true);
            SkewedHandoff(-2000, false, true);
            Console.WriteLine("PASS observer skew +5/+10 ms, +11 ms refused, expiry and lock replay");
            IndependentVessels();
            DelayedCheckpoint();
            MultipleLosses();
            WrongSession();
            IndependentReconciliation();
            ResumeWindow();
            PromotionAndLimit();
            Console.WriteLine("PASS frozen batteries, atomicity, voluntary replay, focus changes and independent vessels");
            return 0;
        }
        catch (InvalidOperationException e)
        {
            Console.Error.WriteLine("FAIL " + e.Message);
            return 1;
        }
        finally { Reset(); }
    }
}
