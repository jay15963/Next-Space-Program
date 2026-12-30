using System;
using LmpClient.Extensions;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.VesselUtilities;

public static class SplitTests
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
    }

    public static int Main()
    {
        var split=new SplitSeat();
        var a=FlightGlobals.ActiveVessel;
        var b=FlightGlobals.child;
        var packet=new VesselProto{VesselId=b.id};
        a.Add(1,true,0); a.Add(2,false,1); a.Add(3,true,2); a.Add(4,false,3);
        FlightKeys.Joined=a.id;
        split.Tick(20);
        Node.parts=new[]{ new Node{uid="3"},new Node{uid="4"} };
        Check(SplitSeat.WaitForSplit(packet),"the child arrived before separation");
        Node.parts[0].uid="99";
        Check(!SplitSeat.WaitForSplit(packet),"unrelated vessel");
        Node.parts[0].uid="3";
        a.parts.RemoveRange(2,2);
        b.Add(3,true,2);
        b.Add(4,false,6);
        split.Tick(20.1f);
        Check(!SplitSeat.WaitForSplit(packet),"child ready");
        Check(!split.Eligible(b),"too early");
        Planetarium.ut+=2;
        Check(!split.Eligible(b),"too close to the parent");
        b.parts[0].transform.position.position=5;
        Check(split.Eligible(b),"valid split");
        ClockClient.Paused=true;
        Check(!split.Take(b.id),"paused");
        ClockClient.Paused=false;
        LockSystem.LockQuery.taken=true;
        Check(!split.Take(b.id),"pilot already present");
        LockSystem.LockQuery.taken=false;
        VesselCommon.IsSpectating=false;
        Check(!split.Take(b.id),"pilot cannot abandon upper stage here");
        VesselCommon.IsSpectating=true;
        b.parts[0].core=false;
        Check(!split.Take(b.id),"no command module");
        b.parts[0].core=true;
        b.parts[0].flightID=1;
        Check(!split.Take(b.id),"duplicate part");
        b.parts[0].flightID=3;
        Check(split.Take(b.id) && split.Waiting && FlightGlobals.ActiveVessel==b,"claim");
        Check(FlightKeys.Joined==Guid.Empty && FlightKeys.Crew==0 &&
            FlightInputHandler.state.mainThrottle==0 && b.ctrlState.wheelThrottle==0,"no input bleed");
        FlightChannel.owned=true;
        split.Tick(21);
        Check(!split.Waiting && !split.Take(b.id),"single acquisition");
        Console.WriteLine("PASS early snapshot, safe separation, focus and control transfer");
        return 0;
    }
}
