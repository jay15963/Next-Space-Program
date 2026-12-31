using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Status = Nsp.Server.FleetLedger.Status;
using Store = Nsp.Server.FleetLedger.Store;
using Parts = System.Collections.Generic.Dictionary<System.Guid, uint[]>;
using Inputs = System.Collections.Generic.Dictionary<System.Guid, long>;

public static partial class FleetLedgerTests
{
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    private static Action<string> Cut(string at) => stage => {
        if (at == stage) throw new OperationCanceledException(at);
    };

    private static void Durability(string folder)
    {
        var file = Path.Combine(folder, "ordered.bin");
        var baseline = Stack();
        baseline.Add(C, Range(51,1));
        baseline.Add(D, Range(52,2));
        var extra = new Parts { { D, Range(51,3) } };
        using (var f = Store.Create(file, Session, Gen, baseline))
        {
            baseline[A][0] = 0;
            Expect(f.Confirm(Session, Gen, Id(11), One(A,0), Split()), Status.Committed, 1);
            Expect(f.Confirm(Session, Gen, Id(12), new Inputs { { D,0 }, { C,0 } }, extra), Status.Committed, 2);
            Throws<IOException>(() => Store.Open(file, Session, Gen).Dispose());
        }
        Throws<IOException>(() => Store.Create(file, Session, Gen, Stack()).Dispose());
        Throws<InvalidDataException>(() => Store.Open(file, Id(90), Gen).Dispose());
        Throws<InvalidDataException>(() => Store.Open(file, Session, Gen+1).Dispose());
        using (var f = Store.Open(file, Session, Gen))
        {
            var s = f.Read();
            Check(s.Revision == 2 && s.Versions[A] == 1 && s.Versions[B] == 1 && s.Versions[D] == 2 &&
                  s.Parts.Count == 3 && s.Parts[A].SequenceEqual(Range(1,5)) &&
                  s.Parts[B].SequenceEqual(Range(6,12)) && s.Parts[D].SequenceEqual(Range(51,3)), "Wrong restored groups");
            var before = File.ReadAllBytes(file);
            Expect(f.Confirm(Session, Gen, Id(11), One(A,0), Split(), fault:Cut("partial")), Status.Replay, 1);
            Expect(f.Confirm(Session, Gen, Id(11), One(A,1), Split()), Status.Conflict);
            Expect(f.Confirm(Session, Gen, Id(13), One(A,0), Split()), Status.Stale);
            Check(before.SequenceEqual(File.ReadAllBytes(file)), "Rejected operation rewrote the file");
            Expect(f.Confirm(Session, Gen, Id(14), new Inputs { { A,1 }, { B,1 } }, Stack()), Status.Committed, 3);
        }
        using (var f = Store.Open(file, Session, Gen))
        {
            var s = f.Read();
            Check(s.Revision == 3 && s.Parts.Count == 2 && s.Parts[A].SequenceEqual(Range(1,17)) &&
                  s.Versions[A] == 3 && s.Versions[D] == 2, "Revision after restart");
            Expect(f.Confirm(Session, Gen, Id(11), One(A,0), Split()), Status.Replay, 1);
        }
    }

    private static void Interruptions(string folder)
    {
        foreach (string point in new[] { "partial", "flushed", "published" })
        {
            var file = Path.Combine(folder, point + ".bin");
            bool published = point == "published";
            Throws<OperationCanceledException>(() => Store.Create(file, Session, Gen, Stack(), Cut(point)).Dispose());
            if (!published)
            {
                Throws<FileNotFoundException>(() => Store.Open(file, Session, Gen).Dispose());
                Store.Create(file, Session, Gen, Stack()).Dispose();
            }
            var merge = new Inputs { { B,1 }, { A,1 } };
            using (var f = Store.Open(file, Session, Gen))
            {
                Check(f.Read().Revision == 0, "Unexpected initial revision");
                int calls = 0;
                Expect(f.Confirm(Session, Gen, Id(11), One(A,0), Split(), (id,p) => ++calls < 2), Status.PrepareFailed);
                Expect(f.Confirm(Session, Gen, Id(11), One(A,0), Split()), Status.Committed, 1);
                Throws<OperationCanceledException>(() => f.Confirm(Session, Gen, Id(12), merge, Stack(), fault:Cut(point)));
                Throws<InvalidOperationException>(() => f.Read());
                Throws<InvalidOperationException>(() => f.Confirm(Session, Gen, Id(13), One(A,2), Split()));
            }
            using (var f = Store.Open(file, Session, Gen))
            {
                var s = f.Read();
                Check(s.Revision == (published ? 2 : 1) && s.Parts.Count == (published ? 1 : 2), "Wrong interrupted revision");
                Check(s.Parts.Values.SelectMany(ids => ids).OrderBy(id => id).SequenceEqual(Range(1,17)), "Lost parts");
                Expect(f.Confirm(Session, Gen, Id(11), One(A,0), Split()), Status.Replay, 1);
                Expect(f.Confirm(Session, Gen, Id(12), merge, Stack()), published ? Status.Replay : Status.Committed, 2);
            }
            using (var f = Store.Open(file, Session, Gen))
                Expect(f.Confirm(Session, Gen, Id(12), merge, Stack()), Status.Replay, 2);
        }
    }

    // Recompute integrity for malformed but complete records to test the parser
    // and replay checks independently of damage to the outer checksum.
    private static byte[] Signed(byte[] body)
    {
        using (var hash = SHA256.Create()) return body.Concat(hash.ComputeHash(body)).ToArray();
    }

    private static void Corruption(string folder)
    {
        var file = Path.Combine(folder, "invalid.bin");
        using (var f = Store.Create(file, Session, Gen, Stack()))
            Expect(f.Confirm(Session, Gen, Id(11), One(A,0), Split()), Status.Committed, 1);
        var original = File.ReadAllBytes(file);
        var body = original.Take(original.Length-32).ToArray();
        var badHash = (byte[])original.Clone();
        badHash[0] ^= 1;
        Action<byte[]> reject = bytes => {
            File.WriteAllBytes(file, bytes);
            Throws<InvalidDataException>(() => Store.Open(file, Session, Gen).Dispose());
            Check(File.ReadAllBytes(file).SequenceEqual(bytes), "Corrupt bytes modified during read");
        };
        reject(badHash);
        reject(original.Take(original.Length/2).ToArray());
        reject(Signed(body.Take(body.Length-1).ToArray()));
        reject(Signed(body.Concat(new byte[] { 5 }).ToArray()));
        // Header: magic, version, session, generation, revision, vessel count.
        // Initial ship: GUID, count, 17 parts. Then operation GUID and revision.
        foreach (int offset in new[] { 0, 4, 32, 40, 60, 148, 176, body.Length-4 })
        {
            var changed = (byte[])body.Clone();
            Array.Copy(BitConverter.GetBytes(int.MaxValue), 0, changed, offset, 4);
            reject(Signed(changed));
        }
        using (var f = new FileStream(file, FileMode.Create, FileAccess.Write)) f.SetLength(8*1024*1024+1);
        Throws<InvalidDataException>(() => Store.Open(file, Session, Gen).Dispose());
    }

    public static int RunStore(string output)
    {
        var folder = Directory.CreateDirectory(Path.Combine(output, "fleet-" + Guid.NewGuid().ToString("N"))).FullName;
        var cases = new Action<string>[] { Durability, Interruptions, Corruption };
        foreach (var test in cases)
        {
            test(folder);
            Console.WriteLine("OK " + test.Method.Name);
        }
        return cases.Length;
    }
}
