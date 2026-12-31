using System;
using System.Collections.Generic;
using System.Linq;

namespace Nsp.Server
{
    // T04.1: host-side composition only. One ledger per session/generation.
    // Input versions belong to the vessels, not to UT or to the pilot. Messages
    // for independent vessels can therefore be confirmed in either order.
    internal sealed partial class FleetLedger
    {
        internal enum Status { Invalid, Committed, Replay, WrongGeneration, Stale, Conflict, PrepareFailed }

        internal readonly struct Result
        {
            internal readonly Status Code;
            // Original revision on replay. Zero means no operation was confirmed.
            internal readonly long Revision;

            internal Result(Status code, long revision = 0)
            {
                Code = code;
                Revision = revision;
            }
        }

        private sealed class Receipt
        {
            internal Dictionary<Guid, long> Inputs;
            internal Dictionary<Guid, uint[]> Outputs;
            internal long Revision;

            internal bool Matches(Dictionary<Guid, long> inputs, Dictionary<Guid, uint[]> outputs)
            {
                return Inputs.Count == inputs.Count && Outputs.Count == outputs.Count &&
                    inputs.All(x => Inputs.TryGetValue(x.Key, out var v) && v == x.Value) &&
                    outputs.All(x => Outputs.TryGetValue(x.Key, out var ids) && ids.SequenceEqual(x.Value));
            }
        }

        // Snapshots returned to callers are detached, including every part array.
        internal sealed class Snapshot
        {
            internal long Revision;
            internal Dictionary<Guid, long> Versions;
            internal Dictionary<Guid, uint[]> Parts;
        }

        private readonly Guid session;
        private readonly long generation;
        private readonly object gate = new object();
        private readonly Dictionary<Guid, Receipt> confirmed = new Dictionary<Guid, Receipt>();
        private Snapshot current;
        private bool preparing;

        internal FleetLedger(Guid session, long generation, IDictionary<Guid, uint[]> baseline)
        {
            if (session == Guid.Empty || generation < 0)
                throw new ArgumentException("Invalid session or generation");
            var parts = CopyParts(baseline);
            if (parts == null || parts.Count == 0)
                throw new ArgumentException("Invalid initial composition", nameof(baseline));
            this.session = session;
            this.generation = generation;
            current = new Snapshot { Parts = parts, Versions = parts.Keys.ToDictionary(id => id, id => 0L) };
        }

        // A sorted copy makes output order irrelevant for retransmissions.
        // Reject duplicates both within one vessel and across different vessels.
        private static Dictionary<Guid, uint[]> CopyParts(IDictionary<Guid, uint[]> source)
        {
            if (source == null) return null;
            var result = new Dictionary<Guid, uint[]>();
            var seen = new HashSet<uint>();
            foreach (var item in source)
            {
                if (item.Key == Guid.Empty || item.Value == null || item.Value.Length == 0) return null;
                var ids = (uint[])item.Value.Clone();
                foreach (uint part in ids)
                    if (part == 0 || !seen.Add(part)) return null;
                Array.Sort(ids);
                result.Add(item.Key, ids);
            }
            return result;
        }

        internal Snapshot Read()
        {
            lock (gate)
            {
                return new Snapshot {
                    Revision = current.Revision,
                    Versions = new Dictionary<Guid, long>(current.Versions),
                    Parts = current.Parts.ToDictionary(x => x.Key, x => (uint[])x.Value.Clone())
                };
            }
        }

        // The host supplies the complete operation. Partial batches never change
        // the ledger. prepare may validate detached candidates only, with no
        // live Unity, network or file effects. False or a throw cancels the batch.
        internal Result Confirm(Guid sourceSession, long sourceGeneration, Guid operation,
            IDictionary<Guid, long> expected, IDictionary<Guid, uint[]> proposed,
            Func<Guid, uint[], bool> prepare = null)
        {
            if (sourceSession != session || sourceGeneration != generation)
                return new Result(Status.WrongGeneration);
            if (operation == Guid.Empty || expected == null || proposed == null ||
                !((expected.Count == 2 && proposed.Count == 1) ||
                  (expected.Count == 1 && proposed.Count == 2)))
                return new Result(Status.Invalid);

            var inputs = new Dictionary<Guid, long>(expected);
            var outputs = CopyParts(proposed);
            if (outputs == null || inputs.Any(x => x.Key == Guid.Empty || x.Value < 0))
                return new Result(Status.Invalid);

            lock (gate)
            {
                if (preparing) throw new InvalidOperationException("Recursive fleet confirmation");
                if (confirmed.TryGetValue(operation, out var receipt))
                    return receipt.Matches(inputs, outputs)
                        ? new Result(Status.Replay, receipt.Revision) : new Result(Status.Conflict);

                var remaining = new HashSet<uint>();
                foreach (var input in inputs)
                {
                    if (!current.Versions.TryGetValue(input.Key, out var v) || input.Value != v)
                        return new Result(Status.Stale);
                    remaining.UnionWith(current.Parts[input.Key]);
                }
                foreach (var output in outputs)
                {
                    if (current.Parts.ContainsKey(output.Key) && !inputs.ContainsKey(output.Key))
                        return new Result(Status.Conflict);
                    foreach (uint id in output.Value)
                        if (!remaining.Remove(id)) return new Result(Status.Invalid);
                }
                if (remaining.Count != 0) return new Result(Status.Invalid);

                var next = new Snapshot {
                    Revision = checked(current.Revision + 1),
                    Versions = new Dictionary<Guid, long>(current.Versions),
                    Parts = new Dictionary<Guid, uint[]>(current.Parts)
                };
                foreach (Guid id in inputs.Keys)
                {
                    next.Parts.Remove(id);
                    next.Versions.Remove(id);
                }
                preparing = true;
                try
                {
                    foreach (var output in outputs)
                    {
                        if (prepare != null && !prepare(output.Key, (uint[])output.Value.Clone()))
                            return new Result(Status.PrepareFailed);
                        next.Parts.Add(output.Key, output.Value);
                        next.Versions.Add(output.Key, next.Revision);
                    }
                }
                finally { preparing = false; }

                // No mutable arrays escape. Both outputs and the receipt become
                // visible together under the same lock, after all validation.
                confirmed.Add(operation, new Receipt { Inputs = inputs, Outputs = outputs, Revision = next.Revision });
                current = next;
                return new Result(Status.Committed, next.Revision);
            }
        }
    }
}
