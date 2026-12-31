    // Call StepSetup(h) beside KinSetup(h). Observe return values by copy.
    static bool stepFailed;
    static void StepFail(Exception e) {
        if(stepFailed)return;
        stepFailed=true;
        try{live.Log("STEPFAIL "+e.GetType().Name);}catch{}
    }
    static void StepSetup(Harmony h) {
        try{
            h.Patch(AccessTools.Method(Nsp("SurfaceReplica"),"PackedOffset"),
                postfix:new HarmonyMethod(typeof(NspRiskProbe),"StepAfter"));
            live.Log("STEPREADY");
        }catch(Exception e){StepFail(e);}
    }
    static void StepAfter(Vessel __0,double __2,Vector3d __result) {
        if(stepFailed || live==null || !live.active || __result.sqrMagnitude==0)return;
        try{
            var p=FlightGlobals.ActiveVessel;
            live.Log(F($"STEP {__2:F6} {Id(__0)} pilot={Id(p)} m={__result.magnitude:F6} up={Vector3d.Dot(__result,p.upAxis):F6} packed={__0.packed} pilotPacked={p.packed}"));
        }catch(Exception e){StepFail(e);}
    }
