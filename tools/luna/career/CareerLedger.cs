#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace Nsp.Career;

// Host-side domain only. Never deserialize a client packet directly into an Entry.
// Actor comes from the authenticated session. Prices, rewards, parts, industrial
// readiness and unanimous approvals must come from trusted host observations.
internal sealed record Agency(string Id, string[] Members, decimal Funds, decimal Science, string[] Tech);
internal enum Operation { Transfer = 1, EarnScience, Research, Build, Accept, Assist, Complete, Strategy }
internal sealed record Entry(Guid Id, Operation Kind, string Actor, string Target,
    decimal Funds = 0, decimal Science = 0, string[]? Items = null,
    bool MaterialsReady = false, bool IndustryReady = false);
internal sealed record Account(decimal Funds, decimal Science, ImmutableHashSet<string> Tech,
    ImmutableHashSet<string> Strategies);
internal sealed record Contract(string AcceptedBy, decimal Funds, decimal Science,
    ImmutableList<string> Helpers, string? CompletedBy = null);
internal enum Outcome { Applied, Duplicate, Conflict, Stale, Invalid, Insufficient, Locked, Unattributed, Closed }
internal sealed record Receipt(Outcome Status, string? AgencyId = null, Account? Balance = null);

internal sealed class CareerLedger : IDisposable
{
    public const string FileName = "NSP-Career.bin";
    private const int Schema = 1;
    private sealed record Image(int Version, Guid Campaign, Agency[] Agencies, Entry[] Events);
    private sealed record World(ImmutableDictionary<string, Account> Accounts,
        ImmutableDictionary<string, Contract> Contracts, ImmutableHashSet<string> Orders);
    private readonly Dictionary<string,string> members = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid,(Entry Event, Receipt Result)> journal = new();
    private readonly List<Entry> events = new();
    private readonly Agency[] agencies;
    private readonly string path;
    private static readonly HashSet<string> Owners = new(StringComparer.OrdinalIgnoreCase);
    private readonly object gate = new();
    private byte[]? lastDigest;
    private World world;
    private bool closed;
    public Guid Generation { get; } = Guid.NewGuid();
    public Guid Campaign { get; }
    public int Revision { get { lock (gate) return events.Count; } }
    public string? AgencyOf(string actor) => members.TryGetValue(actor,out var agency) ? agency : null;
    public void VerifyLive()
    {
        lock (gate)
            if (closed || !Verify(File.ReadAllBytes(path)).AsSpan().SequenceEqual(lastDigest))
                throw new IOException("Imagem substituída desde a última confirmação.");
    }

    public Account Balance(string agency) { lock (gate) return world.Accounts[agency]; }
    public Contract Status(string contract) { lock (gate) return world.Contracts[contract]; }
    public bool Ordered(string order) { lock (gate) return world.Orders.Contains(order); }

    // Existing craft need only the separate flight authority checks. This ledger
    // is consulted for production, never for switching pilots or docking.
    public static CareerLedger Create(string universe, params Agency[] agencies)
    {
        var seed = agencies.Select(a => a with { Members = a.Members.ToArray(), Tech = a.Tech.ToArray() }).ToArray();
        var ledger = new CareerLedger(universe, new Image(Schema, Guid.NewGuid(), seed, Array.Empty<Entry>()));
        lock (Owners)
        {
            if (Owners.Contains(ledger.path)) throw new IOException("Carreira já aberta.");
            ledger.Save(Array.Empty<Entry>(), false);
            Owners.Add(ledger.path);
        }
        return ledger;
    }

    public static CareerLedger Open(string universe)
    {
        lock (Owners)
        {
            var file = Path.GetFullPath(Path.Combine(universe, FileName));
            if (Owners.Contains(file)) throw new IOException("Carreira já aberta.");
            var bytes = File.ReadAllBytes(file);
            var digest = Verify(bytes);
            var image = JsonSerializer.Deserialize<Image>(bytes.AsSpan(32)) ?? throw new InvalidDataException();
            var ledger = new CareerLedger(universe, image) { lastDigest = digest };
            Owners.Add(file);
            return ledger;
        }
    }

    private static byte[] Verify(byte[] bytes)
    {
        if (bytes.Length <= 32 || !SHA256.HashData(bytes.AsSpan(32)).AsSpan().SequenceEqual(bytes.AsSpan(0,32)))
            throw new InvalidDataException("Imagem da carreira incompleta ou corrompida.");
        return bytes[..32];
    }

    private CareerLedger(string universe, Image image)
    {
        path = Path.GetFullPath(Path.Combine(universe, FileName));
        if (image.Version != Schema || image.Agencies is not { Length: > 0 } || image.Events == null)
            throw new InvalidDataException("Formato da carreira inválido.");
        if (image.Campaign == Guid.Empty) throw new InvalidDataException("Carreira sem identidade.");
        Campaign = image.Campaign;
        agencies = image.Agencies;
        var accounts = ImmutableDictionary.CreateBuilder<string,Account>();
        foreach (var a in agencies)
        {
            if (a == null || !Key(a.Id) || accounts.ContainsKey(a.Id) || !Amount(a.Funds) || !Amount(a.Science)
                || a.Tech == null || !a.Tech.All(Key) || a.Members is not { Length: > 0 })
                throw new InvalidDataException("Agência inválida.");
            foreach (var member in a.Members)
                if (!Key(member) || !members.TryAdd(member, a.Id))
                    throw new InvalidDataException("Integrante inválido ou repetido.");
            accounts.Add(a.Id, new Account(a.Funds, a.Science, a.Tech.ToImmutableHashSet(), ImmutableHashSet<string>.Empty));
        }
        world = new World(accounts.ToImmutable(), ImmutableDictionary<string,Contract>.Empty, ImmutableHashSet<string>.Empty);
        foreach (var entry in image.Events)
            if (entry == null || Process(entry, false).Status != Outcome.Applied)
                throw new InvalidDataException("Evento incompatível com a carreira.");
    }

    public Receipt Apply(Guid generation, Entry entry)
    {
        lock (gate)
        {
            if (closed || generation != Generation) return new Receipt(Outcome.Stale);
            return Process(entry with { Items = entry.Items?.ToArray() }, true);
        }
    }

    // A stale transfer can acknowledge a previously applied request, never
    // spend funds that were unavailable when the player saw the balance.
    public Outcome Transfer(CareerWire request, string actor)
    {
        lock (gate)
        {
            if (closed || request.Generation != Generation) return Outcome.Stale;
            if (request.Op != CareerWire.Transfer) return Outcome.Invalid;
            if (request.Revision != events.Count && !journal.ContainsKey(request.Id)) return Outcome.Stale;
            return Process(new Entry(request.Id,Operation.Transfer,actor,request.Agency,
                request.Funds,request.Science),true).Status;
        }
    }

    // F9: retire the active instance under the host barrier before replacing Universe.
    public void Dispose()
    {
        lock (gate)
        {
            if (closed) return;
            closed = true;
            lock (Owners) Owners.Remove(path);
        }
    }

    private Receipt Process(Entry e, bool persist)
    {
        if (journal.TryGetValue(e.Id, out var prior))
        {
            var original = prior.Event;
            bool same = original == (e with { Items = original.Items })
                && (original.Items == null ? e.Items == null : e.Items != null && original.Items.SequenceEqual(e.Items));
            return same ? prior.Result with { Status = Outcome.Duplicate } : new Receipt(Outcome.Conflict);
        }
        if (e.Id == Guid.Empty || !Key(e.Target) || !Amount(e.Funds) || !Amount(e.Science))
            return new Receipt(Outcome.Invalid);
        if (!Key(e.Actor) || !members.TryGetValue(e.Actor, out var agency))
            return new Receipt(e.Kind == Operation.Complete ? Outcome.Unattributed : Outcome.Invalid);
        var status = Project(e, agency, out var next);
        if (status != Outcome.Applied) return new Receipt(status);
        var receipt = new Receipt(status, agency, next.Accounts[agency]);
        // A failed write exposes neither the debit nor the credit and consumes no ID.
        if (persist) Save(events.Append(e).ToArray(), true);
        world = next;
        events.Add(e);
        journal.Add(e.Id, (e, receipt));
        return receipt;
    }

    private Outcome Project(Entry e, string agency, out World next)
    {
        next = world;
        var a = world.Accounts[agency];
        var accounts = world.Accounts;
        var contracts = world.Contracts;
        var orders = world.Orders;
        if (e.Kind != Operation.Build && (e.MaterialsReady || e.IndustryReady)) return Outcome.Invalid;
        if (e.Kind != Operation.Build && e.Kind != Operation.Strategy && e.Items != null) return Outcome.Invalid;
        switch (e.Kind)
        {
            case Operation.Transfer:
                if (e.Target == agency || !accounts.TryGetValue(e.Target, out var dest) || (e.Funds == 0 && e.Science == 0))
                    return Outcome.Invalid;
                if (a.Funds < e.Funds || a.Science < e.Science) return Outcome.Insufficient;
                if (!Amount(dest.Funds + e.Funds) || !Amount(dest.Science + e.Science)) return Outcome.Invalid;
                accounts = accounts.SetItem(e.Target, dest with { Funds = dest.Funds + e.Funds, Science = dest.Science + e.Science });
                a = a with { Funds = a.Funds - e.Funds, Science = a.Science - e.Science };
                break;
            case Operation.EarnScience:
                if (e.Science <= 0 || e.Funds != 0) return Outcome.Invalid;
                a = a with { Science = a.Science + e.Science };
                break;
            case Operation.Research:
                if (e.Funds != 0 || a.Tech.Contains(e.Target)) return Outcome.Invalid;
                if (a.Science < e.Science) return Outcome.Insufficient;
                a = a with { Science = a.Science - e.Science, Tech = a.Tech.Add(e.Target) };
                break;
            case Operation.Build:
                if (orders.Contains(e.Target)) return Outcome.Closed;
                if (e.Science != 0 || e.Items is not { Length: > 0 } || !e.Items.All(Key)) return Outcome.Invalid;
                if (!e.MaterialsReady || !e.IndustryReady || !e.Items.All(a.Tech.Contains)) return Outcome.Locked;
                if (a.Funds < e.Funds) return Outcome.Insufficient;
                orders = orders.Add(e.Target);
                a = a with { Funds = a.Funds - e.Funds };
                break;
            case Operation.Accept:
                if (contracts.ContainsKey(e.Target)) return Outcome.Closed;
                contracts = contracts.Add(e.Target, new Contract(e.Actor, e.Funds, e.Science, ImmutableList<string>.Empty));
                break;
            case Operation.Assist:
            case Operation.Complete:
                if (e.Funds != 0 || e.Science != 0 || !contracts.TryGetValue(e.Target, out var c)) return Outcome.Invalid;
                if (c.CompletedBy != null) return Outcome.Closed;
                if (e.Kind == Operation.Assist)
                    c = c with { Helpers = c.Helpers.Add(e.Actor) };
                else
                {
                    c = c with { CompletedBy = e.Actor };
                    a = a with { Funds = a.Funds + c.Funds, Science = a.Science + c.Science };
                }
                contracts = contracts.SetItem(e.Target, c);
                break;
            case Operation.Strategy:
                if (e.Funds != 0 || e.Science != 0 || e.Items == null || a.Strategies.Contains(e.Target))
                    return Outcome.Invalid;
                if (!members.Where(m => m.Value == agency).Select(m => m.Key).ToHashSet().SetEquals(e.Items))
                    return Outcome.Locked;
                a = a with { Strategies = a.Strategies.Add(e.Target) };
                break;
            default: return Outcome.Invalid;
        }
        if (!Amount(a.Funds) || !Amount(a.Science)) return Outcome.Invalid;
        next = new World(accounts.SetItem(agency, a), contracts, orders);
        return Outcome.Applied;
    }

    // Fixed precision avoids rounding a debit to zero on a large balance.
    private static bool Amount(decimal n) => n >= 0 && n <= 1_000_000_000_000_000m && decimal.Round(n, 6) == n;
    private static bool Key(string? value) => !string.IsNullOrWhiteSpace(value) && value == value.Trim() && value.Length <= 256;

    private void Save(Entry[] entries, bool replace)
    {
        if (replace) VerifyLive();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new Image(Schema, Campaign, agencies, entries));
        var digest = SHA256.HashData(bytes);
        var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                f.Write(digest);
                f.Write(bytes);
                f.Flush(true);
            }
            File.Move(tmp, path, replace);
            lastDigest = digest;
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
