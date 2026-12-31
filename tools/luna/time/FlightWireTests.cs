using System;
using Nsp.Time;

public static class FlightWireTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    private static void LandingTests(FuelState sample)
    {
        byte[] original = sample.Encode();
        Check(FuelState.Parse(original, original.Length, false).Landing == null, "legacy fuel");
        var pose = new LandingState {
            Body = 1, EnginePart = 3394160800u, Ignited = true, Throttle = 0.49,
            Lat = -0.097, Lon = -74.761, Alt = 140.8, Hagl = 76,
            ComLat = -0.097012, ComLon = -74.761002, ComAlt = 134.6,
            Velocity = new[] { 0.123, -25.99, 0.05 }, Rotation = new[] { 0.0, -0.6, 0.0, 0.8 },
            Angular = new[] { 0.01, -0.02, 0.03 }
        };
        sample.Landing = pose;
        var bytes = sample.Encode();
        int start = original.Length;
        Check(bytes.Length == start + LandingState.Bytes, "fixed checkpoint size");
        var decoded = FuelState.Parse(bytes, bytes.Length, false);
        var got = decoded?.Landing;
        Check(got != null && got.Body == pose.Body && got.EnginePart == pose.EnginePart &&
            got.Ignited && !got.Shutdown && !got.Flameout && got.Throttle == pose.Throttle &&
            got.Lat == pose.Lat && got.Lon == pose.Lon && got.Alt == pose.Alt && got.Hagl == pose.Hagl &&
            got.ComLat == pose.ComLat && got.ComLon == pose.ComLon && got.ComAlt == pose.ComAlt &&
            got.Velocity[1] == -25.99 && got.Rotation[3] == 0.8 && got.Angular[2] == 0.03 &&
            decoded.Ut == sample.Ut && decoded.Vessel == sample.Vessel &&
            decoded.Total("LiquidFuel") == sample.Total("LiquidFuel"), "synchronized landing state");
        Check(FuelState.Parse(bytes, bytes.Length, true) == null, "cannot mint an emergency");
        for (int i = 0; i < bytes.Length; ++i)
            Check(FuelState.Parse(bytes, i, false) == null, "truncated landing packet");
        var padded = new byte[bytes.Length + 1];
        bytes.CopyTo(padded, 0);
        Check(FuelState.Parse(padded, padded.Length, false) == null &&
            FuelState.Parse(padded, bytes.Length, false) != null, "respect message length");

        void Corrupt(int offset, byte[] mutation)
        {
            var bad = (byte[])bytes.Clone();
            mutation.CopyTo(bad, start + offset);
            Check(FuelState.Parse(bad, bad.Length, false) == null, "bad landing field " + offset);
        }
        Corrupt(0, new byte[] { 0 }); // version tag
        Corrupt(4, BitConverter.GetBytes(-1));
        Corrupt(8, BitConverter.GetBytes(0u));
        Corrupt(12, new byte[] { 8 }); // unknown ignition flags
        for (int i = 13; i < LandingState.Bytes; i += 8) Corrupt(i, BitConverter.GetBytes(double.NaN));
        Corrupt(13, BitConverter.GetBytes(1.01));
        Corrupt(21, BitConverter.GetBytes(91.0));
        Corrupt(45, BitConverter.GetBytes(-1.0));
        Corrupt(61, BitConverter.GetBytes(361.0));
        Corrupt(77, BitConverter.GetBytes(100001.0));
        Corrupt(101, BitConverter.GetBytes(0.9));
        Corrupt(133, BitConverter.GetBytes(double.PositiveInfinity));
        var badHeader = (byte[])bytes.Clone();
        badHeader[5 * sizeof(long)] = 1;
        Check(FuelState.Parse(badHeader, badHeader.Length, false) == null, "no pose in final sample");
        BitConverter.GetBytes(-1L).CopyTo(badHeader, 3 * sizeof(long));
        BitConverter.GetBytes(100L).CopyTo(badHeader, 4 * sizeof(long));
        Check(FuelState.Parse(badHeader, badHeader.Length, true) == null, "no voluntary pose");

        decoded.Transfer = 7;
        decoded.Released = 999;
        decoded.Landing.Ignited = false;
        decoded.Landing.Shutdown = decoded.Landing.Flameout = true;
        byte[] frozen = decoded.Encode();
        var returned = FuelState.Parse(frozen, frozen.Length, true);
        Check(returned != null && returned.Transfer == 7 && !returned.Landing.Ignited &&
            returned.Landing.Shutdown && returned.Landing.Flameout &&
            returned.Landing.ComAlt == pose.ComAlt && returned.Landing.Velocity[1] == -25.99,
            "frozen return preserves engine stop and phase");

        pose.Angular = new double[4];
        Check(!pose.Valid(), "angular length");
        pose.Angular = null;
        Check(!pose.Valid(), "missing angular vector");
        sample.Landing = null;
        byte[] again = sample.Encode();
        Check(again.Length == original.Length, "no trailer for legacy fuel");
        for (int i = 0; i < again.Length; i++) Check(again[i] == original[i], "unchanged legacy bytes");
        Console.WriteLine("PASS atmospheric checkpoint, stopped engines, malformed and legacy packets");
    }

    public static int Main()
    {
        Guid vessel = Guid.NewGuid();
        var tank = new FuelState.Tank { Part=42, Name="LiquidFuel", Amount=17.740487413706543, Capacity=18 };
        var other = new FuelState.Tank { Part=42, Name="Oxidizer", Amount=19.1, Capacity=22 };
        var f = new FuelState { Session=2, Seq=77, Vessel=vessel, Ut=100, Tanks=new[]{ tank, other } };
        FuelState Read(bool incoming=false)
        {
            byte[] b = f.Encode();
            return FuelState.Parse(b,b.Length,incoming);
        }
        LandingTests(f);
        var decoded = Read();
        Check(decoded.Total("LiquidFuel")==tank.Amount && decoded.Total("Oxidizer")==other.Amount, "precision");
        Check(Read(true)==null, "pilot cannot publish a delivery");
        f.Transfer=1; f.Released=100;
        Check(Read(true)!=null && Read()==null, "emergency transfer");
        f.Transfer=-1;
        Check(Read(true)==null, "cannot hand off a periodic sample as a voluntary exit");
        f.Final=true;
        Check(f.CanTake(90,110) && !f.CanTake(101,110) && !f.CanTake(90,100+2*TimeSpan.TicksPerSecond),
            "a second acquisition or an old message cannot undo consumption");
        Check(Read(true)!=null && Read()==null, "voluntary departure");
        f.Transfer=0; f.Released=0; f.Final=false;
        var bytes = f.Encode();
        for (int i=0; i<bytes.Length; ++i) Check(FuelState.Parse(bytes,i,false)==null, "truncated fuel");
        other.Name=tank.Name;
        Check(Read()==null,"duplicated tank");
        other.Name="Oxidizer";
        foreach (double amount in new[] { -1, 22.00001, double.NaN, double.PositiveInfinity })
        {
            other.Amount=amount;
            Check(Read()==null, "invalid amount");
        }

        var p = new PartOrder { Session=1, Seq=1, Focus=2, Stamp=3, Vessel=vessel,
            Part=42, Slot=0, Module="ModuleEnginesFX", Name="Activate", Kind=PartOrder.Button };
        PartOrder Decode()
        {
            byte[] b = p.Encode();
            return PartOrder.Parse(b,b.Length);
        }
        Check(Decode().Part==42 && Decode().Name==p.Name, "action");
        bytes=p.Encode();
        for (int i=0; i<bytes.Length; ++i) Check(PartOrder.Parse(bytes,i)==null, "truncated order");
        var gate = new PartGate();
        Check(gate.Admit(p,1)==1 && gate.Admit(p,1.2)==0, "two pilots, same click");
        p.Part=43;
        Check(gate.Admit(p,1.21)==2, "independent parts");
        p.Part=42;
        Check(gate.Admit(p,1.25)==3, "next click");
        p.Kind=PartOrder.Number; p.Name="thrustPercentage"; p.Value=37;
        Check(gate.Admit(p,1.26)==4 && gate.Admit(p,1.26)==5 && Decode().Value==37,"slider");
        p.Value=double.NaN;
        Check(Decode()==null, "invalid slider");
        p.Kind=PartOrder.Toggle; p.Value=2;
        Check(Decode()==null,"invalid toggle");
        p.Value=1; p.Slot=-1;
        Check(Decode()==null,"ambiguous module");
        p.Module=""; p.Text="option"; p.Kind=PartOrder.Option; p.Ticket=4; p.Result=true;
        Check(Decode().Result && Decode().Text==p.Text,"part response");
        Console.WriteLine("PASS tank precision, direction, bounds, malformed data, menu and concurrent clicks");
        return 0;
    }
}
