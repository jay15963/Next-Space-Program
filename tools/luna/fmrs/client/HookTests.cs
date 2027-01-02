#if NSP_TEST_FMRS_HOOKS
// Controlled stand-ins for Unity, KSP and FMRS. Harmony and the NSP prefixes
// are real. Dispatch via reflection prevents JIT inlining of the test methods.
using System;
using System.Reflection;
using System.Collections.Generic;
using UI = FMRS.FMRS;
using Save = FMRS.FMRS_SAVE_Util;
using Client = LmpClient.Nsp.FmrsClient;

namespace UnityEngine
{
    public class Object { }
    static class Debug { public static void LogError(string message) { } }
}

enum GameScenes { FLIGHT, MAINMENU }
static class HighLogic { public static GameScenes LoadedScene; }
class Vessel { public Guid id; }
class ProtoVessel { public Guid vesselID; }
class FlightState { public List<ProtoVessel> protoVessels = new List<ProtoVessel>(); }
class Game { public FlightState flightState = new FlightState(); }
static class FlightGlobals { public static bool ready; public static Vessel ActiveVessel = new Vessel(); }

namespace FMRS_THL
{
    class FMRS_THL_Rep { public void start_replay() { } public void flybywire() { } }
}

namespace FMRS
{
    class FMRS_Util : UnityEngine.Object
    {
        public Guid _SAVE_Main_Vessel;
        public bool _SAVE_Switched_To_Dropped, _SAVE_Kick_To_Main;
        public int calls;
    }

    class FMRS_Space_Center : FMRS_Util { public void FixedUpdate() { calls++; } }
    class FMRS_TrackingStation : FMRS_Util { public void FixedUpdate() { calls++; } }
    class FMRS_SAVE_Util : FMRS_Util
    {
        public Game gameToLoad;
        public int vesselToFocus;
        public void StartAndFocusVessel(Game g,int i) { gameToLoad=g; vesselToFocus=i; }
        public void doStartAndFocusVessel() { calls++; }
    }

    class FMRS_Core : FMRS_Util
    {
        public void jump_to_vessel(Guid id,bool flag) { calls++; }
        public void jump_to_vessel(string name) { calls++; }
        public void jump_to_vessel(Guid id,string save) { calls++; }
        public void flight_scene_start_routine() { }
        public void toolbar_button_clicked() { calls++; }
        public void toolbar_open() { } public void drawGUI() { } public void MainGUI() { }
        public void staging_routine() { } public void launch_routine() { } public void crash_handler() { }
        public void vessel_change_handler() { } public void scene_change_handler() { } public void contract_routine() { }
        public void science_sent_routine() { } public void crew_killed_handler() { } public void rep_changed() { }
        public void building_destroyed() { } public void vessel_state_changed() { } public void vessel_create_routine() { }
        public void vessel_on_rails() { } public void vessel_off_rails() { } public void save_landed_vessel() { calls++; }
        public void recover_vessel() { } public void recovery_requested_handler() { } public void write_recovered_values_to_save() { }
    }

    class FMRS : FMRS_Core
    {
        public static UnityEngine.Object toolbarControl;
        public void add_toolbar_button() { toolbarControl=new UnityEngine.Object(); }
        public void remove_toolbar_button() { toolbarControl=null; }
        public void Start() { calls++; }
        public void OnDestroy() { }
        public void ShowUI() { } public void HideUI() { } public void OnGUI() { } public void Update() { } public void FixedUpdate() { }
    }
}

namespace LmpClient.Nsp
{
    static class FmrsClient
    {
        internal static bool Multiplayer, Allowed, CanRequest, Isolated, Permit;
        internal static int Requests, Begins, Finishes;
        internal static bool BeginIsolation() { Begins++; return Isolated=Permit; }
        internal static void Request() { Requests++; }
        internal static void Finish() { Finishes++; }
    }

    internal static partial class FmrsHooks
    {
        private static int checks;
        private static void Check(bool value,string what)
        {
            if (!value) throw new Exception(what);
            checks++;
        }
        private static void Call(object target, string name, params object[] values) =>
            target.GetType().InvokeMember(name, BindingFlags.InvokeMethod | BindingFlags.Public | BindingFlags.Instance,
                null, target, values);

        internal static void Main()
        {
            Initialize();
            Check(Installed && !Ready, "unrecognized assembly rejected");
            Install(typeof(UI).Assembly);
            Ready=true;

            var id=Guid.NewGuid();
            var other=Guid.NewGuid();
            var ui=new UI { _SAVE_Main_Vessel=id };
            var queue=new Save();
            var game=new Game();
            var ksc=new FMRS.FMRS_Space_Center { _SAVE_Main_Vessel=id };
            var tracking=new FMRS.FMRS_TrackingStation { _SAVE_Main_Vessel=id };
            game.flightState.protoVessels.Add(new ProtoVessel { vesselID=other });
            game.flightState.protoVessels.Add(new ProtoVessel { vesselID=id });
            FlightGlobals.ActiveVessel.id=id;
            FlightGlobals.ready=true;
            Call(ui,"add_toolbar_button");
            Call(ui,"jump_to_vessel",id,"before_launch");
            Check(ui.calls==1 && HasButton(), "offline unchanged");
            Client.Multiplayer=true;
            Tick();
            Call(ui,"Start");
            Call(ui,"toolbar_button_clicked");
            Call(ui,"jump_to_vessel",id,"before_launch");
            Call(ui,"jump_to_vessel",other,false);
            Call(ui,"jump_to_vessel","Main");
            Call(ui,"save_landed_vessel");
            Call(ksc,"FixedUpdate");
            Call(tracking,"FixedUpdate");
            Call(queue,"StartAndFocusVessel",game,0);
            Call(queue,"doStartAndFocusVessel");
            Check(!HasButton() && ui.calls==1 && Client.Requests==0, "crew session UI and shortcuts");
            Check(queue.gameToLoad==null && queue.calls+ksc.calls+tracking.calls==0,"stale return paths denied");
            Client.Multiplayer=false;
            Tick();
            Call(queue,"doStartAndFocusVessel");
            Check(!HasButton() && queue.calls==0, "disconnect is not an offline flight");
            Client.Multiplayer=true;
            Client.CanRequest=true;
            Tick();
            Tick();
            Check(HasButton() && ui.calls==2,"solo restores toolbar and starts once");
            Call(ui,"jump_to_vessel",id,"before_launch");
            Call(ui,"jump_to_vessel",other,false);
            Check(ui.calls==2 && Client.Requests==1 && !Recovering, "no optimistic jumps");
            Client.Allowed=true;
            Call(ui,"jump_to_vessel",other,false);
            Check(ui.calls==2 && Client.Begins==1 && !Recovering,"isolation refused");
            Client.Permit=true;
            Call(ui,"jump_to_vessel",other,false);
            Check(ui.calls==3 && Recovering && Client.Begins==2,"isolated start");
            Call(queue,"StartAndFocusVessel",game,1);
            Check(queue.gameToLoad==null, "wrong target refused");
            Call(queue,"StartAndFocusVessel",game,0);
            Client.Allowed=false;
            Call(queue,"doStartAndFocusVessel");
            Client.Allowed=true;
            queue.vesselToFocus=1;
            Call(queue,"doStartAndFocusVessel");
            Check(queue.calls==0,"delayed load rechecks lease and index");
            queue.vesselToFocus=0;
            Call(queue,"doStartAndFocusVessel");
            Call(queue,"doStartAndFocusVessel");
            Call(ui,"flight_scene_start_routine");
            Tick();
            Check(queue.calls==1 && Client.Finishes==0,"no duplicate load or premature release");
            Call(ui,"OnDestroy");
            var booster=new UI { _SAVE_Main_Vessel=id, _SAVE_Switched_To_Dropped=true };
            FlightGlobals.ActiveVessel.id=other;
            Call(booster,"add_toolbar_button");
            Call(booster,"flight_scene_start_routine");
            Call(ksc,"FixedUpdate");
            Check(ksc.calls==0,"KSC cannot initiate a return without the FMRS flag");
            ksc._SAVE_Kick_To_Main=true;
            Call(ksc,"FixedUpdate");
            Check(ksc.calls==1 && Client.Finishes==0,"KSC can resume isolated branch");
            Call(queue,"StartAndFocusVessel",game,1);
            Call(queue,"doStartAndFocusVessel");
            var back=new UI { _SAVE_Main_Vessel=id };
            Call(back,"add_toolbar_button");
            Call(back,"flight_scene_start_routine");
            Tick();
            Check(Client.Finishes==0, "wrong active vessel cannot finish");
            FlightGlobals.ActiveVessel.id=id;
            Call(back,"flight_scene_start_routine");
            Tick();
            Check(Client.Finishes==0,"wait for pending FMRS recovery values");
            FlightGlobals.ready=false;
            Call(back,"write_recovered_values_to_save");
            Tick();
            Check(Client.Finishes==0, "wait until flight ready");
            FlightGlobals.ready=true;
            Tick(); Tick();
            Check(queue.calls==2 && Client.Finishes==1 && Recovering,"one reconciliation, still locked");
            Client.Isolated=Client.Allowed=false;
            Tick();
            Check(!Recovering && HasButton(),"acknowledged release");
            Client.Multiplayer=false;
            Tick();
            Call(back,"OnDestroy");
            HighLogic.LoadedScene=GameScenes.MAINMENU;
            Tick();
            Call(back,"jump_to_vessel",id,"before_launch");
            Check(back.calls==1,"offline mode restored after reaching main menu");
            Console.WriteLine("T11 FMRS hooks: "+checks+" checks (real Harmony, simulated KSP and FMRS)");
        }
    }
}
#endif
