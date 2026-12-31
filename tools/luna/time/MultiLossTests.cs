// Read-only host behavior test. Uses RepeatPluginTests' in-memory doubles.
// The original plugin, game clock and message serializers are compiled directly.
using System;
using System.Linq;
using System.Threading;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.System;

namespace Nsp.Time {
    public sealed partial class ClockPlugin {
        private static FuelState Feed(ClockPlugin h, ClientStructure p, Guid ship, uint part, long seq) {
            var f=new FuelState {
                Session=h.seats[p].Session, Seq=seq, Revision=h.clock.Revision, Ut=h.clock.Ut, Vessel=ship,
                Tanks=new[]{new FuelState.Tank{Part=part,Name="ElectricCharge",Capacity=100,Amount=part+.125}},
                Landing=new LandingState {Body=1, EnginePart=part+1, Ignited=true, Throttle=.58,
                   Alt=578, ComAlt=572, Hagl=513, Velocity=new[]{0d,-129d,0d},
                   Rotation=new[]{0d,0d,0d,1d}, Angular=new double[3]}
            };
            h.OnMessageReceived(p,new TestMessage(FuelState.Channel,f.Encode()));
            return f;
        }
        private static void GuardClean(ClockPlugin h) {
            Require(h.warning==0 && h.pausedLosses.Count==0 && h.pauseSources.Count==0 && h.frozen==null && h.missing==null &&
                h.pendingParts.Count==0 && h.seats.Values.All(s=>s.Delivered.Count==0 && s.Notice==0 && s.ReadyTransfer==0 && s.ReadyUntil==0 &&
                    s.PauseSource==Guid.Empty && s.PauseVessel==Guid.Empty && s.Fuel==null &&
                    s.FuelTime==0 && s.Input.Current==null && s.JoinedDuring==0 &&
                    !s.ControlledOther && !s.ReportedFlightDuringPause),"stale state after pause");
        }
        private static void Probe(string dir,string mode) {
            var h=new ClockPlugin{clock=new UniverseClock(dir,100,Now)};
            var a=Pilot("A"); var b=Pilot("B"); var c=Pilot("C");
            var u=Guid.NewGuid(); var v=Guid.NewGuid();
            var locks=LockSystem.LockQuery.Owners;
            locks.Clear(); locks[u]="B"; locks[v]="C";
            foreach(var p in new[]{a,b,c}) h.OnClientAuthenticated(p);
            h.Send(b,1,h.clock.Revision,0,u); h.Send(c,1,h.clock.Revision,0,mode.StartsWith("focus-")?Guid.NewGuid():v);
            h.Send(a,1,h.clock.Revision,0,Guid.Empty);
            var before=h.clock.Revision;
            var keys=new KeySample {Session=h.seats[a].Session, Seq=1, Focus=1, Revision=before,
                Stamp=DateTime.UtcNow.Ticks, Vessel=u, Keys=64};
            Require(h.seats[a].Input.Accept(keys,keys.Session,h.keyFloor,before,keys.Stamp,Now),"input setup");
            h.pendingParts.Add(1,new PartOrder());
            var source=Feed(h,b,u,42,41);
            if(mode!="no-C") Feed(h,c,v,52,51);
            if(mode=="focus-after")h.Send(c,2,h.clock.Revision,0,v);
            if(mode=="too-old")h.seats[c].Fuel.Ut-=7;
            if(mode=="future")h.seats[c].Fuel.Ut+=2;
            if(mode=="stale-at-start")h.seats[c].FuelTime-=7;
            if(mode=="unowned-at-start")locks.Remove(v);
            h.OnClientDisconnect(b); locks.Remove(u);
            var first=h.clock.EmergencyId; var at=h.clock.Ut;
            Require(h.pendingParts.Count==0 && h.seats[a].Input.Current==null,"live inputs survived pause");
            var bBytes=h.frozen.Encode();
            Require(first>0 && h.frozen.Vessel==u && h.frozen.Seq==41,"initial B sample lost");
            var present=h.pausedLosses[first].Read();
            Require(present.Session==source.Session && present.Seq==source.Seq &&
                present.Transfer==first && present.Encode().SequenceEqual(bBytes),"archived B differs from delivery");
            present.Tanks[0].Amount=0;
            Require(h.pausedLosses[first].Read().Encode().SequenceEqual(bBytes),"sample not immutable");
            if(mode=="unowned-at-start")locks[v]="C";
            var b2=Pilot("B");
            if(mode=="early-return")h.OnClientAuthenticated(b2);
            // Exercise a real wall delay with fresh C heartbeats. RecordFuel does
            // not accept any changes from the simulation after its first pause.
            for(int i=0;i<(mode=="slow"?16:1);i++){
                if(mode=="slow")Thread.Sleep(400);
                h.Send(c,i+2,h.clock.Revision,0,v);
                if(mode=="slow")h.Send(a,h.seats[a].Ack+1,h.clock.Revision,0,Guid.Empty);
            }
            if(mode!="no-C") {
                Feed(h,c,v,52,52);
                Require(h.seats[c].Fuel?.Seq==51,"paused sample overwritten");
            }
            if(mode=="lost-control")locks.Remove(v);
            if(mode=="mutate-seat")h.seats[c].Fuel.Tanks[0].Amount=1;
            h.OnClientDisconnect(c); locks.Remove(v);
            var second=h.clock.EmergencyId;
            Require(second>first && h.clock.Paused && h.clock.Ut==at && h.pausedLosses.Count==2,
                    "wrong generation or time");
            bool expect=mode!="no-C" && mode!="stale-at-start" && mode!="unowned-at-start" && mode!="lost-control" && mode!="too-old" && mode!="future";
            var ch=h.pausedLosses[second].Read();
            Require((ch!=null)==expect && (h.frozen!=null)==expect,"wrong sample status "+mode);
            if(expect)Require(ch.Transfer==second && ch.Vessel==v && ch.Seq==51 &&
                ch.Total("ElectricCharge")==52.125 && ch.Landing.EnginePart==53,"wrong C source");
            Require(h.pausedLosses[first].Read().Encode().SequenceEqual(bBytes),"second drop replaced B");
            if(mode=="empty"){
                h.OnClientDisconnect(a);GuardClean(h);
                h.OnClientAuthenticated(Pilot("D"));
                Require(h.clock.Rate==1 && h.clock.Ut==at,"empty world restart");
            }else if(mode=="stop"){
                h.OnServerStop();GuardClean(h);
                Require(h.clock==null,"host still active");
            }else{
                if(mode!="early-return")h.OnClientAuthenticated(b2);
                h.OnClientDisconnect(b); // old endpoint
                Require(h.seats.ContainsKey(b2),"new login evicted");
                locks[u]="B";
                h.Send(b2,1,h.clock.Revision,0,u);
                Require(!h.seats[b2].ControlledOther,"previous lost ship counted as foreign");
                if(mode=="switch"){
                    var other=Guid.NewGuid();
                    locks.Remove(u);locks[other]="B";
                    h.Send(b2,2,h.clock.Revision,0,other);
                    Require(h.seats[b2].ControlledOther,"another ship not recognized");
                    locks.Remove(other);
                    h.OnClientDisconnect(b2);
                    var third=h.clock.EmergencyId;
                    Require(third>second && h.pausedLosses.Count==3 && h.pausedLosses[third].Read()==null &&
                        h.pausedLosses[first].Read().Encode().SequenceEqual(bBytes) &&
                        h.pausedLosses[second].Read().Encode().SequenceEqual(ch.Encode()),"foreign loss hid another");
                    h.Send(a,2,second,Wire.Resume,Guid.Empty);
                    Require(h.clock.Paused && h.clock.EmergencyId==third,"old resume ignored third loss");
                    h.Send(a,3,third,Wire.Resume,Guid.Empty);
                    Require(!h.clock.Paused && h.clock.Ut==at,"latest resume rejected");
                    GuardClean(h);
                    Console.WriteLine("PASS host retention "+mode);
                    return;
                }
                h.OnClientDisconnect(b2);locks.Remove(u);
                Require(h.clock.EmergencyId==second && h.pausedLosses.Count==2,"repeat B replaced C");
                var c2=Pilot("C");h.OnClientAuthenticated(c2);
                Require(!c2.Received.Any(m=>m.ModName==Wire.Recovery.Channel),"early C2 delivery");
                h.Send(c2,1,h.clock.Revision,0,Guid.Empty);
                var frames=h.CheckDeliveries(c2);
                Require(frames.Length==(expect?2:1) && frames[0].State.Encode().SequenceEqual(bBytes) &&
                    (!expect || frames[1].State.Encode().SequenceEqual(ch.Encode())),"incomplete recovery list");
                var lastSeen=h.seats[a].LastSeen;
                h.Send(a,h.seats[a].Ack+1,first,Wire.Resume,Guid.Empty);
                Require(h.clock.Paused && h.clock.EmergencyId==second && h.clock.Ut==at &&
                    h.seats[a].LastSeen==lastSeen && h.pausedLosses.Count==2 &&
                    h.pausedLosses[first].Read().Encode().SequenceEqual(bBytes),"old resume accepted or changed state");
                h.Send(a,h.seats[a].Ack+1,second,Wire.Resume,Guid.Empty);
                Require(!h.clock.Paused && h.clock.Rate==1 && h.clock.Ut==at,"current resume rejected");
                GuardClean(h);
                long resumed=h.clock.Revision;
                Require(h.keyFloor==resumed,"wrong revision floor");
                keys.Seq++;keys.Stamp=DateTime.UtcNow.Ticks;
                Require(!h.seats[a].Input.Accept(keys,keys.Session,h.keyFloor,resumed,keys.Stamp,Now),
                    "old input bypassed revision floor");
                keys.Seq--;keys.Revision=resumed;
                Require(!h.seats[a].Input.Accept(keys,keys.Session,h.keyFloor,resumed,keys.Stamp,Now),
                    "repeated input bypassed sequence floor");
                keys.Seq++;keys.Keys=0;
                Require(h.seats[a].Input.Accept(keys,keys.Session,h.keyFloor,resumed,keys.Stamp,Now),
                    "fresh input blocked after resume");
                h.Send(c2,2,second,Wire.Resume,Guid.Empty);
                Require(h.clock.Revision==resumed && h.seats[c2].ActiveVessel==Guid.Empty,"late resume had effects");
                // Old session and stale revision cannot repopulate the new world.
                locks[v]="C";
                h.Send(c2,3,resumed,0,v);
                var old=Feed(h,c2,v,52,62);
                var current=h.seats[c2].Fuel;
                var seen=h.seats[c2].LastSeen;
                var delayed=new Wire.Command {Session=h.seats[c2].Session,Seq=4,Revision=second,
                    Rate=0,Reason=0,Alarm=double.PositiveInfinity,Vessel=Guid.Empty};
                h.OnMessageReceived(c2,new TestMessage(Wire.Channel,delayed.Encode()));
                Require(h.seats[c2].LastSeen==seen && h.seats[c2].Fuel==current &&
                    h.seats[c2].ActiveVessel==v,"old heartbeat changed focus or presence");
                h.seats[c2].Fuel=null;
                old.Revision=before;old.Seq++;
                h.OnMessageReceived(c2,new TestMessage(FuelState.Channel,old.Encode()));
                Require(h.seats[c2].Fuel==null && h.seats[c2].LastFuel==62,"late pre-pause delivery applied");
                h.OnClientDisconnect(c2);
                Require(h.clock.EmergencyId>second && h.pausedLosses.Count==1 && h.frozen==null,
                    "new pause reused previous sample");
            }
            Console.WriteLine("PASS host retention "+mode);
        }
        private static void Takeover(string dir,string mode) {
            var h=new ClockPlugin{clock=new UniverseClock(dir,100,Now)};
            var a=Pilot("A");var b=Pilot("B");var c=Pilot("C");
            var u=Guid.NewGuid();var v=Guid.NewGuid();
            var locks=LockSystem.LockQuery.Owners;
            locks.Clear();locks[u]="B";locks[v]="C";
            foreach(var p in new[]{a,b,c})h.OnClientAuthenticated(p);
            h.Send(a,1,h.clock.Revision,0,Guid.Empty);
            h.Send(b,1,h.clock.Revision,0,u);h.Send(c,1,h.clock.Revision,0,v);
            Feed(h,b,u,41,91);
            bool noData=mode=="B-no-data";
            var vSource=noData?null:Feed(h,c,v,51,92).Encode();
            h.OnClientDisconnect(b);locks.Remove(u);
            var first=h.clock.EmergencyId;var ut=h.clock.Ut;
            var uBytes=h.pausedLosses[first].Read().Encode();
            bool early=mode.StartsWith("C1");
            bool takeV=mode.StartsWith("B");
            bool keep=mode.EndsWith("both");
            long before=first;
            byte[] vBytes=null;
            if(!early) {
                h.OnClientDisconnect(c);locks.Remove(v);
                before=h.clock.EmergencyId;
                vBytes=h.pausedLosses[before].Read()?.Encode();
                Require(before>first && (vBytes==null)==noData,"incorrect V freeze");
            }
            string name=takeV?"B":"C";
            Guid focused=takeV?v:u;
            var agent=early?c:Pilot(name);
            if(!early)h.OnClientAuthenticated(agent);
            locks[focused]=name;
            if(keep)locks[takeV?u:v]=name;
            else if(early)locks.Remove(v);
            h.Send(agent,early?2:1,h.clock.Revision,0,focused);
            h.OnClientDisconnect(agent);
            var latest=h.clock.EmergencyId;
            Require(latest>before && h.clock.Paused && h.clock.Ut==ut &&
                h.vessel==focused && h.missing.Name==name,"wrong warning after takeover "+mode);
            Require(h.pausedLosses.Count==(early && !keep?1:2) &&
                h.pausedLosses.Values.Select(x=>x.Pilot.Vessel).Distinct().Count()==h.pausedLosses.Count,
                "duplicate vessel after takeover "+mode);
            Require(h.pausedLosses[first].Read().Encode().SequenceEqual(uBytes),"U changed after takeover");
            if(vBytes!=null)Require(h.pausedLosses[before].Read().Encode().SequenceEqual(vBytes),
                "V changed after takeover");
            if(early && keep)Require(h.pausedLosses.Values.Single(x=>x.Pilot.Vessel==v).Read()?.Seq==92,
                "V not archived when also holding U");
            if(early && !keep)Require(h.pauseSources.Count==1 && h.pauseSources[v].SequenceEqual(vSource) &&
                h.frozen.Vessel==u && h.frozen.Seq==91,"orphaned V not reserved separately");
            var entry=h.pausedLosses.Values.Single(x=>x.Pilot.Vessel==focused);
            Require(entry.Pilot.Name==name && entry.Claimed==latest &&
                entry.HasSample==!noData && (h.frozen==null)==noData,"wrong latest pilot or missing data");
            if(!noData){
                var expected=entry.Read();
                Require(h.frozen.Encode().SequenceEqual(expected.Encode()),"stable transfer changed source");
                Require(h.frozen.Session!=(takeV?h.pausedLosses[first].Read().Session:
                    (vBytes==null?0:h.pausedLosses[before].Read().Session)),"wrong pilot source");
            }
            foreach(var ship in locks.Keys.ToArray())locks.Remove(ship);
            var next=Pilot(name);
            h.OnClientAuthenticated(next);
            Require(!next.Received.Any(m=>m.ModName==Wire.Recovery.Channel),"early takeover delivery");
            h.Send(next,1,h.clock.Revision,0,Guid.Empty);
            var delivered=h.CheckDeliveries(next);
            Require(delivered.Length==h.pausedLosses.Values.Count(x=>x.HasSample) &&
                (noData || delivered.Any(d=>d.State.Encode().SequenceEqual(h.frozen.Encode()))),"missing takeover delivery");
            locks[focused]=name;
            if(keep)locks[takeV?u:v]=name;
            h.Send(next,2,h.clock.Revision,0,focused);
            h.OnClientDisconnect(next);
            Require(h.clock.EmergencyId==latest,"repeated recovery changed generation");
            if(mode=="C1-U-recover"){
                locks.Clear();
                var d=Pilot("D");h.OnClientAuthenticated(d);
                h.Send(d,1,h.clock.Revision,0,Guid.Empty);
                var offer=h.CheckDeliveries(d);
                Require(offer.Length==1 && offer[0].State.Encode().SequenceEqual(h.frozen.Encode()) &&
                    h.frozen.Vessel==u,"reserved V delivered before authorization");
                locks[v]="D";
                h.Send(d,2,h.clock.Revision,0,v);
                h.OnClientDisconnect(d);
                before=latest;
                latest=h.clock.EmergencyId;
                var expected=FuelState.Parse(vSource,vSource.Length,false);
                Require(latest>before && h.clock.Ut==ut && h.frozen!=null &&
                    h.missing.Name=="D" && h.vessel==v && h.pausedLosses.Count==2 &&
                    h.pauseSources.Count==0,"lost previously abandoned V");
                expected.Transfer=latest;
                expected.Released=h.frozen.Released;
                Require(h.frozen.Encode().SequenceEqual(expected.Encode()) &&
                    h.pausedLosses[first].Read().Encode().SequenceEqual(uBytes),
                    "changed V source or overwrote U on recovery");
            }
            h.Send(a,2,before,Wire.Resume,Guid.Empty);
            Require(h.clock.Paused && h.clock.EmergencyId==latest && h.clock.Ut==ut,"old click resumed takeover");
            h.Send(a,3,latest,Wire.Resume,Guid.Empty);
            Require(!h.clock.Paused && h.clock.Ut==ut,"current click did not resume takeover");
            GuardClean(h);
            Console.WriteLine("PASS pilot takeover "+mode);
        }
        private static void PromoteSource(string dir) {
            var h=new ClockPlugin{clock=new UniverseClock(dir,100,Now)};
            var a=Pilot("A");var b=Pilot("B");var c=Pilot("C");
            var u=Guid.NewGuid();var v=Guid.NewGuid();
            var locks=LockSystem.LockQuery.Owners;
            locks.Clear();locks[u]="B";locks[v]="C";
            foreach(var p in new[]{a,b,c})h.OnClientAuthenticated(p);
            h.Send(a,1,h.clock.Revision,0,Guid.Empty);
            h.Send(b,1,h.clock.Revision,0,u);h.Send(c,1,h.clock.Revision,0,v);
            Feed(h,b,u,41,91);
            var source=Feed(h,c,v,51,92);
            h.OnClientDisconnect(b);locks.Remove(u);
            var first=h.clock.EmergencyId;var ut=h.clock.Ut;
            var uBytes=h.pausedLosses[first].Read().Encode();
            // The common lock double aliases update to control. Supply an
            // empty control enumeration explicitly to model update-only V.
            h.clock.Emergency(Now);
            h.FreezeLosses(c,h.seats[c],new Guid[0],Now);
            h.Warn();
            h.seats[c].Interrupted=true;
            h.OnClientDisconnect(c);locks.Remove(v);
            long warning=h.clock.EmergencyId;
            Require(warning>first && h.vessel==v && h.frozen==null && !h.pausedLosses[warning].HasSample &&
                h.pauseSources[v].SequenceEqual(source.Encode()),"update-only lock released V");
            var c2=Pilot("C");h.OnClientAuthenticated(c2);
            Require(!c2.Received.Any(m=>m.ModName==Wire.Recovery.Channel),"reserved V released at login");
            locks[v]="C";
            h.Send(c2,1,h.clock.Revision,0,v);
            h.OnClientDisconnect(c2);
            var latest=h.clock.EmergencyId;
            Require(latest>warning && h.clock.Ut==ut && h.frozen!=null && h.pausedLosses.Count==2 &&
                h.pausedLosses[warning].HasSample && !h.pauseSources.ContainsKey(v),
                "real control did not promote V");
            source.Transfer=warning;
            source.Released=h.frozen.Released;
            Require(h.pausedLosses[warning].Read().Encode().SequenceEqual(source.Encode()) &&
                h.pausedLosses[first].Read().Encode().SequenceEqual(uBytes),"source changed during promotion");
            Require(h.frozen.Encode().SequenceEqual(source.Encode()),"wrong stable transfer after promotion");
            h.Send(a,2,warning,Wire.Resume,Guid.Empty);
            Require(h.clock.Paused && h.clock.EmergencyId==latest,"update-only warning resumed world");
            h.Send(a,3,latest,Wire.Resume,Guid.Empty);
            Require(!h.clock.Paused && h.clock.Ut==ut,"wrong post-promotion resume");
            GuardClean(h);
            Console.WriteLine("PASS pilot takeover update-only promotion");
        }
        public static void CheckPauseGroup(string dir) {
            PromoteSource(System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir,"promote")).FullName);
            foreach(var mode in new[]{"fast","no-C","stale-at-start","unowned-at-start","lost-control",
                "mutate-seat","early-return","empty","stop","switch","too-old","future","focus-before","focus-after","slow"}){
                var path=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir,mode));
                Probe(path.FullName,mode);
            }
            foreach(var mode in new[]{"B-V","B-both","B-no-data","C1-U","C1-U-recover","C1-both","C2-U","C2-both"}){
                var path=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir,mode));
                Takeover(path.FullName,mode);
            }
        }
    }
}
