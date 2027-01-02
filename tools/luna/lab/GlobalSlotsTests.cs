using System;
using System.IO;
using System.Linq;
using Nsp.Server;

internal static class GlobalSlotsTests
{
    private const string Profile = "sandbox-test";
    private static int checks;
    private static void Check(bool ok)
    {
        checks++;
        if (!ok) throw new Exception("Assertion failed #" + checks);
    }
    private static void Reject(Action act)
    {
        try { act(); }
        catch (InvalidDataException) { Check(true); return; }
        throw new Exception("An unsafe operation was accepted.");
    }
    private static void Interrupt(Action<Action<string>> act, string step)
    {
        try { act(at => { if (step == at) throw new OperationCanceledException(); }); }
        catch (OperationCanceledException) { Check(true); return; }
        throw new Exception("Fault injection point missing: " + step);
    }

    public static void Main()
    {
        // Optional fixture created by the test script on a Windows volume.
        string links = Path.Combine(AppContext.BaseDirectory, "links", "Universe");
        if (Directory.Exists(links))
        {
            Check(File.GetAttributes(Path.Combine(links, "jump")).HasFlag(FileAttributes.ReparsePoint));
            Reject(() => GlobalSlots.Save(links, Profile));
            Check(!File.Exists(Path.Combine(AppContext.BaseDirectory, "links", "NspSaves", "current.txt")));
        }
        // No parameters or references to a running server.
        string host = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));
        string live = Path.Combine(host, "Universe");
        string root = Path.Combine(host, "NspSaves");
        string marker = Path.Combine(root, "pending.txt");
        string pointer = Path.Combine(root, "current.txt");
        string clock = Path.Combine(live, "NSP-Clock.txt");
        string pilot = Path.Combine(live, "Kerbals", "João.txt");
        string vessel = Path.Combine(live, "Vessels", "A.txt");
        string extra = Path.Combine(live, "Vessels", "B.txt");
        string empty = Path.Combine(live, "Scenarios", "empty");
        Directory.CreateDirectory(empty);
        Directory.CreateDirectory(Path.GetDirectoryName(pilot));
        Directory.CreateDirectory(Path.GetDirectoryName(vessel));
        File.WriteAllText(vessel, "one");
        File.WriteAllText(pilot, "aboard");
        Check(!GlobalSlots.HasPending(live) && !GlobalSlots.ApplyPending(live, Profile));
        Reject(() => GlobalSlots.Save(live, Profile));
        Reject(() => GlobalSlots.Schedule(live, Profile));
        File.WriteAllText(clock, "10");
        string id = GlobalSlots.Save(live, Profile);
        string first = File.ReadAllText(pointer);
        string savedHull = Path.Combine(root, id, "Universe", "Vessels", "A.txt");
        File.WriteAllText(vessel, "two");
        Interrupt(fault => GlobalSlots.Save(live, Profile, fault), "before-publish");
        Check(File.ReadAllText(pointer) == first && File.ReadAllText(savedHull) == "one");
        Reject(() => GlobalSlots.Schedule(live, "wrong"));
        bool checkedSlot=false;
        Reject(() => GlobalSlots.Schedule(live, Profile, source =>
        {
            checkedSlot=File.Exists(Path.Combine(source,"Vessels","A.txt")) && source!=live;
            throw new InvalidDataException("different campaign");
        }));
        Check(checkedSlot && !GlobalSlots.HasPending(live));
        File.WriteAllText(pointer, "../outside|" + new string('X', 64));
        Reject(() => GlobalSlots.Schedule(live, Profile));
        File.WriteAllText(pointer, first);
        File.WriteAllText(savedHull, "tamper");
        Reject(() => GlobalSlots.Schedule(live, Profile));
        Check(!GlobalSlots.HasPending(live));
        File.WriteAllText(savedHull, "one");
        string bad = Path.Combine(root, id, "Universe", "untracked.bin");
        File.WriteAllText(bad, "extra");
        Reject(() => GlobalSlots.Schedule(live, Profile));
        File.Move(bad, Path.Combine(host, "ignored.bin"));

        foreach (string step in new[] { "staged", "archived", "installed" })
        {
            File.WriteAllText(clock, "100");
            File.WriteAllText(vessel, step);
            File.WriteAllText(extra, "post-F5");
            File.WriteAllText(pilot, "EVA");
            Directory.Move(empty, Path.Combine(live, "Scenarios", "new"));
            Check(GlobalSlots.Schedule(live, Profile) == id && GlobalSlots.HasPending(live));
            string op = File.ReadAllText(marker).Split('|')[2];
            Reject(() => GlobalSlots.Schedule(live, Profile));
            Reject(() => GlobalSlots.Save(live, Profile));
            Reject(() => GlobalSlots.ApplyPending(live, "other"));
            File.WriteAllText(savedHull, "corrupted-after-schedule");
            Reject(() => GlobalSlots.ApplyPending(live, Profile));
            Check(File.ReadAllText(vessel) == step);
            File.WriteAllText(savedHull, "one");
            Interrupt(fault => GlobalSlots.ApplyPending(live, Profile, fault), step);
            Check(GlobalSlots.HasPending(live));
            Check(GlobalSlots.ApplyPending(live, Profile));
            Check(!GlobalSlots.HasPending(live) && !GlobalSlots.ApplyPending(live, Profile));
            Check(File.ReadAllText(vessel) == "one" && File.ReadAllText(clock) == "10");
            Check(File.ReadAllText(pilot) == "aboard" && Directory.Exists(empty) && !File.Exists(extra));
            Check(File.ReadAllText(Path.Combine(root, "before-" + op, "Vessels", "A.txt")) == step);
        }

        File.WriteAllText(vessel, "new-F5");
        string second = GlobalSlots.Save(live, Profile);
        Check(second != id && File.ReadAllText(savedHull) == "one");
        Check(GlobalSlots.Schedule(live, Profile) == second);
        File.WriteAllText(marker, first + "|../../redirect");
        Reject(() => GlobalSlots.ApplyPending(live, Profile));
        Check(File.ReadAllText(vessel) == "new-F5");
        Console.WriteLine("PASS T10 GlobalSlots checks=" + checks + " interrupted save, repeated F9, three restart boundaries, corrupt and missing data");
    }
}
