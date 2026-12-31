using System;
using System.Collections.Generic;
using Tank = global::Nsp.Time.FuelState.Tank;

namespace LmpClient.Nsp
{
    // Unity thread only. The caller validates the sender, vessel, generation
    // and monotonic sequence before handing us the confirmed tank contents.
    internal static class FuelTanks
    {
        private static readonly HashSet<string> Stock = new HashSet<string>(StringComparer.Ordinal)
        {
            "LiquidFuel", "Oxidizer", "MonoPropellant", "XenonGas", "SolidFuel", "ElectricCharge"
        };

        // Always include stock batteries. Optional fuels need an installed engine
        // or RCS unit. Exclude air, life support and generic mod fields.
        private static readonly HashSet<string> Optional = new HashSet<string>(StringComparer.Ordinal)
        {
            "LqdHydrogen", "LqdMethane", "LqdOxygen", "LqdAmmonia", "ArgonGas",
            "KryptonGas", "Kerosene", "Hydrazine", "Aerozine50", "NTO", "UDMH", "MMH"
        };

        internal static bool StockTank(string name) => Stock.Contains(name);

        private static bool Valid(double amount, double capacity) =>
            capacity > 0 && capacity < double.PositiveInfinity && amount >= 0 && amount <= capacity;

        private static bool Supported(Vessel v, string name)
        {
            if (Stock.Contains(name)) return true;
            if (!Optional.Contains(name)) return false;
            foreach (var part in v.parts)
            {
                if (part == null || part.Modules == null) continue;
                for (int i = 0; i < part.Modules.Count; i++)
                {
                    var m = part.Modules[i];
                    var fuels = m is ModuleEngines engine ? engine.propellants :
                        m is ModuleRCS rcs ? rcs.propellants : null;
                    if (fuels == null) continue;
                    foreach (var fuel in fuels)
                        if (fuel != null && fuel.name == name) return true;
                }
            }
            return false;
        }

        // Read the live inventory. resourceRef on a proto snapshot can be
        // missing or refer to an older copy after a vessel has been reloaded.
        private static Dictionary<(uint, string), PartResource> Inventory(Vessel v)
        {
            if (v == null || !v.loaded || v.parts == null || v.parts.Count == 0) return null;
            var parts = new HashSet<uint>();
            var live = new Dictionary<(uint, string), PartResource>();
            foreach (var part in v.parts)
            {
                if (part == null || part.vessel != v || part.Resources == null ||
                    part.flightID == 0 || !parts.Add(part.flightID)) return null;
                foreach (PartResource r in part.Resources)
                {
                    if (r == null || string.IsNullOrEmpty(r.resourceName)) return null;
                    if (!Supported(v, r.resourceName)) continue;
                    var key = (part.flightID, r.resourceName);
                    if (!Valid(r.amount, r.maxAmount) || live.ContainsKey(key)) return null;
                    live.Add(key, r);
                }
            }
            return live;
        }

        // null means the topology is not ready. An empty array is a valid
        // inventory with no supported resources.
        internal static Tank[] Capture(Vessel v)
        {
            var live = Inventory(v);
            if (live == null) return null;
            var tanks = new Tank[live.Count];
            int i = 0;
            foreach (var pair in live)
            {
                var r = pair.Value;
                tanks[i++] = new Tank { Part = pair.Key.Item1, Name = r.resourceName,
                                        Amount = r.amount, Capacity = r.maxAmount };
            }
            Array.Sort(tanks, (a, b) => a.Part != b.Part ? a.Part.CompareTo(b.Part) :
                string.CompareOrdinal(a.Name, b.Name));
            return tanks;
        }

        internal static bool Apply(Vessel v, Tank[] tanks)
        {
            if (tanks == null || v == null || v.protoVessel?.protoPartSnapshots == null) return false;
            var live = Inventory(v);
            if (live == null || live.Count != tanks.Length) return false;
            var saved = new Dictionary<(uint, string), ProtoPartResourceSnapshot>();
            var parts = new HashSet<uint>();
            foreach (var part in v.protoVessel.protoPartSnapshots)
            {
                if (part == null || part.flightID == 0 || !parts.Add(part.flightID)) return false;
                if (part.resources == null) continue;
                foreach (var r in part.resources)
                {
                    if (r == null || string.IsNullOrEmpty(r.resourceName)) return false;
                    if (!Supported(v, r.resourceName)) continue;
                    var key = (part.flightID, r.resourceName);
                    if (saved.ContainsKey(key)) return false;
                    saved.Add(key, r);
                }
            }
            if (saved.Count != tanks.Length) return false;

            // Preflight every destination. Reject a partial or stale layout
            // as a whole and never clamp or spread a total over other tanks.
            var writes = new (PartResource live, ProtoPartResourceSnapshot saved, double amount)[tanks.Length];
            for (int i = 0; i < tanks.Length; i++)
            {
                var t = tanks[i];
                if (t == null || !Valid(t.Amount, t.Capacity) || string.IsNullOrEmpty(t.Name)) return false;
                var key = (t.Part, t.Name);
                if (!live.TryGetValue(key, out var a) || !saved.TryGetValue(key, out var b) ||
                    a.maxAmount != t.Capacity || b.maxAmount != t.Capacity) return false;
                writes[i] = (a, b, t.Amount);
                live.Remove(key); // Reject duplicates even if quantities agree.
            }
            foreach (var w in writes)
            {
                w.live.amount = w.amount;
                w.saved.amount = w.amount;
            }
            return true;
        }
    }
}
