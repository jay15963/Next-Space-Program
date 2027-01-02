#if NSP_LOCAL_FMRS
// Disposable game only. Use the real FMRS UI callbacks with a local grant.
// The two network endpoints are tested separately in GlobalSessionTests.
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using UnityEngine;
namespace LmpClient.Nsp
{
    internal interface IFmrsFork
    {
        bool TryIsolate(long session,long token,Guid id);
        bool TryReconcile(long session,long token);
    }
    internal static class FmrsClient
    {
        internal static bool Multiplayer => true;
        internal static bool CanRequest => !Isolated;
        internal static bool Allowed => true;
        internal static bool Isolated { get; private set; }
        internal static void Request() {}
        internal static bool BeginIsolation()
        {
            var v=FlightGlobals.ActiveVessel;
            Isolated=SoloWorld.Instance.TryIsolate(1,1,v.id);
            Probe.Record("isolate="+Isolated);
            if (Isolated) Probe.Proto(v.BackupVessel(),"primary");
            return Isolated;
        }
        internal static void Finish()
        {
            var ok=SoloWorld.Instance.TryReconcile(1,1);
            Probe.Record("reconcile="+ok+" ut="+Planetarium.GetUniversalTime());
            if (ok)
            {
                Probe.Save(SoloWorld.Instance.Landed,"wire");
                Probe.Proto(FlightGlobals.Vessels.Single(x=>x.id==SoloWorld.Instance.Stage).protoVessel,"final");
                Probe.Proto(FlightGlobals.ActiveVessel.BackupVessel(),"returned");
                Isolated=false;
            }
        }
    }

    [KSPAddon(KSPAddon.Startup.MainMenu,true)]
    public class Probe : MonoBehaviour
    {
        static string root;
        static string PathOf(string name) => Path.Combine(root,"t11-"+name);
        internal static void Record(string text)=>File.AppendAllText(PathOf("probe.log"),Time.realtimeSinceStartup+" "+text+Environment.NewLine);
        internal static void Proto(ProtoVessel v,string name)
        {
            var node=new ConfigNode("VESSEL"); v.Save(node);
            Save(node,name);
        }
        internal static void Save(ConfigNode node,string name) => node.Save(PathOf(name+".txt"));
        Type ui;
        bool jumped,returned,archived;
        float later;
        void Awake()
        {
            root=KSPUtil.ApplicationRootPath;
            if (!File.Exists(PathOf("arm.flag")) || !File.Exists(PathOf("disposable.flag"))) { enabled=false; return; }
            DontDestroyOnLoad(gameObject);
            FmrsHooks.Initialize();
            Record("FMRS ready="+FmrsHooks.Ready+" installed="+FmrsHooks.Installed);
            ui=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("FMRS.FMRS")).FirstOrDefault(t=>t!=null);
        }
        void Update()
        {
            if (File.Exists(PathOf("quit.flag"))) { Application.Quit(); return; }
            try
            {
                FmrsHooks.Tick();
                if (!HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || FlightGlobals.ActiveVessel==null || ui==null) return;
                var inst=UnityEngine.Object.FindObjectOfType(ui);
                if (inst==null) return;
                var v=FlightGlobals.ActiveVessel;
                var dict=(IDictionary)ui.GetField("Vessels_dropped").GetValue(inst);
                ui.Assembly.GetType("FMRS.FMRS_Util").GetField("_SETTING_Auto_Recover").SetValue(inst,false);
                if (v.situation==Vessel.Situations.PRELAUNCH)
                {
                    ui.GetField("_SETTING_Enabled").SetValue(inst,true);
                    ui.GetField("_SETTING_Armed").SetValue(inst,true);
                }
                if (!archived && v.parts.Count==5)
                {
                    var stage=FlightGlobals.Vessels.Find(x=>x!=null && x.id!=v.id && x.loaded && x.parts.Count==12);
                    if(stage!=null){Proto(stage.BackupVessel(),"stage"); archived=true;}
                }
                if (Time.realtimeSinceStartup>later)
                {
                    later=Time.realtimeSinceStartup+10;
                    Record("n="+v.parts.Count+" main="+ui.GetField("_SAVE_Main_Vessel").GetValue(inst)+" dropped="+dict?.Count+
                        " armed="+ui.GetField("_SETTING_Armed").GetValue(inst)+" recovering="+FmrsHooks.Recovering);
                }
                if (!jumped && Planetarium.GetUniversalTime()>330 && File.Exists(PathOf("orbit.flag")) && dict!=null && dict.Count==1)
                {
                    var id=(Guid)dict.Keys.Cast<object>().Single();
                    Record("jump "+id);
                    jumped=true;
                    ui.GetMethod("jump_to_vessel",new[]{typeof(Guid),typeof(bool)}).Invoke(inst,new object[]{id,true});
                }
                if (!returned && File.Exists(PathOf("landed.flag")) && v.Landed)
                {
                    Record("return");
                    returned=true;
                    ui.GetMethod("jump_to_vessel",new[]{typeof(string)}).Invoke(inst,new object[]{"Main"});
                }
            }
            catch(Exception e) { Record(e.ToString()); ui=null; }
        }
    }
}
#endif
