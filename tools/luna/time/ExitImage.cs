using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LunaConfigNode;
using LunaConfigNode.CfgNode;
using Vessel = Server.System.Vessel.Classes.Vessel;

namespace Nsp.Time
{
    // The caller supplies a stable server vessel and an authorized exit.
    // No shared node, partial inventory, new tank or uncorroborated propellant change.
    internal static class ExitImage
    {
        private const string Ec = "ElectricCharge";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly HashSet<string> Stock = new HashSet<string>(StringComparer.Ordinal)
            { "LiquidFuel", "Oxidizer", "MonoPropellant", "SolidFuel", "XenonGas", Ec };

        private static void Require(bool valid, string check = "inventory")
        {
            if (valid) return;
            var error = new InvalidDataException("Invalid exit or unsupported vessel inventory.");
            error.Data["NspExit"] = check;
            throw error;
        }

        private static string Field(ConfigNode node, string name)
        {
            var values = node.GetValues(name).ToArray();
            Require(values.Length == 1 && !string.IsNullOrWhiteSpace(values[0].Value));
            return values[0].Value;
        }

        private static uint Id(ConfigNode node, string name)
        {
            Require(uint.TryParse(Field(node, name), NumberStyles.None, Inv, out var value));
            return value;
        }

        private static double Quantity(ConfigNode node, string name)
        {
            Require(double.TryParse(Field(node, name), NumberStyles.Float, Inv, out var value) &&
                    value >= 0 && value < double.PositiveInfinity);
            return value;
        }

        // Stock LF/Ox engines consume 0.9 and 1.1 units in proportion. The
        // tolerance covers float ratios only. Never infer or round a saved amount.
        private static bool Mixture(double fuel, double oxidizer) =>
            fuel > 0 && oxidizer > 0 &&
            Math.Abs(oxidizer - fuel * (1.1 / 0.9)) <= 1e-9 + oxidizer * 1e-7;

        private static void CheckBurn(FuelState final, FuelState prior,
            Dictionary<(uint part, string name), double> spent)
        {
            Require(prior != null && !prior.Final && prior.Transfer == 0 && prior.Released == 0 &&
                prior.Vessel == final.Vessel && prior.Session == final.Session &&
                prior.Seq > 0 && prior.Seq < final.Seq && prior.Revision >= 0 && prior.Revision <= final.Revision &&
                prior.Ut >= 0 && prior.Ut <= final.Ut && final.Ut - prior.Ut <= 2 &&
                prior.Tanks != null && prior.Tanks.Length == final.Tanks.Length, "burn-sample");
            var live = new Dictionary<(uint, string), FuelState.Tank>();
            foreach (var t in prior.Tanks)
                Require(t != null && t.Amount >= 0 && t.Amount <= t.Capacity &&
                    live.TryAdd((t.Part,t.Name),t), "burn-inventory");
            var recent = new Dictionary<(uint, string), double>();
            foreach (var t in final.Tanks)
            {
                var key = (t.Part,t.Name);
                Require(live.TryGetValue(key,out var p) && p.Capacity == t.Capacity, "burn-tanks");
                if (t.Name == Ec) continue;
                spent.TryGetValue(key,out double total);
                double last = p.Amount - t.Amount;
                // The previous sample must already corroborate a loss. A
                // final packet alone cannot authorize a paired drain.
                // An unchanged stored balance may already reflect the final
                // burn, but cannot legitimize a refill since the live sample.
                Require(last >= 0 && (total == 0 || last < total), "burn-direction");
                recent.Add(key,last);
            }
            foreach (var key in spent.Keys)
            {
                if (key.name == "MonoPropellant" || key.name == "SolidFuel")
                {
                    // A single-propellant tank has no mixture to verify. Its
                    // previous, pinned sample must show at least as much loss
                    // as the additional debit requested by the final packet.
                    // Keep refusing uncorroborated drains and transfers in.
                    Require(recent[key] <= spent[key] - recent[key], "burn-single");
                    continue;
                }
                Require(key.name == "LiquidFuel" || key.name == "Oxidizer", "burn-type");
                var lf = (key.part,"LiquidFuel");
                var ox = (key.part,"Oxidizer");
                Require(spent.TryGetValue(lf,out var fuel) && spent.TryGetValue(ox,out var oxidizer) &&
                    Mixture(fuel,oxidizer), "burn-mixture");
                Require((recent[lf] == 0 && recent[ox] == 0) ||
                    Mixture(recent[lf],recent[ox]), "burn-recent");
            }
        }

        internal static Vessel Prepare(Guid id, Vessel original, FuelState final, FuelState prior = null)
        {
            Require(id != Guid.Empty && original != null && final != null && final.Vessel == id &&
                    final.Final && final.Transfer == -1 && final.Released > 0 && final.Landing == null &&
                    final.Session > 0 && final.Seq > 0 && final.Revision >= 0 &&
                    final.Ut >= 0 && final.Ut < double.PositiveInfinity &&
                    final.Tanks != null && final.Tanks.Length > 0 && final.Tanks.Length <= FuelState.MaxTanks);
            var wanted = new Dictionary<(uint, string), (double amount, double capacity)>();
            foreach (var t in final.Tanks)
                Require(t != null && t.Part != 0 && Stock.Contains(t.Name) &&
                        t.Amount >= 0 && t.Amount <= t.Capacity && t.Capacity > 0 &&
                        t.Capacity < double.PositiveInfinity &&
                        wanted.TryAdd((t.Part, t.Name), (t.Amount, t.Capacity)));

            string before = original.ToString();
            Require(before.Length > 0 && before.Length <= 8 * 1024 * 1024);
            var proto = new ConfigNode(before);
            Require(Guid.TryParseExact(Field(proto, "pid"), "N", out var pid) && id == pid);
            var parts = proto.GetNodes("PART").ToArray();
            Require(parts.Length > 0 && parts.Length <= 4096 && Id(proto, "root") < parts.Length);
            var seen = new HashSet<uint>();
            var changes = new List<(uint part, string name, ConfigNode node, string prior, double next)>();
            var spent = new Dictionary<(uint part, string name), double>();
            bool hasBattery = false;
            foreach (var entry in parts)
            {
                var part = entry.Value;
                uint uid = Id(part, "uid");
                Require(uid != 0 && seen.Add(uid) && Id(part, "parent") < parts.Length);
                var untouched = new HashSet<string>(StringComparer.Ordinal);
                foreach (var resource in part.GetNodes("RESOURCE"))
                {
                    var node = resource.Value;
                    string name = Field(node, "name");
                    if (name == "Ablator" || name == "IntakeAir")
                    {
                        // FuelTanks never sends these stock resources. Preserve
                        // the authoritative values exactly. Only the two-read
                        // path can prove the rest of the inventory still matches.
                        double capacity = Quantity(node, "maxAmount");
                        Require(prior != null && untouched.Add(name) && capacity > 0 &&
                            Quantity(node, "amount") <= capacity, "untouched-resource");
                        continue;
                    }
                    Require(wanted.Remove((uid, name), out var t));
                    double amount = Quantity(node, "amount");
                    Require(t.capacity == Quantity(node, "maxAmount") && amount <= t.capacity);
                    if (name == Ec) hasBattery = true;
                    else if (t.amount == amount) continue;
                    else
                    {
                        Require(t.amount < amount, "propellant-increase");
                        spent.Add((uid,name),amount - t.amount);
                    }
                    changes.Add((uid, name, node, Field(node, "amount"), t.amount));
                }
            }
            Require(wanted.Count == 0 && hasBattery, "manifest");
            if (spent.Count != 0 || prior != null) CheckBurn(final,prior,spent);

            // A reversible edit on a private graph proves the serializer changes
            // only the selected amount fields. Return a separate parsed image.
            var scratch = new Vessel(proto);
            Require(scratch.ToString() == before);
            foreach (var edit in changes)
                if (Quantity(edit.node, "amount") != edit.next)
                    edit.node.UpdateValue("amount", edit.next.ToString("R", Inv));
            string after = scratch.ToString();
            foreach (var edit in changes) edit.node.UpdateValue("amount", edit.prior);
            Require(scratch.ToString() == before);
            var copy = new Vessel(after);
            Require(copy.ToString() == after);
            foreach (var edit in changes)
                Require(Quantity(copy.GetPart(edit.part).Resources.GetSingle(edit.name).Value, "amount") == edit.next);
            return copy;
        }
    }
}
