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
        return new ModMsgData { Data = bytes, NumBytes = bytes.Length, Reliable = true };
    }

    private static void Emergency(bool packed)
    {
        Reset();
        Guid id = Guid.NewGuid();
        var frame = new Wire.Frame { Session = 20, Revision = 7, Incident = 7, Vessel = id, Rate = 1 };
        FlightGlobals.ActiveVessel = Ship(id, Saved);
        var bytes = FuelTransfer.Sample(10, 5, false);
        var delivery = FuelState.Parse(bytes, bytes.Length, false);
        Check(delivery.Tanks.Length == 4 && delivery.Total("ElectricCharge") == Probe + Saved,
            "capture both batteries and propellants, exclude air");
        delivery.Transfer = 7;
        delivery.Released = LunaNetworkTime.UtcNow.Ticks;
        var msg = Packet(delivery);

        Reset();
        FuelTransfer.Receive(msg); // Auth can deliver before the first clock frame.
        var v = FlightGlobals.Vessels[id] = Ship(id, Replica);
        FlightGlobals.ActiveVessel = packed ? v : Ship(Guid.NewGuid(), 970);
        FlightGlobals.ready = !packed;
        v.packed = packed;
        var ec = v.parts[1].Resources[1];
        var proto = v.protoVessel.protoPartSnapshots[1].resources[1];
        ClockClient.Current = frame;
        frame.Vessel = Guid.NewGuid();
        FuelTransfer.Tick(frame);
        Check(ec.amount == Replica, "wrong incident vessel");

        frame.Vessel = id;
        proto.maxAmount = 995;
        v.parts[0].Resources[0].amount = 0;
        FuelTransfer.Tick(frame);
        Check(ec.amount == Replica && v.parts[0].Resources[0].amount == 0, "partial write");
        proto.maxAmount = 1000;
        FuelTransfer.Tick(frame);
        Check(ec.amount == Saved && ec.amount == proto.amount, "apply exact battery amount");
        Check(v.parts[0].Resources[0].amount == 1, "restore missing fuel");
        if (!packed) Check(FlightGlobals.ActiveVessel.parts[1].Resources[1].amount == 970, "wrong stage");
        ec.amount = 900;
        FuelTransfer.Receive(msg);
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
        ClockClient.Current = new Wire.Frame { Session = 20, Revision = 7, Rate = 1 };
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
        FlightGlobals.ActiveVessel = v;
        FuelTransfer.Receive(msg);
        FuelTransfer.Control(id, true);
        Check(battery.amount == 910 && v.protoVessel.protoPartSnapshots[1].resources[1].amount == 910,
            $"duplicate restored battery after focus change={switchFocus}, first owner={acquire}: {battery.amount}");

        LunaNetworkTime.UtcNow = LunaNetworkTime.UtcNow.AddMilliseconds(100);
        FuelTransfer.Receive(Departure(id, 11));
        FuelTransfer.Control(id, true);
        Check(battery.amount == 945, "legitimate new delivery blocked");
    }

    private static void DelayedCheckpoint()
    {
        Reset();
        var id = Guid.NewGuid();
        var other = Guid.NewGuid();
        ModMsgData Frozen(long transfer, long session, Guid vessel) => Packet(new FuelState {
            Session = session, Seq = 3, Vessel = vessel, Ut = 133.969794, Revision = transfer - 1,
            Transfer = transfer, Released = LunaNetworkTime.UtcNow.Ticks,
            Tanks = FuelTanks.Capture(Ship(vessel, 945)),
            Landing = new LandingState {
                Body = 1, EnginePart = 2, Ignited = true, Throttle = .58,
                Alt = 578, Hagl = 513, ComAlt = 572, Rotation = new[] { 0d, 0d, 0d, 1d },
                Velocity = new[] { 0d, -129d, 0d }, Angular = new double[3]
            }
        });
        var current = Frozen(9, 30, id);
        var delayed = Frozen(7, 10, other);
        FuelTransfer.Receive(current);
        FuelTransfer.Receive(delayed);
        var saved = FuelTransfer.Checkpoint(id, 9);
        Check(saved != null && saved.Session == 30, "old incident replaced checkpoint before handshake");
        var frame = ClockClient.Current = new Wire.Frame {
            Session = 40, Revision = 8, Incident = 0, Vessel = Guid.Empty, Rate = 1
        };
        var v = FlightGlobals.ActiveVessel = FlightGlobals.Vessels[id] = Ship(id, 910);
        VesselCommon.IsSpectating = true;
        FuelTransfer.Receive(Departure(id, 12));
        Check(FuelTransfer.Checkpoint(id, 9) == saved, "late exit before pause frame displaced checkpoint");
        VesselCommon.IsSpectating = false;
        frame.Revision = 12; frame.Incident = 9; frame.Vessel = id; frame.Rate = 0;
        FuelTransfer.Receive(Frozen(9, 20, other));
        FuelTransfer.Receive(delayed);
        FuelTransfer.Tick(frame);
        Check(FuelTransfer.Checkpoint(id, 9) == saved && v.parts[1].Resources[1].amount == 945,
            "wrong vehicle or delayed receipt displaced recovery");
        FuelTransfer.Receive(Frozen(9, 11, id));
        Check(FuelTransfer.Checkpoint(id, 9) == saved, "duplicate replay replaced checkpoint");
        // An upcoming new incident can arrive before its new clock frame.
        FuelTransfer.Receive(Frozen(13, 41, other));
        FuelTransfer.Receive(current);
        frame.Incident = frame.Revision = 13;
        frame.Vessel = other;
        FuelTransfer.Tick(frame);
        Check(FuelTransfer.Checkpoint(other, 13) != null && FuelTransfer.Checkpoint(id, 9) == null,
            "next incident lost or attributed to previous vessel");
        frame.Incident = 0; frame.Revision = 14; frame.Vessel = Guid.Empty; frame.Rate = 1;
        VesselCommon.IsSpectating = true;
        FuelTransfer.Tick(frame);
        FuelTransfer.Receive(current);
        Check(FuelTransfer.Checkpoint(id, 9) == null, "retired incident resurrected after resume");
        Console.WriteLine("PASS ordered checkpoints, old sessions, duplicates and delayed delivery");
    }

    private static void IndependentVessels()
    {
        Reset();
        ClockClient.Current = new Wire.Frame { Session = 20, Revision = 7, Rate = 1 };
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

    public static int Main()
    {
        try
        {
            Emergency(false);
            Emergency(true);
            Voluntary(false, true);
            Voluntary(true, true);
            Voluntary(true, false);
            IndependentVessels();
            DelayedCheckpoint();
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
