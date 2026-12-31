// Minimal flight state for exercising the actual SplitSeat class in memory.
// No KSP, Unity or Luna binary is referenced here.
using System;
using System.Collections.Generic;

namespace UnityEngine { static class Time { public static float realtimeSinceStartup = 20; } }
static class Planetarium { public static double ut=50; public static double GetUniversalTime()=>ut; }
static class HighLogic { public static bool LoadedSceneIsFlight=true; }
class ModuleCommand {}
class Part
{
    public uint flightID;
    public Vessel vessel;
    public object rb=new object();
    public bool core;
    public class Position
    {
        public double position;
        public static Position operator -(Position a, Position b)=>new Position{position=a.position-b.position};
        public double sqrMagnitude=>position*position;
    }
    public class Transform { public Position position=new Position(); }
    public Transform transform=new Transform();
    public T FindModuleImplementing<T>() where T:class,new()=>core ? new T() : null;
}
class Inputs { public float mainThrottle=1, wheelThrottle=1; }
static class FlightInputHandler { public static Inputs state=new Inputs(); }
class Vessel
{
    public enum State { ALIVE, DEAD }
    public enum Situations { FLYING, ORBITING }
    public Situations situation=Situations.FLYING;
    public object ReferenceTransform=new object();
    public Part rootPart=>parts.Count>0?parts[0]:null;
    public class Precalc
    {
        public int Calls;
        public void CalculatePhysicsStats(){ Calls++; }
    }
    public Precalc precalc=new Precalc();
    public State state=State.ALIVE;
    public Guid id=Guid.NewGuid();
    public bool loaded=true, packed=false, isEVA=false;
    public List<Part> parts=new List<Part>();
    public Inputs ctrlState=new Inputs();
    public void Add(uint id, bool command, double x)
    {
        var p=new Part{vessel=this, flightID=id, core=command};
        p.transform.position.position=x;
        parts.Add(p);
    }
}
static class FlightGlobals
{
    public static bool ready=true;
    public static Vessel ActiveVessel=new Vessel(), child=new Vessel();
    public static Vessel FindVessel(Guid id)=>id==child.id?child:null;
    public static void ForceSetActiveVessel(Vessel v)=>ActiveVessel=v;
}
namespace LmpClient.VesselUtilities
{
    static class VesselCommon { public static bool IsSpectating=true; }
}
namespace LmpClient.Systems.SettingsSys
{
    static class SettingsSystem
    {
        public static class CurrentSettings { public const string PlayerName="B"; }
    }
}
namespace LmpClient.Systems.Lock
{
    static class LockSystem
    {
        public static class LockQuery
        {
            public static bool taken=false;
            public static string control="A";
            public static bool ControlLockBelongsToPlayer(Guid id,string player)=>control==player;
            public static bool UpdateLockBelongsToPlayer(Guid id,string player)=>update==player;
            public static string update="A";
            public static bool ControlLockExists(Guid id)=>taken;
            public static string GetUpdateLockOwner(Guid id)=>update;
        }
    }
}
namespace LmpClient.Systems.VesselProtoSys
{
    class VesselProto { public Guid VesselId=Guid.NewGuid(); public byte[] RawData=new byte[0]; public int NumBytes=0; }
}
namespace LmpClient.Extensions
{
    class Node
    {
        public static Node[] parts=Array.Empty<Node>();
        public string uid;
        public Node[] GetNodes(string key)=>parts;
        public string GetValue(string key)=>uid;
    }
    static class Parser { public static Node DeserializeToConfigNode(this byte[] data,int length)=>new Node(); }
}
namespace LmpClient.Nsp
{
    static class ClockClient { public static bool HasClock=true, Paused=false, Warping=false; }
    static class FlightChannel { public static bool owned=false; public static bool Own(Guid id)=>owned; }
    static class FlightKeys
    {
        public static Guid Joined=Guid.Empty;
        public static int Crew=2;
        public static void Reset(){ Crew=0; }
    }
}
