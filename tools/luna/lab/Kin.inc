    // Passive T11 probe. No changes to return values, transforms, or velocities.
    static PropertyInfo kinPause;
    static Vessel kinRemote,kinPilot;
    static int kinSeq,kinCalls,kinKinematic,kinPacked,kinMissing,kinWaiting;
    static int kinStartSteps,kinResumes,kinProtected,kinBad,kinDynamic,kinDynResumes,kinServo,kinErrors,kinCount;
    static Part kinPart;
    static bool kinGuarded,kinIsDyn;
    static bool kinInside,kinFailed;
    static double kinDt;
    static string kinPre;
    static void KinFail(Exception e){
        kinInside=false; kinWaiting=0;
        if(kinFailed)return;
        kinFailed=true;
        try{live.Log("KINFAIL "+e.GetType().Name);}catch{}
    }
    static void KinSetup(Harmony h){
        try{
            kinPause=AccessTools.Property(Nsp("ClockClient"),"LastPauseUt");
            var pos=typeof(WarpSystem).Assembly.GetType("LmpClient.Systems.VesselPositionSys.ExtensionMethods.VesselPositioner",true);
            h.Patch(AccessTools.Method(typeof(Part),"ResumeVelocity",Type.EmptyTypes),
                prefix:new HarmonyMethod(typeof(NspRiskProbe),"KinVelocity"));
            h.Patch(AccessTools.Method(Nsp("ReplicaVelocity"),"Refresh",new[]{typeof(Part)}),
                prefix:new HarmonyMethod(typeof(NspRiskProbe),"KinRefresh"),postfix:new HarmonyMethod(typeof(NspRiskProbe),"KinRefreshed"));
            h.Patch(AccessTools.Method(pos,"SetVesselPositionAndRotation"),
                prefix:new HarmonyMethod(typeof(NspRiskProbe),"KinBegin"),postfix:new HarmonyMethod(typeof(NspRiskProbe),"KinEnd"));
            live.Log("KIN installed");
        }catch(Exception e){KinFail(e);}
    }
    static string KinRead(){
        var a=kinRemote.rootPart; var b=kinPilot.rootPart;
        if(!a || !b || !a.rb || !b.rb)return "missing";
        Vector3d up=kinPilot.upAxis;
        var x=(Vector3d)a.transform.position;var y=(Vector3d)b.transform.position;
        var r=(Vector3d)a.rb.position-(Vector3d)b.rb.position;
        var v=(Vector3d)a.rb.velocity-(Vector3d)b.rb.velocity;
        return F($"{(kinRemote.packed?1:0)},{(kinPilot.packed?1:0)},{(a.rb.isKinematic?1:0)},{(b.rb.isKinematic?1:0)},{(x-y).magnitude:F4},{Vector3d.Dot(x-y,up):F4},{Vector3d.Dot(r,up):F4},{Vector3d.Dot(v,up):F4},{Vector3d.Dot(kinRemote.CoMD-kinPilot.CoMD,up):F4},{Vector3d.Dot(kinRemote.srf_velocity-kinPilot.srf_velocity,up):F4}");
    }
    static void KinBegin(Vessel __0){
        kinInside=false;
        if(kinFailed || kinSeq>=70 || live==null || !live.active || !HighLogic.LoadedSceneIsFlight ||
           !__0 || !__0.loaded || UnityEngine.Time.timeScale<=0)return;
        try{
            var p=FlightGlobals.ActiveVessel;
            bool initial=__0==p;
            if(initial && (kinStartSteps>=68 || __0.situation!=Vessel.Situations.PRELAUNCH))return;
            double ut=Planetarium.GetUniversalTime();
            kinDt=ut-(double)kinPause.GetValue(null,null);
            if(initial)kinDt=-1;
            else if(!(kinDt>0 && kinDt<=1.35))return;
            if(!p || !p.loaded || p.mainBody!=__0.mainBody || !__0.vesselName.Contains("NSP Tandem"))return;
            kinRemote=__0; kinPilot=p;
            kinCalls=kinKinematic=kinPacked=kinMissing=0;
            kinResumes=kinProtected=kinBad=kinDynamic=kinDynResumes=kinServo=kinErrors=0;
            kinPart=null;
            kinPre=KinRead();
            kinInside=true;
        }catch(Exception e){KinFail(e);}
    }
    static void KinRefresh(Part __0){
        if(!kinInside)return;
        try{
            if(kinPart!=null || __0.vessel!=kinRemote)++kinErrors;
            kinPart=__0; kinCount=0;
            ++kinCalls;
            if(kinRemote.packed)++kinPacked;
            if(!__0.rb)++kinMissing;
            else if(__0.rb.isKinematic)++kinKinematic;
            if(__0.servoRb!=null)++kinServo;
            kinGuarded=kinRemote.packed && __0.rb && __0.rb.isKinematic && __0.servoRb==null;
            kinIsDyn=__0.rb && !__0.rb.isKinematic;
            if(kinGuarded)++kinProtected;
            if(kinIsDyn)++kinDynamic;
        }catch(Exception e){KinFail(e);}
    }
    static void KinVelocity(Part __instance){
        if(!kinInside)return;
        try{
            if(kinPart!=__instance){++kinErrors;return;}
            ++kinCount; ++kinResumes;
            if(kinGuarded)++kinBad;
            if(kinIsDyn)++kinDynResumes;
        }catch(Exception e){KinFail(e);}
    }
    static void KinRefreshed(Part __0){
        if(!kinInside)return;
        try{
            if(kinPart!=__0 || kinCount!=(kinGuarded?0:1))++kinErrors;
            kinPart=null;
        }catch(Exception e){KinFail(e);}
    }
    static void KinEnd(){
        if(!kinInside)return;
        kinInside=false;
        try{
            if(kinPart!=null || kinCalls!=kinRemote.parts.Count)++kinErrors;
            int n=kinDt<0?-(++kinStartSteps):++kinSeq;
            if(n>0)kinWaiting=n;
            live.Log(F($"KIN {Planetarium.GetUniversalTime():F6} {n} {Time.frameCount} dt={kinDt:F6} remote={Id(kinRemote)} pilot={Id(kinPilot)} active={(kinRemote==FlightGlobals.ActiveVessel?1:0)} parts={kinRemote.parts.Count} calls={kinCalls} resume={kinResumes} packed={kinPacked} kinematic={kinKinematic} missing={kinMissing} servo={kinServo} guarded={kinProtected} bad={kinBad} dynamic={kinDynamic} dynResume={kinDynResumes} errors={kinErrors} pre={kinPre} post={KinRead()}"));
        }catch(Exception e){KinFail(e);}
    }
    static void KinUpdate(){
        if(kinFailed || kinWaiting==0)return;
        try{
            int n=kinWaiting;kinWaiting=0;
            live.Log(F($"KINUPDATE {Planetarium.GetUniversalTime():F6} {n} {Time.frameCount} state={KinRead()}"));
        }catch(Exception e){KinFail(e);}
    }
