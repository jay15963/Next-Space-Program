using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.VesselProtoSys
{
    // One opt-in, fixed set of flight IDs in a single 1x laboratory session.
    // No payload is exposed until the proposed partition is complete.
    internal sealed class NspFleet<T>
    {
        internal sealed class Snapshot
        {
            internal Guid Id;
            internal uint[] Parts;
            internal double Time;
            internal T Payload;
        }

        private readonly HashSet<uint> expected;
        private readonly Dictionary<Guid, Snapshot> pending = new Dictionary<Guid, Snapshot>();
        private readonly HashSet<Guid> retired = new HashSet<Guid>();
        private Dictionary<Guid, Snapshot> applied = new Dictionary<Guid, Snapshot>();
        private double watermark = -1;

        internal NspFleet(IEnumerable<uint> ids)
        {
            var list = ids.ToArray();
            expected = new HashSet<uint>(list);
            if (expected.Count != 6 || list.Length != 6 || expected.Contains(0))
                throw new ArgumentException("Expected six distinct flight IDs");
        }

        internal bool Contains(uint part) => expected.Contains(part);
        internal bool OldSplit(double time, Guid child) =>
            time <= watermark || retired.Contains(child) || applied.ContainsKey(child);

        internal Snapshot[] Stage(Guid id, uint[] parts, double time, T data)
        {
            if (parts == null || id == Guid.Empty || retired.Contains(id) || time < 0 || double.IsNaN(time) ||
                double.IsInfinity(time) || (parts.Length != 3 && parts.Length != 6) ||
                !parts.All(Contains) || parts.Distinct().Count() != parts.Length) return null;

            bool same = applied.TryGetValue(id, out var last) && Same(last.Parts, parts);
            if (time <= watermark && !same) return null;
            if (same && time <= last.Time) return null;
            if (pending.TryGetValue(id, out var prev) && prev.Time > time) return null;

            var next = new Snapshot { Id = id, Time = time, Payload = data, Parts = parts };
            if (parts.Length == 6)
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
            if (pending.Count >= 2 && !pending.ContainsKey(id)) return null;
            pending[id] = next;
            var peer = pending.Values.FirstOrDefault(p => p.Id != id && !p.Parts.Intersect(parts).Any());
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

        private static bool Same(uint[] a, uint[] b) => a.Length == b.Length && a.All(b.Contains);
    }
}
