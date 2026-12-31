using System;
using System.Linq;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;

public static partial class SpentTests
{
    // The lab's original child, unlabelled server resync, drift, canonical
    // parent. Source deltas +0.38 and +0.46 s shifted to the fixture epoch.
    // The second child is a new ProtoVessel, not the first object recycled.
    private static Flight ReplayFlight()
    {
        StageHandoff.Reset(); EngineWitness.Clear(); EngineHandoff.Clear();
        FlightChannel.owned=false;
        LunaLog.Lines.Clear();
        var f=FromRoster();
        var p=f.motor.part;
        p.name="liquidEngine2.v2";
        p.Modules[0]=new ModuleEngines{part=p};
        foreach(var member in f.a.parts) member.inverseStage=member==p ? 2 : 1;
        EngineHandoff.Observe(f.a,p.flightID,"ModuleEngines","EngineIgnited",true);
        EngineHandoff.Observe(f.a,p.flightID,"ModuleEngines","engineShutdown",false);
        EngineHandoff.Observe(f.a,p.flightID,"ModuleEngines","flameout",false);
        f.Split();
        foreach(var proto in new[]{f.upper,f.lower})
            foreach(var snap in proto.protoPartSnapshots)snap.persistentId=2000+snap.flightID;
        f.b.protoVessel=f.lower;
        Check(f.root.persistentId==12006 && f.lower.protoPartSnapshots[0].persistentId==2006,
            "missing preflight remap");
        return f;
    }

    private static ConfigNode InventoryModule(string module)
    {
        var node=new ConfigNode();
        node.fields["name"]=new[]{module};
        return node;
    }

    private static void CaptureInventory(Flight f,bool resync,string mode)
    {
        var id=f.b.id;
        bool extra=resync && mode=="forced";
        double ut=resync ? (mode=="nonzero"?0.01:0) : 149.92;
        string reason=resync ? (mode=="reason"?"Unknown":"") : Flight.Secondary;
        using(var packet=SpentDecoupler.Packet.Open(id,ut,extra,reason)) {
            if(packet==null)return;
            var raw=ConfigNode.Make(f.lower);
            var proto=Flight.Proto(f.b);
            var tail=proto.protoPartSnapshots.Count-1;
            raw.fields["sit"]=new[]{"FLYING"};
            raw.fields["stg"]=new[]{"2"};
            raw.fields["type"]=new[]{"Probe"};
            foreach(var part in raw.parts){
                part.fields["name"]=new[]{"fuelTank.long"};
                part.fields["parent"]=new[]{"0"};
                part.fields["istg"]=new[]{"1"};
            }
            var dec=InventoryModule("ModuleDecouple");
            dec.fields["isDecoupled"]=new[]{"True"};
            dec.fields["stagingEnabled"]=new[]{"False"};
            raw.parts[0].fields["name"]=new[]{"Decoupler.1"};
            raw.parts[0].modules=new[]{dec,InventoryModule("ModuleCargoPart")};
            proto.protoPartSnapshots[0].modules.Add(new SnapshotModule{moduleName="ModuleCargoPart"});
            var source=InventoryModule("ModuleEngines");
            raw.parts[tail].fields["name"]=new[]{"liquidEngine2.v2"};
            raw.parts[tail].fields["istg"]=new[]{"2"};
            raw.parts[tail].modules=new[]{source,InventoryModule("ModuleGimbal")};
            var motor=new SnapshotModule{moduleName="ModuleEngines"};
            var enginePart=proto.protoPartSnapshots[tail];
            enginePart.modules.Clear(); enginePart.modules.Add(motor);
            enginePart.modules.Add(new SnapshotModule{moduleName="ModuleGimbal"});
            motor.moduleValues.staging=new[]{"True"};
            source.fields["stagingEnabled"]=new[]{"True"};
            foreach(var node in new ConfigNode[]{source,motor.moduleValues}){
                node.fields["name"]=new[]{"ModuleEngines"};
                node.fields["EngineIgnited"]=new[]{"True"};
                node.fields["engineShutdown"]=new[]{"False"};
                node.fields["flameout"]=new[]{"False"};
                node.fields["thrustPercentage"]=new[]{"100"};
            }
            if(resync){
                if(mode=="raw-root")raw.fields["root"][0]="2";
                if(mode=="raw-pid")raw.parts[1].fields["persistentId"][0]="9000";
                if(mode=="raw-uid")raw.parts[1].fields["uid"][0]="9";
                if(mode=="raw-id")raw.fields["pid"][0]=f.a.id.ToString("N");
                if(mode=="raw-parent")raw.parts[tail].fields["parent"][0]="1";
                if(mode=="raw-name")raw.parts[tail].fields["name"][0]="liquidEngine3.v2";
                if(mode=="raw-stage")raw.fields["stg"][0]="1";
                if(mode=="raw-inverse")raw.parts[tail].fields["istg"][0]="0";
                if(mode=="raw-attach")raw.parts[2].fields["attN"]=new[]{"top, 6"};
                if(mode=="raw-order" || mode=="both-order")Array.Reverse(raw.parts[tail].modules);
                if(mode=="raw-cut-order" || mode=="both-cut-order")Array.Reverse(raw.parts[0].modules);
                if(mode=="raw-cut" || mode=="both-cut")dec.fields["isDecoupled"][0]="False";
                if(mode=="raw-stage-flag" || mode=="both-stage-flag")dec.fields["stagingEnabled"][0]="True";
                if(mode=="raw-engine" || mode=="both-engine")source.fields["EngineIgnited"][0]="False";
                if(mode=="raw-failure" || mode=="both-failure")source.fields["flameout"][0]="True";
                if(mode=="raw-shutdown" || mode=="both-shutdown")source.fields["engineShutdown"][0]="True";
                if(mode=="raw-limiter" || mode=="both-limiter")source.fields["thrustPercentage"][0]="40";
                if(mode=="raw-double-flag")source.fields["EngineIgnited"]=new[]{"True","True"};
            }
            packet.Capture(raw);
            // The next queue read can recycle the raw data. No retained
            // ConfigNode or reference to the original string array may be used.
            source.fields["EngineIgnited"][0]="recycled";
            raw.parts[0].fields["uid"][0]="0";
            var baseId=resync ? 202000u : 102000u;
            foreach(var p in proto.protoPartSnapshots)p.persistentId=p.flightID+baseId;
            if(resync){
                var list=proto.protoPartSnapshots;
                if(mode=="cohort")list[3].flightID++;
                if(mode=="duplicate")list[3].persistentId=list[4].persistentId;
                if(mode=="alias-live")list[1].persistentId=f.root.persistentId;
                if(mode=="alias-original")list[1].persistentId=2006;
                if(mode=="alias-first")list[1].persistentId=102006;
                if(mode=="missing")list.RemoveAt(2);
                if(mode=="spent" || mode=="both-cut")list[0].modules[0].moduleValues.values=new[]{"False"};
                if(mode=="staging" || mode=="both-stage-flag")list[0].modules[0].moduleValues.staging=new[]{"True"};
                if(mode=="built-order" || mode=="both-order")enginePart.modules.Reverse();
                if(mode=="built-cut-order" || mode=="both-cut-order")list[0].modules.Reverse();
                if(mode=="built-engine" || mode=="both-engine")motor.moduleValues.fields["EngineIgnited"][0]="False";
                if(mode=="built-failure" || mode=="both-failure")motor.moduleValues.fields["flameout"][0]="True";
                if(mode=="built-shutdown" || mode=="both-shutdown")motor.moduleValues.fields["engineShutdown"][0]="True";
                if(mode=="built-limiter" || mode=="both-limiter")motor.moduleValues.fields["thrustPercentage"][0]="40";
                if(mode=="built-root")proto.rootIndex=1;
            }
            packet.Accept(proto);
        }
    }

    private static void CheckInventory(Flight f,string label,bool expected)
    {
        f.Intact();
        Planetarium.ut=label=="expired" ? 158.1 : 155.7;
        if(expected){
            Check(f.seat.Take(f.b.id),"seat "+label);
            Check(f.dec.isDecoupled && !f.menu.active && !f.dec.stagingEnabled && f.b.currentStage==2,
                "verified stage "+label+" "+string.Join(" | ",LunaLog.Lines));
            Check(LunaLog.Lines.Count(x=>x.Contains("engine phase=child"))==1 &&
                LunaLog.Lines.Any(x=>x.Contains("engine phase=take") && x.Contains("issue=none") &&
                    x.Contains("raw=100 canonical=100") && x.Contains("remap=102017")),"canonical witness "+label);
            Check(LunaLog.Lines.Any(x=>x.Contains("observing old stage layout")),"stage guard "+label);
            VesselCommon.IsSpectating=false;
            LockSystem.LockQuery.taken=true;
            LockSystem.LockQuery.control="B";
            var now=UnityEngine.Time.realtimeSinceStartup;
            f.seat.Tick(now+0.1f);
            Check(f.seat.Waiting && !LunaLog.Lines.Any(x=>x.Contains("engine phase=grant")),"partial grant "+label);
            LockSystem.LockQuery.update="B";
            FlightChannel.owned=true;
            f.seat.Tick(now+0.3f);
            var grant=LunaLog.Lines.SingleOrDefault(x=>x.Contains("engine phase=grant"));
            Check(grant!=null,"missing grant "+label+" "+string.Join(" | ",LunaLog.Lines));
            Check(!f.seat.Waiting && grant.Contains("raw=100 canonical=100 cache=100") &&
                grant.Contains("remap=102017") && grant.Contains("before=000 live=000") &&
                grant.Contains("issue=none"),"lost original evidence "+grant);
        }else{
            Check(!SpentDecoupler.TryApply(f.b,f.original),"unexpected authorization "+label);
            f.Intact();
        }
        Check(!SpentDecoupler.TryApply(f.b,f.original),"duplicate side effect "+label);
        Check(ModuleEngines.commands==0 && f.root.persistentId==12006,"no engine or UID mutation "+label);
    }
    private static void ReceiveSequence(Flight f,string series,string variant="valid")
    {
        foreach(char op in series) {
            if(op=='C') CaptureInventory(f,false,variant);
            if(op=='S') {
                if(variant=="clock")++ClockClient.Current.Revision;
                if(variant=="owner")LockSystem.LockQuery.update="Z";
                if(variant=="session")ClockClient.Current.Session++;
                if(variant=="expired-echo")Planetarium.ut=151.91;
                CaptureInventory(f,true,variant);
                if(variant=="clock")--ClockClient.Current.Revision;
                if(variant=="owner")LockSystem.LockQuery.update="A";
                if(variant=="session")ClockClient.Current.Session--;
            }
            if(op=='D')f.Image(false,150.30,Flight.DriftReason,300000,built:p=>{
                if(variant=="drift-alias")p.protoPartSnapshots[0].persistentId=202006;
            });
            if(op=='P')f.Image(false,150.38,Flight.Primary,400000,built:p=>{
                if(variant=="parent-alias")p.protoPartSnapshots[0].persistentId=202006;
            });
            f.Intact();
        }
    }
    public static void InventoryEcho(string scratch) => CheckInventoryOrder(scratch,true);

    public static void CheckInventoryOrder(string scratch,bool expectFixed)
    {
        checks=0;
        KSPUtil.ApplicationRootPath=scratch;
        var control=ReplayFlight();
        ReceiveSequence(control,"CDP");
        CheckInventory(control,"control",true);
        var flight=ReplayFlight();
        ReceiveSequence(flight,"CSDP");
        var lines=LunaLog.Lines.ToArray();
        if(!expectFixed) {
            Check(lines.Any(l=>l.Contains("accepted child")) &&
                lines.Any(l=>l.Contains("reject order.pair")),"expected original defect");
            Check(!lines.Any(l=>l.Contains("origin mismatch")),"wrong failure");
            Check(flight.seat.Eligible(flight.b)==false,"fixture before earliest time");
        }
        CheckInventory(flight,"CSDP",expectFixed);
        if(!expectFixed)Check(flight.seat.Eligible(flight.b),"eligibility differs from spent proof");
        foreach(var series in new[]{"CDSP","CDPS","DCSP","DCPS","DPCS","CSP","CPS","PCS"}){
            var f=ReplayFlight(); ReceiveSequence(f,series); CheckInventory(f,series,expectFixed);
        }
        var modes=new[]{"forced","reason","nonzero","raw-root","raw-pid","raw-uid",
            "raw-id","cohort","duplicate","alias-live","alias-original","alias-first","missing","spent",
            "staging","built-root","clock","owner","expired","expired-echo","session",
            "raw-parent","raw-name","raw-stage","raw-inverse","raw-attach","raw-double-flag",
            "raw-order","built-order","both-order","raw-cut-order","built-cut-order","both-cut-order",
            "raw-cut","both-cut","raw-stage-flag","both-stage-flag",
            "raw-engine","built-engine","both-engine","raw-failure","built-failure","both-failure",
            "raw-shutdown","built-shutdown","both-shutdown","raw-limiter","built-limiter","both-limiter",
            "drift-alias","parent-alias"};
        foreach(string mode in modes){
            var f=ReplayFlight(); ReceiveSequence(f,"CSDP",mode); CheckInventory(f,mode,false);
        }
        var incomplete=new[]{"SDP","CSD","CSSDP","CSPPDD","CDDPS","SCDP"};
        foreach(string series in incomplete){
            var f=ReplayFlight(); ReceiveSequence(f,series); CheckInventory(f,series,false);
        }
        Console.WriteLine("PASS inventory checks="+checks+" control=accepted CSDP="+
            (expectFixed?"accepted":"reproduced order.pair")+" negative="+(modes.Length+incomplete.Length));
    }
}
