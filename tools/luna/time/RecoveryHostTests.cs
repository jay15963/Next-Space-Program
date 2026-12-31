using System;
using System.Linq;
using Server.Client;
using Server.System;
using LmpCommon.Message.Interface;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private static Wire.Frame Latest(ClientStructure c)
        {
            var m=c.Received.Last(x=>x.ModName==Wire.Channel);
            Require(m.Reliable && !m.Relay,"unreliable list");
            return Wire.Frame.Parse(m.Data,m.NumBytes);
        }

        private Wire.Recovery[] CheckDeliveries(ClientStructure c)
        {
            var r=c.Received.Where(x=>x.ModName==Wire.Recovery.Channel)
                .Select(m=>Wire.Recovery.Parse(m.Data,m.NumBytes)).ToArray();
            var frame=Latest(c);
            Require(!c.Received.Any(m=>m.ModName==FuelState.Channel) &&
                r.Length==frame.Losses.Count(x=>x.HasSample) &&
                r.Select(x=>x.State.Transfer).Distinct().Count()==r.Length &&
                r.All(x=>x.Matches(frame) && x.Session==seats[c].Session &&
                    x.State.Encode().SequenceEqual(pausedLosses[x.State.Transfer].Read().Encode())),
                "delivery not bound to manifest and recipient");
            foreach(var m in c.Received.Where(x=>x.ModName==Wire.Recovery.Channel))
            {
                var state=Wire.Recovery.Parse(m.Data,m.NumBytes);
                var prev=c.Received.TakeWhile(x=>!ReferenceEquals(x,m)).Last(x=>x.ModName==Wire.Channel);
                Require(m.Reliable && !m.Relay && state.Matches(Wire.Frame.Parse(prev.Data,prev.NumBytes)),
                    "delivery before its manifest");
            }
            return r;
        }

        private static ClockPlugin StartHarness(string dir,string name)
        {
            var path=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir,name));
            LockSystem.LockQuery.Owners.Clear();
            LockSystem.LockQuery.NoUpdate.Clear();
            return new ClockPlugin{clock=new UniverseClock(path.FullName,100,Now)};
        }

        private ClientStructure Connect(string name,Guid vessel)
        {
            var p=Pilot(name);
            OnClientAuthenticated(p);
            if(vessel!=Guid.Empty)LockSystem.LockQuery.Owners[vessel]=name;
            Send(p,1,clock.Revision,0,vessel);
            return p;
        }

        private TestMessage Pulse(ClientStructure p,Guid vessel,long ready=0,long? notice=null)
        {
            var s=seats[p];
            var packet=new Wire.Command{Session=s.Session,Seq=s.Ack+1,Rate=0,Reason=0,
                Revision=clock.Revision,Alarm=double.PositiveInfinity,Vessel=vessel,
                Warning=notice??warning,ReadyTransfer=ready};
            return new TestMessage(Wire.Channel,packet.Encode());
        }

        private TestMessage Click(ClientStructure p,long incident,long notice,Guid focus=default(Guid))
        {
            var s=seats[p];
            var packet=new Wire.Command{Session=s.Session,Seq=s.Ack+1,Rate=1,Reason=Wire.Resume,
                Revision=incident,Alarm=double.PositiveInfinity,Warning=notice,Vessel=focus};
            return new TestMessage(Wire.Channel,packet.Encode());
        }

        private static void Distribution(string dir)
        {
            var h=StartHarness(dir,"distribution");
            var owners=LockSystem.LockQuery.Owners;
            Guid u=Guid.NewGuid(),v=Guid.NewGuid(),w=Guid.NewGuid();
            var a=h.Connect("A",w);var b=h.Connect("B",u);var c=h.Connect("C",v);
            Feed(h,a,w,31,10);Feed(h,b,u,41,10);Feed(h,c,v,51,10);
            h.OnClientDisconnect(b);owners.Remove(u);
            double ut=h.clock.Ut;
            var stage1=Latest(a);
            var uDelivery=h.CheckDeliveries(a).Single();
            Require(stage1.Total==1 && uDelivery.State.Vessel==u && h.pauseSources.ContainsKey(w) &&
                h.pauseSources.ContainsKey(v) && stage1.Find(w)==null && stage1.Find(v)==null,
                "active pilot exposed by first loss");
            h.OnClientDisconnect(c);owners.Remove(v);
            var stage2=Latest(a);
            long incident=stage2.Incident,warning=stage2.Warning;
            var ux=stage2.Find(u);var vx=stage2.Find(v);
            Require(incident>stage1.Incident && warning>stage1.Warning && stage2.Total==2 &&
                stage2.Find(w)==null && h.pauseSources.ContainsKey(w) && ux.Transfer==stage1.Incident &&
                vx.Transfer==incident && ux.HasLanding && vx.HasLanding &&
                ux.SourceSeq==vx.SourceSeq && ux.SourceSession!=vx.SourceSession &&
                !ux.Returned && !vx.Returned && !ux.Ready && !vx.Ready,"wrong lost ships");
            Require(h.CheckDeliveries(a).Length==2,"wrong incremental deliveries");

            var c2=Pilot("C");
            h.OnClientAuthenticated(c2);
            var forged=h.Pulse(c2,v);
            var old=new TestMessage("NSP.Clock.2",new byte[57]);
            var fakeRecovery=new TestMessage(Wire.Recovery.Channel,uDelivery.Encode());
            h.OnMessageReceived(c2,old);
            h.OnMessageReceived(c2,fakeRecovery);
            h.OnMessageReceived(c,forged); // prior transport with matching endpoint
            h.OnMessageReceived(c2,h.Click(c2,incident,warning));
            h.OnMessageReceived(c2,h.Pulse(c2,v,vx.Transfer));
            var wrong=new Wire.Command{Session=h.seats[c2].Session-1,Seq=1,Rate=0,Reason=0,
                Revision=h.clock.Revision,Alarm=double.PositiveInfinity,Vessel=v};
            h.OnMessageReceived(c2,new TestMessage(Wire.Channel,wrong.Encode()));
            c2.Authenticated=false;
            h.OnMessageReceived(c2,forged);
            c2.Authenticated=true;
            var relayed=h.Pulse(c2,v);
            ((LmpCommon.Message.Data.ModMsgData)relayed.Data).Relay=true;
            h.OnMessageReceived(c2,relayed);
            var unreliable=h.Pulse(c2,v);
            ((LmpCommon.Message.Data.ModMsgData)unreliable.Data).Reliable=false;
            h.OnMessageReceived(c2,unreliable);
            Require(old.Handled && fakeRecovery.Handled && !h.seats[c2].Linked &&
                h.seats[c2].Ack==0 && h.clock.Paused &&
                !c2.Received.Any(x=>x.ModName==Wire.Recovery.Channel),"invalid session admitted");

            owners[v]="C";
            h.OnMessageReceived(c2,h.Pulse(c2,v));
            var deliveries=h.CheckDeliveries(c2);
            Require(deliveries.Length==2 && Latest(c2).Find(v).Returned &&
                !Latest(c2).Find(u).Returned && !deliveries[0].Matches(Latest(a)),
                "wrong per-connection binding or return");
            h.OnMessageReceived(c2,h.Pulse(c2,v,ux.Transfer));
            Require(h.seats[c2].ReadyTransfer==0,"wrong proof accepted");
            LockSystem.LockQuery.NoUpdate.Add(v);
            h.OnMessageReceived(c2,h.Pulse(c2,v,vx.Transfer));
            Require(h.seats[c2].ReadyTransfer==0,"single lock accepted");
            LockSystem.LockQuery.NoUpdate.Remove(v);
            h.OnMessageReceived(c2,h.Pulse(c2,v,vx.Transfer));
            Require(Latest(a).Find(v).Ready && !Latest(a).Find(u).Ready,"first recovery failed");
            var b2=h.Connect("B",u);
            h.OnMessageReceived(b2,h.Pulse(b2,u,ux.Transfer));
            var both=Latest(a);
            Require(both.Incident==incident && both.Warning==warning &&
                both.Losses.All(x=>x.Ready && x.Returned) && h.clock.Ut==ut,
                "reverse recovery did not converge");
            for(int i=0;i<4;i++){
                h.OnMessageReceived(b2,h.Pulse(b2,u,ux.Transfer));
                h.OnMessageReceived(c2,h.Pulse(c2,v,vx.Transfer));
                h.Publish(Now);
            }
            foreach(var p in new[]{a,b2,c2})Require(h.CheckDeliveries(p).Length==2,"duplicate delivery");
            var clickA=h.Click(a,incident,warning);
            var clickB=h.Click(b2,incident,warning);
            h.OnMessageReceived(b2,clickB);
            long resumed=h.clock.Revision;
            h.OnMessageReceived(a,clickA);
            Require(!h.clock.Paused && h.clock.Rate==1 && h.clock.Ut==ut &&
                h.clock.Revision==resumed && Latest(a).Warning==0 &&
                Latest(a).Losses.Length==0 && !uDelivery.Matches(Latest(a)),"multiple resumes");
            GuardClean(h);
            Console.WriteLine("PASS v3 session, active sources, duplicate suppression, reverse order and two clicks");
        }
        private static void WarningCases(string dir,string mode)
        {
            var h=StartHarness(dir,mode);
            Guid id=Guid.NewGuid();
            var a=h.Connect("A",Guid.Empty);var b=h.Connect("B",id);
            Feed(h,b,id,35,7);
            h.OnClientDisconnect(b);
            LockSystem.LockQuery.Owners.Remove(id);
            long incident=h.clock.EmergencyId;
            double ut=h.clock.Ut;
            var b2=h.Connect("B",id);
            h.OnMessageReceived(b2,h.Pulse(b2,id,incident));
            var alert=Latest(a);
            Require(alert.Find(id).Ready,"readiness setup "+mode);
            var click=h.Click(a,incident,alert.Warning);
            var delayed=h.Pulse(b2,id,incident);
            if(mode=="expiry"){
                double deadline=h.seats[b2].ReadyUntil;
                Require(Math.Abs(deadline-h.seats[b2].LastSeen-2)<1e-6,"wrong readiness lifetime");
                h.Publish(deadline-.001);
                Require(Latest(a).Find(id).Ready,"readiness expired early");
                h.Publish(deadline);
            }
            if(mode=="expiry-at-resume")h.seats[b2].ReadyUntil=Now-.001;
            if(mode=="update-lost")LockSystem.LockQuery.NoUpdate.Add(id);
            if(mode=="control-lost")LockSystem.LockQuery.Owners[id]="A";
            if(mode=="focus-lost")h.OnMessageReceived(b2,h.Pulse(b2,Guid.Empty));
            if(mode=="disconnect" || mode=="disconnect-unready"){
                if(mode=="disconnect-unready") {
                    h.OnMessageReceived(b2,h.Pulse(b2,id));
                    alert=Latest(a);
                    Require(!alert.Find(id).Ready,"unready setup");
                    click=h.Click(a,incident,alert.Warning);
                }
                h.OnClientDisconnect(b2);
                LockSystem.LockQuery.Owners.Remove(id);
            }
            h.OnMessageReceived(a,click);
            var updated=Latest(a);
            Require(h.clock.Paused && h.clock.EmergencyId==incident && h.clock.Ut==ut &&
                updated.Warning>alert.Warning && updated.Total==1 &&
                updated.Find(id).HasSample && !updated.Find(id).Ready,
                "old warning resumed a changed recovery "+mode);
            h.OnMessageReceived(b2,delayed);
            h.Publish(Now);
            Require(!Latest(a).Find(id).Ready && h.CheckDeliveries(a).Length==1,
                "delayed proof revived stale readiness "+mode);
            h.OnMessageReceived(a,h.Click(a,incident,updated.Warning));
            Require(!h.clock.Paused && h.clock.Ut==ut && h.clock.Rate==1,"manual risk resume blocked "+mode);
            GuardClean(h);
            Console.WriteLine("PASS v3 invalidated warning "+mode);
        }

        private static void CapacityAndNoData(string dir)
        {
            var h=StartHarness(dir,"capacity");
            var a=h.Connect("A",Guid.Empty);
            var fleet=Enumerable.Range(1,10).Select(n=>Guid.NewGuid()).ToArray();
            var pilots=fleet.Select((id,n)=>h.Connect("P"+n,id)).ToArray();
            for(int n=0;n<pilots.Length;n++)if(n!=2)Feed(h,pilots[n],fleet[n],(uint)(50+n),4);
            for(int n=0;n<pilots.Length;n++){
                h.OnClientDisconnect(pilots[n]);
                LockSystem.LockQuery.Owners.Remove(fleet[n]);
            }
            var frame=Latest(a);
            Require(frame.Total==10 && frame.Losses.Length==8 && h.pausedLosses.Count==10 &&
                frame.Losses.Select(x=>x.Vessel).SequenceEqual(fleet.Take(8)) &&
                h.CheckDeliveries(a).Length==7 && !frame.Find(fleet[2]).HasSample &&
                h.pausedLosses.Values.Count(x=>x.HasSample)==9,"overflow or phantom balance");
            var replacement=h.Connect("Q",fleet[2]);
            h.OnMessageReceived(replacement,h.Pulse(replacement,fleet[2],frame.Find(fleet[2]).Transfer));
            Require(h.seats[replacement].ReadyTransfer==0 &&
                h.CheckDeliveries(replacement).Length==7,"ready without sample");
            var invisible=h.pausedLosses.Single(x=>x.Value.Pilot.Vessel==fleet[9]).Key;
            LockSystem.LockQuery.Owners[fleet[9]]="Q";
            h.OnMessageReceived(replacement,h.Pulse(replacement,fleet[9],invisible));
            Require(h.seats[replacement].ReadyTransfer==0,"unannounced readiness");
            h.OnMessageReceived(a,h.Click(a,frame.Incident,frame.Warning));
            GuardClean(h);
            Console.WriteLine("PASS v3 ten ships, eight shown, missing data, no unannounced proof");
            h=StartHarness(dir,"unidentified");
            a=h.Connect("A",Guid.Empty);
            var b=h.Connect("B",Guid.Empty);var c=h.Connect("C",Guid.Empty);
            h.OnClientDisconnect(b);h.OnClientDisconnect(c);
            var both=Latest(a);
            Require(both.Total==2 && both.Losses.All(x=>x.Vessel==Guid.Empty && !x.HasSample && !x.Ready)
                && h.CheckDeliveries(a).Length==0,"unidentified pilot hidden or assigned a ship");
            h.OnClientDisconnect(a);
            GuardClean(h);
            Console.WriteLine("PASS v3 two unidentified pilots and idle cleanup");
        }

        private static void Voluntary(string dir)
        {
            var h=StartHarness(dir,"voluntary");
            var id=Guid.NewGuid();
            var a=h.Connect("A",Guid.Empty);
            var b=h.Connect("B",id);
            h.Send(a,2,h.clock.Revision,0,id);
            var c=h.Connect("C",Guid.Empty);
            var f=Feed(h,b,id,61,1);
            f.Landing=null;f.Final=true;f.Seq++;
            h.OnMessageReceived(b,new TestMessage(FuelState.Channel,f.Encode()));
            h.Send(b,2,h.clock.Revision,Wire.Leaving,id);
            h.OnClientDisconnect(b);
            var m=a.Received.Single(x=>x.ModName==FuelState.Channel);
            var got=FuelState.Parse(m.Data,m.NumBytes,true);
            Require(got!=null && Batteries(got)=="61/61.125/100","accepted exit battery receipt");
            var check=new FuelState{Tanks=new[]{
                new FuelState.Tank{Part=22,Name="ElectricCharge",Amount=.375,Capacity=5},
                new FuelState.Tank{Part=10,Name="Oxidizer",Amount=2,Capacity=3},
                new FuelState.Tank{Part=7,Name="ElectricCharge",Amount=2.125,Capacity=12}}};
            Require(Batteries(check)=="7/2.125/12,22/0.375/5","battery receipt ordering");
            Require(got!=null && got.Transfer==-1 && got.Session==f.Session && got.Seq==f.Seq &&
                got.Total("ElectricCharge")==f.Total("ElectricCharge") &&
                !c.Received.Any(x=>x.ModName==FuelState.Channel) && Latest(a).Total==0 &&
                !h.clock.Paused && !a.Received.Any(x=>x.ModName==Wire.Recovery.Channel),
                "voluntary handoff crossed recovery channels");
            Console.WriteLine("PASS v3 voluntary transfer still uses the original tanks channel");
        }

        // Reproduce the second pause in flight 130. Transport survives a
        // watchdog timeout. No fresh session or lock acquisition should be
        // needed, but a cached command or mere presence is insufficient.
        private static void SameSession(string dir,string mode)
        {
            var h=StartHarness(dir,"same-session-"+mode);
            var u=Guid.NewGuid();
            var a=h.Connect("A",Guid.Empty);
            var b=h.Connect("B",u);
            var s=h.seats[b];
            if(mode!="empty"){
                var f=new FuelState{Session=s.Session,Seq=7,Revision=h.clock.Revision,
                    Vessel=u,Ut=h.clock.Ut,Tanks=new[]{new FuelState.Tank{
                        Name="LiquidFuel",Part=27,Amount=7,Capacity=21}}};
                h.OnMessageReceived(b,new TestMessage(FuelState.Channel,f.Encode()));
            }
            s.LastSeen=Now-2.01;
            h.OnUpdate();
            var alert=Latest(a);
            var x=alert.Find(u);
            Require(h.clock.Paused && s.Interrupted && alert.Incident>0 && x!=null &&
                !x.Ready && !x.Returned && x.HasSample==(mode!="empty"),"watchdog setup "+mode);
            long incident=alert.Incident;
            var ut=h.clock.Ut;
            h.OnMessageReceived(b,h.Pulse(b,u));
            h.Publish(Now);
            Require(Latest(a).Find(u).Returned && !Latest(a).Find(u).Ready &&
                s.Interrupted && h.clock.Ut==ut,"heartbeat alone was accepted "+mode);
            h.OnMessageReceived(b,h.Click(b,incident,alert.Warning));
            Require(h.clock.Paused && s.ReadyTransfer==0,"pilot reused a stale proof");
            if(mode=="repeat-unready"){
                var click=h.Click(a,incident,alert.Warning);
                h.OnClientDisconnect(b);
                h.OnMessageReceived(a,click);
                var changed=Latest(a);
                Require(h.clock.Paused && h.clock.Ut==ut && changed.Warning>alert.Warning &&
                    changed.Incident==incident && !changed.Find(u).Ready && h.CheckDeliveries(a).Length==1,
                    "old warning survived transport loss before proof");
                Console.WriteLine("PASS same-session timeout "+mode);
                return;
            }
            var early=h.Pulse(b,u,x.Transfer);
            if(mode=="update")LockSystem.LockQuery.NoUpdate.Add(u);
            if(mode=="control")LockSystem.LockQuery.Owners[u]="A";
            if(mode=="identity")b.UniqueIdentifier="different";
            if(mode=="delivery")s.Delivered.Clear();
            if(mode=="focus")early=h.Pulse(b,Guid.NewGuid(),x.Transfer);
            if(mode=="notice")early=h.Pulse(b,u,x.Transfer,alert.Warning+1);
            if(mode=="wrong-transfer")early=h.Pulse(b,u,x.Transfer-1);
            if(mode=="old-proof")h.OnMessageReceived(b,h.Pulse(b,u));
            if(mode=="source")s.ActiveVessel=Guid.NewGuid();
            h.OnMessageReceived(b,early);
            bool valid=mode=="pilot" || mode=="peer" || mode=="revoke" || mode=="repeat" || mode=="warning";
            h.Publish(Now);
            Require(s.Interrupted && h.clock.Paused && h.clock.Ut==ut &&
                s.ReadyTransfer==(valid?x.Transfer:0) && Latest(a).Find(u).Ready==valid,
                "watchdog proof mismatch "+mode);
            if(!valid){
                h.OnMessageReceived(b,h.Click(b,incident,alert.Warning));
                Require(h.clock.Paused,"unverified pilot resumed "+mode);
            }else if(mode=="revoke" || mode=="repeat"){
                var click=h.Click(a,incident,alert.Warning);
                if(mode=="revoke")LockSystem.LockQuery.NoUpdate.Add(u);
                else h.OnClientDisconnect(b);
                h.OnMessageReceived(a,click);
                var changed=Latest(a);
                Require(h.clock.Paused && h.clock.Ut==ut && changed.Warning>alert.Warning &&
                    changed.Incident==incident && !changed.Find(u).Ready && h.CheckDeliveries(a).Length==1,
                    "watchdog lost or duplicated frozen transfer "+mode);
            }else{
                var pilot=mode=="peer"?a:b;
                if(pilot==b){
                    foreach(var focus in new[]{Guid.Empty,Guid.NewGuid()}){
                        h.OnMessageReceived(b,h.Click(b,incident,alert.Warning,focus));
                        Require(h.clock.Paused && s.ReadyTransfer==x.Transfer,"stale pilot focus");
                    }
                }
                if(mode=="warning"){
                    h.Warn();
                    h.Publish(Now);
                    alert=Latest(a);
                    h.OnMessageReceived(b,h.Click(b,incident,alert.Warning,u));
                    Require(h.clock.Paused && h.clock.Ut==ut,"claim from old warning");
                    h.OnMessageReceived(b,h.Pulse(b,u,x.Transfer));
                }
                h.OnMessageReceived(pilot,h.Click(pilot,incident,alert.Warning,pilot==b?u:Guid.Empty));
                Require(!h.clock.Paused && !s.Interrupted && h.clock.Rate==1 && h.clock.Ut==ut,
                    "watchdog did not release on new proof "+mode);
                GuardClean(h);
                h.OnClientDisconnect(b);
                Require(h.clock.Paused && h.clock.EmergencyId>incident,
                    "immediate second disconnect ignored "+mode);
            }
            Console.WriteLine("PASS same-session timeout "+mode);
        }

        public static void CheckHostRecovery(string dir)
        {
            foreach(var mode in new[]{"empty","update","control","identity","delivery","focus","notice",
                "wrong-transfer","old-proof","source","pilot","peer","revoke","repeat","repeat-unready","warning"})SameSession(dir,mode);
            Distribution(dir);
            foreach(string mode in new[]{"expiry","expiry-at-resume","update-lost","control-lost",
                "focus-lost","disconnect","disconnect-unready"})WarningCases(dir,mode);
            CapacityAndNoData(dir);
            Voluntary(dir);
        }
    }
}
