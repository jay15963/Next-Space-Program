// Test methods only. Never invoke the server entry point or initialize networking.
using System;
using System.IO;
using System.Text;
using System.Threading;
using Server.Context;
using Server.System;
using Server.System.Vessel;

internal static class HostHookTests
{
    private static string Craft(Guid id, params int[] parts)
    {
        var s = new StringBuilder("pid = " + id.ToString("N") + "\nname = Test\n");
        foreach (var group in new[] { "ORBIT", "ACTIONGROUPS", "DISCOVERY", "FLIGHTPLAN", "CTRLSTATE", "VESSELMODULES" })
            s.Append(group + "\n{\n\tn = 1\n}\n");
        foreach (int part in parts)
            s.Append("PART\n{\n\tname = unit\n\tuid = " + part + "\n}\n");
        return s.ToString();
    }

    private static void Check(bool ok, string error)
    {
        if (!ok) throw new Exception(error);
    }

    public static void Main()
    {
        string universe = ServerContext.UniverseDirectory;
        if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "NSP-HookTest.flag")) ||
            Directory.GetFileSystemEntries(universe).Length != 0)
            throw new Exception("A new, explicitly marked test folder is required");
        string snapshot = Path.Combine(universe, "NSP-Checkpoint.bin");
        string vessels = Path.Combine(universe, "Vessels");
        Directory.CreateDirectory(vessels);
        File.WriteAllText(Path.Combine(universe, "NSP-Parts.txt"), "1.2.3.4.5.6");

        // No settings or parts catalog are loaded in this isolated method test.
        Server.Settings.Structures.GeneralSettings.SettingsStore.ModControl = false;
        VesselStoreSystem.LoadExistingVessels();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        string small = Path.Combine(vessels, b + ".txt");
        VesselDataUpdater.RawConfigNodeInsertOrUpdate(a, Craft(a, 1, 2, 3));
        VesselDataUpdater.RawConfigNodeInsertOrUpdate(b, Craft(b, 4, 5, 6));
        Check(SpinWait.SpinUntil(() => File.Exists(snapshot), 5000), "No checkpoint for 3+3");
        VesselStoreSystem.BackupVessels();
        Check(File.Exists(small), "Missing projection");
        Console.WriteLine("PASS 3+3 at proto insertion and backup");

        // Force inverted arrival: the new vessel appears before the other is removed.
        VesselDataUpdater.RawConfigNodeInsertOrUpdate(a, Craft(a, 1, 2, 3, 4, 5, 6));
        Check(SpinWait.SpinUntil(() => VesselStoreSystem.GetVesselInConfigNodeFormat(a).Contains("uid = 6"), 5000),
              "New proto missing");
        VesselStoreSystem.RemoveVessel(b);
        Check(SpinWait.SpinUntil(() => !File.Exists(small), 5000), "File removal failed");

        // No backup in between, just reload the authoritative group from disk.
        VesselStoreSystem.CurrentVessels.Clear();
        VesselStoreSystem.LoadExistingVessels();
        Check(VesselStoreSystem.CurrentVessels.Count == 1 &&
              VesselStoreSystem.GetVesselInConfigNodeFormat(a).Contains("uid = 6"), "Stale projection");
        Console.WriteLine("PASS 6 before removal, reload without next backup");

        // Recover the last complete assembly when an interrupted split loses
        // half of the active store before a regular Luna backup.
        VesselStoreSystem.CurrentVessels[a] = new Server.System.Vessel.Classes.Vessel(Craft(a, 1, 2, 3));
        VesselStoreSystem.BackupVessels();
        VesselStoreSystem.CurrentVessels.Clear();
        VesselStoreSystem.LoadExistingVessels();
        Check(VesselStoreSystem.GetVesselInConfigNodeFormat(a).Contains("uid = 6"), "Partial image committed");
        Console.WriteLine("PASS interrupted split retained last complete assembly");

        // Reverse order: remove one file while the remaining proto still has 3 parts.
        VesselStoreSystem.CurrentVessels[a] = new Server.System.Vessel.Classes.Vessel(Craft(a, 1, 2, 3));
        VesselStoreSystem.CurrentVessels[b] = new Server.System.Vessel.Classes.Vessel(Craft(b, 4, 5, 6));
        VesselStoreSystem.BackupVessels();
        VesselStoreSystem.RemoveVessel(b);
        Check(SpinWait.SpinUntil(() => !File.Exists(small), 5000), "File removal failed");
        VesselStoreSystem.CurrentVessels.Clear();
        VesselStoreSystem.LoadExistingVessels();
        Check(VesselStoreSystem.CurrentVessels.Count == 2 &&
              VesselStoreSystem.GetVesselInConfigNodeFormat(b).Contains("uid = 6"), "Missing second ship");
        Console.WriteLine("PASS removal before merged proto retained 3+3");
    }
}
