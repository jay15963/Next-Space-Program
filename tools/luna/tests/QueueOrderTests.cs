using System;
using System.Collections.Generic;
using LmpClient.Extensions;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.VesselUtilities;

public static partial class SpentTests
{
    // Luna has one FIFO per GUID. A drift image of the upper and the
    // canonical child can both mature before ProcessVesselDecouples runs.
    public static void QueueOrderCases()
    {
        var savedParts=Node.parts;
        var savedWall=UnityEngine.Time.realtimeSinceStartup;
        var savedUt=Planetarium.ut;
        const double split=149.90; // Flight.Split uses Begin at this UT.
        VesselProto Packet(Guid id,string reason,double time=split) =>
            new VesselProto {VesselId=id,SplitReason=reason,GameTime=time,ForceReload=false,
                RawData=new byte[1],NumBytes=1};
        void Parts(int first,int count)
        {
            Node.parts=new Node[count];
            for(int i=0;i<count;i++)Node.parts[i]=new Node{uid=(first+i).ToString()};
        }
        bool Parent(Flight f,VesselProto packet)
        {
            Parts(1,5);
            return SplitSeat.WaitForParentSplit(f.a,packet);
        }
        bool Child(VesselProto packet)
        {
            Parts(6,12);
            return SplitSeat.WaitForSplit(packet);
        }
        try
        {
            foreach(bool childFirst in new[]{false,true})
            {
                SplitSeat.ClearAhead();
                var f=FromRoster();
                var drift=Packet(f.a.id,Flight.DriftReason);
                var child=Packet(f.b.id,Flight.Secondary);
                var parent=Packet(f.a.id,Flight.Primary,split+.5);
                Planetarium.ut=split+.005;
                Check(childFirst ? Child(child)&&Parent(f,drift) : Parent(f,drift)&&Child(child),
                    "both due packets stay queued before split");
                Check(f.a.parts.Count==17 && f.a.parts[5]==f.root && f.root.vessel==f.a &&
                    FlightGlobals.FindVessel(f.b.id)==null && FlightGlobals.ActiveVessel==f.a,
                    "queue inspection must not replace the live parent");
                f.Intact();
                f.Split();
                Planetarium.ut=split+.025;
                Check(!Parent(f,drift) && !Child(child),"release both heads after the real event");
                var ids=new HashSet<uint>();
                foreach(var v in new[]{f.a,f.b})
                    foreach(var p in v.parts)
                        Check(p.vessel==v && ids.Add(p.flightID) && (p.flightID<=5)==(v==f.a),
                            "bad live partition after split");
                Check(ids.SetEquals(f.original) && f.a.parts.Count==5 && f.b.parts.Count==12 &&
                    f.a.rootPart.flightID==1 && f.b.rootPart==f.root && !f.seat.Eligible(f.b),
                    "wrong roots, missing parts or premature seat");
                foreach(var proto in new[]{f.upper,f.lower})
                    foreach(var p in proto.protoPartSnapshots)p.persistentId=2000+p.flightID;
                if(childFirst)f.Image(true,child.GameTime,child.SplitReason,100000);
                f.Image(false,drift.GameTime,drift.SplitReason,200000);
                if(!childFirst)f.Image(true,child.GameTime,child.SplitReason,100000);
                f.Intact();
                Planetarium.ut=parent.GameTime+.005;
                Check(!Parent(f,parent),"canonical upper is already the right shape");
                f.Image(false,parent.GameTime,parent.SplitReason,300000);
                f.Intact();
                Planetarium.ut=153;
                Check(f.seat.Take(f.b.id) && FlightGlobals.ActiveVessel==f.b &&
                    f.dec.isDecoupled && !f.menu.active && !f.dec.stagingEnabled &&
                    f.root.persistentId==12006 && f.b.currentStage==2 &&
                    !f.secondary.isDecoupled && !f.motor.ignited && !SpentDecoupler.TryApply(f.b,f.original),
                    "consume proof exactly once without firing an engine or another stage");
            }

            SplitSeat.ClearAhead();
            var g=FromRoster();
            var q=Packet(g.a.id,Flight.DriftReason);
            Planetarium.ut=split;
            foreach (var situation in new[]{ Vessel.Situations.ORBITING, Vessel.Situations.SUB_ORBITAL, Vessel.Situations.ESCAPING })
            {
                g.a.situation=situation;
                Check(Parent(g,q) && Parent(g,Packet(g.a.id,"Part undocked")),
                    "spectator waits for real separation before replacing the active orbital vessel");
                Check(!Parent(g,Packet(g.a.id,"Crew boarded")),"do not delay EVA boarding");
                SplitSeat.ClearAhead();
            }
            g.a.situation=Vessel.Situations.FLYING;
            Check(Parent(g,q),"inclusive UT and wall origin");
            UnityEngine.Time.realtimeSinceStartup+=.249f;
            Check(Parent(g,q),"still within original wall deadline");
            UnityEngine.Time.realtimeSinceStartup=13.25f;
            Check(!Parent(g,q) && !Parent(g,Packet(g.a.id,Flight.DriftReason)),
                "same-stamp retry cannot renew grace");
            Check(g.a.parts.Count==17 && !SpentDecoupler.TryApply(g.b,g.original),
                "timeout cannot create proof or split the parent");
            g.Intact();
            SplitSeat.ClearAhead();
            Planetarium.ut=split+.999;
            Check(Parent(g,q),"packet younger than one second");
            Planetarium.ut=split+1;
            Check(!Parent(g,q),"UT expiry before wall deadline");
            Planetarium.ut=split+.01;
            SplitSeat.ClearAhead();
            Check(Parent(g,q),"fresh event before rechecks");
            Parts(2,5);
            Check(!SplitSeat.WaitForParentSplit(g.a,q),"cached verdict for a tree without its root");
            Parts(1,5);Node.parts[4].uid="1";
            Check(!SplitSeat.WaitForParentSplit(g.a,q),"cached verdict for a duplicated uid");
            Parts(1,17);
            Check(!SplitSeat.WaitForParentSplit(g.a,q),"unchanged count is not a split");
            ClockClient.SecondsSinceFrame=1;
            Check(!Parent(g,q),"stale heartbeat while waiting");
            ClockClient.SecondsSinceFrame=-.001;
            Check(!Parent(g,q),"negative heartbeat age");
            ClockClient.SecondsSinceFrame=0;
            FlightKeys.Crew=1;
            Check(!Parent(g,q),"no longer sharing the vehicle");
            FlightKeys.Crew=2;
            LockSystem.LockQuery.update="B";
            Check(!Parent(g,q),"transfer of update lock");
            LockSystem.LockQuery.control="B";
            Check(!Parent(g,q),"local pilot owns both locks");
        }
        finally
        {
            LockSystem.LockQuery.control=LockSystem.LockQuery.update="A";
            ClockClient.SecondsSinceFrame=0;
            FlightKeys.Crew=2;
            SplitSeat.ClearAhead();
            SpentDecoupler.Clear();
            SpentOrigin.Reset();
            Node.parts=savedParts;
            UnityEngine.Time.realtimeSinceStartup=savedWall;
            Planetarium.ut=savedUt;
        }
    }
}
