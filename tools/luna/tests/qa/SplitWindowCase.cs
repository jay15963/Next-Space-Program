// Official Luna 0.29.2 store methods, in memory. The new ship's proto is sent at
// once, the original ship's proto 0.5 s later (VesselProtoEvents.PartDecoupled).
// The server only relays Decouple. Losing or leaving the pilot in between keeps
// both images. No socket, file, server start or game.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using LmpCommon.Message.Data.Vessel;
using Server.Context;
using Server.Settings.Structures;
using Server.System;
using Server.System.Vessel;

public static class SplitWindowCase
{
    private static string Ship(Guid id, IEnumerable<int> uids, double fuel)
    {
        var s = new StringBuilder($"pid = {id:N}\nname = QA\nroot = 0\nORBIT\n{{\nSMA = 700000\n}}\n");
        foreach (var uid in uids)
            s.Append($"PART\n{{\nname = p{uid}\nuid = {uid}\nparent = 0\nRESOURCE\n{{\nname = LiquidFuel\namount = {fuel.ToString("R",CultureInfo.InvariantCulture)}\nmaxAmount = 100\nflowState = True\n}}\n}}\n");
        return s.Append("ACTIONGROUPS\n{\nSAS = False, 0\n}\nDISCOVERY\n{\nstate = -1\n}\nFLIGHTPLAN\n{\n}\nCTRLSTATE\n{\npitch = 0\n}\nVESSELMODULES\n{\n}\n").ToString();
    }

    private static void Until(Func<bool> done, string what)
    {
        if (!SpinWait.SpinUntil(done, 10000)) throw new TimeoutException(what);
    }

    private static uint[] Parts() => VesselStoreSystem.CurrentVessels.Values.SelectMany(v => v.Parts.GetAllKeys()).ToArray();
    private static double Fuel() => VesselStoreSystem.CurrentVessels.Values.SelectMany(v => v.Parts.GetAllValues())
        .Sum(p => double.Parse(p.Resources.GetSingle("LiquidFuel").Value.GetValues("amount").Single().Value, CultureInfo.InvariantCulture));

    public static string[] Run()
    {
        GeneralSettings.SettingsStore.ModControl = false;
        var store = VesselStoreSystem.CurrentVessels;
        var open = new List<string>();
        Guid ship = Guid.NewGuid(), child = Guid.NewGuid();
        VesselDataUpdater.RawConfigNodeInsertOrUpdate(ship, Ship(ship, Enumerable.Range(1, 17), 50));
        Until(() => store.ContainsKey(ship), "first proto");
        double before = Fuel();
        if (Parts().Length != 17 || before != 850) throw new Exception("fixture");
        VesselDataUpdater.RawConfigNodeInsertOrUpdate(child, Ship(child, Enumerable.Range(6, 12), 50));
        Until(() => store.ContainsKey(child), "child proto");
        var ids = Parts();
        int twice = ids.Length - ids.Distinct().Count();
        if (twice != 0) open.Add(FormattableString.Invariant(
            $"pilot gone within 0.5 s of a 17 -> 5 + 12 split: {ids.Length} parts saved, {twice} uids twice, LF {before} -> {Fuel()}"));
        // Control: the delayed proto of the original ship repairs the store.
        var old = store[ship];
        VesselDataUpdater.RawConfigNodeInsertOrUpdate(ship, Ship(ship, Enumerable.Range(1, 5), 50));
        Until(() => !ReferenceEquals(store[ship], old), "delayed proto");
        ids = Parts();
        if (ids.Length != 17 || ids.Distinct().Count() != 17 || Fuel() != before) throw new Exception("control");

        // The store has no opinion on who may raise a tank. An ordinary resource
        // report from the next pilot replaces any amount the exit gate refused.
        var msg = ServerContext.ClientMessageFactory.CreateNewMessageData<VesselResourceMsgData>();
        msg.VesselId = ship; msg.ResourcesCount = 1;
        msg.Resources = new[] { new VesselResourceInfo { PartFlightId = 1, ResourceName = "LiquidFuel", Amount = 81.5, FlowState = true } };
        VesselDataUpdater.WriteResourceDataToFile(msg);
        string Amount() => store[ship].GetPart(1).Resources.GetSingle("LiquidFuel").Value.GetValues("amount").Single().Value;
        Until(() => Amount() == "81.5", "resource report");
        store.Clear();
        return open.ToArray();
    }
}
