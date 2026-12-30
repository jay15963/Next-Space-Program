using System;
using Nsp.Time;

public static class FlightWireTests
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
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
