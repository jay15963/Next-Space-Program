using System;
using System.Collections.Generic;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;

public static partial class SpentTests
{
    // Simulate the KSC swap, then reuse the exact returned snapshots in Load.
    // A later BackupVessel may regenerate snapshot objects without replacing Parts.
    private static Flight FromRoster(int top=5, int lower=12, double time=0, string reason=null,
        Action<Flight,ConfigNode> raw=null, Action<Flight,ProtoVessel> constructed=null,
        Action<Flight,ProtoVessel> beforeLoad=null, bool restored=false, bool failed=false,
        bool replay=false, bool partial=false)
    {
        SpentOrigin.Reset();
        HighLogic.LoadedSceneIsFlight=true;
        HighLogic.LoadedScene=GameScenes.FLIGHT;
        UnityEngine.Time.realtimeSinceStartup=10;
        var f=new Flight(top,lower);
        var v=f.a;
        HighLogic.LoadedScene=GameScenes.SPACECENTER;
        HighLogic.LoadedSceneIsFlight=false;
        v.loaded=false;
        v.situation=Vessel.Situations.PRELAUNCH;
        var prior=Flight.Proto(v);
        prior.vesselRef=v;
        v.protoVessel=prior;
        foreach(var p in prior.protoPartSnapshots) p.pVesselRef=prior;
        var origin=SpentOrigin.Open(v,time,reason);
        var node=ConfigNode.Make(prior);
        node.fields["sit"]=new[]{"PRELAUNCH"};
        raw?.Invoke(f,node);
        origin?.Capture(node);
        // Recycle the packet before swap. Values in node can never authorize a later ID.
        node.parts[0].fields["persistentId"][0]="99";
        node.parts=null;
        var fresh=Flight.Proto(v);
        foreach(var p in fresh.protoPartSnapshots)
        {
            p.pVesselRef=fresh;
            if(!partial || p.flightID==f.root.flightID) p.persistentId+=10000;
        }
        fresh.vesselRef=v;
        v.protoVessel=fresh;
        constructed?.Invoke(f,fresh);
        if(!failed)origin?.Swapped(v,fresh);
        if(replay){
            // Reuse a queue slot and try to publish the same receipt twice.
            var replacement=Flight.Proto(v);
            foreach(var p in replacement.protoPartSnapshots){ p.pVesselRef=replacement; p.persistentId+=10000; }
            replacement.vesselRef=v;
            v.protoVessel=replacement;
            origin?.Swapped(v,replacement);
            fresh=replacement;
        }
        HighLogic.LoadedScene=GameScenes.FLIGHT;
        HighLogic.LoadedSceneIsFlight=true;
        UnityEngine.Time.realtimeSinceStartup=13;
        v.loaded=true;
        for(int i=0;i<v.parts.Count;i++){
            var p=v.parts[i];
            var s=fresh.protoPartSnapshots[i];
            p.protoPartSnapshot=s;
            s.partRef=p;
            p.persistentId=s.persistentId;
        }
        beforeLoad?.Invoke(f,fresh);
        SpentOrigin.Loaded(v);
        v.situation=Vessel.Situations.FLYING;
        if(restored){
            v.protoVessel=Flight.Proto(v);
            v.protoVessel.vesselRef=v;
            for(int i=0;i<v.parts.Count;i++){
                var p=v.parts[i];
                var s=v.protoVessel.protoPartSnapshots[i];
                p.protoPartSnapshot=s;
                s.pVesselRef=v.protoVessel;
                s.partRef=p;
            }
        }
        return f;
    }

    private static void Prove(Flight f,bool pass,string reason,Action<Flight> change=null,bool reverse=false)
    {
        var proof=f.Begin();
        bool applied=false;
        if(proof!=null)
        {
            f.b.parts=f.a.parts.GetRange(f.keep,f.a.parts.Count-f.keep);
            f.a.parts.RemoveRange(f.keep,f.a.parts.Count-f.keep);
            foreach(var p in f.b.parts) p.vessel=f.b;
            FlightGlobals.Vessels.Add(f.b);
            proof.Separated(f.b);
            f.upper=Flight.Proto(f.a);
            f.lower=Flight.Proto(f.b);
            foreach(var proto in new[]{f.upper,f.lower})
                foreach(var p in proto.protoPartSnapshots) p.persistentId=2000+p.flightID;
            Planetarium.ut=151;
            change?.Invoke(f);
            if(pass) f.RemapAndRecycle(reverse);
            else if(reverse) { f.Parent(); f.Child(); }
            else f.Pair();
            applied=SpentDecoupler.TryApply(f.b,f.original);
        }
        Check(applied==pass && f.dec.isDecoupled==pass && f.menu.active!=pass,reason);
        Check(!f.secondary.isDecoupled && !f.motor.ignited && f.b.currentStage==2 &&
              f.b.ctrlState.mainThrottle==1,reason+": no collateral change");
    }

    private static void OriginCases()
    {
        Prove(FromRoster(),true,"zero-UT prelaunch repeat");
        Prove(FromRoster(2,3,8,"sync",restored:true),true,"part continuity across snapshot rebuild",reverse:true);
        Prove(FromRoster(2,1,partial:true),true,"only the cut PID remapped");
        Prove(FromRoster(time:0,reason:"Part decoupled"),false,"split packet cannot seed roster");
        Prove(FromRoster(time:double.NaN),false,"NaN source UT");
        Prove(FromRoster(time:150),false,"future source UT");
        Prove(FromRoster(time:149.9),false,"same source UT as split");
        Prove(FromRoster(failed:true),false,"failed swap has no receipt");
        Prove(FromRoster(replay:true),false,"reused swap receipt");
        Prove(FromRoster(raw:(f,r)=>r.fields["pid"][0]=Guid.NewGuid().ToString()),false,"redirected node");
        Prove(FromRoster(raw:(f,r)=>r.parts[2].fields["uid"][0]="1"),false,"duplicate wire uid");
        Prove(FromRoster(raw:(f,r)=>r.parts[2].fields["persistentId"][0]="900"),false,"wire PID disagrees with prior");
        Prove(FromRoster(raw:(f,r)=>r.fields["sit"][0]="FLYING"),false,"late update");
        Prove(FromRoster(constructed:(f,p)=>p.protoPartSnapshots[1].persistentId=2001),false,"reassigned PID aliases wire");
        Prove(FromRoster(constructed:(f,p)=>p.protoPartSnapshots[1].persistentId=12001),false,"duplicate local PID");
        Prove(FromRoster(constructed:(f,p)=>p.protoPartSnapshots[1].flightID=500),false,"wire/live UID mismatch");
        Prove(FromRoster(beforeLoad:(f,p)=>p.protoPartSnapshots[0].partRef=f.root),false,"redirected snapshot backlink");
        Prove(FromRoster(beforeLoad:(f,p)=>f.root.protoPartSnapshot=p.protoPartSnapshots[0]),false,"redirected live part");
        Prove(FromRoster(beforeLoad:(f,p)=>p.protoPartSnapshots[2].pVesselRef=new ProtoVessel()),false,"redirected vessel");
        Prove(FromRoster(beforeLoad:(f,p)=>{
            var s=p.protoPartSnapshots[1];
            s.partRef.protoPartSnapshot=p.protoPartSnapshots[1]=new ProtoPartSnapshot {
                pVesselRef=p,partRef=s.partRef,flightID=s.flightID,persistentId=s.persistentId };
        }),false,"equal replacement snapshot lacks reference continuity");
        var x=FromRoster(beforeLoad:(f,p)=>{ ClockClient.SecondsSinceFrame=3; LockSystem.LockQuery.update=null; });
        ClockClient.SecondsSinceFrame=0;
        LockSystem.LockQuery.update="A";
        Prove(x,true,"stale loading frame may bind only; fresh locks still required at split");
        x=FromRoster(beforeLoad:(f,p)=>ClockClient.SecondsSinceFrame=3);
        Prove(x,false,"continued stale clock cannot authorize flight");
        x=FromRoster(beforeLoad:(f,p)=>ClockClient.Current.Session++);
        ClockClient.Current.Session--;
        Prove(x,false,"foreign session at load");
        x=FromRoster(beforeLoad:(f,p)=>{
            var clone=new ProtoVessel{vesselID=p.vesselID,vesselRef=f.a,protoPartSnapshots=p.protoPartSnapshots};
            foreach(var s in clone.protoPartSnapshots)s.pVesselRef=clone;
            f.a.protoVessel=clone;
        });
        Prove(x,false,"equal proto wrapper with relocated snapshots");
        x=FromRoster();
        var impostor=new Vessel{id=x.a.id, parts=x.a.parts};
        foreach(var p in impostor.parts) p.vessel=impostor;
        FlightGlobals.ActiveVessel=impostor; FlightGlobals.Vessels[0]=impostor;
        Check(SpentDecoupler.Begin(impostor,x.root,x.root.flightID,x.b.id,149.9)==null,
            "moved all live Parts to another instance with same GUID");
        x=FromRoster();
        x.a.parts[1]=new Part{flightID=2,persistentId=12002,vessel=x.a};
        Prove(x,false,"equal replacement Part");
        x=FromRoster();x.a.parts[1].persistentId++;
        Prove(x,false,"PID changed after loading");
        x=FromRoster(); ClockClient.Current.Session++;
        Prove(x,false,"another session");
        x=FromRoster(); LockSystem.LockQuery.update=LockSystem.LockQuery.control="NewOwner";
        Prove(x,false,"different owner");
        x=FromRoster(); UnityEngine.Time.realtimeSinceStartup=311;
        Prove(x,false,"receipt expired");
        x=FromRoster(); SpentOrigin.Reset();
        Prove(x,false,"cache reset");
        x=FromRoster(); Check(x.Begin()!=null,"initial origin available"); Prove(x,false,"receipt cannot be replayed");
        x=FromRoster(); Prove(x,false,"incorrect original PID on child",
            f=>f.lower.protoPartSnapshots[0].persistentId=f.root.persistentId);
        x=FromRoster(); Prove(x,false,"incorrect original PID on parent",
            f=>f.upper.protoPartSnapshots[0].persistentId=f.a.rootPart.persistentId,reverse:true);
        SpentOrigin.Reset();
    }
}
