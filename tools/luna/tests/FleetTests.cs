// Standalone tests for the T04 laboratory. Compile with NspFleet.cs only.
using System;
using System.Collections.Generic;
using System.Linq;
using Fleet = LmpClient.Systems.VesselProtoSys.NspFleet<string>;

public static class FleetTests
{
    private static readonly Guid Parent = new Guid("00000000-0000-0000-0000-000000000001");
    private static readonly Guid Child = new Guid("00000000-0000-0000-0000-000000000002");
    private static readonly Guid Other = new Guid("00000000-0000-0000-0000-000000000003");
    private static readonly uint[] All = { 1, 2, 3, 4, 5, 6 };
    private static readonly uint[] Left = { 1, 2, 3 };
    private static readonly uint[] Right = { 4, 5, 6 };

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void Hold(Fleet.Snapshot[] batch, string message)
    {
        Check(batch == null, message);
    }

    private static void Apply(Fleet f, Fleet.Snapshot[] batch, int count, int changed)
    {
        Check(batch != null && batch.Length == count, "Missing complete partition");
        Check(batch.Select(p => p.Id).Distinct().Count() == count, "Repeated vessel");
        Check(batch.SelectMany(p => p.Parts).OrderBy(id => id).SequenceEqual(All), "Part loss or duplication");
        Check(batch.Count(f.Changed) == changed, "Unexpected changes");
        f.Commit(batch);
        Check(!batch.Any(f.Changed), "Committed snapshot still marked changed");
    }

    private static Fleet Joined()
    {
        var f = new Fleet(All);
        Apply(f, f.Stage(Parent, All, 10, "initial"), 1, 1);
        return f;
    }

    private static void Order(bool childFirst)
    {
        var f = Joined();
        var first = childFirst ? Child : Parent;
        var last = childFirst ? Parent : Child;
        var a = childFirst ? Right : Left;
        var b = childFirst ? Left : Right;
        Hold(f.Stage(first, a, 13, "current"), "Published only the first half");
        Hold(f.Stage(first, a, 13, "current"), "Published duplicate half");
        Hold(f.Stage(first, a, 11, "obsolete"), "Accepted older replacement");
        Hold(f.Stage(last, b, 9, "pre-epoch"), "Used stale complement");
        var batch = f.Stage(last, b, 12, "complement");
        Apply(f, batch, 2, 2);
        Check(batch.Single(p => p.Id == first).Payload == "current", "Replaced newer payload");
        Hold(f.Stage(last, b, 12, "replay"), "Accepted replay");
        Hold(f.Stage(Parent, All, 13, "old merge"), "Rolled back split");
        Hold(f.Stage(Other, Right, 15, "unexpected"), "Swapped child without a merge");
        Check(f.OldSplit(14, Child) && f.OldSplit(13, Other), "Duplicate split not blocked");
        Apply(f, f.Stage(Child, new uint[] { 6, 5, 4 }, 16, "ready"), 2, 1);
        Hold(f.Stage(Other, All, 17, "stranger"), "Accepted unrelated merged identity");
        Apply(f, f.Stage(Parent, All, 18, "merged"), 1, 1);
        Hold(f.Stage(Child, Right, 19, "resurrect"), "Retired child resurrected");
        Hold(f.Stage(Parent, Left, 17, "late split"), "Stale parent half escaped");
        Check(f.OldSplit(19, Child) && !f.OldSplit(19, Other), "Wrong child retirement");
        Hold(f.Stage(Other, Right, 20, "next"), "Reused stale parent half");
        Apply(f, f.Stage(Parent, Left, 21, "next parent"), 2, 2);
        Apply(f, f.Stage(Other, All, 22, "other survives"), 1, 1);
        Check(f.OldSplit(23, Parent), "Absorbed parent not retired");
    }

    private static void InvalidPackets()
    {
        var f = Joined();
        foreach (var ids in new[] { new uint[0], new uint[] { 1, 1, 3 },
            new uint[] { 4, 5, 7 }, new uint[] { 0, 1, 2 }, new uint[] { 1, 2, 3, 4, 5, 5 } })
            Hold(f.Stage(Parent, ids, 99, "bad"), "Accepted invalid composition");
        foreach (double t in new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity, -1 })
            Hold(f.Stage(Child, Right, t, "bad"), "Accepted invalid time");
        Hold(f.Stage(Guid.Empty, Right, 99, "bad"), "Accepted missing identity");
        Hold(f.Stage(Parent, Left, 12, "left"), "Published incomplete parent");
        Hold(f.Stage(Child, new uint[] { 3, 4, 5 }, 13, "overlap"), "Published overlapping halves");
        Apply(f, f.Stage(Child, Right, 14, "fixed"), 2, 2);
    }

    private static void Bootstrap()
    {
        var f = new Fleet(All);
        Hold(f.Stage(Child, Right, 0, "sync child"), "Incomplete initial sync");
        Apply(f, f.Stage(Parent, Left, 0, "sync parent"), 2, 2);
        Hold(f.Stage(Parent, All, 0, "old"), "Zero-time replay");
        Apply(f, f.Stage(Parent, All, 1, "joined"), 1, 1);
    }

    private static void Orphan()
    {
        var f = Joined();
        Hold(f.Stage(Other, Right, 11, "orphan"), "Unknown half exposed");
        Hold(f.Stage(Child, Right, 12, "actual"), "Two identical halves published");
        var pair = f.Stage(Parent, Left, 13, "parent");
        Apply(f, pair, 2, 2);
        Check(pair.Any(s => s.Id == Child), "Orphan replaced newer child");
    }

    private static uint[] Parts(int n) => Enumerable.Range(0, n).Select(i => uint.MaxValue - (uint)i).ToArray();

    private static void Asymmetric(int a, int b, bool childFirst)
    {
        var all = Parts(a+b);
        var f = new Fleet(all);
        var left = all.Take(a).ToArray();
        var right = all.Skip(a).ToArray();
        var original = new HashSet<uint>(all);
        void Publish(Fleet.Snapshot[] batch, int count)
        {
            Check(batch != null && batch.Length == count, "expected " + count + " vessels");
            var items = batch.SelectMany(s => s.Parts).ToArray();
            Check(items.Length == all.Length && original.SetEquals(items), "invalid union");
            f.Commit(batch);
        }

        Publish(f.Stage(Parent, all, 0, "bootstrap"), 1);
        var id = childFirst ? Child : Parent;
        var other = childFirst ? Parent : Child;
        var first = (uint[])(childFirst ? right : left).Clone();
        var last = childFirst ? left : right;
        Hold(f.Stage(id, first, 2, "first", true), "half escaped");
        first[0] = 0; // external mutation of the packet must not corrupt a staged snapshot
        Hold(f.Stage(other, last, 0, "old"), "pre-split packet");
        var pair = f.Stage(other, last, 2, "second");
        Publish(pair, 2);
        Check(pair.Single(s => s.Id == id).ForceReload, "held reload flag lost");
        Hold(f.Stage(id, childFirst ? right : left, 2, "duplicate"), "replayed half");
        Publish(f.Stage(Child, right.Reverse().ToArray(), 3, "update"), 2);
        Hold(f.Stage(Parent, all, 3, "old merge"), "replayed merge");
        Publish(f.Stage(Child, all, 4, "merge"), 1);
        Hold(f.Stage(Parent, left, 5, "retired"), "retired vessel resurrected");
        Hold(f.Stage(Child, right, 5, "again"), "next split incomplete");
        Publish(f.Stage(Other, left, 6, "next"), 2);
    }

    private static void Incomplete()
    {
        var f = Joined();
        Hold(f.Stage(Parent, new uint[]{1,2}, 11, "first"), "published two");
        Hold(f.Stage(Child, Right, 12, "missing"), "disjoint but missing a part");
        Hold(f.Stage(Child, new uint[]{2,3,4,5}, 13, "bad"), "overlap with correct total");
        Apply(f, f.Stage(Child, new uint[]{3,4,5,6}, 14, "fixed"), 2, 2);
    }

    private static void Scope()
    {
        foreach (var list in new[]{null, Array.Empty<uint>(), new uint[]{1}, new uint[]{1,1},
                new uint[]{1,2,0}, Parts(Fleet.MaxParts + 1)})
        {
            try { new Fleet(list); }
            catch (ArgumentException) { continue; }
            throw new Exception("accepted invalid scope");
        }
    }

    private static int failures;
    private static void Run(string label, Action test)
    {
        try { test(); Console.WriteLine("PASS " + label); }
        catch (Exception ex) { failures++; Console.Error.WriteLine("FAIL " + label + " " + ex.Message); }
    }

    public static int Main()
    {
        failures = 0;
        Run("Bounds", Scope);
        Run("ExactUnion", Incomplete);
        Run("VariableSizes", () => {
            foreach(var p in new[]{ (1,1), (1,18), (5,12), (13,4), (37,212), (9,4097), (65535,1) })
                foreach (var childFirst in new[]{false,true}) Asymmetric(p.Item1,p.Item2,childFirst);
        });
        Run("ParentFirst", () => Order(false));
        Run("ChildFirst", () => Order(true));
        Run("InvalidPackets", InvalidPackets);
        Run("Bootstrap", Bootstrap);
        Run("Orphan", Orphan);
        Run("NullParts", () => Hold(Joined().Stage(Parent, null, 12, "bad"), "Accepted null parts"));
        return failures == 0 ? 0 : 1;
    }
}
