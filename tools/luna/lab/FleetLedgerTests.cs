// T04.1 core only. Synthetic vessel IDs, no Luna/Unity, no I/O beyond the test report.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ledger = Nsp.Server.FleetLedger;
using Status = Nsp.Server.FleetLedger.Status;
using Parts = System.Collections.Generic.Dictionary<System.Guid, uint[]>;
using Inputs = System.Collections.Generic.Dictionary<System.Guid, long>;

public static partial class FleetLedgerTests
{
    private static Guid Id(int n) => new Guid(n, 0, 0, new byte[8]);
    private static readonly Guid Session = Id(100);
    private static readonly Guid A = Id(1), B = Id(2), C = Id(3), D = Id(4);
    private const long Gen = 7;
    private static uint[] Range(int start, int count) =>
        Enumerable.Range(start, count).Select(n => (uint)n).ToArray();
    private static Inputs One(Guid id, long v) => new Inputs { { id, v } };
    private static Parts Stack() => new Parts { { A, Range(1,17) } };
    private static Parts Split() => new Parts { { A, Range(1,5) }, { B, Range(6,12) } };
    private static Ledger Fresh() => new Ledger(Session, Gen, Stack());

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException(what);
    }

    private static void Expect(Ledger.Result result, Status code, long revision = 0)
    {
        Check(result.Code == code && result.Revision == revision,
              "Expected " + code + " @ " + revision + ", got " + result.Code + " @ " + result.Revision);
    }

    private static void State(Ledger ledger, long revision, Parts parts, Inputs versions)
    {
        var s = ledger.Read();
        Check(s.Revision == revision && s.Versions.Count == versions.Count &&
              s.Parts.Count == parts.Count && parts.Count == versions.Count, "Partial publication");
        foreach (var p in parts)
            Check(s.Versions[p.Key] == versions[p.Key] &&
                  s.Parts[p.Key].SequenceEqual(p.Value.OrderBy(x => x)), "Wrong parts or version");
    }

    private static void LegacySix()
    {
        var joined = new Parts { { A, Range(1,6) } };
        var halves = new Parts { { B, Range(4,3) }, { A, Range(1,3) } };
        var f = new Ledger(Session, Gen, joined);
        Expect(f.Confirm(Session, Gen, Id(11), One(A,0), halves), Status.Committed, 1);
        State(f, 1, halves, new Inputs { { A,1 }, { B,1 } });
        var merged = new Parts { { B, Range(1,6) } };
        Expect(f.Confirm(Session, Gen, Id(12), f.Read().Versions, merged), Status.Committed, 2);
        State(f, 2, merged, One(B,2));
    }

    private static void IndependentGroups()
    {
        var start = Stack();
        start.Add(C, Range(51,1));
        start.Add(D, Range(52,2));
        var f = new Ledger(Session, Gen, start);
        var dock = new Inputs { { D,0 }, { C,0 } };
        Expect(f.Confirm(Session, Gen, Id(11), One(A,0), Split()), Status.Committed, 1);
        // Prepared at revision zero. An unrelated group changed in the meantime.
        Expect(f.Confirm(Session, Gen, Id(12), dock, new Parts { { D, Range(51,3) } }), Status.Committed, 2);
        var now = Split();
        now.Add(D, Range(51,3));
        State(f, 2, now, new Inputs { { A,1 }, { B,1 }, { D,2 } });
        Expect(f.Confirm(Session, Gen, Id(13), new Inputs { { B,1 }, { A,1 } }, Stack()), Status.Committed, 3);
        var final = Stack();
        final.Add(D, Range(51,3));
        State(f, 3, final, new Inputs { { A,3 }, { D,2 } });
    }

    private static void ReplayAndGeneration()
    {
        var f = Fresh();
        var split = Id(11);
        Expect(f.Confirm(Session, Gen, split, One(A,0), Split()), Status.Committed, 1);
        var both = f.Read().Versions;
        Expect(f.Confirm(Session, Gen, Id(12), both, Stack()), Status.Committed, 2);
        var reverse = new Parts { { B,Range(6,12).Reverse().ToArray() }, { A,Range(1,5) } };
        Expect(f.Confirm(Session, Gen, split, One(A,0), reverse,
            (id,ids) => { throw new Exception("Repeated preparation"); }), Status.Replay, 1);
        Expect(f.Confirm(Session, Gen, split, One(A,2), Split()), Status.Conflict);
        Expect(f.Confirm(Session, Gen, split, One(A,0),
            new Parts { { A,Range(1,6) }, { B,Range(7,11) } }), Status.Conflict);
        Expect(f.Confirm(Session, Gen, Id(13), One(A,0), Split()), Status.Stale);
        Expect(f.Confirm(Session, Gen, Id(14), both, Stack()), Status.Stale);
        Expect(f.Confirm(Session, Gen, Id(15), One(A,3), Split()), Status.Stale);
        Expect(f.Confirm(Session, Gen-1, split, One(A,0), Split()), Status.WrongGeneration);
        Expect(f.Confirm(Id(99), Gen, split, One(A,0), Split()), Status.WrongGeneration);
        State(f, 2, Stack(), One(A,2));
        // A restored session may have the same IDs and revisions as an older one.
        var restored = new Ledger(Session, Gen+1, Stack());
        Expect(restored.Confirm(Session, Gen, split, One(A,0), Split()), Status.WrongGeneration);
        State(restored, 0, Stack(), One(A,0));
    }

    private static void InvalidCompositions()
    {
        foreach (var invalid in new Parts[] { null, new Parts(), new Parts { { Guid.Empty, Range(1,1) } },
            new Parts { { A, null } }, new Parts { { A, new uint[0] } }, new Parts { { A, new uint[] { 0 } } },
            new Parts { { A, Range(1,2) }, { B, Range(2,2) } } })
        {
            try { new Ledger(Session, Gen, invalid); }
            catch (ArgumentException) { continue; }
            throw new Exception("Invalid baseline accepted");
        }

        var f = Fresh();
        foreach (var invalid in new Parts[] {
            null, new Parts { { A, Range(1,5) } }, Stack(),
            new Parts { { A, Range(1,5) }, { B, Range(7,11) } },
            new Parts { { A, Range(1,5) }, { B, Range(6,13) } },
            new Parts { { A, Range(1,6) }, { B, Range(6,12) } },
            new Parts { { A, Range(1,16) }, { B, new uint[] { 17,17 } } },
            new Parts { { A, Range(1,17) }, { B, new uint[0] } },
            new Parts { { A, Range(1,17) }, { B, null } },
            new Parts { { A, Range(0,6) }, { B, Range(6,12) } },
            new Parts { { A, Range(1,5) }, { Guid.Empty, Range(6,12) } } })
            Expect(f.Confirm(Session, Gen, Id(11), One(A,0), invalid,
                (id,parts) => { throw new Exception("Invalid batch reached preparation"); }), Status.Invalid);
        Expect(f.Confirm(Session, Gen, Guid.Empty, One(A,0), Split()), Status.Invalid);
        Expect(f.Confirm(Session, Gen, Id(11), One(A,-1), Split()), Status.Invalid);
        State(f, 0, Stack(), One(A,0));
        var baseline = Stack();
        baseline.Add(B, Range(50,1));
        var other = new Ledger(Session, Gen, baseline);
        Expect(other.Confirm(Session, Gen, Id(11), One(A,0), Split()), Status.Conflict);
        State(other, 0, baseline, new Inputs { { A,0 }, { B,0 } });
    }

    private static void SecondLoadFailure()
    {
        var f = Fresh();
        var op = Id(11);
        int calls = 0;
        Expect(f.Confirm(Session, Gen, op, One(A,0), Split(), (id, parts) => {
            State(f, 0, Stack(), One(A,0));
            return ++calls != 2;
        }), Status.PrepareFailed);
        Check(calls == 2, "Second output was not attempted");
        State(f, 0, Stack(), One(A,0));
        calls = 0;
        bool interrupted = false;
        try
        {
            f.Confirm(Session, Gen, op, One(A,0), Split(), (id, parts) => {
                if (++calls == 2) throw new OperationCanceledException();
                return true;
            });
        }
        catch (OperationCanceledException) { interrupted = true; }
        Check(interrupted && calls == 2, "Second preparation did not throw");
        State(f, 0, Stack(), One(A,0));
        Expect(f.Confirm(Session, Gen, op, One(A,0), Split()), Status.Committed, 1);
        State(f, 1, Split(), new Inputs { { A,1 }, { B,1 } });
    }

    private static void DetachedSnapshots()
    {
        var baseline = Stack();
        var f = new Ledger(Session, Gen, baseline);
        baseline[A][0] = 98;
        var expected = One(A,0);
        var proposed = Split();
        Expect(f.Confirm(Session, Gen, Id(11), expected, proposed,
            (id, parts) => { parts[0] = 99; return true; }), Status.Committed, 1);
        expected[A] = 42;
        proposed[B][0] = 100;
        var view = f.Read();
        view.Parts[A][0] = 77;
        view.Parts.Remove(B);
        view.Versions.Clear();
        Expect(f.Confirm(Session, Gen, Id(11), One(A,0), Split()), Status.Replay, 1);
        State(f, 1, Split(), new Inputs { { A,1 }, { B,1 } });
    }

    private static void Contention()
    {
        var f = Fresh();
        var replies = new Ledger.Result[16];
        Parallel.For(0, replies.Length, i =>
            replies[i] = f.Confirm(Session, Gen, Id(11+i), One(A,0), Split()));
        Check(replies.Count(r => r.Code == Status.Committed) == 1 &&
              replies.Count(r => r.Code == Status.Stale) == 15, "Competing operations both committed");
        State(f, 1, Split(), new Inputs { { A,1 }, { B,1 } });
        Parallel.For(0, replies.Length, i =>
            replies[i] = f.Confirm(Session, Gen, Id(50), new Inputs { { A,1 }, { B,1 } }, Stack()));
        Check(replies.Count(r => r.Code == Status.Committed) == 1 &&
              replies.Count(r => r.Code == Status.Replay) == 15 && replies.All(r => r.Revision == 2),
              "Concurrent retries not idempotent");
        State(f, 2, Stack(), One(A,2));
    }

    public static int Run()
    {
        var tests = new Action[] { LegacySix, IndependentGroups, ReplayAndGeneration, InvalidCompositions,
            SecondLoadFailure, DetachedSnapshots, Contention };
        foreach (var test in tests)
        {
            test();
            Console.WriteLine("OK " + test.Method.Name);
        }
        return tests.Length;
    }
}
