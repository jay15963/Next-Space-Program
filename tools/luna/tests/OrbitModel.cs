using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using LmpClient.Systems.VesselPositionSys;

// Model only the inputs and observable effects needed for the queue race.
namespace HarmonyLib {
    [AttributeUsage(AttributeTargets.Class, AllowMultiple=true)]
    public class HarmonyPatch:Attribute { public HarmonyPatch(object x){} }
    public class HarmonyPrefix:Attribute {}
}
namespace UnityEngine {
    public static class Debug { public static void Log(string s) { Output.Add(s); } public static List<string> Output = new List<string>(); }
    public class Object { public static implicit operator bool(Object o)=>o!=null; }
    public struct Quaternion {
        // Only quarter turns about Z are needed for these endpoint tests.
        public int Turns;
        public static Quaternion Slerp(Quaternion a,Quaternion b,float t)=>t==1?b:a;
        public static Quaternion operator *(Quaternion a,Quaternion b)=>new Quaternion {Turns=(a.Turns+b.Turns)%4};
        public static Vector3d operator *(Quaternion a,Vector3d b){
            for(int i=0;i<a.Turns;i++) b=new Vector3d(-b.y,b.x,b.z);
            return b;
        }
    }
    public class Transform { public Quaternion rotation; public Vector3d position; }
    public class Rigidbody:UnityEngine.Object { public bool isKinematic; }
}
namespace LmpCommon {
    public static class LunaMath { public static double Lerp(double a,double b,double w)=>a+(b-a)*w; }
}
namespace LmpCommon.Enums { public enum ClientState { Connected } }
namespace LmpClient {
    public static class MainSystem { public static LmpCommon.Enums.ClientState NetworkState; }
}
namespace LmpClient.Extensions { public class Stub {} }
namespace LmpClient.VesselUtilities { public static class VesselCommon { public static bool IsSpectating=true; } }
namespace LmpClient.Systems.SettingsSys {
    public static class SettingsSystem { public static Settings CurrentSettings=new Settings(); }
    public class Settings { public string PlayerName="guest"; }
}
namespace LmpClient.Systems.Lock {
    public static class LockSystem { public static Query LockQuery = new Query(); }
    public class Query {
        public bool Grant=true;
        public string Owner="host", Update="host";
        public string GetControlLockOwner(Guid id)=>FlightGlobals.ActiveVessel?.id == id ? Owner : null;
        public string GetUpdateLockOwner(Guid id)=>FlightGlobals.ActiveVessel?.id == id ? Owner : (Grant?Update:null);
        public bool ControlLockExists(Guid id)=>GetControlLockOwner(id)!=null;
        public bool ControlLockBelongsToPlayer(Guid id,string name)=>GetControlLockOwner(id)==name;
        public bool UpdateLockBelongsToPlayer(Guid id,string name)=>GetUpdateLockOwner(id)==name;
    }
}
namespace LmpClient.Systems.TimeSync {
    public static class TimeSyncSystem { public static double UniversalTime => Planetarium.GetUniversalTime(); }
}
namespace LmpClient.Systems.VesselPositionSys {
    public sealed class VesselPositionUpdate {
        public Guid VesselId;
        public CelestialBody Body;
        public double GameTimeStamp, HeightFromTerrain;
        public Orbit KspOrbit = new Orbit();
        public double[] LatLonAlt = new double[] { 0,0,25438 };
        public Quaternion SurfaceRelRotation;
        public bool Landed, Splashed;
    }
    public sealed class VesselPositionSystem {
        public static VesselPositionSystem Singleton=new VesselPositionSystem();
        public bool Queued=true;
        public bool VesselHavePositionUpdatesQueued(Guid id)=>Queued;
    }
}
namespace LmpClient.Nsp {
    public static class ClockClient {
        public static bool HasClock=true, Paused;
        public sealed class Frame { public long Session=1; }
        public static Frame Current = new Frame();
    }
    public static class LandingRecovery { public static void HoldPhase(OrbitDriver d){} }
    public static class SoiBoundary {
        // Actual first branch of Check for a non-active vessel.
        public static bool Check(OrbitDriver d,Vector3d p)=>d.CheckDominantBody(p);
        public static bool StaleFrame(Vessel v,Orbit o,double t)=>false;
    }
    public static class SurfaceReplica {
        // SurfaceGuards tests the actual pairing policy. Drive its result here
        // to verify the generated positioner's ordering against SplitOrbit.
        internal static Func<Vessel,VesselPositionUpdate,VesselPositionUpdate,float,double,bool> FirstPosition;
        internal static bool DeferFirstPosition(Vessel ship,VesselPositionUpdate from,VesselPositionUpdate to,float fraction,double now)
            => FirstPosition?.Invoke(ship,from,to,fraction,now) ?? false;
        public static bool Align(Vessel v,VesselPositionUpdate a,VesselPositionUpdate b,CelestialBody c,float t,double now,ref Vector3d pos)=>false;
        public static void AfterPosition(Vessel v){}
    }
    public static class FarSurface { public static void Position(Vessel v,VesselPositionUpdate p){} }
    public static class ReplicaVelocity { public static void Refresh(Part p){} }
}
public static class FlightGlobals {
    public static Vessel ActiveVessel;
    public static double getStaticPressure(double h,CelestialBody body)=>0;
}
public static class GameEvents {
    public sealed class Event { public void Fire(Vessel v){} }
    public static Event onVesselOrbitClosed=new Event(), onVesselOrbitEscaped=new Event();
}
public static class Planetarium { public static double Now=149.445750; public static double GetUniversalTime()=>Now; }
public static class TimeWarp { public const double fixedDeltaTime=.02; }
public static class HighLogic { public static bool LoadedSceneIsFlight=true; }
public struct Vector3d {
    public double x,y,z;
    public Vector3d(double a,double b,double c){x=a;y=b;z=c;}
    public Vector3d xzy=>new Vector3d(x,z,y);
    public double sqrMagnitude=>x*x+y*y+z*z;
    public double magnitude=>Math.Sqrt(sqrMagnitude);
    public void Swizzle(){ var a=y; y=z; z=a; }
    public static Vector3d Lerp(Vector3d a,Vector3d b,float t)=>t==1?b:a;
    public static Vector3d Cross(Vector3d a,Vector3d b)=>new Vector3d(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
    public static Vector3d operator +(Vector3d a,Vector3d b)=>new Vector3d(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3d operator -(Vector3d a,Vector3d b)=>new Vector3d(a.x-b.x,a.y-b.y,a.z-b.z);
}
public sealed class CelestialBody {
    public int flightGlobalsIndex=1;
    public Vector3d position;
    public Quaternion rotation;
    public Vector3d GetFrameVel()=>new Vector3d();
    public Vector3d GetWorldSurfacePosition(double lat,double lon,double alt)=>new Vector3d(600000+alt,0,0);
}
public sealed class Part:UnityEngine.Object {
    public enum PhysicalSignificance { FULL }
    public PhysicalSignificance physicalSignificance;
    public uint flightID=1;
    public Rigidbody rb=new Rigidbody();
    public Transform partTransform=new Transform();
    public Vector3d orgPos;
    public Quaternion orgRot;
}
public sealed class Precalc {
    public Action Recalc;
    public void CalculatePhysicsStats()=>Recalc?.Invoke();
}
public sealed class ProtoVessel {
    public int Count;
    public bool Fail;
    public void UpdatePositionValues(Vessel v){ if(Fail) throw new InvalidOperationException(); Count++; }
}
public sealed class Vessel:UnityEngine.Object {
    public enum Situations { FLYING,ORBITING }
    public Situations situation;
    public Guid id=Guid.NewGuid();
    public CelestialBody mainBody;
    public bool loaded=true, packed, Landed, Splashed;
    public bool IsImmortal()=>true;
    public Part rootPart=new Part();
    public List<Part> parts=new List<Part>();
    public Orbit orbit=new Orbit();
    public Vector3d localCoM;
    public Vector3d CoMD=new Vector3d(625438,15,9), velocityD=new Vector3d(375,1,2);
    public Precalc precalc=new Precalc();
    public double heightFromTerrain, staticPressurekPa, latitude,longitude,altitude;
    public Quaternion srfRelRotation;
    public Transform vesselTransform=new Transform();
    public ProtoVessel protoVessel=new ProtoVessel();
    public Vessel(){parts.Add(rootPart);}
}
public sealed class Orbit {
    public double eccentricity,semiMajorAxis;
    public Vector3d pos,vel;
    public bool Initialized;
    public int Writes;
    public CelestialBody referenceBody;
    public void DrawOrbit(){}
    public Vector3d GetRotFrameVel(CelestialBody body)=>new Vector3d(0,180,0);
    public Vector3d GetRotFrameVelAtPos(CelestialBody body,Vector3d p)=>GetRotFrameVel(body);
    public void UpdateFromStateVectors(Vector3d p,Vector3d v,CelestialBody body,double ut){
        pos=p; vel=v; referenceBody=body; Initialized=true; Writes++;
    }
    public Vector3d getRelativePositionAtUT(double ut)=>pos;
    public Vector3d getOrbitalVelocityAtUT(double ut)=>vel;
    public Vector3d getPositionAtUT(double ut)=>pos;
}
public sealed class OrbitDriver {
    public enum UpdateMode { TRACK_Phys,UPDATE,IDLE }
    public UpdateMode updateMode,lastMode;
    public bool drawOrbit,Before;
    public double lastTrackUT;
    public Vessel vessel;
    public Orbit orbit=>vessel.orbit;
    public CelestialBody referenceBody=>vessel.mainBody;
    public Vector3d pos,vel;
    public int Predicted,InvalidSOI,Checks,Crossings;
    public bool RealBoundary;
    // Model the observed transient invalid orbit, not a numerical KSP integrator.
    public void updateFromParameters(){
        Predicted++;
        if(!orbit.Initialized) { pos=vel=new Vector3d(double.NaN,double.NaN,double.NaN); return; }
        pos=orbit.pos.xzy; vel=orbit.vel.xzy;
    }
    public bool CheckDominantBody(Vector3d p){
        Checks++;
        if(!double.IsFinite(p.magnitude)){InvalidSOI++;return true;}
        if(RealBoundary){Crossings++;RealBoundary=false;return true;}
        return false;
    }
    private void Call(string method, params object[] args){
        string name=(Before?"LmpClient.Control.":"LmpClient.Harmony.")+"OrbitDriver_"+method;
        Type.GetType(name,true).GetMethod(method,BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,args);
    }
    public void TrackRigidbody(CelestialBody body,double dt)=>Call("TrackRigidbody",this,body,dt,0d);
    public void Tick()=>Call("UpdateOrbit",this,false,true,0d,false);
}
