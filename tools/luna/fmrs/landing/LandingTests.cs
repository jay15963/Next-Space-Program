using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nsp.Time;
using Hull = Server.System.Vessel.Classes.Vessel;

internal static class LandingTests
{
    private static readonly Guid primary = Guid.Parse("aaaaaaaa-1111-2222-3333-eeeeeeeeeeee");
    private static readonly Guid stage = Guid.Parse("bbbbbbbb-1111-2222-3333-eeeeeeeeeeee");
    private static int checks;

    private static void Check(bool result,string label)
    {
        if (!result) throw new Exception("Landing proof: " + label);
        checks++;
    }

    private static string Craft(Guid id, int uid) =>
        $"pid = {id:N}\npersistentId = {uid+1000}\nname = Trial\ntype = Probe\nroot = 0\nsit = FLYING\nlanded = False\n" +
        "splashed = False\nlat = 0\nlon = -74.3\nalt = 70\nORBIT\n{\n\tREF = 1\n}\n" +
        string.Concat(new[] { "ACTIONGROUPS", "DISCOVERY", "FLIGHTPLAN", "CTRLSTATE", "VESSELMODULES" }
            .Select(k => k + "\n{\n\tn = 1\n}\n")) +
        "PART\n{\n\tname = probeCore\n\tuid = " + uid + "\n\tpersistentId = " + (uid+2000) + "\n\tparent = 0\n" +
        "\tMODULE\n\t{\n\t\tname = ModuleInventoryPart\n\t\tSTOREDPARTS\n\t\t{\n" +
        "\t\t\tSTOREDPART\n\t\t\t{\n\t\t\t\tpartName = spotLight1\n\t\t\t\tslotIndex = 0\n" +
        "\t\t\t\tquantity = 2\n\t\t\t}\n\t\t}\n\t}\n}\n" +
        "PART\n{\n\tname = tank\n\tuid = " + (uid+1) + "\n\tparent = 0\n" +
        "\tRESOURCE\n\t{\n\t\tname = LiquidFuel\n\t\tamount = 25\n\t\tmaxAmount = 50\n\t}\n" +
        "\tRESOURCE\n\t{\n\t\tname = ElectricCharge\n\t\tamount = 2\n\t\tmaxAmount = 5\n\t}\n}\n";

    private static void RealFlight(string path)
    {
        var fleet = Directory.GetFiles(path,"*.txt").ToDictionary(
            p => Guid.Parse(Path.GetFileNameWithoutExtension(p)), File.ReadAllText);
        var booster = fleet.Single(p => p.Value.Contains("sit = LANDED"));
        var upper = fleet.Single(p => p.Value.Contains("sit = ORBITING") && p.Value.Contains("type = Probe"));
        var landed = new Hull(booster.Value).ToString();
        // The endpoint files are real. Flight before landing is a synthetic input.
        string origin = landed.Replace("sit = LANDED","sit = FLYING").Replace("landed = True","landed = False");
        Check(LandingProof.Valid(upper.Key,booster.Key,origin,landed,fleet),"recorded endpoint");
        fleet.Remove(booster.Key);
        Check(LandingProof.Valid(upper.Key,booster.Key,origin,landed,fleet),"recorded missing booster");
        Check(!LandingProof.Valid(upper.Key,booster.Key,origin,landed.Replace("REF = 1","REF = 2"),fleet),"recorded body change");
        Console.WriteLine("PASS T11 real landing files, synthetic airborne baseline, in-memory fleet");
    }

    public static void Main(string[] args)
    {
        var upper = Craft(primary, 10);
        var original = Craft(stage, 20);
        var result = original.Replace("sit = FLYING","sit = LANDED").Replace("landed = False","landed = True")
            .Replace("amount = 25","amount = 10").Replace("amount = 2\n","amount = 4\n");
        var fleet = new Dictionary<Guid,string> { [primary] = upper };
        bool Valid(string text) => LandingProof.Valid(primary,stage,original,text,fleet);
        Check(Valid(result),"child missing after split");
        Check(Valid(new Hull(result).ToString()),"canonical");
        Check(!Valid(original),"still flying");
        Check(!LandingProof.Valid(primary,stage,null,result,fleet),"no split");
        Check(!LandingProof.Valid(stage,stage,original,result,fleet),"same id");
        Check(!LandingProof.Valid(primary,stage,original,result,new Dictionary<Guid,string>()),"no primary");
        foreach (var edit in new (string from,string to)[] {
            (stage.ToString("N"),primary.ToString("N")), ("REF = 1","REF = 2"), ("REF = 1","n = 1"),
            ("sit = LANDED","sit = ORBITING"), ("landed = True","landed = False"), ("splashed = False","splashed = True"),
            ("lat = 0","lat = NaN"), ("lon = -74.3","lon = 780"), ("alt = 70","alt = Infinity"),
            ("uid = 21","uid = 20"), ("uid = 21","uid = 22"), ("uid = 21","uid = 0"),
            ("name = tank","name = other"), ("uid = 21","uid = 21\n\tcrew = Val"), ("quantity = 2","quantity = 1"),
            ("slotIndex = 0","slotIndex = 1"), ("name = ModuleInventoryPart","name = Empty"),
            ("amount = 10","amount = 26"), ("amount = 10","amount = NaN"), ("amount = 10","amount = -1"),
            ("amount = 10","amount = 10\n\t\tamount = 25"), ("maxAmount = 50","maxAmount = 60"),
            ("name = LiquidFuel","name = MonoPropellant"), ("amount = 4","amount = 6"), ("type = Probe","type = EVA")
        }) Check(!Valid(result.Replace(edit.from,edit.to)),edit.to);
        fleet[stage] = original;
        Check(Valid(result),"current child");
        fleet[stage] = original.Replace("amount = 25","amount = 9");
        Check(!Valid(result),"refill since split");
        fleet[stage] = original.Replace("uid = 20","uid = 20\n\tcrew = Val");
        Check(!Valid(result),"current child crew");
        fleet.Remove(stage);
        var other = Guid.NewGuid();
        fleet[other] = Craft(other,20);
        Check(!Valid(result),"part collision");
        fleet[other] = Craft(other,30).Replace("persistentId = 1030","persistentId = 1020");
        Check(!Valid(result),"vessel persistent id collision");
        fleet[other] = Craft(other,30).Replace("persistentId = 2030","persistentId = 2020");
        Check(!Valid(result),"part persistent id collision");
        fleet[other] = upper;
        Check(!Valid(result),"pid collision");
        Check(fleet[primary]==upper,"primary preserved");
        if (args.Length==1) RealFlight(args[0]);
        Console.WriteLine("PASS T11 sealed booster, cargo, fuel and fleet checks="+checks);
    }
}
