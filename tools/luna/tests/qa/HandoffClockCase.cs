// Two PCs read Luna time from separate NTP queries. Released is stamped by the
// host and compared with the spectator's own clock. Real FuelTransfer, FuelTanks
// and FlightWire sources with FuelStubs. Link latency is 2 ms in every case.
// Model a host frame emitted 100 ms before release, received after 2 ms.
using System;
using System.Collections.Generic;
using LmpClient.Nsp;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Data;
using LmpCommon.Time;
using Nsp.Time;

public static class HandoffClockCase
{
    private const double Replica = 76.942299, Final = 76.542299;

    private static Vessel Ship(Guid id)
    {
        var v = new Vessel { id = id };
        var part = new Part { flightID = 7, vessel = v };
        var saved = new ProtoPart { flightID = 7 };
        part.Resources.Add(new PartResource { resourceName = "LiquidFuel", amount = Replica, maxAmount = 180 });
        saved.resources.Add(new ProtoPartResourceSnapshot { resourceName = "LiquidFuel", amount = Replica, maxAmount = 180 });
        v.parts.Add(part);
        v.protoVessel.protoPartSnapshots.Add(saved);
        return v;
    }

    public static string[] Run()
    {
        var open = new List<string>();
        var host = new DateTime(638123456789012345, DateTimeKind.Utc);
        foreach (int skew in new[] { -250, -50, -5, 0, 5, 50, 250 }) // spectator minus host, ms
        {
            FuelTransfer.Reset();
            FlightGlobals.Vessels.Clear();
            FlightGlobals.ready = true;
            ClockClient.Current = new Wire.Frame { Session = 20, Revision = 7, Rate = 1, Ticks = host.AddMilliseconds(-100).Ticks };
            ClockClient.SecondsSinceFrame = .1;
            VesselCommon.IsSpectating = true;
            var id = Guid.NewGuid();
            var v = FlightGlobals.ActiveVessel = FlightGlobals.Vessels[id] = Ship(id);
            var bytes = new FuelState { Session = 10, Seq = 3, Vessel = id, Ut = 133.9, Revision = 5,
                Final = true, Transfer = -1, Released = host.Ticks,
                Tanks = new[] { new FuelState.Tank { Part = 7, Name = "LiquidFuel", Amount = Final, Capacity = 180 } } }.Encode();
            LunaNetworkTime.UtcNow = host.AddMilliseconds(2 + skew);
            FuelTransfer.Receive(new ModMsgData { ModName = FuelState.Channel, Data = bytes, NumBytes = bytes.Length, Reliable = true });
            LunaNetworkTime.UtcNow = LunaNetworkTime.UtcNow.AddMilliseconds(300);
            ClockClient.SecondsSinceFrame += .3;
            FuelTransfer.Control(id, true);
            double now = v.parts[0].Resources[0].amount;
            if (now != Final) open.Add(FormattableString.Invariant(
                $"spectator {skew} ms from host: delivery dropped, new pilot has LF={now:R}, last pilot left LF={Final:R}"));
        }
        FuelTransfer.Reset();
        return open.ToArray();
    }
}
