using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LunaConfigNode;
using LunaConfigNode.CfgNode;
using Hull = Server.System.Vessel.Classes.Vessel;

namespace Nsp.Time
{
    // A fork may replace exactly one uncrewed, intact, landed booster. The
    // authoritative split image is mandatory even if the live child expired.
    // The caller supplies a stable snapshot and owns the publication lock.
    internal static class LandingProof
    {
        private static void Require(bool value)
        {
            if (!value) throw new InvalidDataException("Invalid booster landing");
        }

        private static string Field(ConfigNode node, string key, bool optional = false)
        {
            var value = node.GetValues(key).SingleOrDefault();
            if (optional && value == null) return null;
            Require(!string.IsNullOrWhiteSpace(value?.Value));
            return value.Value;
        }

        private static double Number(ConfigNode node, string key)
        {
            Require(double.TryParse(Field(node, key), NumberStyles.Float, CultureInfo.InvariantCulture,
                out var value) && double.IsFinite(value));
            return value;
        }

        private static uint Id(ConfigNode part)
        {
            Require(uint.TryParse(Field(part, "uid"), NumberStyles.None, CultureInfo.InvariantCulture,
                out var value) && value > 0);
            return value;
        }

        private static ConfigNode Vessel(Guid id, string text)
        {
            Require(id != Guid.Empty && !string.IsNullOrEmpty(text) && text.Length <= 8 * 1024 * 1024);
            int depth = 0;
            using (var input = new StringReader(text))
            {
                string line;
                while ((line = input.ReadLine()) != null)
                {
                    if (line.Trim() == "{") Require(++depth <= 64);
                    else if (line.Trim() == "}") Require(--depth >= 0);
                }
            }
            Require(depth == 0);
            var root = new ConfigNode(text);
            Require(Guid.TryParseExact(Field(root, "pid"), "N", out var pid) && pid == id);
            var count = root.GetNodes("PART").Count();
            Require(count > 0 && count <= 4096);
            return root;
        }

        private static void Persistent(ConfigNode node, HashSet<uint> seen)
        {
            string field = Field(node, "persistentId", true);
            if (field == null) return;
            Require(uint.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
                value != 0 && seen.Add(value));
        }

        private static void Landed(ConfigNode v)
        {
            Require(Field(v, "sit") == "LANDED" && bool.Parse(Field(v, "landed")) &&
                !bool.Parse(Field(v, "splashed", true) ?? "False"));
            Require(Math.Abs(Number(v, "lat")) <= 90 && Math.Abs(Number(v, "lon")) <= 360);
            Number(v, "alt");
            if (Field(v, "lastUT", true) != null) Require(Number(v, "lastUT") >= 0);
        }

        private static void Body(ConfigNode previous, ConfigNode result)
        {
            var a = previous.GetNodes("ORBIT").Single().Value;
            var b = result.GetNodes("ORBIT").Single().Value;
            bool found = false;
            foreach (var name in new[] { "REF", "IDENT", "body" })
            {
                var value = Field(a, name, true);
                Require(value == Field(b, name, true));
                if (value == null) continue;
                if (name == "REF") Require(uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _));
                found = true;
            }
            Require(found);
        }

        private static IEnumerable<string> Cargo(ConfigNode part)
        {
            foreach (var entry in part.GetNodes("MODULE"))
            {
                var module = entry.Value;
                var name = Field(module, "name");
                if (name == "ModuleInventoryPart" || name == "ModuleCargoPart" ||
                    module.GetNodes("STOREDPARTS").Any() || module.GetNodes("STOREDPART").Any())
                    yield return CfgNodeWriter.WriteConfigNode(module);
            }
        }

        private static void Tanks(ConfigNode a, ConfigNode b)
        {
            var tanks = a.GetNodes("RESOURCE").ToDictionary(r => Field(r.Value, "name"), r => r.Value);
            foreach (var entry in b.GetNodes("RESOURCE"))
            {
                var tank = entry.Value;
                var name = Field(tank, "name");
                Require(tanks.Remove(name, out var old));
                var capacity = Number(tank, "maxAmount");
                var before = Number(old, "amount");
                var after = Number(tank, "amount");
                Require(capacity > 0 && capacity == Number(old, "maxAmount") &&
                    before >= 0 && before <= capacity && after >= 0 && after <= capacity);
                // Alternators and intakes are stock replenishable sources.
                Require(after <= before || name == "ElectricCharge" || name == "IntakeAir");
            }
            Require(tanks.Count == 0);
        }

        private static void SameBooster(ConfigNode a, ConfigNode b)
        {
            Body(a, b);
            var type = Field(a, "type");
            Require(type != "EVA" && type != "SpaceObject" && type == Field(b, "type") &&
                Field(a, "persistentId", true) == Field(b, "persistentId", true) &&
                Field(a, "root", true) == Field(b, "root", true));
            var left = a.GetNodes("PART").Select(p => p.Value).ToArray();
            var right = b.GetNodes("PART").Select(p => p.Value).ToArray();
            Require(left.Length == right.Length);
            for (int i = 0; i < left.Length; i++)
            {
                var x = left[i];
                var y = right[i];
                Require(Id(x) == Id(y) && Field(x, "name") == Field(y, "name") &&
                    Field(x, "persistentId", true) == Field(y, "persistentId", true) &&
                    Field(x, "parent", true) == Field(y, "parent", true) &&
                    !x.GetValues("crew").Any() && !y.GetValues("crew").Any() &&
                    Cargo(x).SequenceEqual(Cargo(y)));
                Tanks(x, y);
            }
        }

        internal static bool Valid(Guid primary, Guid stage, string original, string landed,
            IDictionary<Guid, string> fleet,double present=double.PositiveInfinity)
        {
            try
            {
                Require(primary != Guid.Empty && primary != stage && fleet != null && fleet.ContainsKey(primary));
                var outcome = Vessel(stage, landed);
                Landed(outcome);
                var initial=Vessel(stage, original);
                if (double.IsFinite(present))
                {
                    var ut=Number(outcome,"lastUT");
                    Require(ut<=present+1 && ut>=Number(initial,"lastUT")-1);
                }
                SameBooster(initial, outcome);
                var parts = new HashSet<uint>();
                var persistentVessels = new HashSet<uint>();
                var persistentParts = new HashSet<uint>();
                void Register(ConfigNode vessel)
                {
                    Persistent(vessel, persistentVessels);
                    foreach (var part in vessel.GetNodes("PART"))
                    {
                        Require(parts.Add(Id(part.Value)));
                        Persistent(part.Value, persistentParts);
                    }
                }
                Register(outcome);
                // Validate the object Luna will actually persist as well as the source,
                // so an ambiguous or incomplete serialization cannot drop inventory.
                var canonical = Vessel(stage, new Hull(outcome).ToString());
                Landed(canonical);
                SameBooster(outcome, canonical);
                foreach (var pair in fleet)
                {
                    var live = Vessel(pair.Key, pair.Value);
                    if (pair.Key == stage) SameBooster(live, outcome);
                    else Register(live);
                }
                return true;
            }
            catch (Exception) { return false; } // A malformed ConfigNode must never reach publication.
        }
    }
}
