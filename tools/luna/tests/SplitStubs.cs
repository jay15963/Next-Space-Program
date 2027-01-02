// Minimal flight state for exercising the actual SplitSeat class in memory.
// No KSP, Unity or Luna binary is referenced here.
using System;
using System.Collections.Generic;

namespace UnityEngine { static class Time { public static float realtimeSinceStartup = 20; } }
static class Planetarium { public static double ut=50; public static double GetUniversalTime()=>ut; }
enum GameScenes { FLIGHT, SPACECENTER }
static class HighLogic { public static GameScenes LoadedScene=GameScenes.FLIGHT; public static bool LoadedSceneIsFlight=true; }
class ModuleCommand {}
class Module { public Part part; public bool stagingEnabled=true; }
class ModuleDecouplerBase : Module { public bool isDecoupled=false; }
class BaseEvent
{
    public string name="Decouple";
    public List<BaseEvent> listParent;
    public bool active=true;
}
class ModuleDecouple : ModuleDecouplerBase
{
    public readonly List<BaseEvent> Events=new List<BaseEvent>();
    public ModuleDecouple(){Events.Add(new BaseEvent{listParent=Events});}
}
static class KSPUtil { public static string ApplicationRootPath="."; }
class ModuleEngines : Module {
    public string moduleName="ModuleEngines";
    public bool EngineIgnited=false, engineShutdown=false, flameout=false, throttleLocked=false, allowRestart=true, allowShutdown=true;
    public static int commands;
    public void Activate(){++commands;throw new Exception("unexpected activation");}
    public void Shutdown(){++commands;throw new Exception("unexpected shutdown");}
}
class Motor : ModuleEngines { public bool ignited=false; }
class Values : ConfigNode
{
    public string[] values={"True"};
    public string[] staging={"False"};
    public override string[] GetValues(string key)=>key=="isDecoupled" ? values :
        key=="stagingEnabled" ? staging : base.GetValues(key);
}
class SnapshotModule { public string moduleName; public Values moduleValues=new Values(); }
class ProtoPartSnapshot
{
    public Part partRef;
    public ProtoVessel pVesselRef;
    public uint flightID, persistentId;
    public List<SnapshotModule> modules=new List<SnapshotModule>();
}
class ConfigNode
{
    public readonly Dictionary<string,string[]> fields=new Dictionary<string,string[]>();
    public ConfigNode[] parts;
    public virtual string[] GetValues(string key)=>fields.TryGetValue(key,out var data)?data:Array.Empty<string>();
    public ConfigNode[] modules=Array.Empty<ConfigNode>();
    public string GetValue(string key)=>GetValues(key).Length==1?GetValues(key)[0]:null;
    public ConfigNode[] GetNodes(string key)=>key=="PART" ? parts : key=="MODULE" ? modules : Array.Empty<ConfigNode>();
    public static ConfigNode Make(ProtoVessel proto)
    {
        var result=new ConfigNode{parts=new ConfigNode[proto.protoPartSnapshots.Count]};
        result.fields["pid"]=new[]{proto.vesselID.ToString("N")};
        result.fields["root"]=new[]{proto.rootIndex.ToString()};
        for(int i=0;i<result.parts.Length;i++)
        {
            var p=proto.protoPartSnapshots[i];
            var node=result.parts[i]=new ConfigNode();
            node.fields["uid"]=new[]{p.flightID.ToString()};
            node.fields["persistentId"]=new[]{p.persistentId.ToString()};
        }
        return result;
    }
}
partial class ProtoVessel
{
    public Vessel vesselRef;
    public Guid vesselID;
    public int rootIndex=0;
    public List<ProtoPartSnapshot> protoPartSnapshots=new List<ProtoPartSnapshot>();
}
static class LunaLog { internal static List<string> Lines=new List<string>(); internal static void Log(string line){Lines.Add(line);} internal static void LogWarning(string line)=>Log(line); }
class Part
{
    public string name="test";
    public int inverseStage=0;
    public ProtoPartSnapshot protoPartSnapshot;
    public uint flightID, persistentId;
    public List<Module> Modules=new List<Module>();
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
partial class Vessel
{
    public enum State { ALIVE, DEAD }
    public enum Situations { FLYING, ORBITING, PRELAUNCH, SUB_ORBITAL, ESCAPING }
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
    public ProtoVessel protoVessel=null;
    public int currentStage=2;
    public Inputs ctrlState=new Inputs();
    public void Add(uint id, bool command, double x)
    {
        var p=new Part{vessel=this, flightID=id, persistentId=2000+id, core=command};
        p.transform.position.position=x;
        parts.Add(p);
    }
}
class TimeWarp
{
    public static TimeWarp fetch=new TimeWarp();
    public static float CurrentRate=1;
    public float tgt_rate=1;
}
static class FlightGlobals
{
    public static bool ready=true;
    public static Vessel ActiveVessel=new Vessel(), child=new Vessel();
    public static List<Vessel> Vessels=new List<Vessel>{ActiveVessel,child};
    public static Vessel FindVessel(Guid id)=>Vessels.Find(v=>v.id==id);
    public static void ForceSetActiveVessel(Vessel v)=>ActiveVessel=v;
}
namespace LmpClient.VesselUtilities
{
    static partial class VesselCommon { public static bool IsSpectating=true; }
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
            public static string update="A", secondary=null;
            public static string GetControlLockOwner(Guid id)=>control;
            public static bool ControlLockExists(Guid id)=>taken;
            public static string GetUpdateLockOwner(Guid id)=>id==FlightGlobals.child.id && secondary!=null?secondary:update;
        }
    }
}
namespace LmpClient.Systems.VesselProtoSys
{
    class VesselProto {
        public Guid VesselId=Guid.NewGuid();
        public byte[] RawData=new byte[0];
        public int NumBytes=0;
        public bool ForceReload=false;
        public double GameTime=0;
        public string SplitReason=null;
    }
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
    class World { public double Ut=12; public long Session=10, Revision=7; public int Rate=1; }
    static class ClockClient
    {
        public static bool HasClock=true, Paused=false;
        public static long pending;
        private static bool appliedWarp;
        public static bool Warping
        {
            get=>appliedWarp || pending!=0 || (Current!=null && Current.Rate>1);
            set { appliedWarp=value; if(!value) pending=0; }
        }
        public static World Current=new World();
        public static double SecondsSinceFrame=0;
    }
    static class FlightChannel { public static bool owned=false; public static bool Own(Guid id)=>owned; }
    static class SplitOrbit
    {
        internal static Vessel blocked;
        internal static bool Ready(Vessel v) => v != blocked;
    }
    static class FlightKeys
    {
        public static Guid Joined=Guid.Empty;
        public static int Crew=2;
        public static void Reset(){ Crew=0; }
    }
}
