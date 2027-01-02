// A pilot leaves on purpose while the group is in an emergency pause.
// ClockClient.Paused makes FuelTransfer.Sample return null, so Departure
// sends only the Leaving command. The host already holds the last reading.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.System;
using Graph = Server.System.Vessel.Classes.Vessel;
using Store = Server.System.VesselStoreSystem;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private const uint QaTank = 7, QaBattery = 8;
        // Saved and last observed liquid fuel of flight 162, in units.
        private const double QaSaved = 79.542924, QaLast = 76.542299;

        private static string QaText(Guid id, double fuel, double charge)
        {
            string R(double x) => x.ToString("R", CultureInfo.InvariantCulture);
            string Tank(string name, double amount, double max) =>
                $"RESOURCE\n{{\nname = {name}\namount = {R(amount)}\nmaxAmount = {R(max)}\nflowState = True\n}}\n";
            return $"pid = {id:N}\nname = QA\nroot = 0\n" +
                "ORBIT\n{\nSMA = 700000\n}\n" +
                $"PART\n{{\nname = tank\nuid = {QaTank}\nparent = 0\n{Tank("LiquidFuel",fuel,180)}{Tank("Oxidizer",QaOx(fuel),220)}}}\n" +
                $"PART\n{{\nname = core\nuid = {QaBattery}\nparent = 0\n{Tank("ElectricCharge",charge,1000)}}}\n" +
                "ACTIONGROUPS\n{\nSAS = False, 0\n}\nDISCOVERY\n{\nstate = -1\n}\nFLIGHTPLAN\n{\n}\n" +
                "CTRLSTATE\n{\npitch = 0\n}\nVESSELMODULES\n{\n}\n";
        }

        private static double QaOx(double fuel) => 97.21912933333333 - (QaSaved - fuel) * (1.1 / 0.9);

        private static double QaAmount(Guid id, uint part, string name) => double.Parse(
            Store.CurrentVessels[id].GetPart(part).Resources.GetSingle(name).Value.GetValues("amount").Single().Value,
            CultureInfo.InvariantCulture);

        private FuelState QaFeed(ClientStructure pilot, Guid id, long seq, double fuel, double charge, double ox = double.NaN, bool send = true)
        {
            var f = new FuelState { Session = seats[pilot].Session, Seq = seq, Revision = clock.Revision,
                Ut = clock.Ut, Vessel = id, Tanks = new[] {
                    new FuelState.Tank { Part = QaTank, Name = "LiquidFuel", Amount = fuel, Capacity = 180 },
                    new FuelState.Tank { Part = QaTank, Name = "Oxidizer", Amount = double.IsNaN(ox) ? QaOx(fuel) : ox, Capacity = 220 },
                    new FuelState.Tank { Part = QaBattery, Name = "ElectricCharge", Amount = charge, Capacity = 1000 } },
                // A powered sample carries the atmospheric checkpoint.
                Landing = new LandingState { Body = 1, EnginePart = 9, Ignited = true, Throttle = 1,
                    Alt = 30000, ComAlt = 30000, Hagl = 30000, Velocity = new[] { 0d, 300d, 0d },
                    Rotation = new[] { 0d, 0d, 0d, 1d }, Angular = new double[3] } };
            if (send) OnMessageReceived(pilot, new TestMessage(FuelState.Channel, f.Encode()));
            return f;
        }

        public static string CheckPausedExit(string dir)
        {
            int checks = 0;
            var failed = new List<string>();
            void Test(bool ok, string what) { ++checks; if (!ok) failed.Add(what); }

            foreach (var mode in new[] { "burn", "long pause", "second loss", "idle", "saved is newer",
                "taken", "reacquired control", "reacquired update", "no update", "replaced image", "removed",
                "one sample", "old sample", "refill", "mixture", "other focus", "after resume", "interrupted" })
            {
                var h = StartHarness(dir, "paused-" + mode.Replace(' ', '-'));
                var locks = LockSystem.LockQuery;
                Guid v = Guid.NewGuid(), w = Guid.NewGuid();
                var a = h.Connect("A", Guid.Empty);
                var b = h.Connect("B", v);
                var c = h.Connect("C", w);
                var d = h.Connect("D", Guid.Empty);
                double saved = mode == "saved is newer" ? QaLast - .25 : mode == "idle" ? QaLast : QaSaved;
                var original = Store.CurrentVessels[v] = new Graph(QaText(v, saved, 950));
                var replacement = new Graph(QaText(v, QaSaved + 1, 950));
                var before = original.ToString();

                if (mode != "one sample") h.QaFeed(b, v, 1, mode == "idle" ? QaLast : QaLast + .4, 949);
                h.QaFeed(b, v, 2, mode == "refill" ? QaSaved + 2 : QaLast, 948.5,
                    mode == "mixture" ? QaOx(QaLast) - .5 : double.NaN);
                var seat = h.seats[b];
                Require(seat.LastFuel == 2, "fixture sample " + mode);
                if (mode == "old sample") seat.FuelTime -= 7;
                if (mode == "other focus") seat.ActiveVessel = Guid.NewGuid();

                if (mode == "interrupted") { seat.LastSeen = Now - 2.1; h.OnUpdate(); }
                else { h.OnClientDisconnect(c); locks.Owners.Remove(w); }
                Require(h.clock.Paused, "fixture pause " + mode);
                var incident = h.clock.EmergencyId;
                double ut = h.clock.Ut;
                if (mode == "long pause") seat.FuelTime -= 600;
                if (mode == "second loss") h.OnClientDisconnect(d);
                if (mode == "taken") { locks.Owners[v] = "A"; locks.ControlVersion = new object(); }
                if (mode == "reacquired control") locks.ControlVersion = new object();
                if (mode == "reacquired update") locks.UpdateVersion = new object();
                if (mode == "no update") locks.NoUpdate.Add(v);
                if (mode == "replaced image") Store.CurrentVessels[v] = replacement;
                if (mode == "removed") VesselContext.RemovedVessels.TryAdd(v, 1);
                if (mode == "after resume")
                {
                    h.OnMessageReceived(a, h.Click(a, incident, h.warning));
                    Require(!h.clock.Paused, "fixture resume");
                }

                // Departure.Notify leaves Command.Vessel empty.
                h.Send(b, seat.Ack + 1, h.clock.Revision, Wire.Leaving, Guid.Empty);
                h.OnClientDisconnect(b);

                bool commit = mode == "burn" || mode == "long pause" || mode == "second loss" || mode == "idle";
                var now = Store.CurrentVessels[v];
                if (commit)
                {
                    Test(QaAmount(v, QaTank, "LiquidFuel") == QaLast, FormattableString.Invariant($"{mode}: LiquidFuel saved {QaAmount(v, QaTank, "LiquidFuel"):R}, last reading {QaLast:R}"));
                    Test(QaAmount(v, QaTank, "Oxidizer") == QaOx(QaLast), FormattableString.Invariant($"{mode}: Oxidizer saved {QaAmount(v, QaTank, "Oxidizer"):R}, last reading {QaOx(QaLast):R}"));
                    Test(QaAmount(v, QaBattery, "ElectricCharge") == 948.5, FormattableString.Invariant($"{mode}: ElectricCharge saved {QaAmount(v, QaBattery, "ElectricCharge"):R}, last reading 948.5"));
                }
                else Test(ReferenceEquals(now, mode == "replaced image" ? replacement : original), mode + ": published an unproven image");
                Test(original.ToString() == before, mode + ": changed the previous image in place");

                // The exit settles one ship. It never touches the lost one.
                if (mode == "after resume") continue;
                Test(h.clock.Paused && h.clock.Ut == ut && (mode == "second loss" || h.clock.EmergencyId == incident),
                    mode + ": exit changed the shared pause");
                Test(!a.Received.Any(m => m.ModName == FuelState.Channel), mode + ": voluntary delivery during a pause");
                if (!commit) continue;
                var late = new VesselPacket { Data = new VesselBaseMsgData { VesselId = v } };
                h.OnMessageReceived(b, late);
                h.Send(a, h.seats[a].Ack + 1, h.clock.Revision, 0, Guid.Empty);
                Test(late.Handled && ReferenceEquals(Store.CurrentVessels[v], now), mode + ": late packet reached the store");
                Test(h.pausedLosses.Values.Any(x => x.Pilot.Vessel == w) &&
                    h.pausedLosses.Values.All(x => x.Pilot.Vessel != v), mode + ": exit was counted as a loss");
            }
#if !LUNA
            // Something changes after the first authorization and before the swap.
            foreach (var mode in new[] { "resume", "takeover", "new image", "removal", "transport loss" })
            {
                var h = StartHarness(dir, "race-" + mode.Replace(' ', '-'));
                var locks = LockSystem.LockQuery;
                Guid v = Guid.NewGuid(), w = Guid.NewGuid();
                var a = h.Connect("A", Guid.Empty);
                var b = h.Connect("B", v);
                var c = h.Connect("C", w);
                var original = Store.CurrentVessels[v] = new Graph(QaText(v, QaSaved, 950));
                var replacement = new Graph(QaText(v, QaSaved + 1, 950));
                h.QaFeed(b, v, 1, QaLast + .4, 949);
                h.QaFeed(b, v, 2, QaLast, 948.5);
                h.OnClientDisconnect(c);
                locks.Owners.Remove(w);
                bool ran = false;
                Graph.During = () => {
                    ran = true;
                    if (mode == "resume") h.OnMessageReceived(a, h.Click(a, h.clock.EmergencyId, h.warning));
                    if (mode == "takeover") { locks.Owners[v] = "A"; locks.ControlVersion = new object(); }
                    if (mode == "new image") Store.CurrentVessels[v] = replacement;
                    if (mode == "removal") VesselContext.RemovedVessels.TryAdd(v, 1);
                    if (mode == "transport loss") h.OnClientDisconnect(b);
                };
                h.Send(b, 2, h.clock.Revision, Wire.Leaving, Guid.Empty);
                Graph.During = null;
                Test(ran && h.clock.Paused == (mode != "resume"), "race fixture " + mode);
                Test(ReferenceEquals(Store.CurrentVessels[v], mode == "new image" ? replacement : original),
                    "race " + mode + ": published after losing authority");
            }
#endif
            VesselContext.RemovedVessels.Clear();
            Store.CurrentVessels.Clear();
            if (failed.Count > 0) throw new InvalidOperationException(
                $"{failed.Count} of {checks} checks failed\n  " + string.Join("\n  ", failed));
            return $"PASS {checks} checks of a voluntary exit during an emergency pause";
        }
    }
}
