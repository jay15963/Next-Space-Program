// Item 1 list against the real SurfaceReplica policy, with the clock readings
// recorded in flight 113. Every case must keep refusing the stale pair.
using System;
using System.Collections.Generic;
using LmpClient.Nsp;
using LmpClient.Systems.VesselPositionSys;
using Locks = LmpClient.Systems.Lock.LockSystem.LockQuery;

public static class FirstPositionCase
{
    private static readonly CelestialBody body = new CelestialBody();

    private static Vessel Ship(double speed)
    {
        var v = new Vessel { mainBody = body, altitude = 27000, packed = false, srf_velocity = new Vector3d(speed) };
        v.parts.Add(new Part { vessel = v, isKinematic = false });
        v.protoVessel = new ProtoVessel { vesselID = v.id };
        FlightGlobals.fleet[v.id] = v;
        return v;
    }

    private static VesselPositionUpdate At(Vessel v, double ut, double speed) => new VesselPositionUpdate {
        Body = body, Vessel = v, VesselId = v.id, GameTimeStamp = ut, Velocity = new Vector3d(speed) };

    public static string[] Run(out int held)
    {
        held = 0;
        var open = new List<string>();
        foreach (var mode in new[] { "control only", "repeated", "inverted", "no second packet", "pilot change", "emergency pause" })
        {
            SurfaceReplica.BeginPause();
            var upper = Ship(338);
            var booster = Ship(340);
            Locks.control[upper.id] = Locks.updates[upper.id] = "Local";
            FlightGlobals.ActiveVessel = upper;
            SurfaceReplica.WatchLocalSplit(upper, booster, 126.805);
            var a = At(booster, 130.27574, 340.31);
            var b = At(booster, 130.33574, 339.73);
            a.Target = b;
            VesselPositionSystem.CurrentVesselUpdate[booster.id] = a;
            VesselPositionSystem.TargetVesselUpdateQueue[booster.id] = new PositionUpdateQueue();
            Locks.control[booster.id] = "C";
            Locks.updates[booster.id] = null; // as recorded before the collision
            bool Hold(VesselPositionUpdate x, VesselPositionUpdate y, double now) =>
                SurfaceReplica.DeferFirstPosition(booster, x, y, 0, now);
            bool ok = Hold(a, a, 131.624944) && Hold(a, b, 131.644944);
            if (mode == "repeated") for (int i = 0; i < 20; i++) ok &= Hold(a, a, 131.66 + i * .02);
            if (mode == "inverted") { Locks.updates[booster.id] = "C"; ok &= Hold(b, a, 131.66) && Hold(b, a, 131.68); }
            if (mode == "no second packet") { Locks.updates[booster.id] = "C"; for (int i = 0; i < 1000; i++) ok &= Hold(a, a, 131.66 + i * .02); }
            if (mode == "pilot change") { Locks.updates[booster.id] = "C"; ok &= Hold(a, b, 131.66); Locks.control[booster.id] = Locks.updates[booster.id] = "D"; ok &= Hold(a, b, 131.68); }
            if (mode == "emergency pause")
            {
                // The guest stalls before its first usable pair. The watchdog pauses
                // at 2 s, Luna keeps the transport and the lock for up to 30 s, and
                // someone resumes. EmergencyPanel.Release runs these two calls.
                ClockClient.Paused = true;
                ClockClient.LastPauseUt = 131.65;
                Planetarium.ut = 131.65;
                SurfaceReplica.RefreshCenters();
                SurfaceReplica.BeginPause();
                SurfaceReplica.RememberPause(booster.id, 131.65);
                ClockClient.Paused = false;
                ok &= Hold(a, b, 131.67);
            }
            if (ok) held++;
            else open.Add(mode + ": the refused pair (1.3 s old, no update lock) is released to the orbit and rigid bodies");
            ClockClient.LastPauseUt = 100;
            Planetarium.ut = 100.2;
        }
        SurfaceReplica.BeginPause();
        return open.ToArray();
    }
}
