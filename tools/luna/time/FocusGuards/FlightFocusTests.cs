using System;
using System.Collections.Generic;
using System.Reflection;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;
using UnityEngine;

// Compile with the production FlightFocus and SpectatorSwitch classes.
// Only their KSP, Unity and Luna dependencies are simulated.
public static class FlightFocusTests
{
    private static int checks;
    private static void Check(bool ok,string step)
    {
        if (!ok) throw new Exception("FlightFocus: " + step);
        ++checks;
    }

    private static Vessel Ship(Guid id=default)
    {
        var v=new Vessel { id=id==Guid.Empty ? Guid.NewGuid() : id };
        v.parts.Add(new Part { vessel=v, flightID=10 });
        FlightGlobals.vessels[v.id]=v;
        return v;
    }

    private static Vessel Start()
    {
        FlightFocus.Cancel();
        FlightGlobals.vessels.Clear();
        FlightGlobals.fetch=new FlightGlobals();
        FlightGlobals.ready=HighLogic.LoadedSceneIsFlight=ClockClient.HasClock=VesselCommon.IsSpectating=true;
        ClockClient.Paused=MapView.MapIsEnabled=InputLockManager.locked=FlightDriver.Pause=false;
        GameSettings.FOCUS_PREV_VESSEL.down=GameSettings.FOCUS_NEXT_VESSEL.down=GameSettings.MODIFIER_KEY.down=false;
        ClockClient.Current.Session++;
        LockSystem.LockQuery.owner="pilot";
        FlightGlobals.switches=CockpitMenu.step=0;
        CockpitMenu.accept=true;
        FlightCamera.fetch=new FlightCamera { Distance=24,camHdg=2,camPitch=-1 };
        Time.frameCount++;
        Time.realtimeSinceStartup+=10;
        return FlightGlobals.ActiveVessel=Ship();
    }

    private static void Tick(float elapsed=.05f)
    {
        ++Time.frameCount;
        Time.realtimeSinceStartup+=elapsed;
        FlightFocus.Tick();
    }

    private static bool Key() => (bool)typeof(SpectatorSwitch).GetMethod("Prefix",
        BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);

    private static void Split()
    {
        var original=Start();
        FlightFocus.BeforeSplit(original);
        var child=FlightGlobals.ActiveVessel=Ship();
        Check(FlightFocus.Transient(child) && !FlightFocus.Transient(original),"same-frame child only");
        FlightFocus.Tick();
        Check(FlightGlobals.switches==0,"switch not reentrant");
        FlightGlobals.vessels.Remove(original.id);
        Tick();
        Check(!FlightFocus.Transient(child) && FlightGlobals.switches==0,"missing GUID does not choose another ship");
        var parent=Ship(original.id);
        parent.vesselSpawning=true;
        Tick();
        Check(FlightGlobals.switches==0,"wait for parts");
        parent.vesselSpawning=false;
        Tick();
        Check(FlightGlobals.ActiveVessel==parent && FlightGlobals.switches==1,"recover replaced instance by GUID");
        FlightCamera.fetch=null;
        Tick();
        FlightGlobals.ready=true;
        Tick();
        var camera=FlightCamera.fetch=new FlightCamera();
        Tick();
        Check(camera.target==parent && camera.Distance==24 && camera.camHdg==2 && camera.camPitch==-1,"new camera pose");
        camera.Distance=41;
        Tick();
        Check(camera.Distance==41 && FlightGlobals.switches==1,"restore exactly once");
        original=Start();
        MapView.MapIsEnabled=true;
        FlightFocus.BeforeReload(original);
        FlightGlobals.ActiveVessel=Ship(original.id);
        MapView.MapIsEnabled=false;
        Tick();
        Check(FlightCamera.fetch.target==null,"map camera untouched");

        foreach (string reason in new[]{"leave","pause","session","owner","released","pilot","eva","timeout","cancel","lost"})
        {
            FlightFocus.BeforeSplit(Start());
            var other=FlightGlobals.ActiveVessel=Ship();
            switch(reason)
            {
                case "leave": HighLogic.LoadedSceneIsFlight=false; break;
                case "pause": ClockClient.Paused=true; break;
                case "session": ClockClient.Current.Session++; break;
                case "owner": LockSystem.LockQuery.owner="third"; break;
                case "released": LockSystem.LockQuery.owner=null; break;
                case "pilot": VesselCommon.IsSpectating=false; break;
                case "eva": other.isEVA=true; break;
                case "cancel": FlightFocus.Cancel(); break;
                case "lost": ClockClient.HasClock=false; break;
            }
            Tick(reason=="timeout" ? 1.6f : .05f);
            Check(FlightGlobals.switches==0 && FlightGlobals.ActiveVessel==other,"cancel for "+reason);
        }
        var local=Start();
        LockSystem.LockQuery.owner="local";
        FlightFocus.BeforeReload(local);
        var sibling=FlightGlobals.ActiveVessel=Ship();
        Check(!FlightFocus.Transient(sibling),"local pilot owns the controls");
        Tick();
        Check(FlightGlobals.switches==0,"never restore a local pilot");
    }

    private static ModuleDockingNode Node(Vessel v,uint id)
    {
        var p=new Part { flightID=id,vessel=v };
        v.parts.Add(p);
        return p.port=new ModuleDockingNode {part=p};
    }

    private static void Targets()
    {
        foreach(string reason in new[]{"lost","boxed","other","viewer","expired","missing","session","vessel","dead","empty","alive","changedPort"})
        {
            Start();
            var old=Ship();
            var previous=Node(old,301);
            var tracker=FlightGlobals.fetch;
            tracker.VesselTarget=reason=="vessel" ? (ITargetable)old : previous;
            FlightFocus.BeforeReload(old);
            if(reason=="dead") old.state=Vessel.State.DEAD;
            else if(reason=="empty") old.parts.Clear();
            else FlightGlobals.vessels.Remove(old.id);
            previous.destroyed=reason!="alive";
            tracker.VesselTarget=reason=="boxed" || reason=="alive" ? previous : null;
            Tick();
            Check(tracker.sets==0,"absent target "+reason);
            var replacement=Ship(old.id);
            Node(replacement,999);
            var desired=Node(replacement,reason=="missing" ? 302u : 301u);
            if(reason=="other") tracker.VesselTarget=Ship();
            if(reason=="changedPort") tracker.VesselTarget=Node(replacement,405);
            if(reason=="viewer") FlightGlobals.ActiveVessel=Ship();
            if(reason=="session") ClockClient.Current.Session++;
            replacement.packed=true;
            Tick();
            replacement.packed=false;
            Tick(reason=="expired" ? 2.1f : .05f);
            Tick();
            if(reason=="lost" || reason=="boxed" || reason=="dead" || reason=="empty" || reason=="alive")
                Check(tracker.sets==1 && ReferenceEquals(tracker.VesselTarget,desired),"correct port "+reason);
            else if(reason=="vessel")
                Check(tracker.sets==1 && ReferenceEquals(tracker.VesselTarget,replacement),"target hull replacement");
            else Check(tracker.sets==0,"respect target "+reason);
        }
    }

    private static void Switching()
    {
        foreach(int step in new[]{-1,1})
        {
            FlightFocus.BeforeSplit(Start());
            var child=FlightGlobals.ActiveVessel=Ship();
            GameSettings.FOCUS_PREV_VESSEL.down=step<0;
            GameSettings.FOCUS_NEXT_VESSEL.down=step>0;
            Check(!Key() && CockpitMenu.step==step,"cycle by binding "+step);
            Tick();
            Check(FlightGlobals.ActiveVessel==child && FlightGlobals.switches==0,"manual change supersedes repair");
        }
        Start();
        GameSettings.FOCUS_NEXT_VESSEL.down=true;
        ClockClient.Paused=true;
        Check(!Key() && CockpitMenu.step==0,"paused cannot cycle");
        ClockClient.Paused=false;
        InputLockManager.locked=true;
        Check(Key() && CockpitMenu.step==0,"respect lock");
        InputLockManager.locked=false;
        GameSettings.MODIFIER_KEY.down=true;
        Check(Key() && CockpitMenu.step==0,"modifier kept by KSP");
        GameSettings.MODIFIER_KEY.down=false;
        CockpitMenu.accept=false;
        Check(Key() && CockpitMenu.step==1,"unoccupied fallback");
    }

    private static void Magnets()
    {
        var active=Start();
        VesselCommon.IsSpectating=false;
        ClockClient.Active=true;
        var remote=Ship();
        var a=new ModuleDockingNode{part=active.rootPart,state="Acquire"};
        var b=new ModuleDockingNode{part=remote.rootPart,state="Acquire (dockee)"};
        active.dockingPorts.Add(a);
        remote.dockingPorts.Add(b);
        a.otherNode=b;
        b.otherNode=a;
        b.nodeTransform.position=.25f;
        bool Hold(double offset=.05)=>DockingContact.Hold(remote,new Vector3d(offset));
        Check(Hold(),"native acquisition owns pose for coherent pair");
        Check(!DockingContact.Hold(active,new Vector3d(0)),"never override active");
        Time.realtimeSinceStartup+=2.6f;
        Check(!Hold() && !Hold(),"timeout cannot silently restart");
        a.state=b.state="Ready";
        Check(!Hold(),"ready is not contact");
        a.state="Acquire"; b.state="Acquire (dockee)";
        Check(Hold(),"new acquisition");
        Check(!Hold(.34) && !Hold(),"unsafe drift ends acquisition");
        DockingContact.Reload(remote);
        Check(!Hold(double.NaN),"invalid positional residual");
        DockingContact.Reload(remote);
        ClockClient.SecondsSinceFrame=1.2;
        Check(!Hold(),"stale link");
        ClockClient.SecondsSinceFrame=.04;
        ClockClient.Warping=true;
        Check(!Hold(),"no hold at warp");
        ClockClient.Warping=false;
        remote.packed=true;
        Check(!Hold(),"packed");
        remote.packed=false;
        VesselCommon.IsSpectating=true;
        Check(!Hold(),"no observer authority");
        VesselCommon.IsSpectating=false;
        b.otherNode=null;
        Check(!Hold(),"asymmetric port pair");
        b.otherNode=a;
        b.nodeTransform.position=.9f;
        Check(!Hold(),"out of acquisition range");
        b.nodeTransform.position=.4f;
        remote.rootPart.rb=null;
        Check(!Hold(),"missing physics");
        var rcs=new ModuleRCS{part=remote.rootPart};
        bool Ready()=> (bool)typeof(RcsReady).GetMethod("Prefix",BindingFlags.NonPublic|BindingFlags.Static)
            .Invoke(null,new object[]{rcs});
        Check(!Ready(),"no RCS before the body exists");
        remote.rootPart.rb=new object();
        Check(Ready(),"normal RCS resumes");
        Check(Hold(),"lock regained");
        LockSystem.LockQuery.owner=null;
        Check(!Hold(),"remote control released");
    }

    public static void Run()
    {
        Split();
        Targets();
        Switching();
        Magnets();
        Console.WriteLine("PASS FlightFocus checks="+checks+" focus, camera, targets, keys, authority, magnet window and RCS");
    }
}

namespace HarmonyLib
{
    class HarmonyPatch : Attribute { public HarmonyPatch(Type type,string method){} }
    class HarmonyPrefix : Attribute {}
}
namespace UnityEngine
{
    // Preserve Unity's fake-null behavior on destroyed objects even when
    // the managed ITargetable reference is still present.
    class Object
    {
        public bool destroyed;
        public static bool operator ==(Object a,Object b) =>
            ReferenceEquals(a,b) || (ReferenceEquals(a,null) && b.destroyed) || (ReferenceEquals(b,null) && a.destroyed);
        public static bool operator !=(Object a,Object b) => !(a==b);
        public override bool Equals(object o) => ReferenceEquals(this,o);
        public override int GetHashCode() => base.GetHashCode();
    }
    static class Time {public static float realtimeSinceStartup;public static int frameCount;}
}
namespace LmpClient.Systems.Lock
{
    class LockSystem
    {
        internal static LockSystem LockQuery=new();
        internal string owner;
        internal string GetControlLockOwner(Guid id)=>owner;
        internal bool ControlLockExists(Guid id)=>owner!=null;
    }
}
namespace LmpClient.Systems.SettingsSys {class SettingsSystem{internal static SettingsSystem CurrentSettings=new();internal string PlayerName="local";}}
namespace LmpClient.Systems.VesselLockSys {class Placeholder{}}
namespace LmpClient.VesselUtilities {static class VesselCommon{internal static bool IsSpectating;}}
class ClockClient {public static double SecondsSinceFrame; public static bool HasClock,Paused,Active,Warping;public static ClockClient Current=new();public long Session;}
static class FlightChannel { public static bool Own(Guid id)=>!VesselCommon.IsSpectating && FlightGlobals.ActiveVessel.id==id; }
readonly struct Vector3d
{
    readonly double x;
    public Vector3d(double x){ this.x=x; }
    public static Vector3d operator -(Vector3d a,Vector3d b)=>new Vector3d(a.x-b.x);
    public double magnitude=>Math.Abs(x);
    public double sqrMagnitude=>x*x;
}
class Vector3 { public static float Distance(float x,float y)=>Math.Abs(x-y); }
class ModuleRCS { public Part part; }
static class LunaLog {public static void Log(string text){}public static void LogWarning(string text){}}
static class CockpitMenu {public static int step;public static bool accept;public static bool Cycle(int n){step=n;return accept;}}
interface ITargetable {}
class Vessel : UnityEngine.Object, ITargetable
{
    public enum State {LIVE,DEAD}
    public State state;
    public Guid id;
    public bool packed,vesselSpawning,isEVA,loaded=true;
    public List<Part> parts=new();
    public List<ModuleDockingNode> dockingPorts=new();
    public Part rootPart=>parts[0];
    public Vector3d CoMD;
    public int mainBody;
    public enum Situations { FLYING, ORBITING }
    public Situations situation=Situations.ORBITING;
}
class Part : UnityEngine.Object
{
    public Vessel vessel;
    public uint flightID;
    public object rb=new object();
    public Part RigidBodyPart=>rb==null?null:this;
    public ModuleDockingNode port;
    public T FindModuleImplementing<T>() where T : class => port as T;
}
class ModuleDockingNode : UnityEngine.Object, ITargetable
{
    public Part part;
    public string state;
    public ModuleDockingNode otherNode;
    public float acquireRange=.5f;
    public ModuleDockingNode nodeTransform=>this;
    public float position;
}
class FlightGlobals
{
    public static FlightGlobals fetch;
    public static bool ready;
    public static Vessel ActiveVessel;
    public static int switches;
    public static Dictionary<Guid,Vessel> vessels=new();
    public static Vessel FindVessel(Guid id)=>vessels.TryGetValue(id,out var v) ? v : null;
    public static void ForceSetActiveVessel(Vessel v){ActiveVessel=v;ready=false;switches++;}
    public ITargetable VesselTarget;
    public int sets;
    public void SetVesselTarget(ITargetable value){VesselTarget=value;sets++;}
}
class FlightCamera
{
    public static FlightCamera fetch;
    public float Distance,camHdg,camPitch;
    public Vessel target;
    public static void SetTarget(Vessel v)=>fetch.target=v;
    public void SetDistanceImmediate(float n)=>Distance=n;
}
class VesselSwitching {}
class HighLogic
{
    public static bool LoadedSceneIsFlight;
    public static HighLogic CurrentGame=new();
    public HighLogic Parameters=>this;
    public HighLogic Flight=>this;
    public bool CanSwitchVesselsNear=true;
}
class MapView {public static bool MapIsEnabled;}
class FlightDriver {public static bool Pause;}
enum ControlTypes {VESSEL_SWITCHING}
class InputLockManager {public static bool locked;public static bool IsLocked(ControlTypes type)=>locked;}
class GameSettings
{
    public static GameSettings FOCUS_PREV_VESSEL=new(),FOCUS_NEXT_VESSEL=new(),MODIFIER_KEY=new();
    public bool down;
    public bool GetKeyDown(bool ignored)=>down;
    public bool GetKey(bool ignored)=>down;
}
