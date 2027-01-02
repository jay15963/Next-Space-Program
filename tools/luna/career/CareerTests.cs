#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using static Nsp.Career.Operation;
using static Nsp.Career.Outcome;

namespace Nsp.Career;

internal static class CareerTests
{
    private static int checks;
    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        checks++;
    }

    private static void MustFail<T>(Action action, string label) where T:Exception
    {
        try { action(); }
        catch (T) { checks++; return; }
        throw new Exception(label);
    }

    public static void Main(string[] args)
    {
        var dir = Path.GetFullPath(args.Single());
        var file = Path.Combine(dir, CareerLedger.FileName);
        var a = new Agency("A", new[] { "Ana", "Alice" }, 500, 80, new[] { "start", "engine" });
        var b = new Agency("B", new[] { "Bob" }, 10, 0, new[] { "start" });
        MustFail<InvalidDataException>(() => CareerLedger.Create(dir, a, b with { Members = new[] { "Ana" } }), "dual membership");
        MustFail<InvalidDataException>(() => CareerLedger.Create(dir, a with { Science = -1 }), "negative seed");
        using var host = CareerLedger.Create(dir, a, b);
        MustFail<IOException>(() => CareerLedger.Open(dir), "single in-process writer");
        MustFail<IOException>(() => CareerLedger.Create(dir, a), "must not replace an existing campaign");
        var gen = host.Generation;
        Receipt ApplyEvent(Entry e, Outcome expected = Applied)
        {
            var result = host.Apply(gen, e);
            Check(result.Status == expected, $"{e.Kind} expected {expected}, got {result.Status}");
            return result;
        }
        void Money(CareerLedger ledger, string id, decimal funds, decimal science) =>
            Check(ledger.Balance(id).Funds == funds && ledger.Balance(id).Science == science, $"balance {id}");

        // T06. The host supplies the full technology list of the same blueprint at either site.
        var ksc = new Entry(Guid.NewGuid(), Build, "Bob", "KSC#1", Funds: 45,
            Items: new[] { "start", "engine" }, MaterialsReady: true, IndustryReady: true);
        var yard = ksc with { Id = Guid.NewGuid(), Target = "YardA#1" };
        ApplyEvent(ksc, Locked);
        ApplyEvent(yard, Locked);
        Money(host, "B", 10, 0);
        var transfer = new Entry(Guid.NewGuid(), Transfer, "Alice", "B", 100.5m, 31.25m);
        ApplyEvent(transfer with { Science = 81 }, Insufficient);
        ApplyEvent(transfer with { Funds = 501 }, Insufficient);
        ApplyEvent(transfer with { Funds = -1 }, Invalid);
        ApplyEvent(transfer with { Funds = 0.0000001m }, Invalid);
        ApplyEvent(transfer with { Actor = "Eve" }, Invalid);
        ApplyEvent(transfer with { Target = "A" }, Invalid);
        ApplyEvent(transfer with { Target = "unknown" }, Invalid);
        Money(host, "A", 500, 80);
        Money(host, "B", 10, 0);

        // Force an I/O failure before publication, independently of OS permissions.
        Directory.Move(dir, dir + "-offline");
        try { MustFail<DirectoryNotFoundException>(() => host.Apply(gen, transfer), "failed write"); }
        finally { Directory.Move(dir + "-offline", dir); }
        Money(host, "A", 500, 80);
        Money(host, "B", 10, 0);
        var responses = new Receipt[24];
        Parallel.For(0, responses.Length, i => responses[i] = host.Apply(gen, transfer));
        Check(responses.Count(r => r.Status == Applied) == 1 && responses.Count(r => r.Status == Duplicate) == 23,
            "one accepted transfer under concurrency");
        ApplyEvent(transfer with { Funds = 1 }, Conflict);
        ApplyEvent(transfer with { Actor = "Ana" }, Conflict);
        Money(host, "A", 399.5m, 48.75m);
        Money(host, "B", 110.5m, 31.25m);
        Check(!host.Balance("B").Tech.Contains("engine"), "transfer did not unlock parts");
        ApplyEvent(ksc, Locked);
        ApplyEvent(yard, Locked);
        var tech = new Entry(Guid.NewGuid(), Research, "Bob", "engine", Science: 30);
        ApplyEvent(tech with { Science = 32 }, Insufficient);
        ApplyEvent(tech);
        ApplyEvent(tech with { Id = Guid.NewGuid() }, Invalid);
        ApplyEvent(yard with { IndustryReady = false }, Locked);
        ApplyEvent(yard with { MaterialsReady = false }, Locked);
        ApplyEvent(ksc with { Funds = 120 }, Insufficient);
        Check(!host.Ordered(yard.Target) && !host.Ordered(ksc.Target), "no reservations on rejection");
        ApplyEvent(ksc);
        ApplyEvent(yard);
        ApplyEvent(yard with { Id = Guid.NewGuid() }, Closed);
        ApplyEvent(ksc with { Items = new[] { "start" } }, Conflict);
        Money(host, "B", 20.5m, 1.25m);

        // T07 and R20.
        var strategy = new Entry(Guid.NewGuid(), Strategy, "Ana", "Research", Items: new[] { "Alice", "Ana" });
        ApplyEvent(strategy with { Items = new[] { "Ana" } }, Locked);
        ApplyEvent(strategy with { Items = new[] { "Bob", "Ana" } }, Locked);
        ApplyEvent(strategy);
        Check(host.Balance("A").Strategies.Contains("Research") && !host.Balance("B").Strategies.Contains("Research"), "isolated strategy");
        var science = new Entry(Guid.NewGuid(), EarnScience, "Ana", "experiment#1", Science: 0.25m);
        ApplyEvent(science);
        ApplyEvent(science, Duplicate);
        Check(ApplyEvent(transfer, Duplicate).Balance?.Science == 48.75m, "original receipt");
        Money(host, "A", 399.5m, 49);
        var accept = new Entry(Guid.NewGuid(), Accept, "Ana", "contract#1", 200, 4);
        var finish = new Entry(Guid.NewGuid(), Complete, "Bob", accept.Target);
        ApplyEvent(finish, Invalid);
        ApplyEvent(accept);
        ApplyEvent(accept with { Id = Guid.NewGuid(), Actor = "Bob" }, Closed);
        ApplyEvent(new Entry(Guid.NewGuid(), Assist, "Alice", accept.Target));
        ApplyEvent(finish with { Actor = "" }, Unattributed);
        ApplyEvent(finish with { Actor = "Ana+Bob" }, Unattributed);
        ApplyEvent(finish with { Funds = 10000 }, Invalid);
        Money(host, "A", 399.5m, 49);
        Money(host, "B", 20.5m, 1.25m);

        // Simulate the host checkpoint before contract completion.
        File.Copy(file, file + ".F5");
        ApplyEvent(finish);
        ApplyEvent(finish, Duplicate);
        ApplyEvent(finish with { Id = Guid.NewGuid(), Actor = "Ana" }, Closed);
        Money(host, "A", 399.5m, 49);
        Money(host, "B", 220.5m, 5.25m);
        var confirmed = File.ReadAllBytes(file);
        File.Copy(file + ".F5", file, true);
        MustFail<IOException>(() => host.Apply(gen, science with { Id = Guid.NewGuid() }), "external replacement");
        Money(host, "A", 399.5m, 49);
        Check(File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(file + ".F5")), "preserve replacement");
        File.WriteAllBytes(file, confirmed);
        host.Dispose();
        Check(host.Apply(gen, transfer).Status == Stale, "retired host");
        using var restart = CareerLedger.Open(dir);
        Check(restart.Apply(restart.Generation, finish).Status == Duplicate, "reconnect");
        var c = restart.Status(accept.Target);
        Check(c.AcceptedBy == "Ana" && c.Helpers.SequenceEqual(new[] { "Alice" }) && c.CompletedBy == "Bob", "attribution");
        Money(restart, "B", 220.5m, 5.25m);
        Check(restart.Apply(restart.Generation, ksc with { Items = ksc.Items!.ToArray() }).Status == Duplicate, "rehydrated arrays");
        Check(restart.Apply(restart.Generation, yard with { Id = Guid.NewGuid() }).Status == Closed, "order retained");
        restart.Dispose();

        File.Copy(file + ".F5", file, true);
        using var f9 = CareerLedger.Open(dir);
        Check(f9.Generation != gen && f9.Generation != restart.Generation, "generation rotated");
        Check(f9.Apply(gen, finish).Status == Stale, "late completion");
        Check(f9.Apply(f9.Generation, transfer).Status == Duplicate, "prior transfer retained");
        Check(f9.Status(accept.Target).CompletedBy == null, "contract restored");
        Money(f9, "B", 20.5m, 1.25m);
        Check(f9.Apply(f9.Generation, finish).Status == Applied, "new timeline");
        Money(f9, "B", 220.5m, 5.25m);
        f9.Dispose();
        var bytes = File.ReadAllBytes(file);
        bytes[^1] ^= 1;
        File.WriteAllBytes(file, bytes);
        MustFail<InvalidDataException>(() => CareerLedger.Open(dir), "corrupt data");
        File.WriteAllBytes(file, new byte[10]);
        MustFail<InvalidDataException>(() => CareerLedger.Open(dir), "short data");
        Console.WriteLine($"Career T06/T07 + simulated F5/F9: {checks} checks passed.");
    }
}
