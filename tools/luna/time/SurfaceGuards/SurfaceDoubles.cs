using System;
using System.Collections.Generic;
using UnityEngine;
public sealed class KSPAddon:Attribute {
    public enum Startup { Flight }
    public KSPAddon(Startup s,bool b) {}
}
namespace UnityEngine {
    public class MonoBehaviour {}
    public class DefaultExecutionOrder:Attribute {public DefaultExecutionOrder(int n){}}
    public static class Time { public static double fixedDeltaTime=.02; public static bool inFixedTimeStep=true; public static float timeScale=1; }
    public struct Vector3 {
        internal Vector3d v;
        public static explicit operator Vector3(Vector3d p)=>new Vector3{v=p};
        public static explicit operator Vector3d(Vector3 p)=>p.v;
        public float magnitude=>(float)v.magnitude;
    }
    public struct Quaternion {
        public static Quaternion Inverse(Quaternion q)=>q;
        public static Quaternion operator *(Quaternion a,Quaternion b)=>a;
        public static Vector3 operator *(Quaternion q,Vector3 v)=>v;
    }
}
public struct Vector3d {
    public double x,y,z;
    public Vector3d(double a,double b=0,double c=0) {x=a;y=b;z=c;}
    public static Vector3d zero=>default;
    public double sqrMagnitude=>Dot(this,this);
    public double magnitude=>Math.Sqrt(sqrMagnitude);
    public Vector3d normalized=>this/magnitude;
    public static double Dot(Vector3d a,Vector3d b)=>a.x*b.x+a.y*b.y+a.z*b.z;
    public static Vector3d Lerp(Vector3d a,Vector3d b,double t)=>a+(b-a)*t;
    public static Vector3d operator +(Vector3d a,Vector3d b)=>new Vector3d(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3d operator -(Vector3d a,Vector3d b)=>new Vector3d(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3d operator *(Vector3d a,double s)=>new Vector3d(a.x*s,a.y*s,a.z*s);
    public static Vector3d operator /(Vector3d a,double s)=>a*(1/s);
}
public sealed class Transform {public Quaternion rotation; public Vector3 position;}
public sealed class CelestialBody {
    public Transform bodyTransform=new Transform();
    public Vector3d position;
    public double atmosphereDepth=70000,gravParameter=9*625000d*625000d;
    public Vector3d GetWorldSurfacePosition(double lat,double lon,double alt)=>new Vector3d(600000+alt,lat,lon);
    public void GetLatLonAlt(Vector3d p,out double lat,out double lon,out double alt){lat=p.y;lon=p.z;alt=p.x-600000;}
}
public class Part {
    public Vessel vessel;
    public Part rb=>this;
    public Transform transform=new Transform();
    public Vector3 worldCenterOfMass;
    public double physicsMass=1;
    public bool isKinematic=true;
}
public class ProtoVessel { public Guid vesselID; public Quaternion rotation; public Vector3 CoM; }
public class Vessel {
    public Guid id=Guid.NewGuid();
    public CelestialBody mainBody;
    public ProtoVessel protoVessel;
    public List<Part> parts=new List<Part>();
    public Part rootPart=>parts[0];
    public enum Situations{FLYING}
    public Situations situation;
    public double latitude,longitude,altitude=25000,heightFromTerrain=25000,staticPressurekPa;
    public bool loaded=true,packed=true,LandedOrSplashed;
    public Vector3d srf_velocity=new Vector3d(300),upAxis=new Vector3d(1),CoMD=new Vector3d(625000);
    public Vector3 CoM;
}
public static class Planetarium { public static double ut=100.2; public static double GetUniversalTime()=>ut; }
public static class HighLogic { public static bool LoadedSceneIsFlight=true; }
public class TimeWarp { public static TimeWarp fetch=new TimeWarp(); public double tgt_rate=1; public static double CurrentRate=1; }
public static class FlightGlobals {
    internal static readonly Dictionary<Guid,Vessel> fleet=new Dictionary<Guid,Vessel>();
    public static Vessel ActiveVessel;
    public static Vessel FindVessel(Guid id)=>fleet.TryGetValue(id,out var v)?v:null;
    public static double getStaticPressure(double h,CelestialBody b)=>0;
}
namespace LmpClient.Systems.SettingsSys {
    public static class SettingsSystem {public static class CurrentSettings { public const string PlayerName="Local"; }}
}
namespace LmpClient.Systems.Lock {
    public static class LockSystem {
        public static class LockQuery {
            public static Dictionary<Guid,string> control=new Dictionary<Guid,string>(),updates=new Dictionary<Guid,string>();
            public static string GetControlLockOwner(Guid id)=>control.TryGetValue(id,out var s)?s:null;
            public static string GetUpdateLockOwner(Guid id)=>updates.TryGetValue(id,out var s)?s:null;
            public static bool ControlLockBelongsToPlayer(Guid id,string s)=>GetControlLockOwner(id)==s;
            public static bool UpdateLockBelongsToPlayer(Guid id,string s)=>GetUpdateLockOwner(id)==s;
        }
    }
}
namespace LmpClient.VesselUtilities {public static class VesselCommon {public static bool IsSpectating;}}
namespace LmpClient.Systems.TimeSync {public static class TimeSyncSystem {public static double UniversalTime=100;}}
namespace LmpClient.Systems.VesselPositionSys {
    public class VesselPositionUpdate {
        public Guid VesselId;
        public Vessel Vessel;
        public VesselPositionUpdate Target;
        public double GameTimeStamp,HeightFromTerrain=25000;
        public int BodyIndex,SubspaceId;
        public CelestialBody Body;
        public Vector3d Velocity;
        public double[] LatLonAlt={0,0,25000}, NormalVector=new double[3], Orbit=new double[8];
        public float[] SrfRelRotation=new float[4];
        public bool HackingGravity;
        public bool Landed,Splashed,InterpolationFinished;
    }
    public class PositionUpdateQueue {
        public int Count=>0;
        public bool TryPeek(out VesselPositionUpdate update){update=null;return false;}
        public bool TryDequeue(out VesselPositionUpdate update){update=null;return false;}
        public void Recycle(VesselPositionUpdate update){}
    }
    public class VesselPositionSystem {
        public static readonly VesselPositionSystem Singleton=new VesselPositionSystem();
        public void RemoveVessel(Guid id){
            CurrentVesselUpdate.Remove(id);TargetVesselUpdateQueue.Remove(id);
        }
        public static Dictionary<Guid,VesselPositionUpdate> CurrentVesselUpdate=new Dictionary<Guid,VesselPositionUpdate>();
        public static Dictionary<Guid,PositionUpdateQueue> TargetVesselUpdateQueue=new Dictionary<Guid,PositionUpdateQueue>();
    }
}
namespace LmpClient.Nsp {
    public static class LunaLog { public static void Log(string s){} }
    internal static class EmergencyPanel {
        internal static bool claimed=true;
        internal static bool OwnsRecovery(Guid id,long transfer)=>claimed;
    }
    internal static class FuelTransfer {
        internal static bool reconciled=true;
        internal static bool ReconciledAtRelease(Vessel v,long t,global::Nsp.Time.Wire.Frame f)=>reconciled;
    }
    public static class ClockClient {
        public static bool HasClock=true, Paused;
        internal static global::Nsp.Time.Wire.Frame Current=new global::Nsp.Time.Wire.Frame {Session=1000,Revision=1,Rate=1};
        public static double LastPauseUt=100;
    }
    public static class SplitSeat {
        public static void SetAhead(Guid id,bool enabled){}
        public static void ClearAhead(){}
    }
}
