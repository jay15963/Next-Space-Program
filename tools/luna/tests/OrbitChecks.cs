using System;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.Systems.VesselPositionSys.ExtensionMethods;
using LmpClient.VesselUtilities;

public static class OrbitChecks
{
    private const double Split=149.30526;
    private static int count;
    private static void Check(bool ok,string name)
    {
        if(!ok) throw new Exception(name);
        count++;
    }

    private static OrbitDriver SplitChild(bool prior=false,bool orbital=false)
    {
        var home=new CelestialBody();
        var upper=new Vessel {mainBody=home};
        var child=new Vessel {mainBody=home};
        if (orbital) upper.situation=child.situation=Vessel.Situations.ORBITING;
        FlightGlobals.ActiveVessel=upper;
        VesselPositionSystem.Singleton.Queued=true;
        LockSystem.LockQuery=new Query();
        ClockClient.Paused=false;
        VesselCommon.IsSpectating=true;
        Planetarium.Now=149.44575;
        if(!prior) SplitOrbit.Begin(upper,child,Split);
        return new OrbitDriver {vessel=child,Before=prior};
    }

    private static VesselPositionUpdate Packet(Vessel v)
    {
        var packet=new VesselPositionUpdate {VesselId=v.id,Body=v.mainBody,GameTimeStamp=Split};
        packet.KspOrbit.UpdateFromStateVectors(new Vector3d(625442.62,1,0),new Vector3d(374.47,180,1),v.mainBody,Split);
        return packet;
    }

    private static void Pose(Vessel v,VesselPositionUpdate packet) => v.SetVesselPosition(packet,packet,1);

    private static void DeferredPosition()
    {
        var d=SplitChild();
        var v=d.vessel;
        var from=Packet(v);
        var to=Packet(v);
        to.GameTimeStamp+=.02;
        int calls=0;
        SurfaceReplica.FirstPosition=(ship,a,b,fraction,now)=>{
            Check(ship==v && a==from && b==to && fraction==.25f && now==Planetarium.Now,
                  "first position guard receives original pair, fraction and UT");
            return ++calls==1;
        };
        try {
            v.SetVesselPosition(from,to,.25f);
            Check(calls==1 && d.orbit.Writes==0 && v.protoVessel.Count==0 && !SplitOrbit.Ready(v),
                  "held pair cannot write or certify the orbit");
            d.Tick();
            Check(d.Checks==1 && d.InvalidSOI==0 && d.Predicted==0 && !SplitOrbit.Ready(v),
                  "held position keeps physical SOI checks");
            var before=d.orbit.Writes;
            v.SetVesselPosition(from,to,.25f);
            Check(calls==2 && d.orbit.Writes==before+1 && v.protoVessel.Count==1 && SplitOrbit.Ready(v),
                  "released pair writes and certifies once");
            d.Tick();
            Check(d.Predicted==1 && d.InvalidSOI==0,"released position enables valid prediction");
        }
        finally { SurfaceReplica.FirstPosition=null; }
    }

    public static string Run()
    {
        // The original upstream client has a queue but no applied orbit. Its Start
        // calculation does not seed a conic. The next caller reads NaN.
        var old=SplitChild(prior:true);
        old.TrackRigidbody(old.referenceBody,0);
        Check(!old.orbit.Initialized,"Luna leaves orbit uninitialized");
        old.Tick();
        Check(old.Predicted==1 && old.InvalidSOI==1,"Luna reproduces bad dominant-body input");

        var d=SplitChild();
        var v=d.vessel;
        Check(!SplitOrbit.Ready(v),"initially locked out");
        d.TrackRigidbody(d.referenceBody,0);
        Check(d.orbit.Initialized && d.pos.y==15 && d.pos.z==9 &&
            d.vel.x==375 && d.vel.z==182,"physical seed & axes even with queue");
        for(int i=0;i<3;i++) d.Tick();
        Check(d.Checks==3 && d.Predicted==0 && d.InvalidSOI==0,"one valid physical test every tick");
        Check(!SplitOrbit.Ready(v),"local conic alone is not a packet");
        d.RealBoundary=true; d.Tick();
        Check(d.Checks==4 && d.Crossings==1 && d.InvalidSOI==0,"real crossing delivered before packet");
        var packet=Packet(v);
        Pose(v,packet);
        Check(v.protoVessel.Count==1 && SplitOrbit.Ready(v),"applied first packet");
        d.Tick();
        Check(d.Predicted==1 && d.InvalidSOI==0,"normal projected check after application");

        d=SplitChild(); v=d.vessel;
        d.Tick();
        Check(d.Checks==1 && d.Predicted==0 && d.orbit.Initialized,"no Start case");
        VesselPositionSystem.Singleton.Queued=false;
        d.Tick();
        Check(d.Checks==2 && d.orbit.Writes==2 && !SplitOrbit.Ready(v),"empty queue");
        VesselPositionSystem.Singleton.Queued=true;
        v.rootPart.rb.isKinematic=true;
        d.Tick();
        Check(d.Checks==3 && d.orbit.Writes==3,"Luna uses physical velocityD with kinematic root");
        v.velocityD=new Vector3d(double.NaN,0,0);
        d.Tick();
        Check(d.Checks==4 && d.orbit.Writes==3 && !SplitOrbit.Ready(v),"invalid velocity still checks physical SOI");
        v.velocityD=new Vector3d(100,0,0);
        v.CoMD=new Vector3d(double.NaN,0,0);
        v.precalc.Recalc=()=>v.CoMD=new Vector3d(625445,0,0);
        d.RealBoundary=true; d.Tick();
        Check(d.Checks==5 && d.Crossings==1 && d.InvalidSOI==0,"valid recomputed center delivers real crossing");
        v.CoMD=new Vector3d(double.NaN,0,0);
        v.precalc.Recalc=null; d.Tick();
        Check(d.Checks==5 && d.InvalidSOI==0 && !SplitOrbit.Ready(v),"no fabricated center");
        v.CoMD=new Vector3d(625446,0,0);
        d.Tick();
        Check(d.Checks==6 && d.InvalidSOI==0,"next valid center restored");

        foreach(var bad in new Action<VesselPositionUpdate>[] {
            t=>t.GameTimeStamp=Split-.02,
            t=>t.GameTimeStamp=double.NaN,
            t=>t.VesselId=Guid.NewGuid(),
            t=>t.KspOrbit.pos=new Vector3d(double.NaN,0,0),
            t=>t.KspOrbit.vel=new Vector3d(double.PositiveInfinity,0,0),
            t=>t.KspOrbit.vel=new Vector3d()
        }){
            d=SplitChild();v=d.vessel;
            packet=Packet(v);bad(packet);Pose(v,packet);
            Check(v.protoVessel.Count==0 && !SplitOrbit.Ready(v),"reject bad first packet");
            d.Tick();
            Check(d.Checks==1 && d.InvalidSOI==0,"bad first packet keeps physical check");
            Pose(v,Packet(v));
            Check(SplitOrbit.Ready(v),"new valid packet can establish proof");
        }
        d=SplitChild(); v=d.vessel;
        v.protoVessel.Fail=true;
        try { Pose(v,Packet(v)); throw new Exception("pose should fail"); }
        catch (InvalidOperationException) {}
        Check(!SplitOrbit.Ready(v),"partial write cannot certify");

        d=SplitChild(); v=d.vessel;
        Planetarium.Now+=12;
        v.situation=Vessel.Situations.ORBITING;
        d.RealBoundary=true; d.Tick();
        Check(!SplitOrbit.Ready(v) && d.Crossings==1 && d.InvalidSOI==0,"elapsed UT / orbital label no bypass");
        var other=new Vessel {id=v.id, situation=Vessel.Situations.ORBITING};
        Check(!SplitOrbit.Ready(other),"reloaded object with same id is unproven");
        ClockClient.Current.Session++;
        Check(!SplitOrbit.Ready(v),"expired watch stays unproven");
        Pose(v,Packet(v));
        Check(!SplitOrbit.Ready(v),"late previous session cannot certify");
        d=SplitChild(orbital:true); v=d.vessel;
        Check(SplitOrbit.Ready(v),"unrelated orbital handoff preserved after expiry");
        Pose(v,Packet(v)); d.RealBoundary=true; d.Tick();
        Check(SplitOrbit.Ready(v) && d.Predicted==1 && d.Crossings==1,"orbital delivery plus legitimate check");

        d=SplitChild();v=d.vessel;
        LockSystem.LockQuery.Grant=false;
        Pose(v,Packet(v));
        Check(!SplitOrbit.Ready(v),"first packet without update lock cannot pilot");
        LockSystem.LockQuery.Grant=true;
        Check(SplitOrbit.Ready(v),"expected updater appears");
        LockSystem.LockQuery.Update="other";
        Check(!SplitOrbit.Ready(v),"changed owner invalidates");
        LockSystem.LockQuery.Update="host";
        Check(!SplitOrbit.Ready(v),"reacquiring a lost context is not proof");
        foreach(var expire in new Action[] {
            ()=>ClockClient.Current.Session++,
            ()=>LockSystem.LockQuery.Owner="handoff",
            ()=>VesselCommon.IsSpectating=false
        }){
            d=SplitChild(); v=d.vessel;
            expire();
            Check(!SplitOrbit.Ready(v),"old authority never certifies");
            d.TrackRigidbody(d.referenceBody,0);
            d.RealBoundary=true;
            d.Tick();
            Check(d.InvalidSOI==0 && d.Crossings==1 && d.Predicted==0,
                  "expired authority still requires a physical dominant-body check");
            Pose(v,Packet(v));
            Check(!SplitOrbit.Ready(v),"late packet never renews expired eligibility");
            d.Tick();
            Check(d.Predicted==1 && d.InvalidSOI==0,"valid applied orbit ends physical guard only");
        }
        d=SplitChild(); v=d.vessel;
        d.updateMode=OrbitDriver.UpdateMode.UPDATE;
        Pose(v,Packet(v));d.Tick();
        Check(d.Predicted==1 && d.InvalidSOI==0,"standard UPDATE orbit retained");
        DeferredPosition();
        return count+" assertions passed. Control invalid checks="+old.InvalidSOI;
    }
}
