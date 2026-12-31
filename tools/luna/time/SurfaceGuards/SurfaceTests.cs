using System;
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

    public static void Main()
    {
        Both(false);Both(true);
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
