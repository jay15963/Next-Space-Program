using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Nsp.Server
{
    // One opt-in docking group. One joined craft or two disjoint, nonempty
    // craft must account for every registered flight ID exactly once.
    // The binary snapshot is authoritative. The Luna text files are a projection
    // that can be rebuilt on every startup, even after an interrupted restore.
    public static class VesselCheckpoint
    {
        private const string ScopeName = "NSP-Parts.txt";
        private const string SnapshotName = "NSP-Checkpoint.bin";
        private const int Magic = 0x3150534E; // NSP1
        private const int DigestSize = 32;
        internal const int MaxParts = 65536;
        private const int MaxScopeBytes = 1024 * 1024;
        internal const int MaxRecord = 8 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly object Gate = new object();

        public static void Save(string universe, IDictionary<Guid, byte[]> vessels)
        {
            Save(universe, vessels, null);
        }

        internal static void Save(string universe, IDictionary<Guid, byte[]> vessels, Action<string> fault)
        {
            lock (Gate)
            {
                var scope = Scope(universe);
                if (scope == null || vessels == null || vessels.Count == 0) return;
                var selected = new Dictionary<Guid, byte[]>();
                foreach (var entry in vessels)
                {
                    if (entry.Value == null || entry.Value.Length > MaxRecord) return;
                    var bytes = (byte[])entry.Value.Clone();
                    if (!Inspect(entry.Key, bytes, out var ids, out var transient)) return;
                    if (!scope.Overlaps(ids)) continue;
                    if (transient || selected.Count >= 2 || !scope.IsSupersetOf(ids)) return;
                    selected.Add(entry.Key, bytes);
                }
                if (!Complete(scope, selected)) return;
                var path = Path.Combine(universe, SnapshotName);
                Publish(path, Encode(selected), fault);
                fault?.Invoke("committed");
            }
        }

        public static bool Restore(string universe)
        {
            return Restore(universe, null);
        }

        private static Dictionary<Guid, byte[]> ReadSnapshot(string universe, HashSet<uint> scope)
        {
            var path = Path.Combine(universe, SnapshotName);
            if (scope == null || !File.Exists(path)) return null;
            if (new FileInfo(path).Length > 2 * MaxRecord + 128) throw Invalid();
            var selected = Decode(File.ReadAllBytes(path));
            if (!Complete(scope, selected)) throw Invalid();
            return selected;
        }

        // Import the authoritative snapshot only. The per-vessel projection
        // may be stale or partially restored. Never run Restore to read it.
        internal static Dictionary<Guid, uint[]> ReadComposition(string universe)
        {
            lock (Gate)
            {
                var selected = ReadSnapshot(universe, Scope(universe)) ?? throw Invalid();
                var result = new Dictionary<Guid, uint[]>();
                foreach (var entry in selected)
                {
                    if (!Inspect(entry.Key, entry.Value, out var ids, out var transient) || transient)
                        throw Invalid();
                    result.Add(entry.Key, ids.ToArray());
                }
                return result;
            }
        }

        internal static bool Restore(string universe, Action<string> fault)
        {
            lock (Gate)
            {
                var scope = Scope(universe);
                var selected = ReadSnapshot(universe, scope);
                if (selected == null) return false;

                var folder = Path.Combine(universe, "Vessels");
                Directory.CreateDirectory(folder);
                var outdated = new List<string>();
                var targets = new Dictionary<Guid, string>();
                foreach (var file in Directory.GetFiles(folder, "*.txt"))
                {
                    if (!Guid.TryParse(Path.GetFileNameWithoutExtension(file), out var id)) continue;
                    bool target = selected.ContainsKey(id);
                    if (!Inspect(id, File.ReadAllBytes(file), out var ids, out _))
                    {
                        // A known target may have been truncated by Luna's direct
                        // write. Never guess whether an unknown corrupt file is ours.
                        if (!target) throw Invalid();
                    }
                    else if (!scope.Overlaps(ids))
                    {
                        if (target) throw Invalid();
                        continue;
                    }
                    else if (!scope.IsSupersetOf(ids)) throw Invalid();

                    if (!target) outdated.Add(file);
                    else if (targets.ContainsKey(id)) throw Invalid();
                    else targets.Add(id, file);
                }
                // No writes until the entire snapshot and all affected paths
                // are checked. A failed restore must abort startup before load.
                foreach (var entry in selected)
                {
                    if (!targets.TryGetValue(entry.Key, out var target))
                        target = Path.Combine(folder, entry.Key.ToString("D") + ".txt");
                    Publish(target, entry.Value, fault);
                    fault?.Invoke("projected");
                }
                foreach (var file in outdated)
                {
                    // Retain the old bytes outside Luna's *.txt set.
                    File.Move(file, file + "." + Guid.NewGuid().ToString("N") + ".retired");
                    fault?.Invoke("retired");
                }
                Console.WriteLine($"[NSP] Restored {selected.Count} vessel(s) with {scope.Count} parts.");
                return true;
            }
        }

        private static InvalidDataException Invalid()
        {
            return new InvalidDataException("Invalid NSP vessel checkpoint, scope or conflicting vessel data.");
        }

        private static HashSet<uint> Scope(string universe)
        {
            var path = Path.Combine(universe, ScopeName);
            if (!File.Exists(path)) return null;
            if (new FileInfo(path).Length > MaxScopeBytes) throw Invalid();
            var scope = new HashSet<uint>();
            foreach (string token in File.ReadAllText(path).Trim().Split('.'))
            {
                if (scope.Count >= MaxParts || !Id(token, out var value) || !scope.Add(value)) throw Invalid();
            }
            if (scope.Count < 2) throw Invalid();
            return scope;
        }

        private static bool Id(string text, out uint id)
        {
            return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id != 0;
        }

        // Read only direct PART.uid fields in Luna's flat ConfigNode output.
        // A nested MODULE's uid is not a flight ID.
        internal static bool Inspect(Guid key, byte[] bytes, out List<uint> ids, out bool transient)
        {
            ids = new List<uint>();
            transient = false;
            if (key == Guid.Empty || bytes == null || bytes.Length == 0 || bytes.Length > MaxRecord) return false;
            string text;
            try { text = Utf8.GetString(bytes).TrimStart('\uFEFF'); }
            catch (DecoderFallbackException) { return false; }

            int depth = 0;
            bool pid = false, part = false, uid = false;
            string pending = null;
            using (var input = new StringReader(text))
            {
                string line;
                while ((line = input.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                    if (line == "{")
                    {
                        if (pending == null) return false;
                        if (depth == 0) { part = pending == "PART"; uid = false; }
                        pending = null;
                        depth++;
                        continue;
                    }
                    if (pending != null) return false;
                    if (line == "}")
                    {
                        if (depth == 0 || (depth == 1 && part && !uid)) return false;
                        if (--depth == 0) part = false;
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (eq < 0) { pending = line; continue; }
                    string field = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    if (depth == 0 && field == "pid")
                    {
                        if (pid || !Guid.TryParse(value, out var id) || id != key) return false;
                        pid = true;
                    }
                    if (part && depth == 1 && field == "uid")
                    {
                        if (uid || !Id(value, out var flight)) return false;
                        uid = true;
                        ids.Add(flight);
                    }
                    if (part && depth == 2 && field == "state" &&
                        (value.StartsWith("Acquire", StringComparison.Ordinal) || value == "Disengage"))
                        transient = true;
                }
            }
            return pid && depth == 0 && pending == null && ids.Count > 0;
        }

        private static bool Complete(HashSet<uint> scope, Dictionary<Guid, byte[]> records)
        {
            if (records.Count < 1 || records.Count > 2) return false;
            var remaining = new HashSet<uint>(scope);
            foreach (var record in records)
            {
                if (!Inspect(record.Key, record.Value, out var ids, out var transient) ||
                    transient || ids.Count > remaining.Count) return false;
                foreach (uint id in ids) if (!remaining.Remove(id)) return false;
            }
            return remaining.Count == 0;
        }

        private static byte[] Encode(Dictionary<Guid, byte[]> records)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Utf8, true))
            {
                writer.Write(Magic);
                writer.Write(records.Count);
                foreach (var item in records.OrderBy(e => e.Key))
                {
                    writer.Write(item.Key.ToByteArray());
                    writer.Write(item.Value.Length);
                    writer.Write(item.Value);
                }
                writer.Flush();
                using (var hash = SHA256.Create())
                    writer.Write(hash.ComputeHash(stream.GetBuffer(), 0, (int)stream.Length));
                return stream.ToArray();
            }
        }

        private static Dictionary<Guid, byte[]> Decode(byte[] bytes)
        {
            int size = bytes.Length - DigestSize;
            if (size < 8) throw Invalid();
            using (var hash = SHA256.Create())
                if (!hash.ComputeHash(bytes, 0, size).SequenceEqual(bytes.Skip(size))) throw Invalid();

            using (var stream = new MemoryStream(bytes, 0, size, false))
            using (var reader = new BinaryReader(stream))
            {
                if (reader.ReadInt32() != Magic) throw Invalid();
                int count = reader.ReadInt32();
                if (count < 1 || count > 2) throw Invalid();
                var records = new Dictionary<Guid, byte[]>();
                for (int i = 0; i < count; ++i)
                {
                    if (size - stream.Position < 20) throw Invalid();
                    var id = new Guid(reader.ReadBytes(16));
                    int length = reader.ReadInt32();
                    if (length <= 0 || length > MaxRecord || size - stream.Position < length ||
                        records.ContainsKey(id)) throw Invalid();
                    records.Add(id, reader.ReadBytes(length));
                }
                if (stream.Position != size) throw Invalid();
                return records;
            }
        }

        private static void Publish(string path, byte[] bytes, Action<string> fault)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            // Never recover from a .tmp file, even if it happens to be complete.
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                int split = bytes.Length / 2;
                stream.Write(bytes, 0, split);
                fault?.Invoke("partial");
                stream.Write(bytes, split, bytes.Length - split);
                stream.Flush(true);
            }
            fault?.Invoke("flushed");
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
    }
}
