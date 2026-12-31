using System;
using System.Linq;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;

public static partial class SpentTests
{
    private static void Receipt(string mode)
    {
        var f=new Flight();
        StageHandoff.Reset();
        EngineWitness.Clear();
        EngineHandoff.Clear();
        LunaLog.Lines.Clear();
        FlightChannel.owned=false;
        var p=f.motor.part;
        p.name="liquidEngine2.v2";
        var e=new ModuleEngines {part=p,allowRestart=mode!="limited"};
        if(mode!="subclass")p.Modules[0]=e;
        if(mode=="two")f.a.parts[f.a.parts.Count-2].Modules.Add(new ModuleEngines{part=f.a.parts[f.a.parts.Count-2]});
        if(mode!="uncached"){
            EngineHandoff.Observe(f.a,p.flightID,"ModuleEngines","EngineIgnited",mode!="cache");
            EngineHandoff.Observe(f.a,p.flightID,"ModuleEngines","engineShutdown",false);
            EngineHandoff.Observe(f.a,p.flightID,"ModuleEngines","flameout",false);
        }
        f.Split();
        var slot=f.lower.protoPartSnapshots.Count-1;
        var m=new SnapshotModule{moduleName="ModuleEngines"};
        var snap=f.lower.protoPartSnapshots[slot];
        snap.modules.Clear();snap.modules.Add(m);
        var raw=ConfigNode.Make(f.lower);
        var source=new ConfigNode();
        raw.parts[slot].fields["name"]=new[]{p.name};
        raw.parts[slot].modules=new[]{source};
        foreach(var node in new ConfigNode[]{source,m.moduleValues}){
            node.fields["name"]=new[]{"ModuleEngines"};
            node.fields["EngineIgnited"]=new[]{"True"};
            node.fields["engineShutdown"]=new[]{"False"};
            node.fields["flameout"]=new[]{"False"};
        }
        if(mode=="missing")source.fields.Remove("engineShutdown");
        if(mode=="duplicate")source.fields["flameout"]=new[]{"False","False"};
        if(mode=="multiple")raw.parts[slot].modules=new[]{source,source};
        if(mode=="mismatch")m.moduleValues.fields["EngineIgnited"]=new[]{"False"};
        if(mode=="wire")raw.parts[slot].fields["persistentId"]=new[]{"9123456"};
        using(var packet=f.OpenChild()){
            packet.Capture(raw);
            source.fields["EngineIgnited"][0]="False"; // raw can now be recycled
            foreach(var part in f.lower.protoPartSnapshots)part.persistentId+=100000;
            packet.Accept(f.lower);
        }
        if(mode!="missingParent")f.Parent();
        if(mode=="late")EngineHandoff.Observe(f.b,p.flightID,"ModuleEngines","EngineIgnited",false);
        if(mode=="other")EngineHandoff.Observe(f.a,p.flightID,"ModuleEngines","EngineIgnited",false);
        Planetarium.ut=153;
        Check(f.seat.Take(f.b.id),"seat unaffected "+mode);
        VesselCommon.IsSpectating=false;
        LockSystem.LockQuery.taken=true;
        LockSystem.LockQuery.control="B";
        f.seat.Tick(20.1f);
        Check(!LunaLog.Lines.Any(x=>x.Contains("engine phase=grant")),"partial grant "+mode);
        if(mode=="change")e.EngineIgnited=true;
        if(mode=="lost")ClockClient.Current.Session++;
        if(mode=="part")p.persistentId++;
        if(mode=="lateGrant")EngineHandoff.Observe(f.b,p.flightID,"ModuleEngines","flameout",true);
        if(mode=="focus"){
            FlightGlobals.ActiveVessel=f.a; f.seat.Tick(20.2f); FlightGlobals.ActiveVessel=f.b;
        }
        LockSystem.LockQuery.update="B";
        FlightChannel.owned=true;
        f.seat.Tick(20.3f);
        f.seat.Tick(20.4f);
        Check(e.EngineIgnited==(mode=="change")&&!e.engineShutdown&&!e.flameout&&ModuleEngines.commands==0,
            "never mutate engine "+mode);
        Check(!f.seat.Waiting,"seat released "+mode);
        var report=LunaLog.Lines.SingleOrDefault(x=>x.Contains("engine phase=grant"));
        if(new[]{"silent","wire","missingParent","subclass","limited","two","lost"}.Contains(mode)){
            Check(report==null,"no observation "+mode);return;
        }
        Check(report!=null,"grant observation "+mode);
        string reason=mode=="missing"||mode=="duplicate"?"raw.flags":
            mode=="multiple"?"raw.identity":mode=="mismatch"?"proto.mismatch":
            mode=="late"||mode=="lateGrant"?"field.conflict":mode=="cache"?"cache.conflict":
            mode=="part"?"grant.identity":mode=="focus"?"grant.context":mode=="change"?"grant.live-change":"none";
        Check(report.Contains("issue="+reason),"classification "+mode+" "+report);
        if(reason=="none"){
            Check(report.Contains("raw=100 canonical=100")&&report.Contains("before=000 live=000")&&
                report.Contains("cache="+(mode=="uncached"?"???":"100")),"compare snapshots "+report);
            Check(report.Contains("wire="+p.persistentId+" remap="+snap.persistentId+" local="+p.persistentId),
                "remap "+mode);
        }
    }

    public static void Engine(string lab)
    {
        KSPUtil.ApplicationRootPath=System.IO.Path.Combine(lab,"absent");
        Receipt("silent");
        KSPUtil.ApplicationRootPath=lab;
        foreach(var mode in new[]{"130","wire","missingParent","subclass","limited","two","lost","change",
            "uncached","cache","duplicate","missing","multiple","late","other","lateGrant","part","focus","mismatch"})
            Receipt(mode);
        Console.WriteLine("PASS passive engine witness: "+checks+" assertions");
    }
}
