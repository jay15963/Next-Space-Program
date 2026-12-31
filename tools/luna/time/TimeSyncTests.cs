using System;
using System.Reflection;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.Warp;
using LmpClient.Systems.Lock;
using LmpClient.Nsp;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using UnityEngine;

static class TimeSyncTests {
    static TimeSyncSystem sync = new TimeSyncSystem();
    static WarpSystem server = WarpSystem.Singleton;
    static Action tick = (Action)Delegate.CreateDelegate(typeof(Action),sync,
        typeof(TimeSyncSystem).GetMethod("CheckGameTime",BindingFlags.NonPublic|BindingFlags.Instance));
    static int count;
    static void Need(bool test,string why){if(!test)throw new Exception(why);++count;}
    static void Setup(double behind=3.610803){
        Planetarium.Steps=0;Planetarium.Now=100;server.CurrentSubspaceTime=100+behind;
        server.CurrentSubspace=0;server.WaitingSubspaceIdFromServer=false;
        ClockClient.HasClock=true;ClockClient.Warping=false;ClockClient.Current.Rate=1;
        HighLogic.LoadedScene=GameScenes.FLIGHT;FlightGlobals.ready=true;
        FlightGlobals.ActiveVessel=new Vessel();FlightGlobals.Remote=new Vessel();
        MainSystem.NetworkState=ClientState.Running;VesselCommon.IsSpectating=false;
        LockSystem.LockQuery.Own=true;FlightDriver.Pause=PauseMenu.isOpen=false;
        TimeWarp.fetch=new TimeWarp();TimeWarp.CurrentRate=1;Time.timeScale=1;
    }
    static void Scenario(string name,Action modify,int steps,float rate){
        Setup();modify();tick();
        Need(Planetarium.Steps==steps&&Time.timeScale==rate,name);
    }
    static double Sim(double lag,double capacity){
        Setup(lag);
        // Clock target advances one second per wall second. 'capacity' is the
        // fraction of requested physics throughput that is actually delivered.
        int i=0;
        for(;i<3000 && Math.Abs(TimeSyncSystem.CurrentErrorSec)>=.025;++i){
            tick();
            if(Planetarium.Steps!=0||Time.timeScale<.85f||Time.timeScale>1.20f)throw new Exception("step or speed");
            Planetarium.Now+=.02*Time.timeScale*capacity;
            server.CurrentSubspaceTime+=.02;
        }
        Console.WriteLine(FormattableString.Invariant($"initial lag={lag:F6} capacity={capacity:F3} after={.02*i:F2}s residual={-TimeSyncSystem.CurrentErrorSec:F6}s"));
        return -TimeSyncSystem.CurrentErrorSec;
    }
    public static void Main(){
        Scenario("slow pilot",()=>{},0,1.2f);
        Scenario("ahead",()=>Setup(-5),0,.85f);
        Scenario("exact limit",()=>Setup(3.5),0,1.2f);
        Scenario("ordinary drift",()=>Setup(.5),0,1.2f);
        Scenario("deadband",()=>Setup(.01),0,1);
        Scenario("link hold",()=>{ClockClient.Warping=true;Time.timeScale=0;},0,0);
        Scenario("stock pause",()=>{FlightDriver.Pause=true;Time.timeScale=0;},0,0);
        Scenario("menu",()=>PauseMenu.isOpen=true,0,1);
        Scenario("warp pending",()=>ClockClient.Warping=true,0,1);
        Scenario("warp",()=>{ClockClient.Current.Rate=4;ClockClient.Warping=true;TimeWarp.CurrentRate=4;},0,1);
        Scenario("subspace",()=>server.CurrentSubspace=-1,0,1);
        Scenario("waiting",()=>server.WaitingSubspaceIdFromServer=true,0,1);
        Scenario("before clock",()=>ClockClient.HasClock=false,1,1);
        Scenario("client loading",()=>MainSystem.NetworkState=ClientState.Loading,1,1);
        Scenario("KS center",()=>HighLogic.LoadedScene=GameScenes.SPACECENTER,1,1);
        Scenario("not ready",()=>FlightGlobals.ready=false,1,1);
        Scenario("no active vessel",()=>FlightGlobals.ActiveVessel=null,1,1);
        Scenario("spectating",()=>VesselCommon.IsSpectating=true,1,1);
        Scenario("not owner",()=>LockSystem.LockQuery.Own=false,1,1);
        Scenario("unloaded",()=>FlightGlobals.ActiveVessel.loaded=false,1,1);
        Scenario("on rails",()=>FlightGlobals.ActiveVessel.packed=true,1,1);
        Setup();sync.ForceTimeSync();
        Need(Planetarium.Steps==1&&FlightGlobals.Remote.advances==1&&TimeSyncSystem.CurrentErrorSec==0,"explicit sync");
        Setup();sync.SetGameTime(102);
        Need(Planetarium.Steps==1&&Planetarium.Now==102&&FlightGlobals.Remote.advances==1,"resume");
        foreach(double d in new[]{3.5485515,3.610803,-3.610803})
            Need(Math.Abs(Sim(d,1.0))<.025,"convergence");
        Need(Sim(3.610803,.9)<.2,"limited recovery");
        Need(Sim(3.610803,5.0/6)>3.6,"saturation");
        Need(Sim(3.610803,.8)>5.99,"lag growth");
        Console.WriteLine("PASS "+count+" shared clock scenarios");
    }
}
