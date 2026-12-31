using System;
using System.Collections.Generic;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;

public static partial class SpentTests
{
    private static int checks;
    private static void Check(bool ok,string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
        ++checks;
    }

    private sealed class Flight
    {
        internal readonly Vessel a=new Vessel(), b=new Vessel();
        internal readonly Part root;
        internal readonly HashSet<uint> original=new HashSet<uint>();
        internal readonly SplitSeat seat=new SplitSeat();
        internal readonly ModuleDecouple dec=new ModuleDecouple(), secondary=new ModuleDecouple();
        internal readonly Motor motor=new Motor();
        internal readonly BaseEvent menu;
        internal ProtoVessel upper,lower;
        internal readonly int keep;
        internal const string Primary="Part decoupled", Secondary="Part decoupled (new vessel)";
        internal const string DriftReason="Part count drift (active vessel)";

        internal Flight(int parent=5,int child=12)
        {
            SpentDecoupler.Clear();
            ClockClient.Current=new World();
            ClockClient.HasClock=VesselCommon.IsSpectating=FlightGlobals.ready=true;
            ClockClient.Paused=ClockClient.Warping=false;
            ClockClient.SecondsSinceFrame=0;
            LockSystem.LockQuery.secondary=null;
            LockSystem.LockQuery.update=LockSystem.LockQuery.control="A";
            LockSystem.LockQuery.taken=false;
            Planetarium.ut=150;
            FlightGlobals.ActiveVessel=a;
            FlightGlobals.child=b;
            FlightGlobals.Vessels=new List<Vessel>{a};
            FlightKeys.Joined=a.id;
            FlightKeys.Crew=2;
            keep=parent;
            for(uint i=1; i<=parent+child; ++i){
                a.Add(i,i==1 || i==parent+1, i>parent?10:0);
                original.Add(i);
            }
            root=a.parts[parent];
            dec.part=root;
            menu=dec.Events[0];
            root.Modules.Add(dec);
            // An unrelated decoupler on the retained ship must remain untouched.
            secondary.part=a.rootPart;
            a.rootPart.Modules.Add(secondary);
            motor.part=a.parts[a.parts.Count-1];
            motor.part.Modules.Add(motor);
            seat.Tick(20);
        }

        internal SpentDecoupler Begin(double eventUT=149.90) =>
            SpentDecoupler.Begin(a,root,root.flightID,b.id,eventUT);

        internal static ProtoVessel Proto(Vessel v)
        {
            var result=new ProtoVessel{vesselID=v.id};
            foreach(var p in v.parts)
            {
                var part=new ProtoPartSnapshot{flightID=p.flightID,persistentId=p.persistentId};
                foreach(var module in p.Modules)
                    part.modules.Add(new SnapshotModule{moduleName=module is Motor ? "ModuleEngines" : "ModuleDecouple"});
                result.protoPartSnapshots.Add(part);
            }
            return result;
        }

        internal void Split()
        {
            var proof=Begin();
            if (proof==null) throw new InvalidOperationException("missing initial event");
            b.parts=a.parts.GetRange(keep,a.parts.Count-keep);
            a.parts.RemoveRange(keep,a.parts.Count-keep);
            foreach(var p in b.parts) p.vessel=b;
            FlightGlobals.Vessels.Add(b);
            proof.Separated(b);
            upper=Proto(a);
            lower=Proto(b);
            Planetarium.ut=151;
        }

        internal SpentDecoupler.Packet OpenChild()=>SpentDecoupler.Packet.Open(b.id,150.05,false,Secondary);
        internal void Child(double ut=150.05,bool force=false,string reason=Secondary)
        {
            using(var packet=SpentDecoupler.Packet.Open(b.id,ut,force,reason))
            {
                if(packet==null)return;
                packet.Capture(ConfigNode.Make(lower));
                packet.Accept(lower);
            }
        }
        internal void Parent(double ut=150.55)
        {
            using(var packet=SpentDecoupler.Packet.Open(a.id,ut,false,Primary))
            {
                if(packet==null)return;
                packet.Capture(ConfigNode.Make(upper));
                packet.Accept(upper);
            }
        }

        // Model the queue slot being reused as soon as KSP returns from construction.
        internal void RemapAndRecycle(bool parentFirst=false,bool collide=false)
        {
            var slot=new ConfigNode();
            uint firstId=0;
            foreach(var proto in parentFirst ? new[]{upper,lower} : new[]{lower,upper})
            {
                bool child=proto==lower;
                using(var packet=SpentDecoupler.Packet.Open(proto.vesselID,child?150.05:150.55,
                    false,child?Secondary:Primary))
                {
                    if(packet==null)throw new InvalidOperationException("missing receipt");
                    var input=ConfigNode.Make(proto);
                    slot.fields.Clear();
                    foreach(var pair in input.fields)slot.fields.Add(pair.Key,pair.Value);
                    slot.parts=input.parts;
                    packet.Capture(slot);
                    foreach(var p in proto.protoPartSnapshots) p.persistentId+=100000;
                    if(firstId==0)firstId=proto.protoPartSnapshots[0].persistentId;
                    else if(collide)proto.protoPartSnapshots[0].persistentId=firstId;
                    foreach(var node in slot.parts)
                    {
                        node.fields["persistentId"][0]="0";
                        node.fields["uid"][0]="0";
                    }
                    slot.fields["pid"][0]=Guid.NewGuid().ToString("N");
                    slot.parts=null;
                    packet.Accept(proto);
                }
            }
        }

        internal void Pair(){Child(); Parent();}

        // Capture the wire IDs, then simulate fresh constructor IDs without
        // changing either the live parts or the fixture's next wire image.
        internal void Image(bool child,double ut,string reason,uint remap=0,bool force=false,
            Action<ConfigNode> raw=null,Action<ProtoVessel> built=null)
        {
            var proto=Proto(child?b:a);
            using(var packet=SpentDecoupler.Packet.Open(proto.vesselID,ut,force,reason))
            {
                if(packet==null)return;
                var node=ConfigNode.Make(child?lower:upper);
                raw?.Invoke(node);
                packet.Capture(node);
                foreach(var p in proto.protoPartSnapshots)p.persistentId=2000+p.flightID+remap;
                built?.Invoke(proto);
                packet.Accept(proto);
            }
        }
        internal void Drift(double ut=150.25)=>Image(false,ut,DriftReason);

        internal void Intact()
        {
            Check(!dec.isDecoupled && menu.active && dec.stagingEnabled,"side effect before full proof");
            Check(!secondary.isDecoupled && secondary.Events[0].active && !motor.ignited,"other modules changed");
            Check(b.currentStage==2 && b.ctrlState.mainThrottle==1,"unexpected stage or throttle change");
        }
    }

    private static void Reject(string cause,Action<Flight> mutate,bool after=true)
    {
        var f=new Flight();
        f.Split();
        if (after) f.Pair();
        mutate(f);
        Check(!SpentDecoupler.TryApply(f.b,f.original),cause);
        f.Intact();
    }

    private static void Success(int a,int b)
    {
        var f=new Flight(a,b);
        f.Split();
        f.Child(); f.Child();
        f.Parent(); f.Parent();
        f.Intact();
        Planetarium.ut=153;
        Check(f.seat.Take(f.b.id) && FlightGlobals.ActiveVessel==f.b,"ordinary takeover");
        Check(f.dec.isDecoupled && !f.menu.active && !f.secondary.isDecoupled &&
            f.secondary.Events[0].active && !f.motor.ignited && f.b.currentStage==2,"only root flag and PAW");
        Check(!SpentDecoupler.TryApply(f.b,f.original),"duplicate apply");
    }

    private static void RejectRaw(string label,Action<ConfigNode> change)
    {
        Reject(label,x=>{
            using(var packet=x.OpenChild())
            {
                var node=ConfigNode.Make(x.lower);
                change(node);
                packet.Capture(node);
                packet.Accept(x.lower);
            }
            x.Parent();
        },false);
    }

    private static void ReceiptCases()
    {
        var f=new Flight();
        f.Split();
        f.RemapAndRecycle();
        f.Intact();
        Check(SpentDecoupler.TryApply(f.b,f.original) && f.dec.isDecoupled && !f.menu.active,
            "all 17 constructor IDs remapped, raw slot recycled both times");
        Check(f.root.persistentId==2006 && f.lower.protoPartSnapshots[0].persistentId==102006,
            "never rewrote live or reconstructed IDs");
        f=new Flight();
        Check(f.OpenChild()==null,"no pending proof, no receipt");
        f.Split();
        Check(SpentDecoupler.Packet.Open(Guid.NewGuid(),150,false,"unrelated")==null,"unrelated receipt");
        f.Pair();
        Check(SpentDecoupler.TryApply(f.b,f.original),"unrelated packet leaves proof intact");

        RejectRaw("wrong raw guid",n=>n.fields["pid"]=new[]{Guid.NewGuid().ToString()});
        RejectRaw("missing raw pid",n=>n.fields.Remove("pid"));
        RejectRaw("duplicate raw root",n=>n.fields["root"]=new[]{"0","0"});
        RejectRaw("wrong raw root",n=>n.fields["root"]=new[]{"1"});
        RejectRaw("wrong raw persistent",n=>n.parts[1].fields["persistentId"][0]="12345");
        RejectRaw("missing raw persistent",n=>n.parts[1].fields.Remove("persistentId"));
        RejectRaw("duplicate uid field",n=>n.parts[1].fields["uid"]=new[]{"7","7"});
        RejectRaw("wrong uid",n=>n.parts[1].fields["uid"]=new[]{"999999"});
        RejectRaw("duplicate part",n=>n.parts[2]=n.parts[1]);
        RejectRaw("wrong part count",n=>n.parts=Array.Empty<ConfigNode>());
        RejectRaw("swapped raw rows",n=>{var tmp=n.parts[1];n.parts[1]=n.parts[2];n.parts[2]=tmp;});
        Reject("new pid reused by ctor",x=>{
            using(var q=x.OpenChild()){
                q.Capture(ConfigNode.Make(x.lower));
                x.lower.protoPartSnapshots[1].persistentId=x.lower.protoPartSnapshots[2].persistentId;
                q.Accept(x.lower);
            }
            x.Parent();
        },false);
        Reject("missing constructor result",x=>{
            using(var q=x.OpenChild()){q.Capture(ConfigNode.Make(x.lower));q.Accept(null);}
            x.Pair();
        },false);
        Reject("validation returned early after a good pair",x=>{
            using(var q=x.OpenChild()){q.Capture(ConfigNode.Make(x.lower));}
        });
        Reject("ctor throws after raw capture",x=>{
            try {
                using(var q=x.OpenChild()){
                    q.Capture(ConfigNode.Make(x.lower));
                    throw new InvalidOperationException("injected failure");
                }
            } catch(InvalidOperationException e) when(e.Message=="injected failure") {}
            x.Pair();
        },false);
        Reject("duplicate capture",x=>{
            using(var q=x.OpenChild()){
                var node=ConfigNode.Make(x.lower);q.Capture(node);q.Capture(node);q.Accept(x.lower);
            }
            x.Parent();
        },false);
        Reject("disposed receipt reuse",x=>{
            var q=x.OpenChild();q.Capture(ConfigNode.Make(x.lower));q.Dispose();q.Accept(x.lower);x.Parent();
        },false);
        Reject("no raw capture",x=>{
            using(var q=x.OpenChild()){q.Accept(x.lower);}
            x.Parent();
        },false);
        Reject("pending creation invalidates an old successful pair",x=>{
            using(var q=x.OpenChild()){
                Check(!SpentDecoupler.TryApply(x.b,x.original),"pending packet must not pass");
            }
        });
        Reject("overlapping receipts",x=>{
            using(var q=x.OpenChild()){
                Check(x.OpenChild()==null,"overlap invalidates proof");q.Capture(ConfigNode.Make(x.lower));q.Accept(x.lower);
            }
            x.Parent();
        },false);
        var old=new Flight();
        old.Split();
        var stale=old.OpenChild();
        stale.Capture(ConfigNode.Make(old.lower));
        var current=new Flight();
        current.Split();
        stale.Accept(old.lower); stale.Dispose();
        current.Pair();
        Check(SpentDecoupler.TryApply(current.b,current.original),"stale packet cannot spoil a different incident");
        Check(!old.dec.isDecoupled && old.menu.active,"stale packet leaves previous craft alone");
    }

    private static void DrainOrderCases()
    {
        var f=new Flight();
        f.Split();
        f.Parent(); f.Intact(); f.Parent();
        f.Child(); f.Child(); f.Parent(); f.Intact();
        Planetarium.ut=153;
        Check(f.seat.Take(f.b.id) && f.dec.isDecoupled && !f.menu.active,"parent first, replay both stamps");
        Check(!f.motor.ignited && !f.secondary.isDecoupled && f.b.currentStage==2,"no extra activation");
        Check(!SpentDecoupler.TryApply(f.b,f.original),"single use after reverse drain");
        f=new Flight();
        f.Split(); f.Parent(150.05); f.Child(150.05);
        Check(SpentDecoupler.TryApply(f.b,f.original),"equal source stamp, reversed drain");
        f=new Flight();
        f.Split(); f.RemapAndRecycle(true); f.Intact();
        f.lower=Flight.Proto(f.b);
        using(var packet=f.OpenChild()){
            packet.Capture(ConfigNode.Make(f.lower));
            foreach(var p in f.lower.protoPartSnapshots)p.persistentId+=200000;
            packet.Accept(f.lower);
        }
        Check(SpentDecoupler.TryApply(f.b,f.original),"remapped parent before remapped child");
        Reject("missing child",x=>x.Parent(),false);
        Reject("older parent across reverse drain",x=>{x.Parent(150);x.Child();},false);
        Reject("parent stamp replaced before child",x=>{x.Parent();x.Parent(150.65);x.Child();},false);
        Reject("child stamp replaced after parent",x=>{x.Parent();x.Child();x.Child(150.01);},false);
        Reject("nonfinite first parent",x=>{x.Parent(double.NaN);x.Pair();},false);
        Reject("first parent before split",x=>{x.Parent(149.8);x.Pair();},false);
        Reject("first parent from future",x=>{x.Parent(152);x.Pair();},false);
        Reject("clock changed between sides",x=>{x.Parent();ClockClient.Current.Session++;x.Child();},false);
        Reject("old parent cannot follow reset",x=>{x.Parent();SpentDecoupler.Clear();x.Child();},false);
        Reject("same stamp retries do not extend the split",x=>{
            x.Parent();x.Child();Planetarium.ut=157.8;x.Child();x.Parent();Planetarium.ut=158;
        },false);
        Reject("different pilot between sides",x=>{
            x.Parent();LockSystem.LockQuery.control="C";x.Child();LockSystem.LockQuery.control="A";x.Pair();
        },false);
        Reject("contradictory flag in repeated child",x=>{
            x.Parent();x.Child();x.lower.protoPartSnapshots[0].modules[0].moduleValues.values=new[]{"False"};x.Child();
        },false);
        Reject("parent and child remapped to the same ID",x=>x.RemapAndRecycle(true,true),false);
        Reject("child and parent remapped to the same ID",x=>x.RemapAndRecycle(false,true),false);
        Reject("reconstructed duplicate aliases parent",x=>{
            x.RemapAndRecycle(true);
            x.lower=Flight.Proto(x.b);
            using(var q=x.OpenChild()){
                q.Capture(ConfigNode.Make(x.lower));
                x.lower.protoPartSnapshots[0].persistentId=x.upper.protoPartSnapshots[0].persistentId;
                q.Accept(x.lower);
            }
        },false);
    }

    private static void DriftCases()
    {
        // 5+12, repeated prelaunch roster, then source UTs 128.50, 128.82,
        // 128.98 shifted to the fixture's epoch. One FIFO per vessel.
        var previousTime=UnityEngine.Time.realtimeSinceStartup;
        foreach(var order in new[]{"CDP","DCP","DPC"})
        {
            var f=FromRoster();
            f.Split();
            foreach(var proto in new[]{f.upper,f.lower})
                foreach(var p in proto.protoPartSnapshots)p.persistentId=2000+p.flightID;
            foreach(char step in order)
            {
                if(step=='C')f.Image(true,149.92,Flight.Secondary,100000);
                if(step=='D')f.Image(false,150.24,Flight.DriftReason,200000);
                if(step=='P')f.Image(false,150.40,Flight.Primary,300000);
                f.Intact();
            }
            Planetarium.ut=153;
            Check(f.seat.Take(f.b.id) && f.dec.isDecoupled && !f.menu.active &&
                !f.dec.stagingEnabled && !f.motor.ignited && !f.secondary.isDecoupled &&
                f.root.persistentId==12006 && f.b.currentStage==2,"roster drift "+order);
            Check(!SpentDecoupler.TryApply(f.b,f.original),"drift proof consumed "+order);
        }
        UnityEngine.Time.realtimeSinceStartup=previousTime;
        var equal=new Flight();
        equal.Split();equal.Drift(150.05);equal.Child();equal.Parent(150.05);
        Check(SpentDecoupler.TryApply(equal.b,equal.original),"same stamp, distinct sources");
        void Refuse(string label,Action<Flight> sequence)=>Reject("drift "+label,sequence,false);
        // Follow invalid intermediate images with a good pair: rejecting only
        // the extra image while keeping the old event alive would be unsafe.
        void ThenPair(string label,Action<Flight> bad)=>Refuse(label,x=>{bad(x);x.Pair();});
        Refuse("no canonical parent",x=>{x.Child();x.Drift();});
        Refuse("no canonical child",x=>{x.Drift();x.Parent();});
        Refuse("after parent",x=>{x.Pair();x.Drift(150.75);});
        Refuse("same stamp after parent",x=>{x.Parent();x.Drift(150.55);x.Child();});
        Refuse("repeated",x=>{x.Child();x.Drift();x.Drift();x.Parent();});
        ThenPair("mistyped reason",x=>x.Image(false,150.25,Flight.DriftReason+" "));
        ThenPair("wrong vessel",x=>x.Image(true,150.05,Flight.DriftReason));
        ThenPair("forced",x=>x.Image(false,150.25,Flight.DriftReason,force:true));
        ThenPair("before child",x=>x.Drift(150));
        ThenPair("later than parent",x=>x.Drift(150.75));
        ThenPair("before split",x=>x.Drift(149.5));
        ThenPair("nonfinite",x=>x.Drift(double.NaN));
        ThenPair("future",x=>x.Drift(151.5));
        ThenPair("source deadline",x=>{Planetarium.ut=153;x.Drift(152);});
        Refuse("split deadline",x=>{x.Child();x.Drift();x.Parent();Planetarium.ut=158;});
        ThenPair("different pilot",x=>{LockSystem.LockQuery.control="C";x.Drift();LockSystem.LockQuery.control="A";});
        ThenPair("different update owner",x=>{LockSystem.LockQuery.update="C";x.Drift();LockSystem.LockQuery.update="A";});
        ThenPair("new session",x=>{ClockClient.Current.Session++;x.Drift();ClockClient.Current.Session--;});
        ThenPair("new revision",x=>{ClockClient.Current.Revision++;x.Drift();ClockClient.Current.Revision--;});
        ThenPair("stale clock",x=>{ClockClient.SecondsSinceFrame=1;x.Drift();ClockClient.SecondsSinceFrame=0;});
        ThenPair("raw persistent ID",x=>x.Image(false,150.25,Flight.DriftReason,
            raw:n=>n.parts[0].fields["persistentId"][0]="4444"));
        ThenPair("raw root",x=>x.Image(false,150.25,Flight.DriftReason,raw:n=>n.fields["root"][0]="1"));
        ThenPair("raw UID",x=>x.Image(false,150.25,Flight.DriftReason,raw:n=>n.parts[0].fields["uid"][0]="6"));
        ThenPair("missing part",x=>x.Image(false,150.25,Flight.DriftReason,built:p=>p.protoPartSnapshots.RemoveAt(1)));
        ThenPair("local ID alias",x=>x.Image(false,150.25,Flight.DriftReason,built:p=>p.protoPartSnapshots[0].persistentId=2006));
        Refuse("child alias before drift",x=>{
            x.Image(true,150.05,Flight.Secondary,100000);
            x.Image(false,150.25,Flight.DriftReason,100005);x.Parent();
        });
        Refuse("child alias after canonical parent",x=>{
            x.Image(false,150.25,Flight.DriftReason,100005);x.Parent();
            x.Image(true,150.05,Flight.Secondary,100000);
        });
        Refuse("remap reassigned within parent",x=>{
            x.Child();x.Image(false,150.25,Flight.DriftReason,100000);
            x.Image(false,150.55,Flight.Primary,100001);
        });
    }

    private static void ControlCases()
    {
        const string yes="Controle do estágio confirmado.";
        const string no="Controle não confirmado. Confira quem assumiu o estágio.";
        Flight Claim()
        {
            var f=new Flight();
            f.Split();
            f.Pair();
            Planetarium.ut=153;
            FlightChannel.owned=false;
            Check(f.seat.Take(f.b.id) && f.seat.Waiting,"wait for local permissions");
            return f;
        }
        void GrantControl()
        {
            FlightChannel.owned=true;
            LockSystem.LockQuery.taken=true;
            LockSystem.LockQuery.control="B";
        }
        var f=Claim();
        LockSystem.LockQuery.update="B";
        Check(f.seat.Tick(21)==null && f.seat.Waiting,"update arrived before control");
        GrantControl();
        Check(f.seat.Tick(22)==yes && !f.seat.Waiting,"confirmed after control");
        Check(f.seat.Tick(23)==null,"no repeated confirmation");

        f=Claim();
        GrantControl();
        Check(f.seat.Tick(21)==null && f.seat.Waiting,"pending update");
        LockSystem.LockQuery.update="B";
        FlightChannel.owned=false;
        Check(f.seat.Tick(22)==null && f.seat.Waiting,"still spectating");
        FlightChannel.owned=true;
        Check(f.seat.Tick(23)==yes && !f.seat.Waiting,"spectator transition");

        f=Claim();
        LockSystem.LockQuery.control="C";
        LockSystem.LockQuery.taken=true;
        Check(f.seat.Tick(21)==no && !f.seat.Waiting,"another pilot won");
        f=Claim();
        GrantControl();
        Check(f.seat.Tick(26)==no && !f.seat.Waiting,"update timed out");
        f=Claim();
        GrantControl();
        LockSystem.LockQuery.update="B";
        ClockClient.Current.Session++;
        Check(f.seat.Tick(21)==no && !f.seat.Waiting,"session changed");
        f=Claim();
        GrantControl();
        LockSystem.LockQuery.update="B";
        ClockClient.HasClock=false;
        Check(f.seat.Tick(21)==no && !f.seat.Waiting,"clock missing");
        f=Claim();
        GrantControl();
        LockSystem.LockQuery.update="B";
        Check(f.seat.Tick(26)==no && !f.seat.Waiting,"late dual grant");
    }

    public static int Main()
    {
        foreach(var stage in new[]{new[]{"True"},new[]{"False"},new[]{"False","False"},
            new[]{"bad"},Array.Empty<string>()})
        {
            var split=new Flight();
            split.Split();
            split.lower.protoPartSnapshots[0].modules[0].moduleValues.staging=stage;
            split.Pair();
            bool known=stage.Length==1 && bool.TryParse(stage[0],out _);
            Check(SpentDecoupler.TryApply(split.b,split.original) && !split.menu.active &&
                split.dec.isDecoupled && split.dec.stagingEnabled!=known,"stock staging witness");
            Check(split.b.currentStage==2 && !split.motor.ignited && split.motor.stagingEnabled &&
                split.secondary.stagingEnabled && !split.secondary.isDecoupled,"collateral stage change");
        }
        var partial=new Flight();
        partial.Split();partial.Pair();
        partial.dec.isDecoupled=true;
        partial.menu.active=false;
        Check(SpentDecoupler.TryApply(partial.b,partial.original) && !partial.dec.stagingEnabled,
            "spent menu with live staging");
        Success(5,12);
        Success(3,8);
        Success(2,2);
        Success(1,1);
        var f=new Flight();
        f.root.Modules.Add(new ModuleDecouple{part=f.root});
        Check(f.Begin()==null,"duplicate live module on same part");
        f=new Flight(); f.root.Modules.Clear();
        Check(f.Begin()==null,"missing decoupler");
        f=new Flight(); f.dec.isDecoupled=true;
        Check(f.Begin()==null,"spent event ignored");
        f=new Flight(); Check(f.Begin(148)==null && f.Begin(151)==null && f.Begin(double.NaN)==null,"bad event time");
        f=new Flight(); Check(SpentDecoupler.Begin(f.a,f.root,500,f.b.id,150)==null,"wrong event part");
        f=new Flight(); f.a.parts[1].flightID=f.root.flightID;
        Check(f.Begin()==null,"ambiguous original");
        f=new Flight(); f.a.parts[2].persistentId=f.root.persistentId;
        Check(f.Begin()==null,"ambiguous persistent ID");
        f=new Flight(); f.Pair();
        Check(!SpentDecoupler.TryApply(f.b,f.original),"protos alone cannot imply separation");
        Reject("missing pair",x=>{},false);
        Reject("missing parent",x=>x.Child(),false);
        DrainOrderCases();
        DriftCases();
        Reject("older parent",x=>{x.Child();x.Parent(150);},false);
        Reject("late stale child",x=>x.Child(149.80));
        Reject("old event",x=>{x.Child(149);x.Parent();},false);
        Reject("future proto",x=>{x.Child(151.2);x.Parent();},false);
        Reject("nonfinite proto",x=>{x.Child(double.NaN);x.Parent();},false);
        Reject("different origin",x=>{x.Child(150,false,"undock");x.Parent();},false);
        Reject("reload",x=>{x.Child(150,true);x.Parent();},false);
        Reject("wrong vessel",x=>{x.lower.vesselID=Guid.NewGuid();x.Pair();},false);
        Reject("wrong root",x=>{x.lower.rootIndex=1;x.Pair();},false);
        Reject("other flight id",x=>{x.lower.protoPartSnapshots[1].flightID=700;x.Pair();},false);
        Reject("missing upper part",x=>{x.upper.protoPartSnapshots.RemoveAt(0);x.Pair();},false);
        Reject("wrong persistent ID",x=>{x.lower.protoPartSnapshots[0].persistentId++;x.Pair();},false);
        Reject("root wire module absent",x=>{x.lower.protoPartSnapshots[0].modules.Clear();x.Pair();},false);
        Reject("duplicate wire module",x=>{var list=x.lower.protoPartSnapshots[0].modules;list.Add(list[0]);x.Pair();},false);
        Reject("false flag",x=>{x.lower.protoPartSnapshots[0].modules[0].moduleValues.values=new[]{"False"};x.Pair();},false);
        Reject("duplicate field",x=>{x.lower.protoPartSnapshots[0].modules[0].moduleValues.values=new[]{"True","True"};x.Pair();},false);
        Reject("session change",x=>ClockClient.Current.Session++);
        Reject("revision change",x=>ClockClient.Current.Revision++);
        Reject("paused",x=>ClockClient.Paused=true);
        Reject("different parent",x=>FlightKeys.Joined=Guid.NewGuid());
        Reject("expired",x=>Planetarium.ut=161);
        Reject("stale clock",x=>ClockClient.SecondsSinceFrame=2);
        Reject("other pilot",x=>LockSystem.LockQuery.taken=true);
        Reject("update changed",x=>LockSystem.LockQuery.secondary="C");
        Reject("authority briefly lost",x=>{LockSystem.LockQuery.control="C";SpentDecoupler.Expire();LockSystem.LockQuery.control="A";});
        Reject("new module instance",x=>x.root.Modules[0]=new ModuleDecouple{part=x.root});
        Reject("UID reused",x=>{var old=x.b.parts[1];x.b.parts[1]=new Part{flightID=old.flightID,persistentId=old.persistentId,vessel=x.b};});
        Reject("other fleet overlaps",x=>{var v=new Vessel();v.Add(2,true,0);FlightGlobals.Vessels.Add(v);});
        Reject("unloaded fleet overlaps",x=>FlightGlobals.Vessels.Add(new Vessel{loaded=false,protoVessel=x.lower}));
        Reject("different preflight",x=>x.original.Remove(2));
        Reject("menu entry missing",x=>x.dec.Events.Clear());
        Reject("duplicate menu",x=>x.dec.Events.Add(x.menu));
        Reject("wrong owner menu",x=>x.menu.listParent=null);
        Reject("cleared",x=>SpentDecoupler.Clear());
        f=new Flight(); f.Split(); f.Pair();
        Check(SpentDecoupler.TryApply(f.b,f.original),"fresh proof");
        Check(!f.motor.ignited && f.b.ctrlState.mainThrottle==1 && f.b.currentStage==2,"no side effects");
        Check(!SpentDecoupler.TryApply(f.b,f.original),"consumed proof");
        ReceiptCases();
        ControlCases();
        OriginCases();
        Console.WriteLine("PASS declarative spent decoupler, four partitions, "+checks+" checks");
        return 0;
    }
}
