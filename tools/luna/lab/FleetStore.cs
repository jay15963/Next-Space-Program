using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Nsp.Server
{
    internal sealed partial class FleetLedger
    {
        // T04.2. One local writer. The file contains the initial state followed
        // by ordered receipts. Replaying them checks the entire lineage and
        // rebuilds current vessel versions without a second source of truth.
        // Separate format from the Luna checkpoint, no vessel payloads.
        internal sealed class Store : IDisposable
        {
            private const int Magic = 0x464C534E; // NSLF, little endian
            private const int Format = 1, Digest = 32;
            private const int MaxFile = 8 * 1024 * 1024;
            private const int MaxVessels = 1024, MaxParts = VesselCheckpoint.MaxParts, MaxReceipts = 4096;
            private readonly string path;
            private readonly object sync = new object();
            private readonly FileStream lease;
            private FleetLedger ledger;
            private Dictionary<Guid, uint[]> initial;
            private bool saving;

            private Store(string file)
            {
                path = Path.GetFullPath(file);
                lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }

            internal static Store Create(string file, Guid session, long generation,
                IDictionary<Guid, uint[]> baseline, Action<string> fault = null)
            {
                var store = new Store(file);
                try
                {
                    if (File.Exists(store.path)) throw new IOException("Fleet file already exists");
                    store.ledger = new FleetLedger(session, generation, baseline);
                    store.initial = store.ledger.current.Parts;
                    store.Publish(true, fault);
                    return store;
                }
                catch { store.Dispose(); throw; }
            }

            // Seed revision zero from a complete, scoped checkpoint. Never
            // overwrite a ledger, infer receipts or promote a shadow event.
            internal static Store Import(string universe, string file, Guid session, long generation)
            {
                var baseline = VesselCheckpoint.ReadComposition(universe);
                return Create(file, session, generation, baseline);
            }

            internal static Store Open(string file, Guid session, long generation)
            {
                var store = new Store(file);
                try
                {
                    store.Load(session, generation);
                    return store;
                }
                catch { store.Dispose(); throw; }
            }

            private FleetLedger Live => ledger ?? throw new InvalidOperationException("Reopen fleet store");
            internal Snapshot Read()
            {
                lock (sync)
                {
                    if (saving) throw new InvalidOperationException("Recursive fleet read");
                    return Live.Read();
                }
            }

            // A delayed retry can arrive after another maneuver has already
            // changed the checkpoint. Never submit a historical plan as new data.
            // The store was opened for the specific session and generation.
            internal long? ReceiptFor(Guid operation, Dictionary<Guid,long> inputs,
                IDictionary<Guid,uint[]> planned)
            {
                lock (sync)
                {
                    if (saving) throw new InvalidOperationException("Recursive fleet read");
                    if (!Live.confirmed.TryGetValue(operation,out var receipt)) return null;
                    var outputs = CopyParts(planned);
                    return outputs != null && receipt.Matches(inputs,outputs) ? receipt.Revision : 0;
                }
            }

            // For the host's post-acceptance path only. The caller must hold
            // its ordering lock through the authority checks and publication.
            // A shadow observation is never a source of accepted payloads.
            internal Result ConfirmAccepted(Guid session, long generation, Guid operation,
                IDictionary<Guid, long> expected, IDictionary<Guid, byte[]> accepted,
                Func<Guid, long, bool> authorized)
            {
                if (expected == null || accepted == null ||
                    !((expected.Count == 1 && accepted.Count == 2) ||
                      (expected.Count == 2 && accepted.Count == 1))) return new Result(Status.Invalid);
                var inputs = new Dictionary<Guid, long>(expected);
                var outputs = new Dictionary<Guid, uint[]>();
                foreach (var entry in accepted)
                {
                    if (entry.Value == null || entry.Value.Length > VesselCheckpoint.MaxRecord ||
                        !VesselCheckpoint.Inspect(entry.Key, (byte[])entry.Value.Clone(),
                            out var parts, out var transient) || transient) return new Result(Status.Invalid);
                    outputs.Add(entry.Key, parts.ToArray());
                }
                if (authorized == null || !inputs.All(x => authorized(x.Key, x.Value)))
                    return new Result(Status.PrepareFailed);
                return Confirm(session, generation, operation, inputs, outputs);
            }

            internal Result Confirm(Guid session, long generation, Guid operation,
                IDictionary<Guid, long> expected, IDictionary<Guid, uint[]> proposed,
                Func<Guid, uint[], bool> prepare = null, Action<string> fault = null)
            {
                lock (sync)
                {
                    if (saving) throw new InvalidOperationException("Recursive fleet write");
                    saving = true;
                    try
                    {
                        var result = Live.Confirm(session, generation, operation, expected, proposed, prepare);
                        if (result.Code != Status.Committed) return result;
                        // No observer can see this revision before publication.
                        // After an I/O failure the rename may have succeeded.
                        // Reopen and retry by operation ID, never write stale state.
                        try { Publish(false, fault); }
                        catch { ledger = null; throw; }
                        return result;
                    }
                    finally { saving = false; }
                }
            }

            public void Dispose()
            {
                lock (sync)
                {
                    if (saving) throw new InvalidOperationException("Fleet write in progress");
                    ledger = null;
                    lease.Dispose();
                }
            }

            private static void Require(bool ok)
            {
                if (!ok) throw new InvalidDataException("Invalid or oversized fleet file");
            }

            private static void WriteParts(BinaryWriter writer, Dictionary<Guid, uint[]> parts)
            {
                Require(parts.Count <= MaxVessels && parts.Values.Sum(a => (long)a.Length) <= MaxParts);
                writer.Write(parts.Count);
                foreach (var p in parts.OrderBy(p => p.Key))
                {
                    writer.Write(p.Key.ToByteArray());
                    writer.Write(p.Value.Length);
                    foreach (var id in p.Value) writer.Write(id);
                }
            }

            private void Publish(bool create, Action<string> fault)
            {
                Require(ledger.confirmed.Count <= MaxReceipts && ledger.current.Parts.Count <= MaxVessels);
                byte[] body;
                using (var stream = new MemoryStream())
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(Magic);
                    writer.Write(Format);
                    writer.Write(ledger.session.ToByteArray());
                    writer.Write(ledger.generation);
                    writer.Write(ledger.current.Revision);
                    WriteParts(writer, initial);
                    foreach (var op in ledger.confirmed.OrderBy(p => p.Value.Revision))
                    {
                        writer.Write(op.Key.ToByteArray());
                        writer.Write(op.Value.Revision);
                        writer.Write(op.Value.Inputs.Count);
                        foreach (var entry in op.Value.Inputs.OrderBy(e => e.Key))
                        {
                            writer.Write(entry.Key.ToByteArray());
                            writer.Write(entry.Value);
                        }
                        WriteParts(writer, op.Value.Outputs);
                        Require(stream.Length <= MaxFile - Digest);
                    }
                    body = stream.ToArray();
                }
                // Only the final path is authoritative. Never promote a leftover
                // temporary file on startup, even if its checksum is valid.
                string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    f.Write(body, 0, body.Length);
                    fault?.Invoke("partial");
                    using (var hash = SHA256.Create()) f.Write(hash.ComputeHash(body), 0, Digest);
                    f.Flush(true);
                }
                fault?.Invoke("flushed");
                if (create) File.Move(tmp, path);
                else File.Replace(tmp, path, null);
                fault?.Invoke("published");
            }

            private static Dictionary<Guid, uint[]> ReadParts(BinaryReader reader, int limit)
            {
                int count = reader.ReadInt32(), budget = MaxParts;
                Require(count > 0 && count <= limit);
                var parts = new Dictionary<Guid, uint[]>();
                for (int i = 0; i < count; i++)
                {
                    var vessel = new Guid(reader.ReadBytes(16));
                    int length = reader.ReadInt32();
                    Require(length > 0 && length <= budget);
                    budget -= length;
                    var ids = new uint[length];
                    for (int k = 0; k < length; k++) ids[k] = reader.ReadUInt32();
                    parts.Add(vessel, ids);
                }
                return parts;
            }

            private void Load(Guid session, long generation)
            {
                byte[] bytes;
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var reader = new BinaryReader(f))
                {
                    Require(f.Length > Digest && f.Length <= MaxFile);
                    bytes = reader.ReadBytes((int)f.Length);
                    Require(bytes.Length == f.Length);
                }
                int size = bytes.Length - Digest;
                using (var hash = SHA256.Create())
                    Require(hash.ComputeHash(bytes, 0, size).SequenceEqual(bytes.Skip(size)));
                try
                {
                    using (var stream = new MemoryStream(bytes, 0, size, false))
                    using (var r = new BinaryReader(stream))
                    {
                        Require(r.ReadInt32() == Magic && r.ReadInt32() == Format);
                        Require(new Guid(r.ReadBytes(16)) == session && r.ReadInt64() == generation);
                        long revision = r.ReadInt64();
                        Require(revision >= 0 && revision <= MaxReceipts);
                        initial = ReadParts(r, MaxVessels);
                        ledger = new FleetLedger(session, generation, initial);
                        for (long i = 1; i <= revision; i++)
                        {
                            var operation = new Guid(r.ReadBytes(16));
                            Require(r.ReadInt64() == i);
                            int count = r.ReadInt32();
                            Require(count == 1 || count == 2);
                            var inputs = new Dictionary<Guid, long>();
                            for (int n = 0; n < count; n++) inputs.Add(new Guid(r.ReadBytes(16)), r.ReadInt64());
                            var outputs = ReadParts(r, 2);
                            var result = ledger.Confirm(session, generation, operation, inputs, outputs);
                            Require(result.Code == Status.Committed && result.Revision == i &&
                                ledger.current.Parts.Count <= MaxVessels);
                        }
                        Require(stream.Position == size);
                    }
                }
                catch (Exception ex) when (ex is EndOfStreamException || ex is ArgumentException)
                {
                    throw new InvalidDataException("Corrupt fleet record", ex);
                }
            }
        }
    }
}
