// Compile together with VesselCheckpoint.cs. All test universes are newly created.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Nsp.Server;

public static class CheckpointTests
{
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();
    private static readonly Guid Asteroid = Guid.NewGuid();
    private const string Baseline = "1.2.3.4.5.6";
    private const string Scope = "NSP-Parts.txt";
    private const string Snapshot = "NSP-Checkpoint.bin";
    private static string root;

    private sealed class Interrupted : Exception { }

    private static string Case()
    {
        string dir = Path.Combine(root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Vessels"));
        File.WriteAllText(Path.Combine(dir, Scope), Baseline);
        return dir;
    }

    private static string FileOf(string dir, Guid id)
    {
        return Path.Combine(dir, "Vessels", id.ToString("D") + ".txt");
    }

    private static byte[] Ship(Guid pid, string ids, string state = "Ready")
    {
        var text = new StringBuilder("pid = " + pid.ToString("N") + "\n");
        foreach (var id in ids.Split('.'))
        {
            text.Append("PART\n{\n uid = " + id +
                        "\n MODULE\n {\n uid = 99\n state = " + state + "\n }\n}\n");
        }
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    private static Dictionary<Guid, byte[]> Parts(bool joined)
    {
        var result = new Dictionary<Guid, byte[]>
        {
            { Asteroid, Ship(Asteroid, "98") },
            { First, Ship(First, joined ? Baseline : "1.2.3", joined ? "PreAttached" : "Ready") }
        };
        if (!joined) result.Add(Second, Ship(Second, "4.5.6"));
        return result;
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    private static Action<string> Fail(string where)
    {
        return point => { if (point == where) throw new Interrupted(); };
    }

    private static void Verify(string dir, bool joined)
    {
        Check(VesselCheckpoint.Restore(dir), "restore unavailable");
        var expected = Parts(joined);
        Check(Directory.GetFiles(Path.Combine(dir, "Vessels"), "*.txt").Length == expected.Count,
              "wrong vessel count");
        foreach (var item in expected)
            Check(File.ReadAllBytes(FileOf(dir, item.Key)).SequenceEqual(item.Value), "incorrect bytes");
    }

    private static void SaveInterruption()
    {
        foreach (string at in new[] { "partial", "flushed", "committed" })
        foreach (bool joined in new[] { false, true })
        {
            var dir = Case();
            File.WriteAllBytes(FileOf(dir, Asteroid), Ship(Asteroid, "98"));
            VesselCheckpoint.Save(dir, Parts(!joined));
            Throws<Interrupted>(() => VesselCheckpoint.Save(dir, Parts(joined), Fail(at)));
            Verify(dir, at == "committed" ? joined : !joined);
        }
    }

    private static void RestoreInterruption()
    {
        foreach (string at in new[] { "partial", "flushed", "projected", "retired" })
        foreach (bool joined in new[] { false, true })
        {
            if (at == "retired" && !joined) continue;
            var dir = Case();
            foreach (var item in Parts(!joined)) File.WriteAllBytes(FileOf(dir, item.Key), item.Value);
            VesselCheckpoint.Save(dir, Parts(joined));
            Throws<Interrupted>(() => VesselCheckpoint.Restore(dir, Fail(at)));
            Verify(dir, joined);
            Verify(dir, joined);
        }
    }

    private static void MissingOrCorrupt()
    {
        string dir = Case();
        string checkpoint = Path.Combine(dir, Snapshot);
        Check(!VesselCheckpoint.Restore(dir), "empty universe should not restore");
        Throws<Interrupted>(() => VesselCheckpoint.Save(dir, Parts(true), Fail("flushed")));
        Check(!VesselCheckpoint.Restore(dir), "uncommitted first snapshot was used");
        VesselCheckpoint.Save(dir, Parts(true));
        byte[] saved = File.ReadAllBytes(checkpoint);
        byte[] old = Ship(First, "1.2.3");
        File.WriteAllBytes(FileOf(dir, First), old);
        foreach (var bad in new[] { saved.Take(saved.Length - 1).ToArray(), new byte[0], saved.ToArray() })
        {
            if (bad.Length == saved.Length) bad[12] ^= 1;
            File.WriteAllBytes(checkpoint, bad);
            Throws<InvalidDataException>(() => VesselCheckpoint.Restore(dir));
            Check(old.SequenceEqual(File.ReadAllBytes(FileOf(dir, First))), "mutated before validation");
        }
        File.WriteAllBytes(checkpoint, saved);
        File.WriteAllText(Path.Combine(dir, Scope), "1.2.3.4.5.7");
        Throws<InvalidDataException>(() => VesselCheckpoint.Restore(dir));
        File.WriteAllText(Path.Combine(dir, Scope), "1.2.3.4.5.5");
        Throws<InvalidDataException>(() => VesselCheckpoint.Restore(dir));
        File.Move(Path.Combine(dir, Scope), Path.Combine(dir, Scope + ".off"));
        VesselCheckpoint.Save(dir, Parts(false));
        Check(!VesselCheckpoint.Restore(dir), "cannot restore without explicit scope");
        Check(saved.SequenceEqual(File.ReadAllBytes(checkpoint)), "save ignored opt-in");
    }

    private static void RejectPartialAndRepeated()
    {
        string dir = Case();
        VesselCheckpoint.Save(dir, Parts(true));
        string checkpoint = Path.Combine(dir, Snapshot);
        var old = File.ReadAllBytes(checkpoint);
        var candidates = new List<Dictionary<Guid, byte[]>> {
            new Dictionary<Guid, byte[]>(),
            new Dictionary<Guid, byte[]> { { First, Ship(First, "1.2.3") } }
        };
        foreach (byte[] bad in new[] {
            Ship(First, "1.2.2"), Ship(First, "1.2.4"), Ship(First, "1.2.77"),
            Ship(First, "1.2.3.4"), Ship(First, "1.2.3", "Acquire (dockee)"),
            Ship(First, "1.2.3", "Disengage"), Ship(Second, "1.2.3"),
            Ship(First, "1.2.3").Take(60).ToArray(), new byte[0]
        })
        {
            var input = Parts(false);
            input[First] = bad;
            candidates.Add(input);
        }
        foreach (var input in candidates)
        {
            VesselCheckpoint.Save(dir, input);
            Check(File.ReadAllBytes(checkpoint).SequenceEqual(old), "inconsistent photo committed");
        }
    }

    private static void StockFailureWindow()
    {
        string dir = Case();
        // The original server removed the weak ship but did not save the merged one yet.
        VesselCheckpoint.Save(dir, Parts(false));
        File.WriteAllBytes(FileOf(dir, Asteroid), Ship(Asteroid, "98"));
        File.WriteAllBytes(FileOf(dir, First), Ship(First, "1.2.3"));
        Verify(dir, false);
        // A later checkpoint committed the union, but the text file was truncated.
        VesselCheckpoint.Save(dir, Parts(true));
        File.WriteAllBytes(FileOf(dir, First), new byte[0]);
        Verify(dir, true);
        // A valid but unrelated ship at a target path must be left alone.
        byte[] conflict = Ship(First, "70");
        File.WriteAllBytes(FileOf(dir, First), conflict);
        Throws<InvalidDataException>(() => VesselCheckpoint.Restore(dir));
        Check(File.ReadAllBytes(FileOf(dir, First)).SequenceEqual(conflict), "overwrote unrelated ship");
    }

    private static void VariableGroups()
    {
        // Non-consecutive IDs, different port sizes, either dominant vessel.
        foreach (var size in new[] { (1,1), (1,5), (4,2), (5,12), (73,2), (257,1031), (1,65535) })
        {
            var dir = Case();
            var ids = Enumerable.Range(0,size.Item1+size.Item2).Select(i=>uint.MaxValue-(uint)i*3).ToArray();
            File.WriteAllText(Path.Combine(dir,Scope),string.Join(".",ids.Reverse()));
            var left = Ship(First,string.Join(".",ids.Take(size.Item1)));
            var right = Ship(Second,string.Join(".",ids.Skip(size.Item1)));
            var unrelated = Ship(Asteroid,"8");
            File.WriteAllBytes(FileOf(dir,Asteroid),unrelated);
            var pair = new Dictionary<Guid,byte[]> { { Second,right }, { First,left }, { Asteroid,unrelated } };
            VesselCheckpoint.Save(dir,pair);
            var split = File.ReadAllBytes(Path.Combine(dir,Snapshot));
            var group = VesselCheckpoint.ReadComposition(dir);
            Check(group.Count==2 && group[First].SequenceEqual(ids.Take(size.Item1)) &&
                group[Second].SequenceEqual(ids.Skip(size.Item1)), "invalid split "+size);
            Check(VesselCheckpoint.Restore(dir), "no initial projection");
            // A merged proto with the old child still visible must not replace the pair.
            var merged = Ship(Second,string.Join(".",ids));
            pair[Second]=merged;
            VesselCheckpoint.Save(dir,pair);
            Check(split.SequenceEqual(File.ReadAllBytes(Path.Combine(dir,Snapshot))), "overlap");
            pair.Remove(First);
            Throws<Interrupted>(()=>VesselCheckpoint.Save(dir,pair,Fail("flushed")));
            Check(split.SequenceEqual(File.ReadAllBytes(Path.Combine(dir,Snapshot))), "uncommitted union");
            VesselCheckpoint.Save(dir,pair);
            Throws<Interrupted>(()=>VesselCheckpoint.Restore(dir,Fail("projected")));
            Check(VesselCheckpoint.Restore(dir) && !File.Exists(FileOf(dir,First)) &&
                merged.SequenceEqual(File.ReadAllBytes(FileOf(dir,Second))), "dominant vessel or partial merge");
            pair[First]=left;
            pair[Second]=right;
            VesselCheckpoint.Save(dir,pair);
            Throws<Interrupted>(()=>VesselCheckpoint.Restore(dir,Fail("projected")));
            Check(VesselCheckpoint.Restore(dir) && right.SequenceEqual(File.ReadAllBytes(FileOf(dir,Second))) &&
                left.SequenceEqual(File.ReadAllBytes(FileOf(dir,First))) &&
                unrelated.SequenceEqual(File.ReadAllBytes(FileOf(dir,Asteroid))), "split lost data");
            Console.WriteLine($"PASS {size.Item1}+{size.Item2} -> {ids.Length} -> {size.Item1}+{size.Item2}");
        }
    }

    private static void ScopeLimits()
    {
        var dir=Case();
        string path=Path.Combine(dir,Scope);
        foreach (var invalid in new[] {"", "1", "0.2", "5.5", "1..2", "1.4294967296",
                string.Join(".",Enumerable.Range(1,65537))})
        {
            File.WriteAllText(path,invalid);
            Throws<InvalidDataException>(()=>VesselCheckpoint.Save(dir,Parts(true)));
            Check(!File.Exists(Path.Combine(dir,Snapshot)),"accepted invalid scope");
        }
        // A gap, an overlap, or a third nonempty output must not pass simply by size.
        File.WriteAllText(path,"1.2.3.4.5.6.7");
        var input=new Dictionary<Guid,byte[]> { { First,Ship(First,"1.2") } };
        foreach (string ids in new[]{"3.4.5.6","2.4.5.6.7","3.3.5.6.7","3.4.5.6.8"})
        {
            input[Second]=Ship(Second,ids);
            VesselCheckpoint.Save(dir,input);
            Check(!File.Exists(Path.Combine(dir,Snapshot)),"invalid set");
        }
        input[Second]=Ship(Second,"3.4.5.6");
        input[Asteroid]=Ship(Asteroid,"7");
        VesselCheckpoint.Save(dir,input);
        Check(!File.Exists(Path.Combine(dir,Snapshot)),"committed three outputs");
    }

    public static int Main(string[] args)
    {
        root = Path.Combine(args.Length == 0 ? Path.GetTempPath() : args[0],
                            "nsp-checkpoint-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (Action test in new Action[] { SaveInterruption, RestoreInterruption, MissingOrCorrupt,
                                                  RejectPartialAndRepeated, StockFailureWindow, VariableGroups, ScopeLimits })
            {
                test();
                Console.WriteLine("PASS " + test.Method.Name);
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
