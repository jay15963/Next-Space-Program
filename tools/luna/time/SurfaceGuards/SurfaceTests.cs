using System;
using Wire=Nsp.Time.Wire;
using System.Collections;
using System.Reflection;
using UnityEngine;
using LmpClient.Nsp;
using LmpClient.Systems.VesselPositionSys;
using Locks=LmpClient.Systems.Lock.LockSystem.LockQuery;
public static class SurfaceTests
{
    static CelestialBody body=new CelestialBody();
    static int count;
    static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception(label);
        ++count;
    }
    static void Close(double value,double expected,string name)=>Check(Math.Abs(value-expected)<.0001,name+" "+value);
    static void Own(Vessel v,string who)=>Locks.control[v.id]=Locks.updates[v.id]=who;
    static Vessel Ship(string who,double height=25000,double speed=300)
    {
        var v=new Vessel{mainBody=body,altitude=height,srf_velocity=new Vector3d(speed)};
        v.parts.Add(new Part{vessel=v,worldCenterOfMass=(Vector3)new Vector3d(625005)});
        v.protoVessel=new ProtoVessel{vesselID=v.id};
        v.rootPart.transform.position=(Vector3)new Vector3d(625005);
        FlightGlobals.fleet[v.id]=v;
        Own(v,who);
        return v;
    }
    static object Field(string name)=>typeof(SurfaceReplica).GetField(name,BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
    static IDictionary Anchors=>(IDictionary)Field("anchors");
    static VesselPositionUpdate Packet(Vessel v,double ut,double speed)=>new VesselPositionUpdate{
        Body=body,Vessel=v,VesselId=v.id,GameTimeStamp=ut,Velocity=new Vector3d(speed)};
    static bool Align(Vessel v,double ut,double speed,double now=100.5)
    {
        var pos=new Vector3d(625000);
        return SurfaceReplica.Align(v,Packet(v,ut,speed),Packet(v,ut,speed),body,1,now,ref pos);
    }
    static void Capture(Vessel v)=>SurfaceReplica.RememberPause(v.id,100);
    static void Both(bool reverse)
    {
        var a=Ship("Local");FlightGlobals.ActiveVessel=a;
        var u=Ship("B");var v=Ship("C",26000,350);
        SurfaceReplica.BeginPause();
        SurfaceReplica.ConfirmedRotation(a,v.id,100,1,0);
        Capture(reverse?u:v);Capture(a);Capture(reverse?v:u);
        Check(Anchors.Count==2 && (Guid)Field("returning")==a.id && (Guid)Field("phasePeer")==v.id,"anchor order");
        Check(Align(u,99,309),"coasting bridge");
        Close(u.altitude,25000+150-.5*9*.25,"coast drop U");
        Check(Align(v,99,342),"powered bridge");
        Close(v.altitude,26000+175,"no drop V");
        Capture(u);
        Check(Align(u,100,0),"zero sample bridge U");
        Close(u.altitude,25000+150-.5*9*.25,"zero does not remove evidence from U");
        Check(Align(v,100,0),"zero sample bridge V");
        Close(v.altitude,26000+175,"U coast cannot leak to V");
        SurfaceReplica.BeginPause();
        Check(Anchors.Count==0 && (Guid)Field("returning")==Guid.Empty &&
            (Guid)Field("phasePeer")==Guid.Empty,"clean next pause");
    }
    static void Invalid(string which)
    {
        var v=Ship("Remote");
        SurfaceReplica.BeginPause();Capture(v);
        var target=v;
        if(which=="other")Own(v,"Other");
        if(which=="none")Own(v,null);
        if(which=="mixed")Locks.updates[v.id]="Other";
        if(which=="local")Own(v,"Local");
        if(which=="prior session")ClockClient.Current.Session++;
        if(which=="other UT")ClockClient.LastPauseUt++;
        if(which=="new object"){target=Ship("Remote");target.id=v.id;}
        if(which=="active")FlightGlobals.ActiveVessel=v;
        Check(!Align(target,99,309) && !Anchors.Contains(v.id),which);
        ClockClient.LastPauseUt=100;
    }
    static void Center(string kind)
    {
        SurfaceReplica.BeginPause();
        var v=Ship("C");
        SurfaceReplica.AfterPosition(v);
        if(kind=="active")FlightGlobals.ActiveVessel=v;
        if(kind=="unpacked")v.packed=false;
        if(kind=="dynamic")v.rootPart.isKinematic=false;
        if(kind=="dynamic child")v.parts.Add(new Part{vessel=v,isKinematic=false,physicsMass=0});
        if(kind=="detached")v.rootPart.vessel=Ship("X");
        if(kind=="new owner")Own(v,"X");
        if(kind=="mixed")Locks.updates[v.id]="Y";
        if(kind=="free")Own(v,null);
        if(kind=="local")Own(v,"Local");
        SurfaceReplica.RefreshCenters();
        Close(v.CoMD.x,kind=="normal"?625005:625000,"centroid "+kind);
        if(kind=="dynamic" || kind=="dynamic child" || kind=="detached" || kind=="free" || kind=="local")
            Check(!Align(v,99,309),"invalid packed align "+kind);
    }

    static void Meridian(string kind)
    {
        SurfaceReplica.BeginPause();
        var local=Ship("Local");var peer=Ship("Peer");
        FlightGlobals.ActiveVessel=local;
        const double angle=.00001;
        var center=new Vector3d(625000*Math.Cos(angle),0,625000*Math.Sin(angle));
        peer.rootPart.transform.position=(Vector3)center;
        peer.rootPart.worldCenterOfMass=(Vector3)center;
        SurfaceReplica.ConfirmedRotation(local,peer.id,100,Math.Cos(angle),Math.Sin(angle));
        Capture(peer);Capture(local);
        if(kind=="no-pilot")Own(local,null);
        if(kind=="new-pilot")Own(peer,"Other");
        if(kind=="loose")peer.rootPart.isKinematic=false;
        if(kind=="phase-session")ClockClient.Current.Session++;
        if(kind=="spectator")LmpClient.VesselUtilities.VesselCommon.IsSpectating=true;
        SurfaceReplica.RefreshCenters();
        Close(peer.CoMD.z,kind=="pair"?center.z:0,"phase "+kind);
        if(kind=="pair"){
            peer.CoMD=new Vector3d(625000);
            FlightGlobals.ActiveVessel=Ship("Local");
            SurfaceReplica.RefreshCenters();
            Close(peer.CoMD.z,0,"stale confirmed pilot");
        }
        LmpClient.VesselUtilities.VesselCommon.IsSpectating=false;
    }

    static void DoubleLoss(bool localFirst, bool witness)
    {
        SurfaceReplica.BeginPause();
        var pilot=Ship("Local",25000,279);
        var peer=Ship("Other",26000,389);
        FlightGlobals.ActiveVessel=pilot;
        if(witness) SurfaceReplica.ConfirmedRotation(pilot,peer.id,100,1,0);
        Capture(localFirst?pilot:peer);
        Capture(localFirst?peer:pilot);
        Check(Anchors.Count==1,"retain coast anchor");
        Check((Field("release")!=null)==witness,"double loss by evidence only, local first="+localFirst);
        pilot.packed=peer.packed=pilot.rootPart.isKinematic=peer.rootPart.isKinematic=false;
        var pos=new Vector3d(626126-.2*389);
        Check(SurfaceReplica.Align(peer,Packet(peer,100.86,389),Packet(peer,100.86,389),body,1,101.06,ref pos),
            "double loss placement");
        Close(pos.x,626126-(witness?2.2:0),"double loss order");
    }

    static void Release(bool host, string scenario="normal")
    {
        SurfaceReplica.BeginPause();
        var pilot=Ship("Local",25000,host?389:279);
        var peer=Ship("Other",25000,host?279:389);
        FlightGlobals.ActiveVessel=pilot;
        if(scenario=="proto")peer.loaded=false;
        if(host)Capture(peer);
        else{
            SurfaceReplica.ConfirmedRotation(pilot,peer.id,100,1,0);
            Capture(pilot);
        }
        if(scenario=="ambiguous") Capture(Ship("Third"));
        double sign=host?-1:1;
        void Place(double time,double movement,double age=.2)
        {
            double speed=peer.srf_velocity.x;
            var pos=new Vector3d(625005+sign*1121-age*speed);
            bool aligned=SurfaceReplica.Align(peer,Packet(peer,time-age,speed),Packet(peer,time-age,speed),body,1,time,ref pos);
            if(!aligned && scenario=="owner" && host && time==101.06)
            {
                Close(pos.x,625005+sign*1121-age*speed,"discard stale anchor");
                return;
            }
            Check(aligned,"valid placement "+scenario);
            Close(pos.x,625005+sign*(1121-movement),"pre-physics "+scenario+" "+time);
            Close(peer.altitude,25005+sign*1121,"end-of-tick altitude");
            Close(((Vector3d)pilot.rootPart.transform.position).x,625005,"pilot unchanged");
            Close(peer.srf_velocity.x,speed,"remote velocity unchanged");
        }
        if(scenario=="proto"){
            Check(!Align(peer,100.01,389,100.02),"pending peer");
            Check(!Align(peer,100.02,389,100.04),"pending peer second frame");
            peer.loaded=true;
        }
        if(scenario!="before" && scenario!="exact")Place(101.04,0);
        pilot.packed=peer.packed=pilot.rootPart.isKinematic=peer.rootPart.isKinematic=false;
        if(scenario=="exact"){
            Place(101.06,2.2,0);
            Place(101.08,2.2);
            return;
        }
        if(scenario=="switch" || scenario=="before")
        {
            var changed=Ship("Local",25000,pilot.srf_velocity.x);
            changed.packed=changed.rootPart.isKinematic=false;
            FlightGlobals.ActiveVessel=changed;
            Place(101.06,0);
            FlightGlobals.ActiveVessel=pilot;
            Place(101.08,0);
            return;
        }
        if(scenario=="ambiguous"){Place(101.06,host?0:2.2); return;}
        if(scenario=="owner")
        {
            Own(peer,"New"); Place(101.06,0);
            Own(peer,"Other"); Place(101.08,0);
            return;
        }
        Place(101.06,2.2);
        Place(101.06,2.2);
        Place(101.08,2.2,0);
        Place(101.10,2.2);
        if(scenario=="proto"){
            peer.loaded=false;
            Check(!Align(peer,101.10,389,101.12),"revoked on unload");
            peer.loaded=true;
            Place(101.14,0);
            return;
        }
        Time.inFixedTimeStep=false;
        Place(101.12,0);
        Time.inFixedTimeStep=true;
        Time.fixedDeltaTime=.04;
        Place(101.14,0);
        Time.fixedDeltaTime=.02;
        for(int i=102;i<=109;++i) Place(i,2.2);
        Planetarium.ut=110;
        SurfaceReplica.RefreshCenters();
        Place(110,2.2);
        Own(peer,"New");
        Place(111,0);
        Own(peer,"Other");
        Place(112,0);
        SurfaceReplica.BeginPause();
        Place(101.06,0);
        Planetarium.ut=100.2;
    }

    static void LateRelease(bool host,string end)
    {
        SurfaceReplica.BeginPause();
        double sign=host?-1:1;
        var pilot=Ship("Local",40000,host?390:280);
        var peer=Ship("Other",40000,host?280:390);
        FlightGlobals.ActiveVessel=pilot;
        pilot.rootPart.transform.position=(Vector3)new Vector3d(640000);
        if(host)Capture(peer);
        else{
            SurfaceReplica.ConfirmedRotation(pilot,peer.id,100,1,0);
            Capture(pilot);
        }
        peer.packed=pilot.packed=peer.rootPart.isKinematic=pilot.rootPart.isKinematic=false;
        void Test(double age,double gap,double speed,bool active,double side=0)
        {
            var now=100+age;
            Planetarium.ut=now;
            pilot.srf_velocity=new Vector3d(host?speed+80:80);
            peer.srf_velocity=pilot.srf_velocity + new Vector3d(sign*speed,side);
            var target=new Vector3d(640000+sign*gap);
            var pos=target-peer.srf_velocity*.25;
            var x=Packet(peer,now-.25,0);var y=Packet(peer,now-.25,0);
            x.Velocity=y.Velocity=peer.srf_velocity;
            Check(SurfaceReplica.Align(peer,x,y,body,1,now,ref pos),"late placement "+end);
            var result=pos+(peer.srf_velocity-pilot.srf_velocity)*(active?.02:0);
            Close((result-target).magnitude,0,"late post-physics "+age+" "+end);
            Close(peer.altitude,40000+sign*gap,"late altitude "+age);
            Close(((Vector3d)pilot.rootPart.transform.position).x,640000,"late pilot");
            SurfaceReplica.RefreshCenters();
        }
        Test(1.04,1121,110,true);
        for(int age=2;age<=37;++age){
            double gap=age<15?1121+300*(age-1):5993+650*(age-15);
            Test(age,gap,age<15?110+25*age:506+17*(age-15),true);
        }
        Test(37.42,22382,879.43,true,174);
        if(end=="turn")Test(37.44,22380,-45,false);
        if(end=="stale")Test(39.2,22385,920,false);
        if(end=="old packet")Align(peer,135,100,137.44);
        if(end=="pack")peer.packed=true;
        if(end=="kinematic")pilot.rootPart.isKinematic=true;
        if(end=="unload")peer.loaded=false;
        if(end=="owner")Own(peer,"Third");
        if(end=="warp")TimeWarp.fetch.tgt_rate=4;
        if(end=="ground")pilot.LandedOrSplashed=true;
        if(end=="focus")FlightGlobals.ActiveVessel=Ship("Local");
        if(end=="clock")ClockClient.HasClock=false;
        if(end=="root")peer.parts[0]=new Part{vessel=peer,isKinematic=false};
        if(end=="body")peer.mainBody=new CelestialBody();
        SurfaceReplica.RefreshCenters();
        Check(Field("release")==null,"retired "+end);
        peer.loaded=true; peer.packed=false; pilot.rootPart.isKinematic=false;
        pilot.LandedOrSplashed=false;peer.mainBody=body;Own(peer,"Other");
        TimeWarp.fetch.tgt_rate=1;ClockClient.HasClock=true;FlightGlobals.ActiveVessel=pilot;
        Test(end=="stale"?39.22:37.48,22420,900,false);
        Planetarium.ut=100.2;
    }

    // B received the same pre-pause endpoint for 18 ticks. The first
    // placement uses the verified pause anchor instead of the stale packet.
    static void AnchoredRelease()
    {
        SurfaceReplica.BeginPause();
        var pilot=Ship("Local",26000,380);
        var peer=Ship("Other",25000,270);
        FlightGlobals.ActiveVessel=pilot;
        pilot.rootPart.transform.position=(Vector3)new Vector3d(626121);
        Capture(peer);
        pilot.packed=peer.packed=pilot.rootPart.isKinematic=peer.rootPart.isKinematic=false;
        for(int k=1;k<=18;k++){
            double age=k*.02;
            var pos=new Vector3d(624520);
            Check(SurfaceReplica.Align(peer,Packet(peer,98.17,270),Packet(peer,98.21,270),body,1,
                100+age,ref pos),"anchored old input");
            Close(pos.x,625000+age*270+2.2,"use verified current anchor");
        }
        var root=new Vector3d(625035);
        Check(SurfaceReplica.Align(peer,Packet(peer,100.08,270),Packet(peer,100.10,270),body,1,
            100.38,ref root),"live endpoint");
        Close(root.x,625035+.28*270+2.2,"continuous pair after stale input");
        SurfaceReplica.BeginPause();
    }

    static void Transfer(string scenario)
    {
        SurfaceReplica.BeginPause();
        var parent=Ship("Local",27000,338);
        var child=Ship("Local",27000,340);
        FlightGlobals.ActiveVessel=parent;
        parent.packed=child.packed=false;
        parent.rootPart.isKinematic=child.rootPart.isKinematic=false;
        if(scenario=="ground")parent.heightFromTerrain=300;
        SurfaceReplica.WatchLocalSplit(parent,child,126.805);
        var a=Packet(child,130.27574,340.31);
        var b=Packet(child,130.33574,339.73);
        var c=Packet(child,130.35574,339.54);
        bool Hold(VesselPositionUpdate x,VesselPositionUpdate y,double time)=>
            SurfaceReplica.DeferFirstPosition(child,x,y,0,time);

        Locks.control[child.id]="C"; Locks.updates[child.id]=null;
        if(scenario=="ground"){Check(!Hold(a,a,131.624944),"no ground gate");return;}
        if(scenario=="idle"){
            Planetarium.ut=142;
            SurfaceReplica.RefreshCenters();
            Check(!Hold(a,a,142),"idle watch expires");
            Planetarium.ut=100.2;
            return;
        }
        if(scenario=="other"){
            var u=Ship("Third");
            Check(!SurfaceReplica.DeferFirstPosition(u,a,a,0,131.624944),"separate vessel");
        }
        var pending=VesselPositionSystem.CurrentVesselUpdate;
        var queues=VesselPositionSystem.TargetVesselUpdateQueue;
        a.Target=b;
        pending[child.id]=a;
        queues[child.id]=new PositionUpdateQueue();
        Check(Hold(a,a,131.624944),"113 control only");
        Check(Hold(a,a,131.684944),"repeat without update");
        if(scenario=="local" || scenario=="reclaim" || scenario=="new queue" || scenario=="mixed locks" ||
            scenario=="reused id" || scenario=="new stream" || scenario=="new target queue"){
            pending[parent.id]=Packet(parent,131,338);
            if(scenario=="new queue" || scenario=="new stream")pending[child.id]=Packet(child,132,326);
            if(scenario=="new target queue")queues[child.id]=new PositionUpdateQueue();
            if(scenario=="reused id"){
                var replacement=Ship("Local");
                replacement.id=child.id;
                FlightGlobals.fleet[child.id]=replacement;
            }
            Locks.updates[child.id]="Local";
            Locks.control[child.id]=scenario=="mixed locks"?"C":scenario=="local"?"Local":null;
            if(scenario=="local"){
                FlightGlobals.ActiveVessel=child;
                SurfaceReplica.RefreshCenters();
            }else if(scenario=="new stream"){
                var next=pending[child.id];
                Check(Hold(next,b,132.14) && Hold(next,b,132.16),"no local overwrite by replacement");
            }else Check(Hold(a,b,131.704944),"reject held point after local grant "+scenario);
            bool retain=scenario!="local" && scenario!="reclaim";
            Check(pending.ContainsKey(child.id)==retain,"remove only held update "+scenario);
            Check(queues.ContainsKey(child.id)==retain,"remove only held queue "+scenario);
            Check(pending.ContainsKey(parent.id),"retain upper queue");
            pending.Clear();queues.Clear();
            return;
        }
        if(scenario=="pause"){
            ClockClient.LastPauseUt=131.70;
            ClockClient.Paused=true;
            Planetarium.ut=131.70;
            child.packed=true;
            SurfaceReplica.RefreshCenters();
            Check(Hold(a,b,131.70),"do not consume first position during pause");
            child.packed=false;
            ClockClient.Paused=false;
            SurfaceReplica.BeginPause();
            Check(Hold(a,b,131.72),"pause cannot release a held position");
            Own(child,"C");
            Check(Hold(a,b,131.74),"reacquire both locks after pause");
            Check(Hold(b,c,131.76),"fresh enough before pause is still before resume");
            var d=Packet(child,131.78,325.4);
            var e=Packet(child,131.84,324.8);
            Check(Hold(c,d,131.80),"do not mix old and resumed positions");
            Check(!Hold(d,e,131.86),"accept the new pair after pause");
            Planetarium.ut=100.2;
            ClockClient.LastPauseUt=100;
            return;
        }
        if(scenario=="focus")FlightGlobals.ActiveVessel=Ship("Local");
        if(scenario=="late" || scenario=="sweep"){
            Own(child,"C");
            Check(Hold(a,b,131.704944),"first confirmed point");
            Planetarium.ut=142;
            if(scenario=="sweep")SurfaceReplica.RefreshCenters();
            Check(Hold(b,c,142),"stale point after 15 s "+scenario);
            var d=Packet(child,141.90,225);
            var e=Packet(child,141.96,224.4);
            Check(Hold(c,d,142.02),"no mixed pair after long gap");
            Check(!Hold(d,e,142.04),"fresh packets after 15 s");
            Planetarium.ut=100.2;
            return;
        }
        if(scenario=="session")ClockClient.Current.Session++;
        if(scenario=="body")child.mainBody=new CelestialBody();
        Own(child,"C");
        if(scenario=="sustained"){
            Check(Hold(a,b,131.704944),"confirmed prior to warp");
            ClockClient.Current.Rate=4;TimeWarp.CurrentRate=TimeWarp.fetch.tgt_rate=4;
            Check(Hold(b,c,131.744944),"4x cannot apply stale samples");
            Check(SurfaceReplica.LimitTransfer(),"request 1x for active transfer");
            Check(!SurfaceReplica.LimitTransfer(),"no repeated request for same warp");
            ClockClient.Current.Rate=1;TimeWarp.CurrentRate=TimeWarp.fetch.tgt_rate=1;
            Check(Hold(b,c,131.764944),"baseline after warp");
            Check(!Hold(c,Packet(child,130.43574,338.56),131.784944),"fresh pair after warp");
            ClockClient.Current.Rate=2;
            Check(!SurfaceReplica.LimitTransfer(),"no request after delivery");
            ClockClient.Current.Rate=1;
            return;
        }
        if(scenario=="warp" || scenario=="target" || scenario=="actual" || scenario=="missing"){
            Check(Hold(a,b,131.704944),"baseline before warp");
            var warp=TimeWarp.fetch;
            if(scenario=="warp")ClockClient.Current.Rate=2;
            if(scenario=="target")warp.tgt_rate=2;
            if(scenario=="actual")TimeWarp.CurrentRate=2;
            if(scenario=="missing")TimeWarp.fetch=null;
            Check(Hold(b,c,131.744944),"no raw placement during "+scenario);
            TimeWarp.fetch=warp;
            ClockClient.Current.Rate=1;TimeWarp.CurrentRate=warp.tgt_rate=1;
            Check(Hold(b,c,131.764944),"discard pair seen during "+scenario);
            Check(!Hold(c,Packet(child,130.43574,338.56),131.784944),"resume after "+scenario);
            return;
        }
        if(scenario!="pair" && scenario!="other" && scenario!="owner"){
            Check(!Hold(a,a,131.704944),"end "+scenario);
            return;
        }
        Check(Hold(a,b,131.704944),"require baseline from confirmed grant");
        Check(Hold(b,b,131.724944),"duplicate confirmed point");
        if(scenario=="owner"){
            Own(child,"Next");
            Check(Hold(b,c,131.744944),"new owner needs own baseline");
            Check(!Hold(c,Packet(child,130.43574,338.56),131.764944),"next pair");
        }else Check(!Hold(b,c,131.744944),"validated pair");
        Check(!Hold(a,a,131.764944),"handoff drained");
        Close(((Vector3d)child.rootPart.transform.position).x,625005,"child position");
        Close(parent.srf_velocity.x,338,"pilot motion");
        Close(child.srf_velocity.x,340,"child motion");
    }

    static void Retransmit()
    {
        // Round 119. Same target after a good 40 ms pair. A zero span
        // loses the acceleration sample until the next packet arrives.
        var v=Ship("C");v.packed=false;
        var a=Packet(v,169.90259,142.23);
        VesselPositionUpdate Copy()=>Packet(v,169.90259,142.23);
        bool Skip(VesselPositionUpdate next)=>SurfaceReplica.Late(v,a,next);
        Check(Skip(Copy()),"duplicate must retain previous acceleration");
        var delta=Copy();delta.Velocity=new Vector3d(142.24);
        Check(!Skip(delta),"velocity correction");
        delta=Copy();delta.Orbit[7]=1;
        Check(!Skip(delta),"orbit correction");
        delta=Copy();delta.SrfRelRotation[3]=1;
        Check(!Skip(delta),"attitude correction");
        delta=Copy();delta.LatLonAlt[2]=27000;
        Check(!Skip(delta),"altitude correction");
        delta=Copy();delta.NormalVector[0]=1;
        Check(!Skip(delta),"surface normal correction");
        delta=Copy();delta.HeightFromTerrain=26000;
        Check(!Skip(delta),"terrain correction");
        delta=Copy();delta.HackingGravity=true;
        Check(!Skip(delta),"gravity change");
        delta=Copy();delta.GameTimeStamp+=.00001;
        Check(!Skip(delta),"keep newer point");
        delta=Copy();delta.GameTimeStamp-=.02;
        Check(Skip(delta),"reject older point as before");
        delta=Copy();delta.GameTimeStamp=a.GameTimeStamp=100;
        Check(!Skip(delta),"do not fold pause receipts");
        a.GameTimeStamp=169.90259;
        Own(v,"Local");
        Check(!Skip(Copy()),"only remote");
        Own(v,"C");
        Locks.updates[v.id]=null;
        Check(!Skip(Copy()),"no owner");
    }

    static void Live(bool guest, string scenario)
    {
        var prev=ClockClient.Current;
        double sign=guest?1:-1;
        double own=guest?88:681,remote=guest?681:88;
        var pilot=Ship("Local",40000,own);
        var peer=Ship("Other",40000+sign*8384,remote);
        pilot.packed=peer.packed=pilot.rootPart.isKinematic=peer.rootPart.isKinematic=false;
        pilot.rootPart.transform.position=(Vector3)new Vector3d(640000);
        FlightGlobals.ActiveVessel=pilot;
        var lost=guest?pilot.id:peer.id;
        var other=guest?peer.id:pilot.id;
        long local=guest?202:101;
        var p=new Wire.Frame {Session=local,Revision=12,Serial=1197,Incident=12,Warning=3,Players=2,
            Total=1,Rate=0,Ut=100,Losses=new[]{new Wire.Loss {Transfer=12,Vessel=lost,Returned=true,
                SourceSession=202,SourceSeq=42,HasSample=true,Ready=true}}};
        var offer=new Wire.PairNotice {Session=local,SourceSession=202,OtherSession=101,SourceSeq=42,
            Vessel=lost,Other=other,Incident=12,Warning=3,Serial=1198,Revision=13,Transfer=12,Ut=100};
        if(scenario=="wrong peer")offer.Other=Guid.NewGuid();
        if(scenario=="wrong transfer")offer.SourceSeq++;
        if(scenario!="no witness")p.OfferPair(offer);
        ClockClient.Current=new Wire.Frame {Session=local,Revision=13,Serial=1198,Players=2,Rate=1,Ut=100};
        if(scenario=="late")ClockClient.Current.Serial++;
        if(scenario=="bad running")ClockClient.Current.Players++;
        var displayed=p;
        if(scenario=="batch" || scenario=="stale panel")
        {
            displayed=new Wire.Frame {Session=local,Revision=12,Serial=1196,Incident=12,Warning=3,Players=2,
                Total=1,Rate=0,Ut=100,Losses=new[]{new Wire.Loss {Transfer=12,Vessel=lost,Returned=true,
                    SourceSession=202,SourceSeq=42,HasSample=true,Ready=scenario=="batch"}}};
            p.AfterReceive(displayed);
        }
        ClockClient.Current.AfterReceive(p);
        if(scenario=="replay")ClockClient.Current.ClaimPair(p);
        var a=Packet(peer,100,remote);var b=Packet(peer,100,remote);
        a.Target=b;
        var streams=VesselPositionSystem.CurrentVesselUpdate;
        var queues=VesselPositionSystem.TargetVesselUpdateQueue;
        streams[peer.id]=a;
        queues[peer.id]=new PositionUpdateQueue();
        EmergencyPanel.claimed=scenario!="not claimed";
        FuelTransfer.reconciled=scenario!="not reconciled";
        Time.timeScale=scenario=="running"?1:0;
        if(scenario=="wrong crew")Locks.updates[peer.id]="Third";
        if(scenario=="packed")peer.packed=true;
        if(scenario=="low")pilot.heightFromTerrain=4999;
        SurfaceReplica.BeginPause(); Capture(lost==pilot.id?pilot:peer);
        SurfaceReplica.ResumePair(displayed,scenario=="entered");
        Time.timeScale=1;
        EmergencyPanel.claimed=FuelTransfer.reconciled=true;
        Own(peer,"Other");peer.packed=false;pilot.heightFromTerrain=40000;
        if (scenario.StartsWith("first "))
        {
            // Real k=1 ages round to 0.02000000000001; fixed dt can be a few ns shorter.
            double correction=guest?48.5:8.1;
            if(scenario=="first large")correction=50.01;
            if(scenario=="first ratio")correction=12;
            if(scenario=="first negative")correction=-7;
            if(scenario=="first tiny")correction=.4;
            if(scenario=="first limit")correction=50;
            double lateral=scenario=="first lateral"?1.51:scenario=="first limit"?0:.15;
            var cached=new Vector3d(remote-correction,lateral,0);
            peer.srf_velocity=cached;
            if(scenario=="first mixed")a.Velocity=new Vector3d(remote+.01);
            if(scenario=="first altitude")a.LatLonAlt[2]+=.01;
            if(scenario=="first height")a.HeightFromTerrain+=.01;
            if(scenario=="first wrong clock")a.GameTimeStamp=b.GameTimeStamp=100-.0000005;
            if(scenario=="first descent")pilot.upAxis=new Vector3d(-1);
            if(scenario=="first revision")++ClockClient.Current.Revision;
            if(scenario=="first owner")Own(peer,"Stranger");
            if(scenario=="first changed stream")streams[peer.id]=Packet(peer,100,remote);
            if(scenario=="first invalid")a.HackingGravity=true;
            bool apply=scenario=="first valid" || scenario=="first limit";
            bool noStep=scenario=="first revision" || scenario=="first owner" ||
                scenario=="first changed stream" || scenario=="first invalid";
            double t=scenario=="first late"?.04:.02;
            void ObserveStep(double age,bool borrow)
            {
                double expect=100+age;
                var position=new Vector3d(640000+sign*8384);
                Planetarium.ut=expect;
                double beforePilot=((Vector3d)pilot.rootPart.transform.position).x;
                var v=borrow?new Vector3d(remote):cached;
                var offset=noStep?Vector3d.zero:(v-pilot.srf_velocity)*Time.fixedDeltaTime;
                bool aligned=SurfaceReplica.Align(peer,a,b,body,1,expect,ref position);
                if(scenario=="first owner" && !guest) {
                    Check(!aligned && Field("release")==null,"retire foreign anchor");
                    Close(position.x,640000+sign*8384,"untouched old anchor");return;
                }
                Check(aligned,"project "+scenario);
                Close(position.x+offset.x,640000+sign*8384+remote*(expect-b.GameTimeStamp),"shift "+scenario);
                Close(position.y+offset.y,0,"lateral "+scenario);
                Close(peer.altitude,40000+sign*8384+remote*(expect-b.GameTimeStamp),"physical target "+scenario);
                Close((peer.srf_velocity-cached).magnitude,0,"no peer velocity "+scenario);
                Close(pilot.srf_velocity.x,own,"no pilot velocity "+scenario);
                Close(((Vector3d)pilot.rootPart.transform.position).x,beforePilot,"no pilot drift "+scenario);
            }
            Time.fixedDeltaTime=.019999992102384567;
            ObserveStep(t,apply);
            if(apply)ObserveStep(.04,false); // cache deliberately remains stale
            Time.fixedDeltaTime=.02;
            ClockClient.Current=prev;
            Planetarium.ut=100.2;
            SurfaceReplica.BeginPause();
            return;
        }
        bool bound=scenario=="pair"||scenario=="batch"||scenario=="new"||scenario.StartsWith("retire ");
        void Step(double time,bool allowed,bool bad)
        {
            double now=100+time;
            double h=40000+sign*8384;
            a.GameTimeStamp=time<.25?100:now-.16;
            b.GameTimeStamp=time<.25?100:now-.12;
            a.LatLonAlt[2]=h+(a.GameTimeStamp-100)*remote;
            b.LatLonAlt[2]=h+(b.GameTimeStamp-100)*remote;
            if(bad){
                if(scenario=="different target")a.Target=Packet(peer,100,remote);
                if(scenario=="motion")b.LatLonAlt[2]+=5;
                if(scenario=="gravity")a.HackingGravity=true;
                if(scenario=="speed")a.Velocity=new Vector3d(1200);
                if(scenario=="bad altitude")a.LatLonAlt[2]=double.NaN;
                if(scenario=="wrong body")a.Body=new CelestialBody();
            }
            var position=new Vector3d(600000+h+(b.GameTimeStamp-100)*remote);
            pilot.rootPart.transform.position=(Vector3)new Vector3d(640000+time*own);
            Planetarium.ut=now;
            Check(SurfaceReplica.Align(peer,a,b,body,1,now,ref position),"align "+scenario);
            Close(position.x+(allowed?sign*11.86:0),600000+h+time*remote,"dynamic pair "+scenario);
            Close(peer.altitude,h+time*remote,"target UT "+scenario);
            Close(((Vector3d)pilot.rootPart.transform.position).x,640000+time*own,"pilot position");
            Close(pilot.srf_velocity.x,own,"pilot velocity");
            Close(peer.srf_velocity.x,remote,"peer velocity");
        }
        if(scenario!="new")Step(.02,bound,true);
        if(scenario.StartsWith("retire ")){
            if(scenario.StartsWith("retire packet")){
                float fraction=1;
                if(scenario=="retire packet fraction")fraction=float.NaN;
                if(scenario=="retire packet time")b.GameTimeStamp=double.NaN;
                if(scenario=="retire packet velocity")a.Velocity=new Vector3d(double.NaN);
                if(scenario=="retire packet id")b.VesselId=Guid.NewGuid();
                if(scenario=="retire packet subspace")b.SubspaceId=2;
                if(scenario=="retire packet ground")a.Landed=true;
                if(scenario=="retire packet infinite")a.HeightFromTerrain=double.PositiveInfinity;
                if(scenario=="retire packet target")b.GameTimeStamp=100.1;
                if(scenario=="retire packet coordinates")a.LatLonAlt[2]+=4;
                var pos=new Vector3d(640000+sign*8384);
                SurfaceReplica.Align(peer,a,b,body,fraction,100.04,ref pos);
                a.Velocity=new Vector3d(remote);b.VesselId=peer.id;b.SubspaceId=0;a.Landed=false;a.HeightFromTerrain=25000;
            }
            if(scenario=="retire registry")FlightGlobals.fleet[peer.id]=new Vessel{id=peer.id};
            if(scenario=="retire changed"){
                a.LatLonAlt[2]+=2;b.LatLonAlt[2]+=2;
                var pos=new Vector3d(640002+sign*8384);
                SurfaceReplica.Align(peer,a,b,body,1,100.04,ref pos);
            }
            if(scenario=="retire stream")streams[peer.id]=Packet(peer,100,remote);
            if(scenario=="retire queue")queues[peer.id]=new PositionUpdateQueue();
            if(scenario=="retire revision")ClockClient.Current.Revision++;
            if(scenario=="retire roster")ClockClient.Current.Players++;
            if(scenario=="retire owner")Own(peer,"Third");
            if(scenario=="retire pause")ClockClient.Paused=true;
            SurfaceReplica.RefreshCenters();
            Check(Field("release")==null,"permanent "+scenario);
            streams[peer.id]=a;Own(peer,"Other");ClockClient.Paused=false;
            Step(.34,false,false);
        }
        if(scenario=="pair" || scenario=="batch" || scenario=="new"){
            if(scenario!="new")Step(.22,true,false);
            Step(.34,true,false);
            Step(.36,true,false);
            Step(.58,true,false);
            Step(1,true,false);
            Step(2,true,false);
        }
        ClockClient.Current=prev;
        Planetarium.ut=100.2;
        SurfaceReplica.BeginPause();
    }

    public static void Main()
    {
        foreach(var side in new[]{false,true})
            foreach(var mode in new[]{"pair","batch","stale panel","new","wrong peer","wrong transfer","no witness","late","bad running",
                "replay","running","wrong crew","packed","low","entered","different target","motion","gravity",
                "speed","bad altitude","wrong body","retire stream","retire queue","retire revision",
                "retire roster","retire owner","retire pause","retire packet fraction","retire packet time",
                "retire packet velocity","retire packet id","retire packet subspace","retire packet ground",
                "retire packet infinite","retire packet target","retire packet coordinates","retire registry","retire changed"}) Live(side,mode);
        foreach (var side in new[]{false,true})
            foreach (var mode in new[]{"valid","mixed","altitude","height","wrong clock","descent",
                "revision","owner","changed stream","invalid","late","large","tiny","negative","lateral"})
                Live(side,"first "+mode);
        Live(false,"first ratio"); Live(true,"first limit");
        Live(true,"not claimed"); Live(true,"not reconciled");
        Both(false);Both(true);
        Retransmit();
        foreach(var mode in new[]{"pair","owner","body","other","focus","idle","late","sweep",
            "warp","target","actual","missing","pause","session","ground",
            "local","reclaim","new queue","mixed locks","new target queue","new stream","reused id",
            "sustained"})Transfer(mode);
        DoubleLoss(false,false); DoubleLoss(true,false);
        DoubleLoss(false,true); DoubleLoss(true,true);
        AnchoredRelease();
        Release(false,"proto");
        foreach(var scenario in new[]{"switch","before","owner","ambiguous","exact","normal"}){
            Release(true,scenario); Release(false,scenario);
        }
        foreach(var end in new[]{"turn","stale","old packet","pack","kinematic","unload","owner",
            "warp","ground","focus","clock","root","body"}){
            LateRelease(true,end);LateRelease(false,end);
        }
        foreach(var kind in new[]{"other","none","mixed","local","prior session","other UT","new object","active"}) Invalid(kind);
        foreach(var kind in new[]{"normal","active","unpacked","dynamic","dynamic child","detached","new owner","mixed","free","local"})Center(kind);
        foreach(var kind in new[]{"pair","no-pilot","new-pilot","loose","phase-session","spectator"})Meridian(kind);
        SurfaceReplica.BeginPause();
        var unknown=Ship(null);Capture(unknown);
        Check(!Anchors.Contains(unknown.id),"no owner");
        var u=Ship("X"); Capture(u);Planetarium.ut=102;SurfaceReplica.RefreshCenters();
        Check(Anchors.Count==0,"expired");
        Console.WriteLine("PASS "+count+" independent surface checks");
    }
}
