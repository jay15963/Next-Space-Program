using System;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;
using LmpClient.Systems.VesselUpdateSys;
using KSP.UI.Screens;

public static partial class SpentTests
{
    private static Flight PrepareTake(string mode)
    {
        StageHandoff.Reset();
        StageSync.Reset();
        StageManager.calls=0;
        UnityEngine.Time.realtimeSinceStartup=20;
        TimeWarp.fetch=new TimeWarp();
        TimeWarp.CurrentRate=1;
        var f=new Flight();
        foreach(var p in f.a.parts)p.inverseStage=1;
        f.motor.part.inverseStage=2;
        f.Split();
        if(mode=="wireUnknown")f.lower.protoPartSnapshots[0].modules[0].moduleValues.staging=Array.Empty<string>();
        if(mode=="wireEnabled")f.lower.protoPartSnapshots[0].modules[0].moduleValues.staging=new[]{"True"};
        if(mode=="thirdSlot")f.b.parts[1].inverseStage=0;
        if(mode=="secondaryEngine"){
            var p=f.b.parts[2];
            p.Modules.Add(new Motor{part=p});
        }
        if(mode!="missingProof")f.Pair();
        if(mode=="alreadySpent"){
            f.dec.isDecoupled=true;f.dec.stagingEnabled=false;f.menu.active=false;
        }
        f.b.protoVessel=f.lower;
        Planetarium.ut=153;
        if(mode=="initialShutdown")f.motor.engineShutdown=true;
        if(mode=="initialTarget")TimeWarp.fetch.tgt_rate=2;
        Check(f.seat.Take(f.b.id),"take remains available "+mode);
        // OnVesselChange stops spectating and submits a stop request before
        // Control is granted. Simulate its ACK arriving later than compaction.
        if(mode=="pending" || mode=="pendingAck")ClockClient.pending=81;
        VesselCommon.IsSpectating=mode=="stillSpectating";
        if(mode=="initialTarget")TimeWarp.fetch.tgt_rate=1;
        if(mode=="initialShutdown")f.motor.engineShutdown=false;
        FlightGlobals.ready=false;
        f.seat.Tick(20);
        FlightGlobals.ready=true;
        VesselCommon.IsSpectating=false;
        Check(f.b.currentStage==2,"no forced index on focus");
        // Simulate the actual local SetCurrentStage observed in frame 39231.
        f.b.currentStage=1;
        f.motor.part.inverseStage=0;
        f.root.inverseStage=-1;
        f.seat.Tick(20.05f);
        return f;
    }

    private static VesselUpdate Deliver(Flight f,int index,double stamp=152,string situation="FLYING")
    {
        var packet=new VesselUpdate {VesselId=f.b.id,Stage=index,GameTime=stamp,
            Name="secondary",Type="Probe",Situation=situation,MissionTime=71};
        var queue=new VesselUpdateQueue();
        queue.Enqueue(packet);
        StageSync.Drain(queue);
        Check(queue.recycled==1&&queue.Count==0&&packet.Stage==index,"packet and recycling");
        return packet;
    }

    public static void RunHandoff(bool guarded)
    {
        var f=PrepareTake("123");
        Deliver(f,2);
        Check(f.b.currentStage==(guarded?1:2),"reproduce old secondary overwrite");
        Check(StageManager.calls==(guarded?0:1),"recalc only on normal path");
        Check(f.b.missionTime==71&&f.lower.missionTime==71&&f.lower.stage==2,"Luna metadata and raw proto");
        Check(f.dec.isDecoupled&&!f.dec.stagingEnabled&&!f.menu.active&&!f.motor.EngineIgnited,"no rearm");
        if(!guarded){Console.WriteLine("CONTROL 123 reproduced 2 -> 1 -> 2");return;}
        Deliver(f,2,152.25);
        Check(f.b.currentStage==1&&StageManager.calls==0,"repeated old layout");
        Deliver(f,0,152.5);
        Check(f.b.currentStage==0&&StageManager.calls==1,"genuine lower stage");
        f=PrepareTake("alreadySpent");
        Deliver(f,2);
        Check(f.b.currentStage==1,"already disabled with validated proof");

        foreach(var mode in new[]{"pending","pendingAck"})
        {
            f=PrepareTake(mode);
            Check(ClockClient.Warping&&ClockClient.Current.Rate==1&&TimeWarp.CurrentRate==1&&TimeWarp.fetch.tgt_rate==1,
                "pending 1x with normal physics");
            if(mode=="pendingAck")ClockClient.pending=0;
            UnityEngine.Time.realtimeSinceStartup=21.034f;
            Deliver(f,2);
            Check(f.b.currentStage==1 && StageManager.calls==0,"1x handoff preserved "+mode);
            Deliver(f,0,152.25);
            Check(f.b.currentStage==0 && StageManager.calls==1,"valid stage during 1x request "+mode);
        }
        foreach(var mode in new[]{"wirePhysical","wireTarget","wireRate"})
        {
            f=PrepareTake(mode);
            ClockClient.pending=84;
            if(mode=="wirePhysical")TimeWarp.CurrentRate=1.25f;
            if(mode=="wireTarget")TimeWarp.fetch.tgt_rate=2;
            if(mode=="wireRate")ClockClient.Current.Rate=2;
            Deliver(f,2);
            Check(f.b.currentStage==2&&StageManager.calls==1,"rate changed between poll and drain "+mode);
        }
        foreach(string m in new[]{"wireUnknown","wireEnabled","missingProof","secondaryEngine","thirdSlot","owner","focus","scene",
            "session","clock","expired","paused","packed","activeEngine","slotEdit","reactivated","root",
            "id","extraPart","reference","remoteControl","changedLayout","previousSample","changedIndex",
            "serverRate","targetRate","physicsRate","noWarp","initialTarget","initialShutdown",
            "stillSpectating","spectator","engineShutdown"})
        {
            f=PrepareTake(m);
            switch(m)
            {
                case "owner": LockSystem.LockQuery.secondary="Other";break;
                case "focus": FlightGlobals.ActiveVessel=f.a;break;
                case "scene": HighLogic.LoadedSceneIsFlight=false;break;
                case "session": ClockClient.Current.Session++;break;
                case "clock": ClockClient.HasClock=false;break;
                case "expired": UnityEngine.Time.realtimeSinceStartup=22.1f;break;
                case "paused": ClockClient.Paused=true;break;
                case "serverRate": ClockClient.Current.Rate=2;break;
                case "targetRate": ClockClient.pending=82;TimeWarp.fetch.tgt_rate=2;break;
                case "physicsRate": ClockClient.pending=83;TimeWarp.CurrentRate=1.25f;break;
                case "noWarp": TimeWarp.fetch=null;break;
                case "spectator": VesselCommon.IsSpectating=true;break;
                case "engineShutdown": f.motor.engineShutdown=true;break;
                case "packed": f.b.packed=true;break;
                case "activeEngine": f.motor.EngineIgnited=true;break;
                case "slotEdit": f.b.parts[1].inverseStage=3;break;
                case "reactivated": f.dec.stagingEnabled=true;break;
                case "root": f.root.inverseStage=1;break;
                case "id": f.b.parts[1].flightID++;break;
                case "extraPart": f.b.Add(99,false,40);break;
                case "reference": f.b.parts[1]=new Part{vessel=f.b,flightID=f.b.parts[1].flightID};break;
                case "remoteControl":LockSystem.LockQuery.taken=true;break;
                case "changedLayout": f.motor.part.inverseStage=1;break;
                case "changedIndex": f.b.currentStage=0;break;
            }
            f.seat.Tick(20.25f);
            // A revoked watch must stay revoked even when all rates return to 1x.
            TimeWarp.fetch=new TimeWarp();
            TimeWarp.CurrentRate=1;
            ClockClient.Current.Rate=1;
            FlightGlobals.ActiveVessel=f.b;
            HighLogic.LoadedSceneIsFlight=true;
            VesselCommon.IsSpectating=false;
            ClockClient.Paused=ClockClient.Warping=false;
            LockSystem.LockQuery.taken=false;
            Deliver(f,2,m=="previousSample"?149:152);
            Check(f.b.currentStage==2&&StageManager.calls==1,"preserve legitimate update "+m);
        }
        f=PrepareTake("grant");
        LockSystem.LockQuery.control=LockSystem.LockQuery.update="B";
        LockSystem.LockQuery.taken=FlightChannel.owned=true;
        f.seat.Tick(20.3f);
        Deliver(f,2);
        Check(f.b.currentStage==1,"Luna still ignores own grant");
        LockSystem.LockQuery.control=LockSystem.LockQuery.update="A";
        LockSystem.LockQuery.taken=FlightChannel.owned=false;
        Deliver(f,2,152.5);
        Check(f.b.currentStage==2,"previous grant never revives");
        f=PrepareTake("manual");
        Deliver(f,3);
        Check(f.b.currentStage==3&&StageManager.calls==1,"manual increase not filtered");
        f=PrepareTake("orbit");
        Deliver(f,2,152,"ORBITING");
        Check(f.b.currentStage==2&&f.b.situation==Vessel.Situations.ORBITING,"situation changed");
        f=PrepareTake("duplicate");
        Deliver(f,2);
        Deliver(f,3,152);
        Check(f.b.currentStage==1&&StageManager.calls==0,"stage gate still discards duplicate UT");
        Console.WriteLine("PASS stage handoff: "+checks+" assertions");
    }
}
