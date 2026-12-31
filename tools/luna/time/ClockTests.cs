using Nsp.Time;
using System;
using System.IO;

// Synthetic monotonic times. No process, network, game files or real sleeps.
public static class ClockTests
{
    private const double None = double.PositiveInfinity;
    private static void Check(bool ok, string cause)
    {
        if (!ok) throw new InvalidOperationException(cause);
    }

    private static void Near(double got, double wanted)
    {
        Check(Math.Abs(got - wanted) < 1e-8, "Expected " + wanted + ", received " + got);
    }

    private static UniverseClock Pair(string dir)
    {
        var c = new UniverseClock(dir, 100, 0);
        c.Join("A", 0);
        c.Join("B", 0);
        return c;
    }

    private static void EmptyWorld(string dir)
    {
        var c = new UniverseClock(dir, 56.5, 200);
        c.Tick(1000000);
        Near(c.Ut, 56.5);
        Check(c.Count == 0 && c.Rate == 0, "Fresh host ran while empty");
        c.Join("A", 1000000);
        c.Join("A", 1000002);
        c.Join("B", 1000003);
        c.Leave("B", 1000004);
        c.Leave("B", 1000005);
        Check(c.Count == 1 && c.Rate == 1, "Incorrect membership");
        c.Command("A", 0, c.Revision, 50, None, false, 1000005);
        c.Leave("A", 1000006);
        Near(c.Ut, 111.5);
        Check(c.Rate == 0, "Last disconnect failed to pause");
        c.Tick(9000000);
        c.Command("A", 1, c.Revision, 10000, None, false, 9000001);
        Near(c.Ut, 111.5);
        c.Join("A2", 9000002);
        c.Tick(9000003);
        Near(c.Ut, 112.5);
        Check(c.Rate == 1, "Reconnect did not resume normally");
    }

    private static void Restart(string dir)
    {
        var old = Pair(dir);
        old.Command("B", 1, old.Revision, 100, None, false, 0);
        old.Tick(0.25);
        old.Tick(0.30);
        var next = new UniverseClock(dir, 99999, 0);
        Check(next.Rate == 0 && next.Count == 0 && next.Revision > old.Revision,
              "Restored previous session as live");
        next.Tick(100000);
        Near(next.Ut, 125);
        next.Join("B2", 100001);
        next.Command("B2", 1, old.Revision, 100, None, false, 100002);
        Check(next.Rate == 1, "Accepted a previous revision");
        next.Flush(100002.875);
        Near(new UniverseClock(dir, 0, 5).Ut, 126.875);
    }

    private static void Control(string dir)
    {
        var c = Pair(dir);
        c.Command("A", 1, c.Revision, 10, None, false, 1);
        c.Command("B", 1, c.Revision, 100, None, false, 3);
        c.Command("A", 2, c.Revision, 1, None, false, 3.5);
        Near(c.Ut, 171);
        Near(c.LastStopUt, 171);
        c.Command("B", 2, c.Revision, 5, None, false, 4);
        c.Command("A", 3, c.Revision, 0, None, true, 4.2);
        Near(c.Ut, 172.5);
        Near(c.LastStopUt, 172.5);
        c.Tick(4.1);
        c.Tick(5.2);
        Near(c.Ut, 173.5);
    }

    private static void Arbitration(string dir)
    {
        foreach (bool reverse in new[] { true, false })
        {
            var c = Pair(Path.Combine(dir, reverse.ToString()));
            long r = c.Revision;
            c.Command("A", 1, r, reverse ? 50 : 10, None, false, 1);
            c.Command("B", 1, r, reverse ? 10 : 50, None, false, 1);
            Check(c.Rate == 10, "Packet order chose the faster request");
            c.Command("A", 2, c.Revision, 1, None, false, 2);
            r = c.Revision;
            c.Command("B", 2, r, 0, None, true, 2);
            c.Command("A", 3, r, 1000, None, false, 2);
            Check(c.Rate == 1, "Old acceleration won over a brake");
            c.Command("A", 4, c.Revision, 1000, None, false, 3);
            c.Command("B", 2, c.Revision, 0, None, true, 3);
            Check(c.Rate == 1000, "Stop replayed");
            c.Command("B", 4, c.Revision, 0, None, false, 3);
            c.Command("B", 3, r, 1, None, false, 3);
            Check(c.Rate == 1, "A delayed brake was masked by a heartbeat");
        }
    }

    private static void Alarms(string dir)
    {
        var c = Pair(dir);
        long baseline = c.Revision;
        c.Command("B", 1, baseline, 0, 120, false, 0);
        Check(c.Revision > baseline, "Did not publish alarm change");
        c.Command("A", 1, baseline, 100, 130, false, 0);
        Check(c.Rate == 100, "Alarm-only change blocked warp");
        Near(c.NextAlarmUt, 120);
        long before = c.Revision;
        c.Tick(1);
        Near(c.LastStopUt, 120);
        Near(c.Ut, 120.8);
        Near(c.NextAlarmUt, 130);
        Check(c.Rate == 1, "Remote alarm failed to brake");
        c.Command("A", 2, before, 10000, 130, false, 1);
        Check(c.Rate == 1, "Replayed an increase after alarm");
        c.Command("B", 2, c.Revision, 10, 120, false, 1);
        c.Tick(2);
        Near(c.LastStopUt, 130);
        Near(c.Ut, 130.08);
        Check(c.Rate == 1 && double.IsPositiveInfinity(c.NextAlarmUt), "Second alarm lost");
        before = c.Revision;
        c.Command("A", 3, before, 0, 130, false, 2);
        c.Command("B", 3, before, 0, None, false, 2);
        Check(c.Revision == before, "Duplicate alert published again");
    }

    private static void EqualAndLateAlarms(string dir)
    {
        var c = Pair(dir);
        c.Command("A", 1, c.Revision, 1000000, 110, false, 0);
        c.Command("B", 1, c.Revision, 0, 110, false, 0);
        long rev = c.Revision;
        c.Tick(0.02);
        Near(c.LastStopUt, 110);
        Near(c.Ut, 110.01999);
        Check(c.Revision == rev + 1 && double.IsPositiveInfinity(c.NextAlarmUt),
              "Equal alarms stopped twice");
        c.Command("B", 2, c.Revision, 1000, None, false, 0.02);
        c.Command("A", 2, c.Revision, 0, 115, false, 0.04);
        Near(c.LastStopUt, 115);
        Near(c.Ut, 115.01501999);
        c.Command("A", 3, c.Revision, 10, None, false, 0.04);
        c.Command("B", 3, c.Revision, 0, 113, false, 0.05);
        Check(c.Rate == 1, "Late report did not brake");
        Near(c.Ut, 115.02501999);

        c.Command("A", 4, c.Revision, 100, 120, false, 0.05);
        c.Command("B", 4, c.Revision, 0, 120.01, false, 0.05);
        rev = c.Revision;
        c.Tick(0.15);
        Near(c.LastStopUt, 120);
        Near(c.Ut, 120.0502501999);
        Check(c.Revision == rev + 2 && double.IsPositiveInfinity(c.NextAlarmUt),
              "Two distinct limits in a single tick were not consumed exactly once");
    }

    private static void SafeUpdates(string dir)
    {
        var c = Pair(dir);
        c.Command("B", 1, c.Revision, 0, 301, false, 0);
        c.Command("B", 2, c.Revision, 0, 203, false, 0);
        c.Command("B", 1, c.Revision, 0, None, false, 0);
        c.Command("B", 3, c.Revision, 0, double.NaN, false, 0);
        Near(c.NextAlarmUt, 203);
        c.Command("A", 1, c.Revision, 100, None, false, 0);
        c.Command("B", 4, c.Revision, 0, None, false, 1.04);
        Near(c.LastStopUt, 203);
        Near(c.Ut, 203.01);
        c.Command("A", 2, c.Revision, 100, 250, false, 1.04);
        c.Leave("A", 1.05);
        Check(c.Rate == 1 && double.IsPositiveInfinity(c.NextAlarmUt), "Ghost limit");
    }

    private static void Corrupt(string dir)
    {
        Pair(dir);
        string path = Path.Combine(dir, "NSP-Clock.txt");
        string bytes = File.ReadAllText(path).Replace("|100|", "|999|");
        File.WriteAllText(path, bytes);
        try { new UniverseClock(dir, 0, 0); }
        catch (InvalidDataException)
        {
            Check(File.ReadAllText(path) == bytes, "Corrupt checkpoint overwritten");
            return;
        }
        throw new Exception("Damaged clock was accepted");
    }

    private static void SafetyStop(string dir)
    {
        var c = Pair(dir);
        c.Command("B", 1, c.Revision, 50, 500, false, 0);
        long before = c.Revision;
        c.SafetyStop(0.5);
        Near(c.Ut, 125);
        Near(c.LastStopUt, 125);
        Near(c.NextAlarmUt, 500);
        Check(c.Rate == 1 && c.Revision > before, "Safety stop did not fence warp");
        long stopped = c.Revision;
        c.SafetyStop(0.75);
        Near(c.Ut, 125.25);
        Check(c.Revision == stopped, "Repeated stop changed revision");
        c.Command("A", 1, before, 50, None, false, 1);
        Check(c.Rate == 1, "Stale acceleration cancelled safety stop");
        c.Command("B", 2, c.Revision, 5, 500, false, 1.5);
        Check(c.Rate == 5, "Safety stop consumed a client sequence");
        c.SafetyStop(2);
        Near(c.Ut, 128.5);
        string saved = File.ReadAllText(Path.Combine(dir, "NSP-Clock.txt"));
        Check(saved.StartsWith("NSP1|128.5|", StringComparison.Ordinal), "Safety stop not persisted");
        c.Leave("A", 2);
        c.Leave("B", 2);
        c.SafetyStop(100);
        Near(c.Ut, 128.5);
        Check(c.Rate == 0, "Empty universe resumed on safety stop");
    }

    private static void SafetyAndLimits(string dir)
    {
        foreach (double alarm in new[] { 120d, 200d, 225d })
        {
            var c = Pair(Path.Combine(dir, alarm.ToString("0")));
            c.Command("A", 1, c.Revision, 50, None, false, 0);
            c.Command("B", 1, c.Revision, 0, alarm, false, 0);
            long before = c.Revision;
            // After a long host stall, brake exactly at the silence deadline
            // and only then advance to the current observation time.
            c.SafetyStop(2);
            c.Tick(10);
            Near(c.LastStopUt, Math.Min(alarm, 200));
            Near(c.Ut, alarm == 120 ? 129.6 : 208);
            Check(c.Rate == 1 && c.Revision == before + 1, "Double or missing safety brake");
            if (alarm == 225) Near(c.NextAlarmUt, alarm);
            else Check(double.IsPositiveInfinity(c.NextAlarmUt), "Past alarm remained armed");
            // A repeated, older timeout cannot roll back the next tick.
            c.SafetyStop(2);
            c.Tick(11);
            Near(c.Ut, alarm == 120 ? 130.6 : 209);
        }
    }

    private static void ReductionAndIncrease(string dir)
    {
        foreach (bool brakeFirst in new[] { true, false })
        {
            var c = Pair(Path.Combine(dir, brakeFirst.ToString()));
            c.Command("A", 1, c.Revision, 100, 1000, false, 0);
            long same = c.Revision;
            c.Command("A", 2, same, brakeFirst ? 5 : 1000, 1000, false, 1);
            c.Command("B", 1, same, brakeFirst ? 1000 : 5, 900, false, 1);
            Check(c.Rate == 5, "Faster request masked a simultaneous reduction");
            Near(c.Ut, 200);
            Near(c.NextAlarmUt, 900);
            // A newer heartbeat reports a revised alarm, but shouldn't suppress
            // the earlier command or let the command overwrite that alarm.
            c.Command("B", 3, c.Revision, 0, 800, false, 1.5);
            c.Command("B", 2, same, 2, 900, false, 1.75);
            Check(c.Rate == 2, "Heartbeat masked a delayed reduction");
            Near(c.NextAlarmUt, 800);
            c.SafetyStop(1.875);
            Near(c.LastStopUt, 204);
            Near(c.Ut, 204);
        }
    }

    private static void CommandAtDeadline(string dir)
    {
        foreach (int request in new[] { 0, 1, 5, 1000 })
        {
            var c = Pair(Path.Combine(dir, request.ToString()));
            c.Command("A", 1, c.Revision, 100, 120, false, 0);
            c.Command("B", 1, c.Revision, 0, 140, false, 0);
            long same = c.Revision;
            // Includes explicit SOI-style braking and requests in both
            // directions. The deadline must win even if it falls mid-command.
            c.Command("B", 2, same, request, 140, request == 0, 0.2);
            c.Command("A", 2, same, 10000, None, false, 0.2);
            Check(c.Rate == 1 && c.Revision == same + 1, "Input overrode or repeated an alarm");
            Near(c.LastStopUt, 120);
            Near(c.NextAlarmUt, 140);
            c.Command("A", 3, c.Revision, 10, None, false, 0.2);
            c.Tick(2.7);
            Near(c.LastStopUt, 140);
            Near(c.Ut, 140.5);
            Check(c.Rate == 1, "Second player's alarm lost after override");
        }
    }

    private static void MembershipAtWarp(string dir)
    {
        var c = Pair(dir);
        c.Command("A", 1, c.Revision, 20, 200, false, 0);
        long r = c.Revision;
        c.Join("B", 0.5);
        c.Leave("missing", 0.75);
        Check(c.Rate == 20 && c.Revision == r, "Spurious membership event stopped warp");
        c.Join("C", 1);
        Near(c.Ut, 120);
        Near(c.LastStopUt, 120);
        Near(c.NextAlarmUt, 200);
        c.Command("B", 1, r, 50, None, false, 1);
        Check(c.Rate == 1, "Old request survived membership change");
        c.Command("C", 1, c.Revision, 10, 180, false, 1);
        c.Leave("C", 2);
        Near(c.Ut, 130);
        Near(c.NextAlarmUt, 200);
        Check(c.Count == 2 && c.Rate == 1, "Departure did not brake");
    }

    private static void AutomaticRamp(string dir)
    {
        var c = Pair(dir);
        long start = c.Revision;
        c.Command("A", 1, start, 5, None, false, 1);
        c.Command("A", 2, start, 100, 600, false, 1.01);
        Check(c.Rate == 100, "Auto-warp blocked by its own first step");
        c.Command("B", 1, start, 10, None, false, 1.02);
        c.Command("A", 3, start, 1000, 600, false, 1.03);
        Check(c.Rate == 10, "Ramp beat a concurrent reduction");
        start = c.Revision;
        c.Command("A", 4, start, 100, 600, false, 1.05);
        c.Command("A", 5, start, 1000, 600, false, 1.35);
        Check(c.Rate == 100, "Old ramp was still valid");
        start = c.Revision;
        c.Command("B", 2, start, 1000, c.Ut + 10, false, 1.35);
        c.Command("B", 3, start, 10000, None, false, 1.37);
        Check(c.Rate == 1, "Ramp overrode a deadline");
    }

    private static void DropDuringWarp(string dir)
    {
        var c = Pair(dir);
        long start = c.Revision;
        c.Command("A", 1, start, 100, 150, false, 0);
        c.Emergency(0.125);
        long incident = c.EmergencyId;
        Check(c.Paused && incident > start && c.Rate == 0, "Warp survived signal loss");
        Near(c.Ut, 112.5);
        Near(c.LastStopUt, 112.5);
        // A queued auto-warp step, a local brake and a timeout must all keep 0x.
        c.Command("A", 2, start, 1000, 150, false, 0.13);
        c.Command("B", 1, c.Revision, 1, None, true, 0.14);
        c.SafetyStop(2);
        c.Leave("B", 30);
        c.Tick(600);
        Check(c.Count == 1 && c.EmergencyId == incident && c.Rate == 0, "Timeout cleared incident");
        Near(c.Ut, 112.5);
        Near(c.NextAlarmUt, 150);
        Check(c.Resume("A", 3, incident, 600), "Survivor could not resume");
        c.Command("A", 4, incident, 1000, 150, false, 600);
        Check(!c.Paused && c.Rate == 1, "Delayed pre-resume warp was applied");
        c.Tick(600.25);
        Near(c.Ut, 112.75);
    }

    private static void RejoinWhilePaused(string dir)
    {
        var c = Pair(dir);
        c.Emergency(1);
        long incident = c.EmergencyId;
        c.Leave("B", 2);
        c.Join("B2", 20);
        c.Join("C", 21);
        c.Leave("A", 22);
        c.Join("B2", 23);
        c.Leave("B", 24);
        Check(c.Count == 2 && c.Paused && c.Rate == 0 && c.EmergencyId == incident,
              "Changing members resumed or replaced the incident");
        Near(c.Ut, 101);
        Check(!c.Resume("B", 80, incident, 25), "Disconnected seat resumed");
        Check(!c.Resume("C", 1, c.Revision, 25), "Membership revision treated as incident");
        Check(c.Resume("B2", 1, incident, 25), "Returning player could not resume");
        c.Tick(26);
        Near(c.Ut, 102);
    }

    private static void EmergencyToIdle(string dir)
    {
        var c = Pair(dir);
        c.Emergency(1);
        long incident = c.EmergencyId;
        c.Leave("B", 3);
        c.Leave("A", 4);
        c.Emergency(5);
        c.Tick(500);
        Check(!c.Paused && c.Rate == 0 && c.Count == 0, "Empty host retained a live incident");
        Near(c.Ut, 101);
        c.Join("C", 600);
        Check(!c.Paused && c.Rate == 1, "First join after an emergency did not start at 1x");
        Check(!c.Resume("C", 1, incident, 600), "Previous incident resumed after idle");
        c.Tick(601);
        Near(c.Ut, 102);
    }

    private static void RepeatedLossDuringRecovery(string dir)
    {
        var c = Pair(dir);
        c.Emergency(1);
        long first = c.EmergencyId;
        Guid ship = Guid.NewGuid(), other = Guid.NewGuid();
        var missing = new EmergencyPilot(first, "B", "id-b", ship);
        c.Leave("B", 2);
        var none = Array.Empty<Guid>();
        Check(!missing.SameLoss(first, first, "C", "id-c", false, none), "A different pilot was ignored");
        Check(!missing.SameLoss(first, first, "B", "id-c", false, none), "Matched by name only");
        Check(!missing.SameLoss(first, first, "C", "id-b", false, none), "Matched by identifier only");
        Check(!missing.SameLoss(first, 0, "B", "id-b", false, none), "Existing connection treated as a rejoin");
        Check(!missing.SameLoss(first, first, "B", "id-b", true, none), "Forgot control of another ship");
        Check(!missing.SameLoss(first, first, "B", "id-b", false, new[] { ship, other }), "Ignored another lock");
        Check(!new EmergencyPilot(first,"B",null,ship).SameLoss(first,first,"B",null,false,none),
            "Missing identity is not proof of the same pilot");
        // One retry fails at the space center, one after reclaiming the booster.
        for (int i = 0; i < 2; ++i)
        {
            string key = "B-" + i;
            long joined = c.EmergencyId;
            c.Join(key, 3 + 2*i);
            Check(missing.SameLoss(c.EmergencyId, joined, "B", "id-b", false,
                i == 0 ? none : new[] { ship }), "Another emergency would replace the checkpoint");
            c.Leave(key, 4 + 2*i);
            Check(c.Paused && c.EmergencyId == first && c.Revision > first, "Retry changed incident");
            Check(!c.Resume(key, 1, first, 4 + 2*i), "Departed connection resumed the game");
            Near(c.Ut, 101);
        }
        c.Join("C", 7);
        c.Emergency(8);
        long second = c.EmergencyId;
        Check(second > first && !missing.SameLoss(second,first,"B","id-b",false,none),
            "A stale return suppressed a different loss");
        Check(!c.Resume("A",1,first,9), "A stale button resumed another emergency");
        Check(c.Resume("A",2,second,10), "Current incident did not resume");
        Check(!missing.SameLoss(c.EmergencyId,first,"B","id-b",false,none), "Repeat after resume");
        Near(c.Ut,101);
    }

    private static void ConcurrentResume(string dir)
    {
        // The plugin serializes commands. Test both arrival orders at the same instant.
        foreach (var first in new[] { "A", "C" })
        {
            var c = Pair(Path.Combine(dir, first));
            string second = first == "A" ? "C" : "A";
            c.Join("C", 0);
            c.Join("D", 0);
            c.Emergency(1);
            long firstDrop = c.EmergencyId;
            c.Leave("B", 2);
            c.Emergency(3);
            long secondDrop = c.EmergencyId;
            c.Leave("D", 4);
            Check(secondDrop > firstDrop, "Second loss reused the first incident");
            Check(!c.Resume(first, 1, firstDrop, 5), "Old button resumed a new loss");
            Check(c.Rate == 0 && c.Paused, "Second incident stopped waiting");
            c.Command(first, 3, c.Revision, 50, None, false, 6);
            Check(!c.Resume(first, 2, secondDrop, 6), "Old command bypassed sequence check");
            Check(c.Resume(first, 4, secondDrop, 6), "First valid click failed");
            long resumed = c.Revision;
            Check(!c.Resume(second, 1, secondDrop, 6), "Concurrent click applied twice");
            Check(!c.Resume(first, 4, secondDrop, 7), "Duplicate applied twice");
            Check(!c.Resume(first, 5, secondDrop, 8), "Completed incident accepted fresh click");
            Check(c.Revision == resumed && !c.Paused && c.Rate == 1, "Resume was not idempotent");
            c.Tick(8);
            Near(c.Ut, 103);
        }
    }

    private static void AlarmsWhilePaused(string dir)
    {
        var c = Pair(dir);
        c.Command("A", 1, c.Revision, 10, 110, false, 0);
        c.Emergency(0.5);
        long incident = c.EmergencyId;
        c.Command("B", 2, c.Revision, 0, 107, false, 1);
        c.Command("B", 1, c.Revision, 0, None, false, 2);
        c.Command("A", 2, c.Revision, 0, 109, false, 3);
        c.Tick(1000);
        Near(c.Ut, 105);
        Near(c.NextAlarmUt, 107);
        Check(c.Rate == 0 && c.EmergencyId == incident, "Alarm edit released the pause");
        Check(c.Resume("A", 3, incident, 1000), "Alarm edit invalidated the resume button");
        c.Command("A", 4, c.Revision, 10, 109, false, 1000);
        c.Tick(1000.5);
        Check(c.Rate == 1, "First alarm skipped after resume");
        Near(c.LastStopUt, 107);
        Near(c.Ut, 107.3);
        Near(c.NextAlarmUt, 109);
        c.Command("B", 3, c.Revision, 100, 107, false, 1000.5);
        c.Tick(1000.6);
        Near(c.LastStopUt, 109);
        Check(c.Rate == 1 && double.IsPositiveInfinity(c.NextAlarmUt), "Remaining alarm lost or replayed");
    }

    private static void AtmosphericFlight(string dir)
    {
        var c = Pair(dir);
        c.Command("A", 2, c.Revision, 0, None, false, 0, true);
        c.Command("B", 1, c.Revision, 1000000, None, false, 0);
        c.Tick(1);
        Check(c.Rate == 1, "Orbital jump before atmospheric veto");
        Near(c.Ut, 101);
        c.Command("B", 2, c.Revision, 4, None, false, 1);
        c.Command("A", 1, c.Revision, 0, None, false, 1, false);
        c.Command("B", 3, c.Revision, 5, None, false, 1);
        c.Tick(2);
        Check(c.Rate == 4, "Stale atmospheric exit or failed physical warp");
        Near(c.Ut, 105);
        c.Command("A", 3, c.Revision, 0, None, false, 2, false);
        c.Command("B", 4, c.Revision, 100, None, false, 2);
        Check(c.Rate == 100, "Atmospheric veto outlived exit");
        c.Command("A", 4, c.Revision, 0, None, false, 2.1, true);
        Check(c.Rate == 1, "Entry failed to interrupt rails");
        Near(c.Ut, 115);
        c.Emergency(3);
        c.Command("B", 5, c.Revision, 4, None, false, 4);
        Check(c.Paused && c.Rate == 0, "Flight bypassed emergency");
        c.Leave("A", 5);
        Check(c.Resume("B", 6, c.EmergencyId, 5), "Resume failed");
        c.Command("B", 7, c.Revision, 50, None, false, 5);
        Check(c.Rate == 50, "Departed pilot left a veto");
    }

    public static int Main(string[] args)
    {
        string root = Path.Combine(args.Length == 0 ? Path.GetTempPath() : args[0],
                                   "nsp-time-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var test in new Action<string>[] { EmptyWorld, Restart, Control, Arbitration,
                                                         Alarms, EqualAndLateAlarms, SafeUpdates, Corrupt, SafetyStop,
                                                         SafetyAndLimits, ReductionAndIncrease, CommandAtDeadline,
                                                         MembershipAtWarp, AutomaticRamp, DropDuringWarp,
                                                         RejoinWhilePaused, EmergencyToIdle, RepeatedLossDuringRecovery, ConcurrentResume,
                                                         AlarmsWhilePaused, AtmosphericFlight })
            {
                test(Path.Combine(root, test.Method.Name));
                Console.WriteLine("PASS " + test.Method.Name);
            }
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e);
            return 1;
        }
    }
}
