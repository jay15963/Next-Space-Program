#if NSP_CONNECTED_FMRS
// Separate test assembly. Read the real client's state, never supply permissions,
// snapshots, clocks or network replies. Only the FMRS button callbacks are driven.
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using UnityEngine;

[KSPAddon(KSPAddon.Startup.MainMenu,true)]
public class T11ConnectedProbe : MonoBehaviour
{
    const BindingFlags Flags=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    Type client,ui,main;
    string root,last;
    double orbitUt=-1;
    float next;
    bool armed,asked,confirmed,returned,accepted;
    Guid primary,stage;
    string PathOf(string name)=>Path.Combine(root,"t11-"+name);
    bool Flag(string name)=>File.Exists(PathOf(name+".flag"));
    void Log(string line)=>File.AppendAllText(PathOf("probe.log"),Time.realtimeSinceStartup+" "+line+Environment.NewLine);
    static Type Find(string name)=>AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(name)).Single(t=>t!=null);
    bool CanRequest=>(bool)client.GetProperty("CanRequest",Flags).GetValue(null,null);
    void Awake()
    {
        root=KSPUtil.ApplicationRootPath;
        if (!Flag("disposable") || !Flag("arm") || !Flag("connected") ||
            Flag("orbit") || Flag("landed") || Flag("return")) { enabled=false; return; }
        DontDestroyOnLoad(gameObject);
        Application.runInBackground=true;
        client=Find("LmpClient.Nsp.FmrsClient");
        ui=Find("FMRS.FMRS");
        main=Find("LmpClient.MainSystem");
        Log("ready");
    }

    void Save(ProtoVessel pv,string key)
    {
        var node=new ConfigNode("VESSEL");
        pv.Save(node);
        node.Save(PathOf(key+".txt"));
    }

    void Update()
    {
        if (Flag("quit")) { Application.Quit(); return; }
        if (client==null) return;
        try
        {
            var state=client.GetField("state",Flags).GetValue(null).ToString();
            var network=main.GetProperty("NetworkState",Flags).GetValue(null,null).ToString();
            var v=FlightGlobals.ActiveVessel;
            var summary=network+" "+HighLogic.LoadedScene+" "+state+" ready="+CanRequest;
            if (last!=summary || Time.realtimeSinceStartup>=next)
            {
                last=summary; next=Time.realtimeSinceStartup+8;
                Log(summary+" n="+v?.parts?.Count+" ut="+(HighLogic.LoadedSceneIsFlight ? Planetarium.GetUniversalTime() : 0));
            }
            if (network!="Running" || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || v==null) return;
            var inst=UnityEngine.Object.FindObjectOfType(ui);
            if (inst==null) return;
            var dict=(IDictionary)ui.GetField("Vessels_dropped").GetValue(inst);
            ui.Assembly.GetType("FMRS.FMRS_Util").GetField("_SETTING_Auto_Recover").SetValue(inst,false);
            if (v.situation==Vessel.Situations.PRELAUNCH)
            {
                ui.GetField("_SETTING_Enabled").SetValue(inst,true);
                ui.GetField("_SETTING_Armed").SetValue(inst,true);
                primary=v.id;
                armed=true;
            }
            if (!armed) return;
            if (!asked && v.id==primary && v.parts.Count==5 && stage==Guid.Empty)
            {
                var booster=FlightGlobals.Vessels.FirstOrDefault(x=>x!=null && x.id!=primary && x.loaded && x.parts.Count==12);
                if (booster!=null)
                {
                    stage=booster.id;
                    Save(booster.BackupVessel(),"stage");
                    Log("separation recorded");
                }
            }
            if (!Flag("orbit")) return;
            double ut=Planetarium.GetUniversalTime();
            if (orbitUt<0) orbitUt=ut;
            if (!confirmed && v.id==primary && CanRequest && ut>=orbitUt+98 && dict!=null && dict.Count==1)
            {
                if (stage==Guid.Empty || (Guid)dict.Keys.Cast<object>().Single()!=stage) throw new Exception("wrong split");
                if ((!asked && state=="Idle") || (asked && state=="Granted"))
                {
                    if (asked) { confirmed=true; Save(v.BackupVessel(),"primary"); }
                    asked=true;
                    Log(confirmed?"confirm":"request");
                    ui.GetMethod("jump_to_vessel",new[]{typeof(Guid),typeof(bool)}).Invoke(inst,new object[]{stage,true});
                }
            }
            if (confirmed && !returned && Flag("landed") && v.id==stage && v.Landed)
            {
                returned=true;
                Log("return");
                Save(v.BackupVessel(),"touchdown");
                ui.GetMethod("jump_to_vessel",new[]{typeof(string)}).Invoke(inst,new object[]{"Main"});
            }
            if (returned && !accepted && v.id==primary && state=="Idle" && CanRequest && Flag("return"))
            {
                var b=FlightGlobals.Vessels.Single(x=>x!=null && x.id==stage);
                if (!b.Landed || v.situation!=Vessel.Situations.ORBITING || v.parts.Count!=5 ||
                    b.protoVessel.protoPartSnapshots.Count!=12) throw new Exception("wrong final fleet");
                accepted=true;
                Save(b.protoVessel,"final");
                Save(v.BackupVessel(),"returned");
                Log("confirmed, flying primary and landed booster");
                File.WriteAllText(PathOf("accepted.flag"),"ok");
            }
        }
        catch(Exception e) { Log(e.ToString()); client=null; }
    }
}
#endif
