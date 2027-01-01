using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.VesselProtoSys
{
    // One opt-in, fixed set of flight IDs in a single 1x laboratory session.
    // No payload is exposed until the proposed partition is complete.
    internal sealed class NspFleet<T>
    {
        internal const int MaxParts = 65536;

        internal sealed class Snapshot
        {
            internal Guid Id;
            internal uint[] Parts;
            internal double Time;
            internal T Payload;
            internal bool ForceReload;
        }

        private readonly HashSet<uint> expected;
        private readonly Dictionary<Guid, Snapshot> pending = new Dictionary<Guid, Snapshot>();
        private readonly HashSet<Guid> retired = new HashSet<Guid>();
        private Dictionary<Guid, Snapshot> applied = new Dictionary<Guid, Snapshot>();
        private double watermark = -1;

        internal NspFleet(IEnumerable<uint> ids)
        {
            if (ids == null) throw new ArgumentNullException(nameof(ids));
            expected = new HashSet<uint>();
            foreach (var part in ids)
                if (part == 0 || !expected.Add(part) || expected.Count > MaxParts)
                    throw new ArgumentException("Invalid protected flight IDs");
            if (expected.Count < 2) throw new ArgumentException("A split requires at least two parts");
        }

        internal bool Contains(uint part) => expected.Contains(part);
        internal bool Protected(Guid id) => applied.ContainsKey(id) || retired.Contains(id);
        internal bool ValidSubset(uint[] ids) => ids != null && ids.Length > 0 &&
            ids.Length <= expected.Count && ids.All(Contains) && new HashSet<uint>(ids).Count == ids.Length;
        internal bool OldSplit(double time, Guid child) =>
            time <= watermark || retired.Contains(child) || applied.ContainsKey(child);

        internal Snapshot[] Stage(Guid id, uint[] parts, double time, T data, bool forceReload = false)
        {
            if (id == Guid.Empty || retired.Contains(id) || time < 0 || double.IsNaN(time) ||
                double.IsInfinity(time) || !ValidSubset(parts)) return null;

            bool same = applied.TryGetValue(id, out var last) && Same(last.Parts, parts);
            if (time <= watermark && !same) return null;
            if (same && time <= last.Time) return null;
            if (pending.TryGetValue(id, out var prev) && prev.Time > time) return null;

            var next = new Snapshot { Id = id, Time = time, Payload = data,
                Parts = (uint[])parts.Clone(), ForceReload = forceReload };
            if (parts.Length == expected.Count)
            {
                if (applied.Count > 0 && !applied.ContainsKey(id)) return null;
                if (pending.Values.Any(p => p.Time > time)) return null;
                return new[] { next };
            }

            if (same && applied.Count == 2)
                return new[] { next, applied.Values.Single(p => p.Id != id) };

            // Ids are unique in this experiment. A new half cannot replace the
            // old child without an intervening, confirmed merge.
            if (applied.Count == 2) return null;
            if (applied.Count == 1 && !applied.ContainsKey(id))
            {
                var other = pending.Values.FirstOrDefault(x => !applied.ContainsKey(x.Id) && x.Id != id);
                if (other != null)
                {
                    if (other.Time >= time) return null;
                    pending.Remove(other.Id);
                }
            }
            // Subsets are unique and drawn from expected. Disjointness alone
            // is insufficient when neither side has a prescribed length.
            var peer = pending.Values.FirstOrDefault(p => p.Id != id &&
                p.Parts.Length + parts.Length == expected.Count && !p.Parts.Intersect(parts).Any());
            if (pending.Count >= 2 && !pending.ContainsKey(id) && peer == null) return null;
            if (peer == null || pending.Count < 2 || pending.ContainsKey(id)) pending[id] = next;
            if (peer == null || (applied.Count == 1 && !applied.ContainsKey(peer.Id) &&
                                !applied.ContainsKey(id))) return null;
            return new[] { next, peer };
        }

        internal bool Changed(Snapshot snapshot) =>
            !applied.TryGetValue(snapshot.Id, out var old) || old != snapshot;

        internal void Commit(Snapshot[] snapshots)
        {
            var replacement = snapshots.ToDictionary(s => s.Id);
            foreach (var id in applied.Keys.Concat(pending.Keys))
                if (!replacement.ContainsKey(id)) retired.Add(id);
            applied = replacement;
            pending.Clear();
            watermark = Math.Max(watermark, snapshots.Max(s => s.Time));
        }

        internal static bool Same(uint[] a, uint[] b) =>
            a.Length == b.Length && new HashSet<uint>(a).SetEquals(b);
    }
}
