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
    // No shared node, partial inventory, new tank, or change to propellant.
    internal static class ExitImage
    {
        private const string Ec = "ElectricCharge";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly HashSet<string> Stock = new HashSet<string>(StringComparer.Ordinal)
            { "LiquidFuel", "Oxidizer", "MonoPropellant", "SolidFuel", "XenonGas", Ec };

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("Invalid exit or unsupported vessel inventory.");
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

        internal static Vessel Prepare(Guid id, Vessel original, FuelState final)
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
            var changes = new List<(uint part, ConfigNode node, string prior, double next)>();
            foreach (var entry in parts)
            {
                var part = entry.Value;
                uint uid = Id(part, "uid");
                Require(uid != 0 && seen.Add(uid) && Id(part, "parent") < parts.Length);
                foreach (var resource in part.GetNodes("RESOURCE"))
                {
                    var node = resource.Value;
                    string name = Field(node, "name");
                    Require(wanted.Remove((uid, name), out var t));
                    double amount = Quantity(node, "amount");
                    Require(t.capacity == Quantity(node, "maxAmount") && amount <= t.capacity);
                    if (name == Ec) changes.Add((uid, node, Field(node, "amount"), t.amount));
                    else Require(t.amount == amount);
                }
            }
            Require(wanted.Count == 0 && changes.Count != 0);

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
                Require(Quantity(copy.GetPart(edit.part).Resources.GetSingle(Ec).Value, "amount") == edit.next);
            return copy;
        }
    }
}
