#requires -Version 7.0
# Runs without KSP, Unity or transport. Exercise the actual lifecycle methods
# and the early-return part of Tick. Fail if their boundaries ever change.
param([string]$Source=$PSScriptRoot)
$ErrorActionPreference='Stop'
function Get-LifecycleCode([string]$Code,[string]$Begin,[string]$End) {
    $p=$Code.IndexOf($Begin,[StringComparison]::Ordinal)
    if($p -lt 0){throw "Missing $Begin"}
    $q=$Code.IndexOf($End,$p,[StringComparison]::Ordinal)
    if($q -lt 0){throw "Missing $End"}
    $Code.Substring($p,$q-$p)
}
$c=Get-Content -LiteralPath (Join-Path $Source 'ClockClient.cs') -Raw
$e=Get-Content -LiteralPath (Join-Path $Source 'EmergencyPanel.cs') -Raw
$test=@'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
namespace OrphanFixture {
 using UnityEngine;
 namespace UnityEngine {
    public class Time {
        public static float realtimeSinceStartup, scale=1;
        public static int thaw;
        public static float timeScale {get=>scale;set{if(value>0 && scale==0)++thaw;scale=value;}}
    }
    class GameObject {
        public GameObject(string s){}
        public T AddComponent<T>() where T:MonoBehaviour,new()=>new T{gameObject=this};
    }
    class MonoBehaviour {
        public GameObject gameObject;
        protected static void DontDestroyOnLoad(GameObject g){}
        protected static void Destroy(GameObject g){} // tests invoke OnDestroy separately
    }
 }
 enum ControlTypes {None,All}
 class InputLockManager {
    public static readonly HashSet<string> locks=new HashSet<string>();
    public static void SetControlLock(ControlTypes t,string key){if(!locks.Add(key))throw new Exception("Double lock");}
    public static void RemoveControlLock(string key){if(!locks.Remove(key))throw new Exception("Double removal");}
    public static ControlTypes GetControlLock(string key)=>locks.Contains(key)?ControlTypes.All:ControlTypes.None;
 }
 class Planetarium {
    public static object fetch=new object();
    static double ut;
    public static double GetUniversalTime()=>ut;
    public static void SetUniversalTime(double t)=>ut=t;
 }
 class HighLogic {public static bool LoadedSceneIsFlight=true,LoadedSceneIsGame=true;}
 class MockShip { public Guid id; }
 class FlightGlobals {public static MockShip ActiveVessel=new MockShip();}
 class FlightChannel {public static bool Own(Guid id)=>id==FlightGlobals.ActiveVessel.id;}
 class Wire {
    public class Loss {
        public long Transfer=7,SourceSession=15,SourceSeq=6;
        public Guid Vessel=Guid.NewGuid();
        public bool HasLanding=true, HasSample=true, Ready, Returned;
        public string Missing="B";
    }
    public class Frame {
        public long Incident,Ticks,Session=41,Warning=1,Revision=10;
        public double Ut=279.688115;
        public int Rate=1;
        public Loss[] Losses=Array.Empty<Loss>();
        public int Total=>Losses.Length;
        public Guid Vessel=>Losses.Length>0 ? Losses[0].Vessel : Guid.Empty;
        public Loss Find(Guid id)=>Array.Find(Losses,x=>x.Vessel==id);
    }
 }
 class LunaLog {public static void Log(string s){} public static void LogWarning(string s){}}
 class SurfaceReplica {public static int remembered,begun; public static void BeginPause(){++begun;} public static void RememberPause(Guid v,double ut){++remembered;} public static void ResumePair(Wire.Frame paused,bool entered){}}
 class RemoteExhaust {public static void Tick(){} public static void Clear(bool b){}}
 class AlarmBridge {public static void Activate(Action<string> cb){} public static void Deactivate(){}}
 class FlightKeys {public static void Reset(bool force=false){}}
 class EngineHandoff {public static void Clear(){}}
 class CockpitMenu {public static void StartMenu(){}public static void EndMenu(){}}
 class PartMenu {public static void Clear(){}}
 class LandingRecovery {public static void Reset(){} public static void ClearHolds(){} public static int holds; public static void Hold(object o,double t){++holds;}}
 class FuelTransfer {public static void Reset(){}public static void Tick(Wire.Frame f){}public static object Checkpoint(Guid v,long i)=>null;}
 class TimeWarp { public enum Modes{High} public static object fetch=new object(); }
 class LunaNetworkTime {public static DateTime UtcNow=>new DateTime(1000000000);}
 enum ClientState {Running}
 class MainSystem {public static ClientState NetworkState=ClientState.Running;}
 //LINK
 }
 //PANEL
 internal static int prepared;
 private void PrepareArrival(){++prepared;}
 //RELEASE
 }
 static class ClockClient {
    //FIELDS
    static double Now=>10;
    static bool burning; static Guid lastReported;
    static void Stop(string reason){}
    static int Rate()=>1;
    static void Apply(int n){}
    static void Send(int rate,int why,double alarm){}
    internal static void ReceiveTest(int incident,double receivedAge=0,double sentAge=0){
        frame=new Wire.Frame{Incident=incident,Losses=incident==0 ? Array.Empty<Wire.Loss>() : new[]{new Wire.Loss()},Ticks=LunaNetworkTime.UtcNow.Ticks-(long)(sentAge*TimeSpan.TicksPerSecond)};
        received=Now-receivedAge;
    }
    //RESET
    //STATE
    //LIFE
    //TICK
    }
 }
 public static class Regression {
    static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
    static LinkHold Owner()=>(LinkHold)typeof(LinkHold).GetField("owner",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
    static void Call(LinkHold owner,string method)=>typeof(LinkHold).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(owner,null);
    static void Held(string reason){
        Check(LinkHold.Active && !EmergencyPanel.Visible && Time.timeScale==0 &&
        InputLockManager.locks.SetEquals(new[]{"NSP.LinkHold"}),reason);
    }
    static void Free(string reason,float scale=1){
        Check(!LinkHold.Active && !EmergencyPanel.Visible && Time.timeScale==scale && InputLockManager.locks.Count==0,reason);
    }
    public static string Run(){
        ClockClient.Start();
        ClockClient.ReceiveTest(7);ClockClient.Tick();
        Check(EmergencyPanel.Visible && Time.timeScale==0 && Planetarium.GetUniversalTime()==279.688115,"Initial pause");
        Check(LandingRecovery.holds==1,"First ship not held");
        var single=ClockClient.Current.Losses;
        ClockClient.Current.Losses=new[]{single[0],new Wire.Loss{Transfer=8}};
        ClockClient.Tick();
        Check(LandingRecovery.holds==3 && Time.timeScale==0 && Time.thaw==0,"Both ships must remain frozen");
        ClockClient.Current.Losses=single;
        var u=single[0];
        FlightGlobals.ActiveVessel.id=u.Vessel;
        Check(!EmergencyPanel.OwnsRecovery(u.Vessel,u.Transfer),"Implicit automatic ownership");
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var panel=typeof(EmergencyPanel).GetField("panel",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        typeof(EmergencyPanel).GetField("claimed",flags).SetValue(panel,true);
        typeof(EmergencyPanel).GetField("enteredFlight",flags).SetValue(panel,true);
        typeof(EmergencyPanel).GetField("action",flags).SetValue(panel,"resume");
        ClockClient.ReceiveTest(9);
        ClockClient.Current.Warning=2;
        ClockClient.Current.Losses=new[]{u,new Wire.Loss{Transfer=9}};
        ClockClient.Tick();
        Check(EmergencyPanel.OwnsRecovery(u.Vessel,u.Transfer) &&
            !EmergencyPanel.OwnsRecovery(u.Vessel,9),"Selection lost or rebound to another ship");
        Check(typeof(EmergencyPanel).GetField("action",flags).GetValue(panel)==null,"Stale resume survived warning");
        ClockClient.ReceiveTest(10);
        ClockClient.Current.Warning=3;
        ClockClient.Current.Losses=new[]{new Wire.Loss{Vessel=u.Vessel,Transfer=u.Transfer,SourceSession=22}};
        ClockClient.Tick();
        Check(!EmergencyPanel.OwnsRecovery(u.Vessel,u.Transfer),"Old claim survived a different source");
        ClockClient.End();
        Held("Second disconnect resumed the local flight");
        var old=Owner();
        ClockClient.End(); Held("Repeated End");
        Check(Time.thaw==0 && EmergencyPanel.prepared==0 && SurfaceReplica.remembered==0,"Transient thaw or false handoff");
        Time.timeScale=1;Call(old,"LateUpdate"); Held("External scale reset");
        ClockClient.Start();ClockClient.Tick(); Held("Restart without a server clock");
        ClockClient.ReceiveTest(0,0,1.2);ClockClient.Tick(); Held("Delayed packet");
        ClockClient.ReceiveTest(0,.8);ClockClient.Tick(); Held("Stale local receipt");
        int before=Time.thaw;
        ClockClient.ReceiveTest(7);ClockClient.Tick();
        Check(Time.thaw==before && !LinkHold.Active && EmergencyPanel.Visible && Time.timeScale==0 &&
            InputLockManager.locks.SetEquals(new[]{"NSP.Emergency"}),"Hand back to emergency");
        ClockClient.End(); Held("Third disconnect");
        Call(old,"OnDestroy"); Held("Delayed destruction released the new lock");
        HighLogic.LoadedSceneIsFlight=false;
        Call(Owner(),"OnDestroy");Free("Scene unload");
        ClockClient.Start();ClockClient.ReceiveTest(7);ClockClient.Tick();ClockClient.End();Free("Disconnect outside flight");
        HighLogic.LoadedSceneIsFlight=true;
        ClockClient.Start();ClockClient.ReceiveTest(7);ClockClient.End();Held("Timeout before first Tick");
        ClockClient.Start();ClockClient.ReceiveTest(0);ClockClient.Tick();Free("Fresh server frame");
        ClockClient.ReceiveTest(7);ClockClient.Tick();
        ClockClient.ReceiveTest(0);ClockClient.Tick();ClockClient.Tick();Free("Normal resume");
        Check(EmergencyPanel.prepared==1 && SurfaceReplica.remembered==1,"Expected exactly one authorized handoff");
        Check(SurfaceReplica.begun==1,"Multiple initializations of the fleet cache");
        ClockClient.ReceiveTest(11);
        ClockClient.Current.Losses=new[]{new Wire.Loss{Transfer=9},new Wire.Loss{Transfer=11}};
        ClockClient.Tick();
        ClockClient.ReceiveTest(0); ClockClient.Tick(); ClockClient.Tick();
        Check(EmergencyPanel.prepared==2 && SurfaceReplica.begun==2 && SurfaceReplica.remembered==3,"Multi-ship release");
        ClockClient.End();Free("Normal End");
        Time.timeScale=0;LinkHold.Freeze();Free("Unrelated pause",0);
        Time.timeScale=.95f;LinkHold.Freeze();Held("Normal link hold");LinkHold.Release();Free("Restore prior scale",.95f);
        return "OK second timeout, restart, stale frames, delayed destruction, authorized resume and cleanup";
    }
 }
}
'@
$test=$test.Replace('//LINK',(Get-LifecycleCode $e 'internal sealed class LinkHold' 'private void OnGUI()'))
$test=$test.Replace('//PANEL',(Get-LifecycleCode $e 'internal sealed class EmergencyPanel' '// A packed vessel'))
$test=$test.Replace('//RELEASE',(Get-LifecycleCode $e 'internal static void Release(bool' 'private void Update()'))
$test=$test.Replace('//FIELDS',(Get-LifecycleCode $c 'private static TimeWarp.Modes?' 'private static bool AtmosphericFlight'))
$test=$test.Replace('//RESET',(Get-LifecycleCode $c 'private static void ResetMeter()' 'private static double Now'))
$test=$test.Replace('//STATE',(Get-LifecycleCode $c 'internal static bool Active =>' 'internal static double Target'))
$test=$test.Replace('//LIFE',(Get-LifecycleCode $c 'internal static void Start()' 'private static bool Recent('))
$test=$test.Replace('//TICK',(Get-LifecycleCode $c 'internal static void Tick()' 'if (!Playable && !InEditor)'))
Add-Type -TypeDefinition $test -CompilerOptions '/nowarn:0649,0414,0169'
[OrphanFixture.Regression]::Run()
