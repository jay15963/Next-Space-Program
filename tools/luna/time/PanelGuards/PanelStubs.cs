// Presentation, locks and KSP doubles for the compiled production panel.
// None of these doubles can connect to Luna or execute a KSP installation.
using System;
using System.Collections.Generic;
using Wire = global::Nsp.Time.Wire;
using FuelState = global::Nsp.Time.FuelState;
using UnityEngine;

namespace UnityEngine
{
    internal class GameObject
    {
        internal GameObject(string name) {}
        internal T AddComponent<T>() where T:MonoBehaviour,new() => new T{gameObject=this};
    }
    internal class MonoBehaviour
    {
        public GameObject gameObject;
        protected static void DontDestroyOnLoad(GameObject g) {}
        protected static void Destroy(GameObject g) {}
    }
    internal static class Time { internal static float timeScale=1, realtimeSinceStartup; }
    internal struct Rect
    {
        internal float x,y;
        internal Rect(float x,float y,float width,float height) { this.x=x; this.y=y; }
    }
    internal struct Color
    {
        internal Color(float r,float g,float b,float a=1) {}
        internal static Color white => default(Color);
    }
    internal struct Vector3 { internal Vector3(float x,float y,float z){} }
    internal struct Matrix4x4
    {
        internal static Matrix4x4 identity => default(Matrix4x4);
        internal static Matrix4x4 TRS(Vector3 a,Quaternion q,Vector3 b)=>identity;
    }
    internal struct Quaternion { internal static Quaternion identity=>default(Quaternion); }
    internal static class Texture2D { internal static object whiteTexture; }
    internal static class Screen { internal static int width=1920,height=1080; }
    internal enum EventType {Repaint,MouseDown,MouseUp}
    internal sealed class Event { internal static Event current=new Event(); internal EventType rawType; }
    internal enum TextAnchor {MiddleCenter}
    internal enum FontStyle {Normal,Bold}
    internal static class Mathf
    {
        internal static float Min(float a,float b)=>Math.Min(a,b);
        internal static float Min(float a,float b,float c)=>Math.Min(Math.Min(a,b),c);
        internal static float Max(float a,float b)=>Math.Max(a,b);
    }
    internal sealed class GUIStyle
    {
        internal GUIStyle(object style){}
        internal class State { internal Color textColor; }
        internal State normal=new State();
        internal bool richText,wordWrap;
        internal int fontSize;
        internal TextAnchor alignment;
        internal FontStyle fontStyle;
    }
    internal class Skin { internal object label,button; }
    internal static class GUI
    {
        internal static int depth,button;
        internal static Color color;
        internal static Skin skin=new Skin();
        internal static bool enabled=true;
        internal static Matrix4x4 matrix;
        internal static List<string> labels=new List<string>();
        internal static void DrawTexture(Rect r,object texture){}
        internal static void Label(Rect r,string text,GUIStyle s){labels.Add(text);}
        internal static bool Button(Rect r,string text,GUIStyle s=null)
        {
            labels.Add(text);
            int id=r.x==567 ? (int)((r.y-177)/55)+1 : r.x==296 ? 3 : 4;
            return enabled && Event.current.rawType==EventType.MouseUp && button==id;
        }
    }
}
namespace LmpCommon.Enums { internal enum ClientState {Disconnected,Running} }
namespace LmpClient.Network
{
    internal static class NetworkConnection { internal static void Disconnect(string reason)=>throw new InvalidOperationException(); }
}
namespace LmpClient.Systems.SettingsSys
{
    internal static class SettingsSystem { internal static class CurrentSettings { internal const string PlayerName="Guest"; } }
}
namespace LmpClient.Systems.Lock
{
    internal static class LockSystem
    {
        internal static class LockQuery
        {
            internal static readonly Dictionary<Guid,string> Owners=new Dictionary<Guid,string>();
            internal static readonly HashSet<Guid> Updates=new HashSet<Guid>();
            internal static string GetControlLockOwner(Guid id)=>Owners.TryGetValue(id,out var who)?who:"";
            internal static bool ControlLockExists(Guid id)=>Owners.ContainsKey(id);
            internal static string GetUpdateLockOwner(Guid id)=>Updates.Contains(id)?GetControlLockOwner(id):"";
            internal static bool ControlLockBelongsToPlayer(Guid id,string who)=>GetControlLockOwner(id)==who;
            internal static bool UpdateLockBelongsToPlayer(Guid id,string who)=>Updates.Contains(id) && who=="Guest";
        }
        internal static class Singleton
        {
            internal static int attempts;
            internal static void AcquireControlLock(Guid id){attempts++;}
        }
    }
}
namespace LmpClient.VesselUtilities { internal static class VesselCommon { internal static bool IsSpectating; } }
namespace LmpClient.Nsp
{
    internal static class MainSystem
    {
        internal static LmpCommon.Enums.ClientState NetworkState=LmpCommon.Enums.ClientState.Running;
        internal static class Singleton { internal static bool ForceQuit; }
    }
    internal enum ControlTypes {None,All}
    internal static class InputLockManager
    {
        internal static readonly HashSet<string> Blocks=new HashSet<string>();
        internal static void SetControlLock(ControlTypes t,string id){if(!Blocks.Add(id)) throw new Exception("double lock");}
        internal static void RemoveControlLock(string id){if(!Blocks.Remove(id)) throw new Exception("double removal");}
        internal static ControlTypes GetControlLock(string id)=>Blocks.Contains(id)?ControlTypes.All:ControlTypes.None;
    }
    internal static class Planetarium
    {
        internal static object fetch=new object();
        internal static double ut;
        internal static double GetUniversalTime()=>ut;
        internal static void SetUniversalTime(double value){ut=value;}
    }
    internal enum GameScenes {FLIGHT,SPACECENTER,TRACKSTATION}
    internal static class HighLogic
    {
        internal static bool LoadedSceneIsFlight=true,LoadedSceneIsGame=true;
        internal static GameScenes LoadedScene=GameScenes.FLIGHT;
        internal static Game CurrentGame=new Game();
    }
    internal sealed class Game
    {
        internal Game Updated()=>this;
        internal Game flightState=>this;
        internal double universalTime;
        internal List<ProtoVessel> protoVessels=new List<ProtoVessel>();
    }
    internal sealed class ProtoVessel { internal Guid vesselID; internal Orbit orbitSnapShot; internal double altitude,latitude,longitude; }
    internal static class FlightDriver
    {
        internal static void StartAndFocusVessel(Game g,int index)=>throw new InvalidOperationException("unexpected scene switch");
    }
// Isolated geometry doubles for the additional meridian paths only.
    internal struct Vector3d
    {
        internal double x,y,z;
        internal Vector3d(double x,double y,double z){this.x=x;this.y=y;this.z=z;}
        internal double magnitude=>Math.Sqrt(x*x+y*y+z*z);
        internal Vector3d normalized=>new Vector3d(x/magnitude,y/magnitude,z/magnitude);
        internal Vector3d xzy=>new Vector3d(x,z,y);
        internal static Vector3d zero=>default;
        internal static Vector3d up=>new Vector3d(0,1,0);
        internal static double Dot(Vector3d p,Vector3d q)=>p.x*q.x+p.y*q.y+p.z*q.z;
        internal static Vector3d Cross(Vector3d p,Vector3d q)=>new Vector3d(
            p.y*q.z-p.z*q.y,p.z*q.x-p.x*q.z,p.x*q.y-p.y*q.x);
        public static explicit operator Vector3(Vector3d p)=>new Vector3((float)p.x,(float)p.y,(float)p.z);
        public static Vector3d operator -(Vector3d a,Vector3d b)=>new Vector3d(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3d operator +(Vector3d a,Vector3d b)=>new Vector3d(a.x+b.x,a.y+b.y,a.z+b.z);
    }
    internal sealed class Body
    {
        internal double Radius=1000,rotationPeriod=21600,atmosphereDepth=70000;
        internal bool rotates=true,broken;
        internal Vector3d position;
        internal Vector3d GetWorldSurfacePosition(double lat,double lon,double alt)
        {
            if(broken)throw new InvalidOperationException("no anchor");
            return position+new Vector3d(Radius+alt,0,0);
        }
    }
    internal sealed class Transform { internal Vector3d position=new Vector3d{x=1300}; }
    internal sealed class Orbit
    {
        internal Body referenceBody;
        internal double predicted=1300,epoch;
        internal bool reject;
        internal Vessel linked;
        internal Vector3d? pos;
        internal Vector3d vel;
        internal Vector3d getRelativePositionAtUT(double ut)=>pos??new Vector3d{x=predicted};
        internal Vector3d getOrbitalVelocityAtUT(double ut)=>vel;
        internal int updates;
        internal void UpdateFromStateVectors(Vector3d p,Vector3d s,Body b,double ut)
        {
            pos=p;vel=s;referenceBody=b;epoch=ut;
        }
        internal void updateFromParameters()
        {
            ++updates;
            if(linked==null)return;
            linked.rootPart.transform.position=getRelativePositionAtUT(epoch).xzy;
            if(reject && updates==2) linked.rootPart.transform.position.x+=1;
            linked.vesselTransform.position=linked.rootPart.transform.position;
        }
    }

    internal sealed class Part
    {
        internal Part rb=>this; internal Transform transform=new Transform();
        internal bool isKinematic=true;
    }
    internal sealed class Vessel
    {
        internal enum Situations {FLYING}
        internal Guid id=Guid.NewGuid();
        internal string vesselName;
        internal Situations situation=Situations.FLYING;
        internal bool loaded=true,packed=true,LandedOrSplashed;
        internal Part rootPart=new Part();
        internal Body mainBody=new Body();
        internal Orbit orbit=new Orbit();
        internal Orbit orbitDriver=>orbit;
        internal Transform vesselTransform=new Transform();
        internal int restarts;
        internal double altitude=300,heightFromTerrain,latitude,longitude;
        internal ProtoVessel protoVessel;
        internal Vector3d CoMD;
        internal Vector3 CoM;
        internal Vessel(){orbit.referenceBody=mainBody;}
        private void RestartPhysicsHold(){restarts++;}
    }
    internal static class FlightGlobals
    {
        internal static Vessel ActiveVessel;
        internal static IEnumerable<Vessel> Vessels=>Fleet.Values;
        internal static readonly Dictionary<Guid,Vessel> Fleet=new Dictionary<Guid,Vessel>();
        internal static int switches;
        internal static bool maySwitch=true;
        internal static Vessel FindVessel(Guid id)=>Fleet.TryGetValue(id,out var v)?v:null;
        internal static bool SetActiveVessel(Vessel v){switches++;if(!maySwitch)return false;ActiveVessel=v;return true;}
    }
    internal static class FlightChannel
    {
        internal static bool Own(Guid id)=>!LmpClient.VesselUtilities.VesselCommon.IsSpectating &&
            LmpClient.Systems.Lock.LockSystem.LockQuery.ControlLockBelongsToPlayer(id,"Guest");
    }
    internal static class LunaLog
    {
        internal static List<string> warnings=new List<string>();
        internal static void Log(string s){}
        internal static void LogWarning(string s){warnings.Add(s);}
    }
    internal static class SurfaceReplica
    {
        internal static int resets;
        internal static List<Guid> seen=new List<Guid>();
        internal static Guid pilot,peer;
        internal static void BeginPause(){++resets;pilot=peer=Guid.Empty;}
        internal static void ConfirmedRotation(Vessel v,Guid id,double ut,double c,double s){pilot=v.id;peer=id;}
        internal static void RememberPause(Guid id,double ut){seen.Add(id);}
        internal static void ResumePair(Wire.Frame paused,bool entered){}
    }
    internal static class FuelTransfer
    {
        internal static readonly Dictionary<Guid,FuelState> Samples=new Dictionary<Guid,FuelState>();
        internal static bool matched=true;
        internal static bool Received(Guid id,long transfer)=>Samples.TryGetValue(id,out var f) && f.Transfer==transfer;
        internal static bool Reconciled(Vessel v,long transfer)=>matched && Received(v.id,transfer);
        internal static bool Frozen(Guid id)=>ClockClient.Current?.Find(id)?.HasSample==true;
        internal static FuelState Checkpoint(Guid id,long transfer)=>Received(id,transfer) && Samples[id].Landing!=null?Samples[id]:null;
        internal static Wire.Frame last;
        internal static FuelState Checkpoint(Guid id,long transfer,Wire.Frame paused)=>
            ReferenceEquals(paused,last) && ClockClient.Current.Incident==0 ? Checkpoint(id,transfer):null;
    }
    internal static class LandingRecovery
    {
        internal static bool ready=true;
        internal static int orientations,restores;
        internal static Guid restored;
        internal static double power;
        internal static bool Apply(Vessel v,FuelState f,double ut,ProtoVessel p=null)=>ready;
        internal static bool Ready(Vessel v,FuelState f,double ut)=>ready && v.id==f.Vessel && v.packed;
        internal static void Orient(Vessel v,FuelState f){orientations++;}
        internal static void RestoreInput(Vessel v,FuelState f,double ut)
        {
            restores++;restored=v.id;power=f.Landing.Throttle;
        }
    }
    internal static class LunaNetworkTime
    {
        internal static DateTime UtcNow=>new DateTime(2026,12,1,0,0,0,DateTimeKind.Utc);
    }
    internal static partial class ClockClient
    {
        internal static Wire.Frame frame;
        internal static Wire.Frame Current=>frame;
        internal static bool HasClock=>frame!=null;
        internal static bool Emergency=>HasClock && frame.Incident!=0;
        internal static double SecondsSinceFrame,LastPauseUt,announced=double.PositiveInfinity;
        internal static bool reported=true;
        internal static long retiredSession;
        internal static int resumes;
        internal static long Proof(Vessel v)=>ReadyTransfer(v);
        private static void Send(int rate,int reason,double alarm)
        {
            if(rate!=1 || reason!=Wire.Resume) throw new InvalidOperationException("invalid command");
            ++resumes;
        }
    }
}
