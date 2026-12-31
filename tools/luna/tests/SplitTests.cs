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

    private static void ParentOrder(Vessel v)
    {
        var packet = new VesselProto { VesselId=v.id, GameTime=Planetarium.ut-.005,
            RawData=new byte[1], NumBytes=1, SplitReason="Part count drift (active vessel)" };
        bool Wait() => SplitSeat.WaitForParentSplit(v,packet);
        Node.parts=new[]{new Node{uid="1"},new Node{uid="2"}};
        float start=UnityEngine.Time.realtimeSinceStartup;
        Check(Wait(),"defer shrinking parent with original root");
        UnityEngine.Time.realtimeSinceStartup=start+.24f;
        Check(Wait(),"preserve FIFO while decouple pending");
        UnityEngine.Time.realtimeSinceStartup=start+.25f;
        Check(!Wait() && !Wait(),"expired hold must not renew during the same tick");
        UnityEngine.Time.realtimeSinceStartup=start+.4f;
        Check(!Wait(),"expired hold cannot restart");
        SplitSeat.ClearAhead();
        UnityEngine.Time.realtimeSinceStartup=start;
        packet.SplitReason="Part decoupled";
        Check(Wait(),"canonical parent can lead event");
        ClockClient.Current.Revision++;
        Check(!Wait(),"new clock revision");
        ClockClient.Current.Revision--;
        LockSystem.LockQuery.control=LockSystem.LockQuery.update="C";
        Check(!Wait(),"owner changed");
        LockSystem.LockQuery.control="A";
        Check(!Wait(),"partial handoff");
        LockSystem.LockQuery.control=LockSystem.LockQuery.update="B";
        Check(!Wait(),"local parent");
        LockSystem.LockQuery.control=LockSystem.LockQuery.update="A";
        ClockClient.Paused=true;
        Check(!Wait(),"emergency");
        ClockClient.Paused=false;
        ClockClient.Warping=true;
        Check(!Wait(),"warp");
        ClockClient.Warping=false;
        ClockClient.SecondsSinceFrame=1;
        Check(!Wait(),"stale clock");
        ClockClient.SecondsSinceFrame=0;
        VesselCommon.IsSpectating=false;
        Check(!Wait(),"only spectator");
        VesselCommon.IsSpectating=true;
        FlightKeys.Crew=1;
        Check(!Wait(),"solo flight");
        FlightKeys.Crew=2;
        packet.ForceReload=true;
        Check(!Wait(),"forced load follows Luna");
        packet.ForceReload=false;
        packet.SplitReason="";
        Check(!Wait(),"inventory");
        packet.SplitReason="Part decoupled";
        packet.NumBytes=2;
        Check(!Wait(),"length");
        packet.NumBytes=1;
        packet.GameTime=Planetarium.ut-1;
        Check(!Wait(),"old event");
        packet.GameTime=Planetarium.ut+.01;
        Check(!Wait(),"future event");
        packet.GameTime=Planetarium.ut;
        foreach (var uid in new[]{"0","1","999",null,"bad"}) {
            Node.parts[1].uid=uid;
            Check(!Wait(),"invalid or repeated uid");
        }
        Node.parts[0].uid="3"; Node.parts[1].uid="4";
        Check(!Wait(),"missing root");
        Node.parts=new[]{new Node{uid="1"},new Node{uid="2"},new Node{uid="3"},new Node{uid="4"}};
        Check(!Wait(),"unchanged assembly");
        Node.parts=new[]{new Node{uid="1"},new Node{uid="2"}};
        Check(Wait() && v.parts.Count==4 && v.currentStage==2,"no side effects");
        SplitSeat.ClearAhead();
    }

    public static int Main()
    {
        var parent=new Vessel();
        parent.Add(1,true,0);
        parent.packed=true;
        SplitSeat.RefreshRemoteParent(parent);
        parent.packed=false;
        parent.situation=Vessel.Situations.ORBITING;
        SplitSeat.RefreshRemoteParent(parent);
        parent.situation=Vessel.Situations.FLYING;
        ClockClient.Paused=true;
        SplitSeat.RefreshRemoteParent(parent);
        ClockClient.Paused=false;
        LockSystem.LockQuery.update="B";
        SplitSeat.RefreshRemoteParent(parent);
        LockSystem.LockQuery.update="A";
        LockSystem.LockQuery.control="B";
        SplitSeat.RefreshRemoteParent(parent);
        LockSystem.LockQuery.control="A";
        Check(parent.precalc.Calls==0,"no refresh outside live remote physics");
        SplitSeat.RefreshRemoteParent(parent);
        Check(parent.precalc.Calls==1,"immediate remote parent refresh");
        var child=new Vessel();
        LockSystem.LockQuery.update="B";
        SplitSeat.RefreshLocalParent(parent,child);
        VesselCommon.IsSpectating=false;
        SplitSeat.RefreshLocalParent(parent,null);
        SplitSeat.RefreshLocalParent(parent,parent);
        LockSystem.LockQuery.update="A";
        SplitSeat.RefreshLocalParent(parent,child);
        Check(parent.precalc.Calls==1,"no local refresh without a real split and update ownership");
        LockSystem.LockQuery.update="B";
        SplitSeat.RefreshLocalParent(parent,child);
        Check(parent.precalc.Calls==2,"immediate sender refresh");
        LockSystem.LockQuery.update="A";
        VesselCommon.IsSpectating=true;

        var split=new SplitSeat();
        var a=FlightGlobals.ActiveVessel;
        var b=FlightGlobals.child;
        var packet=new VesselProto{VesselId=b.id};
        a.Add(1,true,0); a.Add(2,false,1); a.Add(3,true,2); a.Add(4,false,3);
        FlightKeys.Joined=a.id;
        split.Tick(20);
        ParentOrder(a);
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
        SplitSeat.SetAhead(b.id,true);
        Check(!split.Take(b.id),"future booster");
        SplitSeat.SetAhead(b.id,false);
        SplitSeat.SetAhead(a.id,true);
        Check(!split.Take(b.id),"future parent");
        SplitSeat.ClearAhead();
        SplitOrbit.blocked=b;
        Check(!split.Eligible(b) && !split.Take(b.id) && !split.Waiting &&
              FlightGlobals.ActiveVessel==a && FlightKeys.Joined==a.id,"pending physical orbit");
        SplitOrbit.blocked=a;
        Check(split.Eligible(b),"other vessel may wait independently");
        SplitOrbit.blocked=null;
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
        LockSystem.LockQuery.taken=true;
        LockSystem.LockQuery.control="B";
        FlightChannel.owned=true;
        Check(split.Tick(21)==null && split.Waiting,"control before update");
        LockSystem.LockQuery.update="B";
        Check(split.Tick(21.1f)=="Controle do estágio confirmado.","both permissions");
        Check(!split.Waiting && !split.Take(b.id),"single acquisition");
        Console.WriteLine("PASS early snapshot, safe separation, focus and control transfer");
        return 0;
    }
}
