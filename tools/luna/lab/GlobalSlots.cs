using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Nsp.Server
{
    // The caller holds the server's world/backup lock during F5 and calls
    // ApplyPending before Luna creates Universe or opens any of its files.
    public static class GlobalSlots
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static string NewId() => Guid.NewGuid().ToString("N");
        private static void Require(bool condition)
        {
            if (!condition) throw new InvalidDataException("Invalid NSP global save or restore state");
        }

        // Do not follow junctions, including ones above the lab tree.
        // Missing is distinct from unreadable. Never turn an I/O error into
        // permission to start a different universe.
        private static bool Exists(string path, bool directory)
        {
            FileAttributes flags;
            try { flags = File.GetAttributes(path); }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            Require((flags & FileAttributes.ReparsePoint) == 0 &&
                ((flags & FileAttributes.Directory) != 0) == directory);
            return true;
        }

        private static string Root(string universe)
        {
            var live = new DirectoryInfo(Path.GetFullPath(universe));
            Require(live.Parent != null && live.Name.Equals("Universe", StringComparison.OrdinalIgnoreCase));
            for (var p = live.Parent; p != null; p = p.Parent) Require(Exists(p.FullName, true));
            string root = Path.Combine(live.Parent.FullName, "NspSaves");
            Exists(root, true);
            return root;
        }

        private static FileStream Enter(string root)
        {
            Directory.CreateDirectory(root);
            string file = Path.Combine(root, "slot.lock");
            Exists(file, false);
            return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }

        private static void Publish(string path, string text, bool replace = false)
        {
            Exists(path, false);
            string temp = path + "." + NewId();
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(Utf8.GetBytes(text));
                file.Flush(true);
            }
            File.Move(temp, path, replace);
        }

        private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(text)));

        // A manifest is compared as a whole. No path is ever read back from
        // it. Only enumerate the directory, with exact names and empty dirs.
        private static string Tree(string source, string profile, string copy = null)
        {
            Require(!string.IsNullOrWhiteSpace(profile) && Exists(source, true));
            string clock = Path.Combine(source, "NSP-Clock.txt");
            Require(Exists(clock, false) && new FileInfo(clock).Length > 0);
            if (copy != null)
            {
                Require(!Exists(copy, true));
                Directory.CreateDirectory(copy);
            }
            var manifest = new StringBuilder("NSP-Sandbox-1 ").Append(Convert.ToBase64String(Utf8.GetBytes(profile))).Append('\n');
            using var sha = SHA256.Create();
            Visit(source, copy);
            return manifest.ToString();

            void Visit(string dir, string dst)
            {
                foreach (var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos().OrderBy(x => x.Name, StringComparer.Ordinal))
                {
                    Require(entry.Name != "." && entry.Name != ".." && !entry.Name.EndsWith('.') && !entry.Name.EndsWith(' ') &&
                        entry.Name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !entry.Name.Contains('\\'));
                    bool folder = entry is DirectoryInfo;
                    Require(Exists(entry.FullName, folder));
                    string name = Path.GetRelativePath(source, entry.FullName).Replace('\\', '/');
                    string to = dst == null ? null : Path.Combine(dst, entry.Name);
                    if (folder)
                    {
                        manifest.Append("D ").Append(name).Append('\n');
                        if (to != null) Directory.CreateDirectory(to);
                        Visit(entry.FullName, to);
                        continue;
                    }
                    using var input = File.OpenRead(entry.FullName);
                    if (to != null)
                    {
                        using var output = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                        input.CopyTo(output);
                        output.Flush(true);
                        input.Position = 0;
                    }
                    manifest.Append("F ").Append(Convert.ToHexString(sha.ComputeHash(input))).Append(' ')
                        .Append(name).Append('\n');
                }
            }
        }

        private static string[] Read(string file, int fields)
        {
            Require(Exists(file, false) && new FileInfo(file).Length <= 150);
            var parts = File.ReadAllText(file, Utf8).Split('|');
            Require(parts.Length == fields && Guid.TryParseExact(parts[0], "N", out var id) &&
                id.ToString("N") == parts[0] && parts[1].Length == 64 &&
                (fields == 2 || (Guid.TryParseExact(parts[2], "N", out var op) && op.ToString("N") == parts[2])));
            return parts;
        }

        private static string Verify(string root, string[] slot, string profile)
        {
            string dir = Path.Combine(root, slot[0]);
            Require(Exists(dir, true));
            string manifest = Path.Combine(dir, "manifest.txt");
            Require(Exists(manifest, false));
            string src = Path.Combine(dir, "Universe");
            string actual = Tree(src, profile);
            Require(Hash(actual) == slot[1] && File.ReadAllText(manifest, Utf8) == actual);
            return src;
        }

        public static bool HasPending(string universe) => Exists(Path.Combine(Root(universe), "pending.txt"), false);

        public static string Save(string universe, string profile) => Save(universe, profile, null);
        internal static string Save(string universe, string profile, Action<string> fault)
        {
            string root = Root(universe);
            using var guard = Enter(root);
            Require(!HasPending(universe));
            string id = NewId();
            string dir = Path.Combine(root, id);
            Require(!Exists(dir, true));
            Directory.CreateDirectory(dir);
            string copy = Path.Combine(dir, "Universe");
            string manifest = Tree(universe, profile, copy);
            Publish(Path.Combine(dir, "manifest.txt"), manifest);
            string digest = Hash(manifest);
            Verify(root, new[] { id, digest }, profile);
            Require(Tree(universe, profile) == manifest);
            fault?.Invoke("before-publish");
            // Existing generations remain immutable, including the previous F5.
            Publish(Path.Combine(root, "current.txt"), id + "|" + digest, true);
            return id;
        }

        public static string Schedule(string universe, string profile, Action<string> validate = null)
        {
            string root = Root(universe);
            using var guard = Enter(root);
            Require(!HasPending(universe) && Exists(universe, true));
            var slot = Read(Path.Combine(root, "current.txt"), 2);
            var source = Verify(root, slot, profile);
            validate?.Invoke(source);
            Publish(Path.Combine(root, "pending.txt"), string.Join("|", slot) + "|" + NewId());
            return slot[0];
        }

        public static bool ApplyPending(string universe, string profile) => ApplyPending(universe, profile, null);
        internal static bool ApplyPending(string universe, string profile, Action<string> fault)
        {
            if (!HasPending(universe)) return false;
            string root = Root(universe);
            using var guard = Enter(root);
            string pending = Path.Combine(root, "pending.txt");
            var slot = Read(pending, 3);
            Require(Read(Path.Combine(root, "current.txt"), 2).SequenceEqual(slot.Take(2)));
            string src = Verify(root, slot, profile);
            string before = Path.Combine(root, "before-" + slot[2]);
            string stage = Path.Combine(root, "staged-" + slot[2]);
            if (!Exists(before, true))
            {
                Require(Exists(universe, true));
                // A crash while copying cannot affect the live tree. Leave an
                // incomplete stage for inspection and use fresh files on retry.
                if (Exists(stage, true)) Directory.Move(stage, Path.Combine(root, "partial-" + NewId()));
                Tree(src, profile, stage);
                Require(Hash(Tree(stage, profile)) == slot[1]);
                fault?.Invoke("staged");
                Directory.Move(universe, before);
                fault?.Invoke("archived");
            }
            // At most one path is live after the first rename. An unrelated
            // new Universe is never merged with, deleted or silently replaced.
            if (Exists(stage, true))
            {
                Require(!Exists(universe, true) && Hash(Tree(stage, profile)) == slot[1]);
                Directory.Move(stage, universe);
                fault?.Invoke("installed");
            }
            Require(Hash(Tree(universe, profile)) == slot[1]);
            File.Move(pending, Path.Combine(root, "applied-" + slot[2] + ".txt"));
            return true;
        }
    }
}
