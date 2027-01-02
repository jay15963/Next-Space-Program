#if NSP_LOCAL_FMRS || NSP_CONNECTED_FMRS
using System;
using System.Linq;
using System.IO;
using System.Globalization;
using UnityEngine;
using KSP.UI.Screens;

// Disposable isolated T11 fixture only. No writes to vessel position, speed, fuel, UT or orbit.
[KSPAddon(KSPAddon.Startup.MainMenu,true)]
public class T11LocalPilot : MonoBehaviour {
    string dir;
    string craft;
    const string SaveName="T11Solo";
    bool connected, made, launched, flying, orbitReady, landedReady, final, recover, failed;
    Func<bool> soloReady;
    Func<Guid,bool> own;
    double launchUt;
    double nextSample, stableOrbit, stableLand, stableReturn;
    Guid mainId, boosterId;
    GameScenes prior;
    double lastBeat;
    static string F(FormattableString s)=>s.ToString(CultureInfo.InvariantCulture);
    static string Id(Vessel v)=>v.id.ToString("D");
    static double Q(Vessel v,string key)=>v.parts.Where(p=>p!=null && p.Resources.Get(key)!=null).Sum(p=>p.Resources.Get(key).amount);
    void Log(string s){
        var row=DateTime.UtcNow.ToString("HH:mm:ss.fff",CultureInfo.InvariantCulture)+" "+s;
        File.AppendAllText(Path.Combine(dir,"t11-pilot.log"),row+Environment.NewLine);
        Debug.Log("[T11Pilot] "+s);
    }
    void Signal(string key,Guid id){
        var path=Path.Combine(dir,"t11-"+key+".flag");
        File.WriteAllText(path+".partial",id.ToString("D"),new System.Text.UTF8Encoding(false));
        File.Move(path+".partial",path);
        Log("SIGNAL "+key+" "+id.ToString("D"));
    }
    void Awake(){
        dir=Path.GetFullPath(KSPUtil.ApplicationRootPath).TrimEnd('\\','/');
        if(!File.Exists(Path.Combine(dir,"t11-disposable.flag")) ||
            !File.Exists(Path.Combine(dir,"t11-arm.flag"))){
            enabled=false;Destroy(this);return;
        }
        DontDestroyOnLoad(gameObject);
        Application.runInBackground=true;
        craft=Path.Combine(dir,"NSP-Ascend.craft");
        connected=File.Exists(Path.Combine(dir,"t11-connected.flag"));
        Log("INIT "+dir+" connected="+connected);
        if(!File.Exists(craft) || (!connected && Directory.Exists(Path.Combine(dir,"saves",SaveName))) ||
           new[]{"orbit","landed","return"}.Any(k=>File.Exists(Path.Combine(dir,"t11-"+k+".flag")))){
            failed=true;Log("BLOCK non-fresh scratch or craft missing"); return;
        }
        prior=HighLogic.LoadedScene;
        lastBeat=Time.realtimeSinceStartup;
    }
    // Bind only in the connected fixture. The local probe builds without Luna.
    bool CanLaunch(){
        if(soloReady==null){
            var luna=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetType("LmpClient.MainSystem")!=null);
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Static |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var grant=luna.GetType("LmpClient.Nsp.FmrsClient",true).GetProperty("CanRequest",flags).GetGetMethod(true);
            var control=luna.GetType("LmpClient.Nsp.FlightChannel",true).GetMethod("Own",flags);
            soloReady=(Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>),grant);
            own=(Func<Guid,bool>)Delegate.CreateDelegate(typeof(Func<Guid,bool>),control);
        }
        return soloReady();
    }
    void Update(){
        if(failed||final)return;
        try{
            var scene=HighLogic.LoadedScene;
            if(scene!=prior){
                prior=scene;nextSample=0;
                Log(F($"SCENE {scene} save={HighLogic.SaveFolder}"));
            }
            if(Time.realtimeSinceStartup-lastBeat>9){
                Log(F($"STATUS {scene} level={Time.timeSinceLevelLoad:F2} scale={Time.timeScale:F3} flag={made}/{launched}/{flying}/{orbitReady}/{recover}/{landedReady}"));
                lastBeat=Time.realtimeSinceStartup;
            }
            if(!connected && !made && scene==GameScenes.MAINMENU && Time.timeSinceLevelLoad>=4 && !HighLogic.LoadedSceneIsFlight){
                made=true;
                Log("CREATE");
                HighLogic.CurrentGame=GamePersistence.CreateNewGame(SaveName,Game.Modes.SANDBOX,
                    GameParameters.GetDefaultParameters(Game.Modes.SANDBOX,GameParameters.Preset.Normal),
                    "Squad/Flags/default",GameScenes.SPACECENTER,EditorFacility.None);
                GameEvents.onGameNewStart.Fire();
                HighLogic.CurrentGame.Start();
                return;
            }
            if(connected && !made && scene==GameScenes.SPACECENTER && HighLogic.SaveFolder=="LunaMultiplayer" &&
                HighLogic.CurrentGame!=null && HighLogic.CurrentGame.Mode==Game.Modes.SANDBOX && CanLaunch()){
                made=true;
                Log("CONNECTED solo ready");
            }
            if(!made || HighLogic.SaveFolder!=(connected?"LunaMultiplayer":SaveName))return;
            if(!launched && scene==GameScenes.SPACECENTER && Time.timeSinceLevelLoad>5){
                if(connected && !CanLaunch())return;
                launched=true;Log("LAUNCH");
                FlightDriver.StartWithNewLaunch(craft,"Squad/Flags/default","LaunchPad",new VesselCrewManifest());
                return;
            }
            if(!launched || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || Time.timeScale<=0)return;
            var v=FlightGlobals.ActiveVessel;
            if(v==null||v.id==Guid.Empty||!v.loaded||v.packed||v.rootPart==null||v.parts==null||v.parts.Count==0)return;
            var ut=Planetarium.GetUniversalTime();
            var count=v.parts.Count;
            if(ut>=nextSample || nextSample-ut>2){
                nextSample=ut+(firstBurn&&!landed?.1:1);
                var engine=v.FindPartModulesImplementing<ModuleEngines>().LastOrDefault();
                var legs=v.FindPartModulesImplementing<ModuleWheels.ModuleWheelDeployment>();
                Log(F($"M {ut:F3} id={Id(v)} {v.situation} n={count} h={v.altitude:F2} radar={v.radarAltitude:F2} agl={floorH:F2} v={v.verticalSpeed:F3} s={v.srf_velocity.magnitude:F3} pe={v.orbit.PeA:F2} ap={v.orbit.ApA:F2} lf={Q(v,"LiquidFuel"):F6} ox={Q(v,"Oxidizer"):F6} thrust={engine?.finalThrust:F2} tilt={Vector3.Angle((Vector3)v.upAxis,v.ReferenceTransform.up):F2} gear={string.Join(",",legs.Select(l=>l.Position.ToString("F1",CultureInfo.InvariantCulture)))}"));
            }
            if(!flying){
                if(count!=17 || Time.timeSinceLevelLoad<5 || v.situation!=Vessel.Situations.PRELAUNCH)return;
                if(connected && (!CanLaunch() || !own(v.id)))return;
                launchUt=ut;
                stageAt=launchUt-2;
                mainId=v.id; flying=true; ascend=true; Log("GO "+Id(v));
            }
            if(!orbitReady && v.id==mainId && (count==17 || count==5)){
                Fly(v,ut);
                if(orbit && count==5 && v.situation==Vessel.Situations.ORBITING &&
                    v.orbit.PeA>70000 && v.orbit.ApA>v.orbit.PeA &&
                    v.FindPartModulesImplementing<ModuleEngines>().All(e=>e.finalThrust<.05f)){
                    if(stableOrbit==0)stableOrbit=ut;
                    if(ut-stableOrbit>=1.6){
                        orbitReady=true; ascend=false;
                        Log(F($"ORBIT READY ut={ut:F3} elapsed={ut-launchUt:F3}"));
                        Signal("orbit",mainId);
                    }
                } else stableOrbit=0;
                return;
            }
            if(orbitReady && !landedReady && count==12 && v.id!=mainId){
                if(!recover){
                    boosterId=v.id; orbit=false;recover=true;
                    Log(F($"BOOSTER {ut:F3} {Id(v)}"));
                }
                if(v.id!=boosterId)return;
                Fly(v,ut);
                if(landed && firstBurn && v.situation==Vessel.Situations.LANDED &&
                    v.srf_velocity.magnitude<.15 && Vector3.Angle((Vector3)v.upAxis,v.ReferenceTransform.up)<7 &&
                    v.FindPartModulesImplementing<ModuleEngines>().All(e=>e.finalThrust<.05f)){
                    if(stableLand==0)stableLand=ut;
                    if(ut-stableLand>=10){
                        landedReady=true;recover=false;
                        Signal("landed",boosterId);
                    }
                } else stableLand=0;
                return;
            }
            if(landedReady && v.id==mainId && count==5 && v.situation==Vessel.Situations.ORBITING &&
                v.orbit.PeA>70000 && v.orbit.ApA>v.orbit.PeA){
                if(stableReturn==0)stableReturn=ut;
                if(ut-stableReturn>=3){
                    Log(F($"RETURNED {ut:F3} {Id(v)} PE={v.orbit.PeA:F3} AP={v.orbit.ApA:F3} LF={Q(v,"LiquidFuel"):F6}"));
                    CameraShot("return");Signal("return",mainId);final=true;
                }
            }else stableReturn=0;
        }catch(Exception ex){failed=true;Log("ERROR "+ex);}
    }

    bool burnPicture, retract, climbDone, ascend, separated, orbit, deployed, ignited, landed, firstBurn;

    double zeroScreen,meco, stageAt, acquired, orbitAt;
    double floorH, latV, desired;
    Vessel driven;
    float throttle;
    Vector3 aim;
    void CameraShot(string name){
        ScreenCapture.CaptureScreenshot(Path.Combine(dir,"pad-"+System.Diagnostics.Process.GetCurrentProcess().Id+"-"+name+".png"));
    }
    void Inputs(FlightCtrlState state){
        var v=driven;
        if(v==null || v!=FlightGlobals.ActiveVessel || v.packed || landed || orbit || (!ascend && !recover) || Time.timeScale<=0 || v.rootPart==null || !v.rootPart.rb)return;
        var r=v.ReferenceTransform;
        var d=r.InverseTransformDirection(Vector3.RotateTowards(r.up,aim.normalized,.5f,0f));
        var w=r.InverseTransformDirection(v.rootPart.rb.angularVelocity);
        float kp=v.parts.Count==5?1.8f:5.5f;
        float kd=v.parts.Count==5?1.3f:4.8f;
        state.pitch=Mathf.Clamp(-kp*Mathf.Atan2(d.z,d.y)+kd*w.x,-1,1);
        state.yaw=Mathf.Clamp(kp*Mathf.Atan2(d.x,d.y)+kd*w.z,-1,1);
        state.roll=Mathf.Clamp(.14f*w.y,-1,1);
        state.mainThrottle=throttle;
    }
    static float Limit(double d)=>Mathf.Clamp01((float)d);
    void Fly(Vessel v,double ut){

        if(v.packed)return;
        int n=v.parts.Count;
        if(landed || orbit || !((ascend && (n==17 || n==5)) || (recover && n==12)))return;
        var up=(Vector3)v.upAxis;
        var east=(Vector3)v.east;
        var lat=(Vector3)(v.srf_velocity-v.upAxis*v.verticalSpeed);
        latV=lat.magnitude;
        aim=up;
        if(driven!=v){
            if(driven!=null)driven.OnFlyByWire-=Inputs;
            driven=v;v.OnFlyByWire+=Inputs;
            v.ActionGroups.SetGroup(KSPActionGroup.SAS,false);

            Log(F($"PILOT {Id(v)} ut={ut:F3} n={n} ign={v.FindPartModulesImplementing<ModuleEngines>().Last().EngineIgnited}"));
        }
        double h=v.altitude,s=v.verticalSpeed,gravity=v.mainBody.gravParameter/Math.Pow(v.mainBody.Radius+h,2);
        var motor=v.FindPartModulesImplementing<ModuleEngines>().Last();
        throttle=0;
        if(n==17){
            if(!retract && h>175){
                v.ActionGroups.SetGroup(KSPActionGroup.Gear,false);
                foreach(var leg in v.FindPartModulesImplementing<ModuleWheels.ModuleWheelDeployment>())
                    if(leg.fsm!=null)leg.ActionToggle(KSPActionType.Deactivate);
                retract=true;Log(F($"GEAR UP {ut:F3} h={h:F1}"));
            }
            if(meco==0 && v.orbit.ApA<34500){
                if(!motor.EngineIgnited && ut>stageAt+1.5){Log("start stage");stageAt=ut;StageManager.ActivateNextStage();}
                throttle=1;
                double goal=210+h*.024;
                if(h>5000)goal=330+(h-5000)*.031;
                if(s>goal-16)throttle=Limit(.65+(goal-s)*.035);
                aim=(up-Vector3.ClampMagnitude((lat+east*(h>3100?14f:0f))*.003f,.04f)).normalized;
            }else{
                if(meco==0){meco=ut;Log(F($"MECO {ut:F3} h={h:F1} ap={v.orbit.ApA:F0}"));CameraShot("cut");}
                if(h>=25300 && ut>meco+1.2 && stageAt<meco){

                    stageAt=ut; StageManager.ActivateNextStage(); Log(F($"STAGING {ut:F3} h={h:F1} atm={v.mainBody.atmosphereDepth} q={v.dynamicPressurekPa:F4}"));
                }
            }
        }else if(n==5){
            if(!separated){separated=true;orbitAt=ut;Log(F($"UPPER {ut:F3} h={h:F2}"));CameraShot("sep");}
            if(ut>=orbitAt+4.2 && !climbDone){
                if(v.orbit.ApA<85900 && h<81500){
                    if(!motor.EngineIgnited){ motor.Activate();Log(F($"CLIMB {ut:F3} h={h:F1}")); }
                    throttle=1;
                }else{
                    climbDone=true;
                    Log(F($"CLIMB CUT {ut:F3} h={h:F1} ap={v.orbit.ApA}"));
                }
            }
            if(climbDone){
                var vc=Math.Sqrt(gravity*(v.mainBody.Radius+h));
                var vx=Vector3d.Dot(v.obt_velocity,v.east);
                var a=60/v.GetTotalMass();
                double t=Math.Max(4,3383/a*(1-Math.Exp(-Math.Max(0,vc-vx)/3383)));
                double k=vx/vc;
                double ae=gravity*(1-k*k);
                double t1=Math.Max(7,t);
                double target=83500;
                double slope=Math.Max(-.7,Math.Min(.46,(ae+6*(target-h)/(t1*t1)-4*s/t1)/a));
                if(h>=target-2000 || t<12)slope=Math.Max(-.8,Math.Min(.75,(ae-s/Math.Max(1.6,t*.52))/a));
                aim=(east+up*(float)slope).normalized;
                if(!ignited && Vector3.Dot(aim,v.ReferenceTransform.up)>.997 && ut>orbitAt+6){
                    if(!motor.EngineIgnited)motor.Activate();ignited=true;Log(F($"INSERT {ut:F3} h={h:F1}"));CameraShot("terrier");
                }
                if(ignited){
                    throttle=1;
                    if(v.orbit.PeA>=78000 || vx>2460 || Q(v,"LiquidFuel")<1){
                        throttle=0;orbit=true;Log(F($"ORBIT CUT {ut:F3} pe={v.orbit.PeA} ap={v.orbit.ApA}"));
                        v.ActionGroups.SetGroup(KSPActionGroup.SAS,true);CameraShot("orbit");
                    }
                }
            }
        }else if(n==12){
            if(zeroScreen==0 && v.radarAltitude<120 && firstBurn){zeroScreen=ut;CameraShot("final");}
            if(acquired==0){acquired=ut;CameraShot("claim");}

            var legs=v.FindPartModulesImplementing<ModuleWheels.ModuleWheelDeployment>();
            floorH=v.radarAltitude;
            if(floorH<1200 && legs.Count==4){
                double ground=v.radarAltitude;
                floorH=ground+legs.Min(p=>Vector3.Dot(p.part.transform.position-v.vesselTransform.position,up))-1.37;
            }
            if(s<0 && floorH<4250 && !deployed){
                v.ActionGroups.SetGroup(KSPActionGroup.Gear,true);
                foreach(var l in legs)if(l.fsm!=null)l.ActionToggle(KSPActionType.Activate);
                deployed=true;Log(F($"GEAR {ut:F3} h={floorH:F2} n={legs.Count}"));
            }
            if(s<0 || firstBurn){
                double z=Math.Max(0,floorH);
                double vs=Math.Min(Math.Sqrt(2*17*z),.62+z*.39);
                vs=Math.Max(.62,vs);
                desired=vs;
                var err=-s-vs;
                if(!firstBurn && err>-4){
                    firstBurn=true;Log(F($"BRAKE {ut:F3} h={z:F1} speed={s:F2} ign={motor.EngineIgnited}"));CameraShot("ignite");
                }
                if(firstBurn){
                    if(!burnPicture && floorH<1200 && motor.finalThrust>1){burnPicture=true;CameraShot("powered");}
                    if(!motor.EngineIgnited && !v.LandedOrSplashed)motor.Activate();
                    double acc=215*(1-.21875*Math.Min(1,v.staticPressurekPa/101.325))/v.GetTotalMass();
                    double feed=z>170?17:z>1?.39*vs:0;
                    double request=gravity+feed+err*(z>180?2.4:3.3);
                    throttle=Limit(request/(acc*Math.Max(.8,Vector3.Dot(v.ReferenceTransform.up,up))));
                    double gain=z>250?.012:z>40?.038:.065;
                    aim=(up-Vector3.ClampMagnitude(lat*(float)gain,z>120?.24f:z>12?.16f:.055f)).normalized;
                    if(v.LandedOrSplashed){
                        landed=true; throttle=0; v.ActionGroups.SetGroup(KSPActionGroup.SAS,true); Log("SAS ON");
                        Log(F($"CONTACT {ut:F3} h={floorH:F2} lat={latV:F3} vert={s:F3} n={n}"));
                        CameraShot("touch");
                    }
                }else if(floorH<40000)aim=(up-Vector3.ClampMagnitude(lat*.004f,.08f)).normalized;
            }
        }
        FlightInputHandler.state.mainThrottle=throttle;
    }

}
#endif
