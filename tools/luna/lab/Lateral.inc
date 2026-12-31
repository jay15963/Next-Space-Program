    // Lab only. No __state shared with the existing Align probes.
    static double latPause=double.NaN, latLastPose=-1,latLastTx=-1,latLastRx=-1;
    static int latCalls,latRows;
    static bool latInside,latFailed;
    static Vector3d latBefore;
    static double latOrigin,latSeconds;
    static Guid latBooster;
    static string LatV(Vector3d v)=>F($"{v.x:F7},{v.y:F7},{v.z:F7}");
    static string LatG(CelestialBody body,Vector3d world){
        body.GetLatLonAlt(world,out var la,out var lo,out var al);
        return F($"{la:F9},{lo:F9},{al:F5}");
    }
    static string LatBody(CelestialBody b){
        var q=b.bodyTransform.rotation;
        return F($"angle={b.rotationAngle:F9} q={q.x:F9},{q.y:F9},{q.z:F9},{q.w:F9} radius={b.Radius:F3} now={Planetarium.GetUniversalTime():F6} frame={Time.frameCount}");
    }
    static string LatPose(Vessel v){
        var b=v.mainBody;
        var root=v.rootPart==null?"missing":LatG(b,(Vector3d)v.rootPart.transform.position);
        return F($"geo={v.latitude:F9},{v.longitude:F9},{v.altitude:F5} root={root} center={LatG(b,v.CoMD)} surface={LatV(v.srf_velocity)} packed={v.packed}");
    }
    static void LatFail(Exception e){
        latInside=false;
        if(latFailed)return;
        latFailed=true;
        try{live.Log("LATFAIL "+e.GetType().Name);}catch{}
    }
    static bool LatWindow(double ut)=> !latFailed && live!=null && live.active &&
        ut>latPause+.000001 && ut-latPause<=1.20 && latRows<200;
    static void LatFreeze(string phase,Vessel v,double ut){
        if(latFailed || live==null || v==null || v.mainBody==null)return;
        var b=v.mainBody;
        var rv=v.orbit==null?Vector3d.zero:v.orbit.getRelativePositionAtUT(ut);
        live.Log(F($"LATFREEZE {ut:F6} {Id(v)} phase={phase} {LatBody(b)} {LatPose(v)} orbitXYZ={LatV(rv)} xyzGeo={LatG(b,b.position+rv)} xzyGeo={LatG(b,b.position+rv.xzy)}"));
    }
    static void LatPrepare(){
        try{LatFreeze("before",FlightGlobals.ActiveVessel,Planetarium.GetUniversalTime());}
        catch(Exception e){LatFail(e);}
    }
    static void LatPrepared(){
        try{LatFreeze("after",FlightGlobals.ActiveVessel,Planetarium.GetUniversalTime());}
        catch(Exception e){LatFail(e);}
    }
    static void LatRemember(Guid __0,double __1){
        try{
            latPause=__1;latBooster=__0;latLastTx=latLastRx=latLastPose=-1;latRows=0;
            LatFreeze("held",FlightGlobals.FindVessel(__0),__1);
        }catch(Exception e){LatFail(e);}
    }
    static void LatTx(Vessel __0,LmpCommon.Message.Data.Vessel.VesselPositionMsgData __result){
        if(__result==null || __result.VesselId!=latBooster || !LatWindow(__result.GameTime) ||
           __result.GameTime==latLastTx)return;
        try{
            latLastTx=__result.GameTime;++latRows;
            var a=__result.LatLonAlt;var v=__result.VelocityVector;
            live.Log(F($"LATTX {latLastTx:F6} {Id(__0)} {LatBody(__0.mainBody)} {LatPose(__0)} sent={a[0]:F9},{a[1]:F9},{a[2]:F5} localVel={v[0]:F6},{v[1]:F6},{v[2]:F6}"));
        }catch(Exception e){LatFail(e);}
    }
    static void LatBegin(Vessel vessel,double now,Vector3d position){
        latInside=false;
        if(!LatWindow(now) || vessel==null || vessel.id!=latBooster || now==latLastRx)return;
        latInside=true;latBefore=position;latCalls=0;latOrigin=latSeconds=double.NaN;
    }
    static void LatSeconds(double __1,double __result){
        if(!latInside)return;
        ++latCalls;latOrigin=__1;latSeconds=__result;
    }
    static void LatEnd(Vessel vessel,LmpClient.Systems.VesselPositionSys.VesselPositionUpdate from,
        LmpClient.Systems.VesselPositionSys.VesselPositionUpdate to,float fraction,double now,
        Vector3d position,bool __result){
        if(!latInside)return;
        latInside=false;
        try{
            latLastRx=now;++latRows;
            var b=vessel.mainBody;var x=from.LatLonAlt;var y=to.LatLonAlt;
            string mode=!__result?"skip":latCalls==2 && Math.Abs(latOrigin-latPause)<.000002?"held":latCalls==1?"packet":"unknown";
            live.Log(F($"LATRX {now:F6} {Id(vessel)} mode={mode} calls={latCalls} origin={latOrigin:F6} lead={latSeconds:F6} f={fraction:F6} {LatBody(b)} from={from.GameTimeStamp:F6} to={to.GameTimeStamp:F6} a={x[0]:F9},{x[1]:F9},{x[2]:F5} b={y[0]:F9},{y[1]:F9},{y[2]:F5} va={LatV(from.Velocity)} vb={LatV(to.Velocity)} input={LatG(b,latBefore)} projected={LatG(b,position)} {LatPose(vessel)}"));
        }catch(Exception e){LatFail(e);}
    }
    static void LateralNear(Vessel a,Vessel b,double ut){
        if(!LatWindow(ut) || ut==latLastPose)return;
        try{
            latLastPose=ut;++latRows;
            var body=b.mainBody;
            var d=a.CoMD-b.CoMD;
            var east=Vector3d.Cross((Vector3d)body.bodyTransform.up,(Vector3d)a.upAxis).normalized;
            var north=Vector3d.Cross((Vector3d)a.upAxis,east);
            live.Log(F($"LATPAIR {ut:F6} {Id(b)} upper={Id(a)} {LatBody(body)} {LatPose(b)} upperRoot={LatG(body,(Vector3d)a.rootPart.transform.position)} upperCom={LatG(body,a.CoMD)} east={Vector3d.Dot(d,east):F5} north={Vector3d.Dot(d,north):F5}"));
        }catch(Exception e){LatFail(e);}
    }
    static void LateralSetup(Harmony h){
        try{
            var p=typeof(NspRiskProbe);
            h.Patch(AccessTools.Method(Nsp("EmergencyPanel"),"PrepareArrival"),prefix:new HarmonyMethod(p,"LatPrepare"),postfix:new HarmonyMethod(p,"LatPrepared"));
            h.Patch(AccessTools.Method(Nsp("SurfaceReplica"),"RememberPause"),postfix:new HarmonyMethod(p,"LatRemember"));
            h.Patch(AccessTools.Method(Nsp("SurfaceLead"),"Seconds"),postfix:new HarmonyMethod(p,"LatSeconds"));
            h.Patch(AccessTools.Method(Nsp("SurfaceReplica"),"Align"),prefix:new HarmonyMethod(p,"LatBegin"),postfix:new HarmonyMethod(p,"LatEnd"));
            h.Patch(AccessTools.Method(typeof(LmpClient.Systems.VesselPositionSys.VesselPositionMessageSender),"CreateMessageFromVessel"),postfix:new HarmonyMethod(p,"LatTx"){priority=Priority.Last});
            live.Log("LATREADY");
        }catch(Exception e){LatFail(e);}
    }
