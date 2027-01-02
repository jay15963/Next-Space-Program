// Order between the voluntary delivery to a spectator and the host's decision
// about the same final reading. Uses StoreDoubles and the host test harness.
using System;
using System.Collections.Generic;
using System.Linq;
using Server.Client;
using Graph = Server.System.Vessel.Classes.Vessel;
using Store = Server.System.VesselStoreSystem;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        public static string[] ObserverOrder(string dir)
        {
            var open = new List<string>();
            foreach (var mode in new[] { "accepted", "refill", "mixture" })
            {
                var h = StartHarness(dir, "observer-" + mode);
                var v = Guid.NewGuid();
                var a = h.Connect("A", Guid.Empty);
                var b = h.Connect("B", v);
                h.Send(a, 2, h.clock.Revision, 0, v); // A watches the same ship
                var original = Store.CurrentVessels[v] = new Graph(QaText(v, QaSaved, 950));
                h.QaFeed(b, v, 1, QaLast + .4, 949);
                var f = h.QaFeed(b, v, 2, QaLast + .1, 948.7);
                f.Landing = null; f.Final = true; f.Seq = 3;
                f.Tanks[0].Amount = mode == "refill" ? QaSaved + 2 : QaLast;
                f.Tanks[1].Amount = mode == "mixture" ? QaOx(QaLast) - .5 : QaOx(f.Tanks[0].Amount);
                h.OnMessageReceived(b, new LmpCommon.Message.Interface.TestMessage(FuelState.Channel, f.Encode()));
                h.Send(b, 2, h.clock.Revision, Wire.Leaving, Guid.Empty);
                bool saved = !ReferenceEquals(Store.CurrentVessels[v], original);
                Require(saved == (mode == "accepted"), "fixture " + mode);
                var got = a.Received.Where(m => m.ModName == FuelState.Channel)
                    .Select(m => FuelState.Parse(m.Data, m.NumBytes, true)).ToArray();
                Require(got.Length <= 1, "duplicate delivery " + mode);
                if (saved) Require(got.Length == 1 && got[0] != null &&
                    Math.Abs(got[0].Total("LiquidFuel")-QaAmount(v,QaTank,"LiquidFuel")) < 0.000001,
                    "missing or divergent committed reading");
                if (!saved && got.Length == 1)
                    open.Add(FormattableString.Invariant($"{mode}: host kept LF={QaAmount(v,QaTank,"LiquidFuel"):R}, observer was sent LF={got[0].Total("LiquidFuel"):R}"));
            }
            Store.CurrentVessels.Clear();
            return open.ToArray();
        }

        // A normal exit, clock running, burning LF/Ox in the stock mixture. Only
        // the extra resource differs. A refusal keeps the whole older inventory.
        public static string[] ExitCoverage(string dir)
        {
            var open = new List<string>();
            foreach (var extra in new[] { "none", "Ablator", "IntakeAir", "MonoPropellant", "SolidFuel", "Unknown" })
            foreach (var mode in extra == "MonoPropellant" || extra == "SolidFuel"
                ? new[] { "normal", "refill", "missing", "last-only", "capacity", "drain" }
                : extra == "Ablator" || extra == "IntakeAir"
                    ? new[] { "normal", "inject", "missing-amount", "overfull" } : new[] { "normal" })
            {
                var h = StartHarness(dir, "coverage-" + extra + "-" + mode);
                var v = Guid.NewGuid();
                h.Connect("A", Guid.Empty);
                var b = h.Connect("B", v);
                bool used = extra == "MonoPropellant" || extra == "SolidFuel";
                var text = QaText(v, QaSaved, 950);
                if (extra != "none") text = text.Replace("name = core\nuid = 8\nparent = 0\n", "name = core\nuid = 8\nparent = 0\n" +
                    $"RESOURCE\n{{\nname = {extra}\namount = 10\nmaxAmount = 10\nflowState = True\n}}\n");
                if (mode == "overfull") text = text.Replace("maxAmount = 10\n", "maxAmount = 2\n");
                if (mode == "missing-amount") text = text.Replace("amount = 10\n", "other = 10\n");
                var original = Store.CurrentVessels[v] = new Graph(text);
                for (int seq = 1; seq <= 3; seq++)
                {
                    // Build one complete reading per step. Sending the base tanks
                    // first accidentally omitted the extra fuel from the prior reading.
                    var f = h.QaFeed(b, v, seq * 10, QaLast + (3-seq) * .1, 949, send:false);
                    f.Landing = null; f.Final = seq == 3; f.Seq++;
                    // FuelTanks.Capture leaves ablator and air out of the manifest.
                    if ((used && (mode != "missing" || seq == 3)) || mode == "inject")
                    {
                        double amount = mode == "last-only" && seq < 3 ? 10 :
                            mode == "refill" && seq == 3 ? 9.5 :
                            mode == "drain" && seq == 3 ? 0 : 10 - seq * .5;
                        f.Tanks = f.Tanks.Append(new FuelState.Tank {
                            Part = QaBattery, Name = extra, Amount = amount, Capacity = mode == "capacity" && seq == 3 ? 11 : 10 }).ToArray();
                    }
                    h.OnMessageReceived(b, new LmpCommon.Message.Interface.TestMessage(FuelState.Channel, f.Encode()));
                }
                h.Send(b, 2, h.clock.Revision, Wire.Leaving, Guid.Empty);
                bool saved = !ReferenceEquals(Store.CurrentVessels[v], original);
                if (mode != "normal" || extra == "Unknown")
                {
                    Require(!saved && QaAmount(v,QaTank,"LiquidFuel")==QaSaved, "unexpected write " + extra + " " + mode);
                    continue;
                }
                Require(extra != "none" || saved, "coverage control");
                if (saved)
                {
                    Require(QaAmount(v,QaTank,"LiquidFuel")==QaLast && QaAmount(v,QaBattery,"ElectricCharge")==949,
                        "wrong stock balances " + extra);
                    if (extra != "none") Require(QaAmount(v,QaBattery,extra)==(used ? 8.5 : 10), "wrong " + extra);
                }
                if (!saved) open.Add(FormattableString.Invariant(
                    $"ship with {extra}{(used ? " in use" : "")}: whole exit refused, LF stays {QaSaved:R} instead of {QaLast:R}"));
            }
            Store.CurrentVessels.Clear();
            return open.ToArray();
        }
    }
}
