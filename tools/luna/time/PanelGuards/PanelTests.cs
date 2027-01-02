// Exercise the real panel and its Unity button callbacks with an in-memory
// active vessel, deterministic clocks and no game or listening process.
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using LmpClient.Systems.Lock;
using Wire = global::Nsp.Time.Wire;
using FuelState = global::Nsp.Time.FuelState;
using LandingState = global::Nsp.Time.LandingState;

namespace LmpClient.Nsp
{
    public static class PanelTests
    {
        private static Vessel u,v;
        private static Wire.Frame paused;
        private static readonly BindingFlags fields=BindingFlags.NonPublic|BindingFlags.Instance;
        private static object Panel=>typeof(EmergencyPanel).GetField("panel",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        private static T Get<T>(string name)=>(T)typeof(EmergencyPanel).GetField(name,fields).GetValue(Panel);
        private static void Call(string name)=>typeof(EmergencyPanel).GetMethod(name,fields).Invoke(Panel,null);
        private static void Require(bool ok,string why){if(!ok)throw new Exception(why);}
        private static Wire.Loss Lost(Vessel ship,long transfer,string name)
        {
            var loss=new Wire.Loss {Vessel=ship.id,Transfer=transfer,SourceSession=100+transfer,
                SourceSeq=52,HasSample=true,HasLanding=true,Missing=name};
            FuelTransfer.Samples[ship.id]=new FuelState{Vessel=ship.id,Session=loss.SourceSession,
                Seq=52,Transfer=transfer,Landing=new LandingState{Ignited=true,Throttle=transfer==7?.58:.4}};
            return loss;
        }
        private static void Show(long alert=3)
        {
            var f=new Wire.Frame{Session=30,Serial=alert,Revision=15,Ut=201.25,
                Incident=11,Warning=alert,Total=2,Players=3,Rate=0,LastStop=double.NaN,
                Ticks=LunaNetworkTime.UtcNow.Ticks,Alarm=double.PositiveInfinity,
                Losses=new[]{Lost(u,7,"B"),Lost(v,11,"C")}};
            var bytes=f.Encode();
            paused=Wire.Frame.Parse(bytes,bytes.Length);
            ClockClient.frame=FuelTransfer.last=paused;
            ClockClient.LastPauseUt=paused.Ut;
            EmergencyPanel.Show(paused);
        }
        private static void Start(bool claim=true)
        {
            Require(!EmergencyPanel.Visible && InputLockManager.Blocks.Count==0,"leaked panel");
            u=new Vessel();v=new Vessel();
            FuelTransfer.Samples.Clear();FuelTransfer.matched=true;
            LockSystem.LockQuery.Owners.Clear();LockSystem.LockQuery.Updates.Clear();
            LockSystem.LockQuery.Owners[u.id]="Guest";LockSystem.LockQuery.Owners[v.id]="Other";
            LockSystem.LockQuery.Updates.Add(u.id);
            LockSystem.Singleton.attempts=0;
            FlightGlobals.ActiveVessel=u;
            FlightGlobals.Fleet.Clear(); FlightGlobals.Fleet[u.id]=u; FlightGlobals.Fleet[v.id]=v;
            FlightGlobals.switches=0;FlightGlobals.maySwitch=true;
            Time.realtimeSinceStartup=1;
            SurfaceReplica.resets=0;SurfaceReplica.seen.Clear();
            LandingRecovery.ready=true;
            LandingRecovery.restores=LandingRecovery.orientations=0;
            LandingRecovery.restored=Guid.Empty;LandingRecovery.power=0;
            ClockClient.SecondsSinceFrame=0;ClockClient.resumes=0;
            LmpClient.VesselUtilities.VesselCommon.IsSpectating=false;
            LunaLog.warnings.Clear();
            Show();
            Require(!EmergencyPanel.OwnsRecovery(u.id,7) && ClockClient.Proof(u)==0,
                "automatic locks presented as ready");
            if(!claim)return;
            Click(1);
            Require(EmergencyPanel.OwnsRecovery(u.id,7) && ClockClient.Proof(u)==7 &&
                ClockClient.Proof(v)==0 && Get<bool>("enteredFlight"),"U not claimed");
        }
        private static void Draw(int button,EventType type)
        {
            GUI.labels.Clear();GUI.button=button;Event.current.rawType=type;
            Time.realtimeSinceStartup+=.01f;
            Call("OnGUI");
        }
        private static void Click(int button,bool update=true)
        {
            Draw(button,EventType.MouseDown);
            Draw(button,EventType.MouseUp);
            if(update)Call("Update");
        }
        private static void Release(bool restore,bool live=true,bool onV=false)
        {
            if(live)ClockClient.frame=new Wire.Frame{Session=paused.Session,Revision=paused.Revision+1,Rate=1};
            EmergencyPanel.Release();
            EmergencyPanel.Release();
            Require(!EmergencyPanel.Visible && Time.timeScale==1 && InputLockManager.Blocks.Count==0 &&
                SurfaceReplica.resets==1 && SurfaceReplica.seen.SequenceEqual(new[]{u.id,v.id}) &&
                !LunaLog.warnings.Any(x=>x.Contains("arrival failed")),"bad release, duplicates or caught exception");
            int expected=restore?1:0;
            var pilot=onV?v:u;
            var other=onV?u:v;
            Require(pilot.orbit.updates==expected && pilot.restarts==expected && other.orbit.updates==0 && other.restarts==0 &&
                LandingRecovery.restores==expected && LandingRecovery.orientations==expected &&
                (!restore || (LandingRecovery.restored==pilot.id && LandingRecovery.power==(onV?.4:.58))),
                "wrong vessel, restart count or power restoration");
        }
        private static void Occupied()
        {
            Start();
            Draw(0,EventType.Repaint);
            Require(GUI.labels.Count(s=>s.StartsWith("Controle detectado"))==2 &&
                !GUI.labels.Any(s=>s.StartsWith("Piloto pronto")),"wrong occupied indicator");
            Click(2);
            Require(Get<long>("confirmSwitch")==11 && Get<long>("pending")==0 &&
                ClockClient.Proof(u)==7 && FlightGlobals.switches==0,"V requested without confirmation");
            Click(2);
            Require(Get<string>("status").Contains("ocupado") && Get<long>("selection")==7 &&
                Get<long>("pending")==0 && !Get<bool>("switching") && Get<bool>("enteredFlight") &&
                FlightGlobals.ActiveVessel==u && FlightGlobals.switches==0 && LockSystem.Singleton.attempts==0 &&
                EmergencyPanel.OwnsRecovery(u.id,7) && ClockClient.Proof(u)==7 &&
                !EmergencyPanel.OwnsRecovery(v.id,11) && Time.timeScale==0,
                "occupied V consumed U, changed power or requested ownership");
            Show(4);
            Require(ClockClient.Proof(u)==7,"new warning discarded U");
            Click(3);
            Require(ClockClient.resumes==1 && GUI.labels.Contains("Retomar mesmo assim"),"risk click failed");
            Release(true);
            Console.WriteLine("PASS occupied V preserves U, confirmation, source, release and single throttle restore");
        }
        private static void Stale(string phase,string kind)
        {
            Start();
            Draw(3,EventType.MouseDown);
            if(phase=="queue")Draw(3,EventType.MouseUp);
            if(kind=="warning")Show(4);
            if(kind=="focus")FlightGlobals.ActiveVessel=v;
            if(kind=="expiry")Time.realtimeSinceStartup+=2.01f;
            if(kind=="control")LockSystem.LockQuery.Owners.Remove(u.id);
            if(kind=="update")LockSystem.LockQuery.Updates.Remove(u.id);
            if(phase=="press")Draw(3,EventType.MouseUp);
            Call("Update");
            Require(ClockClient.resumes==0 && Time.timeScale==0 &&
                Get<string>("status")?.Contains("clique de novo")==true,
                "stale click accepted or no warning "+phase+" "+kind);
            Click(3);
            Require(ClockClient.resumes==1,"fresh manual click blocked "+phase+" "+kind);
            Release(kind=="expiry" || kind=="warning");
            Console.WriteLine("PASS new confirmation after "+phase+" "+kind);
        }
        private static void Risk()
        {
            Start(false);
            LockSystem.LockQuery.Owners.Remove(u.id);LockSystem.LockQuery.Updates.Clear();
            Click(3);
            Require(GUI.labels.Contains("Retomar mesmo assim") && ClockClient.resumes==1 &&
                !EmergencyPanel.OwnsRecovery(u.id,7) && ClockClient.Proof(u)==0,"explicit risk resume unavailable");
            Release(false);
            Console.WriteLine("PASS voluntary risk resume without controls never restores an engine");
        }
        private static void UnsafeRelease(string kind)
        {
            Start();
            ClockClient.frame=new Wire.Frame{Session=paused.Session,Revision=paused.Revision+1,Rate=1};
            if(kind=="control")LockSystem.LockQuery.Owners.Remove(u.id);
            if(kind=="update")LockSystem.LockQuery.Updates.Remove(u.id);
            if(kind=="focus")FlightGlobals.ActiveVessel=v;
            if(kind=="session")ClockClient.frame.Session++;
            if(kind=="revision")ClockClient.frame.Revision--;
            if(kind=="ut")ClockClient.LastPauseUt++;
            if(kind=="altitude")u.orbit.predicted=0;
            if(kind=="dynamic")u.rootPart.isKinematic=false;
            if(kind=="missing")FuelTransfer.Samples.Remove(u.id);
            if(kind=="invalid")LandingRecovery.ready=false;
            if(kind=="spectating")LmpClient.VesselUtilities.VesselCommon.IsSpectating=true;
            if(kind=="live")u.packed=false;
            if(kind=="stale-pause")FuelTransfer.last=null;
            Release(false,false);
            Console.WriteLine("PASS no arrival mutation after "+kind);
        }
        private static void RejectedSwitch()
        {
            Start();
            LockSystem.LockQuery.Owners.Remove(v.id);FlightGlobals.maySwitch=false;
            Click(2);Click(2);
            Require(FlightGlobals.switches==1 && FlightGlobals.ActiveVessel==u &&
                ClockClient.Proof(u)==7 && LockSystem.Singleton.attempts==0,"failed focus lost U");
            Release(true);
            Start();
            LockSystem.LockQuery.Owners.Remove(v.id);
            Click(2);Click(2,false);
            ClockClient.SecondsSinceFrame=2.1;
            Call("Update");
            Require(FlightGlobals.switches==0 && LockSystem.Singleton.attempts==0 &&
                Get<long>("pending")==0,"expired command switched to V");
            ClockClient.SecondsSinceFrame=0;Release(true);
            Console.WriteLine("PASS refused focus and expired request leave U recoverable");
        }
        // Flight 130: the returning pilot loses heartbeat without a new
        // transport session. The panel must replace its earlier proof, even
        // though both locks and the live vessel still match.
        private static void SecondPauseInFlight()
        {
            Start(false);
            EmergencyPanel.Release(false);
            SurfaceReplica.resets=0;SurfaceReplica.seen.Clear();
            FuelTransfer.Samples.Clear();
            const long session=30;
            foreach (long incident in new long[]{7,12})
            {
                bool second=incident==12;
                u.packed=!second;
                var loss=new Wire.Loss {Vessel=u.id,Transfer=incident,SourceSession=second?session:29,
                    SourceSeq=second?7:11,HasSample=true,Returned=true,Missing="Guest"};
                var f=new Wire.Frame {Session=session,Serial=incident*100,Revision=incident+2,
                    Ut=second?182.598287:177.414231,Incident=incident,Warning=second?2:1,
                    Total=1,Players=2,Rate=0,LastStop=double.NaN,Ticks=LunaNetworkTime.UtcNow.Ticks,
                    Alarm=double.PositiveInfinity,Losses=new[]{loss}};
                var bytes=f.Encode();
                paused=Wire.Frame.Parse(bytes,bytes.Length);
                ClockClient.frame=FuelTransfer.last=paused;
                ClockClient.LastPauseUt=paused.Ut;
                EmergencyPanel.Show(paused);
                Call("Update");
                Require(Time.timeScale==0 && !EmergencyPanel.OwnsRecovery(u.id,7) &&
                    !EmergencyPanel.OwnsRecovery(u.id,12) && ClockClient.Proof(u)==0 &&
                    ClockClient.resumes==(second?1:0),"reused previous takeover or automatic resume");
                FuelTransfer.Samples[u.id]=new FuelState {Vessel=u.id,Session=loss.SourceSession,
                    Seq=loss.SourceSeq,Transfer=loss.Transfer};
                Require(ClockClient.Proof(u)==0,"resources and locks alone authorized the pilot");
                Click(1);
                Require(EmergencyPanel.OwnsRecovery(u.id,incident) && ClockClient.Proof(u)==incident &&
                    Get<bool>("enteredFlight")==!second && FlightGlobals.switches==0 &&
                    LockSystem.Singleton.attempts==0 && Time.timeScale==0,"same pilot failed explicit confirmation");
                paused.Losses[0].Ready=true;
                if(second)
                {
                    ClockClient.Resume(7,1);
                    Require(ClockClient.resumes==1 && Time.timeScale==0,"old confirmation resumed new incident");
                }
                Click(3);
                Require(ClockClient.resumes==(second?2:1) && Time.timeScale==0,"fresh confirmation did not wait for server");
                ClockClient.frame=new Wire.Frame{Session=session,Revision=paused.Revision+1,Rate=1};
                EmergencyPanel.Release();
                Require(!EmergencyPanel.Visible && Time.timeScale==1 &&
                    InputLockManager.Blocks.Count==0 && SurfaceReplica.resets==(second?2:1) &&
                    u.restarts==1 && u.orbit.updates==1 && LandingRecovery.restores==0 &&
                    LandingRecovery.orientations==0,"restart or burn applied to live vessel");
            }
            Console.WriteLine("PASS second in-flight pause on the same session requires new confirmation and never reloads physics");
        }

        private static void NoBurn()
        {
            Start(false);
            paused.Find(u.id).HasLanding=false;
            FuelTransfer.Samples[u.id].Landing=null;
            Draw(0,EventType.Repaint);
            Require(ClockClient.Proof(u)==0 && GUI.labels.Count(s=>s.StartsWith("Controle detectado"))==2 &&
                !GUI.labels.Any(s=>s.StartsWith("Piloto pronto")),"unclaimed non-burning ship advertised");
            FuelTransfer.matched=false;
            Click(1);
            Require(!EmergencyPanel.OwnsRecovery(u.id,7) && ClockClient.Proof(u)==0,"unmatched inventory accepted");
            Time.realtimeSinceStartup+=1;
            FuelTransfer.matched=true;
            Call("Update");
            Require(EmergencyPanel.OwnsRecovery(u.id,7) && ClockClient.Proof(u)==7,
                "explicit non-burning claim or proof failed");
            Draw(0,EventType.Repaint);
            Require(!GUI.labels.Any(s=>s.StartsWith("Piloto pronto")),"status became ready before host proof");
            paused.Find(u.id).Ready=true;
            Draw(0,EventType.Repaint);
            Require(GUI.labels.Count(s=>s.StartsWith("Piloto pronto"))==1 &&
                GUI.labels.Count(s=>s.StartsWith("Controle detectado"))==1,"server readiness not shown per ship");
            ClockClient.SecondsSinceFrame=2;
            Draw(0,EventType.Repaint);
            Require(ClockClient.Proof(u)==0 && !GUI.labels.Any(s=>s.StartsWith("Piloto pronto")),
                "expired status stayed green");
            ClockClient.SecondsSinceFrame=0;
            ClockClient.frame=new Wire.Frame{Session=paused.Session,Revision=paused.Revision+1,Rate=1};
            EmergencyPanel.Release();
            Require(LandingRecovery.restores==0 && LandingRecovery.orientations==0 &&
                SurfaceReplica.seen.Count==2 && InputLockManager.Blocks.Count==0,
                "non-burning release invented a burn or lost the second craft");
            Console.WriteLine("PASS non-burning ship requires takeover, reconciliation and host proof, no engine restored");
        }
        private static void SuspendedSwitch()
        {
            Start();
            LockSystem.LockQuery.Owners.Remove(v.id);
            Click(2);Click(2);
            Require(FlightGlobals.switches==1 && FlightGlobals.ActiveVessel==v &&
                LockSystem.Singleton.attempts==1 && Get<bool>("switching"),"expected a lock request");
            Time.realtimeSinceStartup+=1;
            ClockClient.SecondsSinceFrame=2.1;
            Call("Update");
            Require(LockSystem.Singleton.attempts==1,"expired warning issued another lock request");
            ClockClient.SecondsSinceFrame=0;
            LockSystem.LockQuery.Owners[v.id]="Guest";
            LockSystem.LockQuery.Owners.Remove(u.id);
            LockSystem.LockQuery.Updates.Add(v.id);
            Show(4);Call("Update");
            Require(!Get<bool>("switching") && Get<long>("pending")==0 &&
                ClockClient.Proof(v)==0 && Get<string>("status")?.Contains("clique de novo")==true,
                "new warning accepted automatic locks without another click");
            Click(2);
            Require(ClockClient.Proof(v)==11 && !EmergencyPanel.OwnsRecovery(u.id,7) &&
                EmergencyPanel.OwnsRecovery(v.id,11),"cannot explicitly reclaim V");
            Release(true,true,true);
            Console.WriteLine("PASS pending ownership suspended on expiry and confirmed anew after warning change");
        }
private static void MeridianCase(string kind)
        {
            Start(false);
            foreach (var loss in paused.Losses)
            {
                loss.HasLanding=false;
                FuelTransfer.Samples[loss.Vessel].Landing=null;
            }
            if(kind=="second-row")
            {
                var first=u;u=v;v=first;
                FlightGlobals.ActiveVessel=u;
                LockSystem.LockQuery.Owners[u.id]="Guest";LockSystem.LockQuery.Owners[v.id]="Other";
                LockSystem.LockQuery.Updates.Clear();LockSystem.LockQuery.Updates.Add(u.id);
            }
            Click(kind=="second-row"?2:1);
            Require(EmergencyPanel.OwnsRecovery(u.id,kind=="second-row"?11:7),"pilot not claimed");
            var own=paused.Find(u.id);
            var peer=paused.Find(v.id);
            own.Ready=peer.Ready=true;
            v.mainBody=u.mainBody;
            var b=u.mainBody;
            b.Radius=600000;
            bool wide=kind.StartsWith("wide-");
            u.altitude=wide ? 28599.34 : 25000;
            v.altitude=wide ? 29089.49 : 24800;
            if(kind=="wide-close")v.altitude=u.altitude+150;
            if(wide)b.rotationPeriod=21549.425;
            foreach(var vessel in new[]{u,v})
            {
                double r=b.Radius+vessel.altitude,theta=.00001;
                if(wide)
                {
                    // Round 123. An independent 2.743565 s clock correction
                    // at freeze explains a 503 m rotation at this radius.
                    theta=2*Math.PI*(kind=="wide-expired" ? 3.05 : 2.743565)/b.rotationPeriod;
                    if(kind=="wide-reverse")theta=-theta;
                    if(kind=="wide-disagree" && vessel==v)theta+=.0000005;
                    if(kind=="wide-no-shift" && vessel==v)theta=0;
                    if(kind=="wide-drift" && vessel==v)r+=7;
                }
                var p=new Vector3d(r*Math.Cos(theta),r*Math.Sin(theta),0);
                var velocity=new Vector3d(320*Math.Cos(theta),320*Math.Sin(theta),0);
                vessel.heightFromTerrain=vessel.altitude;
                vessel.rootPart.transform.position=vessel.vesselTransform.position=new Vector3d(r,0,0);
                vessel.orbit.linked=vessel;
                vessel.orbit.UpdateFromStateVectors(p,velocity,b,paused.Ut);
                vessel.CoMD=p.xzy;
                vessel.protoVessel=new ProtoVessel{vesselID=vessel.id,altitude=vessel.altitude,
                    orbitSnapShot=new Orbit{epoch=paused.Ut}};
            }
            LockSystem.LockQuery.Updates.Add(v.id);
            if(wide && kind!="wide-loss"){paused.Losses=new[]{own};paused.Total=1;}
            if(kind=="wide-epoch")v.protoVessel.orbitSnapShot.epoch-=.01;
            if(kind=="wide-update")LockSystem.LockQuery.Updates.Remove(v.id);
            if(kind=="wide-ambiguous")
            {
                var extra=new Vessel { mainBody=b, altitude=v.altitude };
                extra.orbit.UpdateFromStateVectors(v.orbit.pos.Value,v.orbit.vel,b,paused.Ut);
                extra.protoVessel=new ProtoVessel{vesselID=extra.id,altitude=extra.altitude,
                    orbitSnapShot=new Orbit{epoch=paused.Ut}};
                FlightGlobals.Fleet.Add(extra.id,extra);
                LockSystem.LockQuery.Owners[extra.id]="Third";LockSystem.LockQuery.Updates.Add(extra.id);
            }
            if(kind=="wide-rollback")u.orbit.reject=true;
            if(kind=="single" || kind=="truncated")
            {
                paused.Losses=new[]{own};paused.Total=kind=="single"?1:2;
            }
            if(kind=="risk")own.Ready=false;
            if(kind=="peer-risk")peer.Ready=false;
            if(kind=="landing")peer.HasLanding=true;
            if(kind=="epoch")v.protoVessel.orbitSnapShot.epoch-=1;
            if(kind=="update")LockSystem.LockQuery.Updates.Remove(v.id);
            if(kind=="spectating")LmpClient.VesselUtilities.VesselCommon.IsSpectating=true;
            if(kind=="no-data")own.HasSample=false;
            if(kind=="dynamic")u.rootPart.isKinematic=false;
            if(kind=="bad-center")u.CoMD.x+=2;
            if(kind=="rollback")u.orbit.reject=true;
            if(kind=="no-anchor")b.broken=true;
            if(kind=="expired")ClockClient.LastPauseUt+=1;
            var p0=u.orbit.pos.Value;
            var v0=u.orbit.vel;
            ClockClient.frame=new Wire.Frame{Session=paused.Session,Revision=paused.Revision+1,Rate=1};
            EmergencyPanel.Release();
            bool rotate=kind=="pair" || kind=="single" || kind=="second-row" ||
                kind=="wide-forward" || kind=="wide-reverse";
            Require(SurfaceReplica.resets==1 && SurfaceReplica.seen.Count==paused.Losses.Length &&
                SurfaceReplica.pilot==(rotate?u.id:Guid.Empty) &&
                SurfaceReplica.peer==(rotate?v.id:Guid.Empty),"wrong confirmation or reset order "+kind);
            Require(v.orbit.updates==0 && LandingRecovery.restores==0 && LandingRecovery.orientations==0,
                "modified peer or started an engine "+kind);
            Require(rotate?Math.Abs(u.orbit.pos.Value.y)<.00001 && Math.Abs(u.orbit.vel.y)<.00001 &&
                  Math.Abs(u.CoMD.z)<.00001 :
                (u.orbit.pos.Value-p0).magnitude<.00001 && (u.orbit.vel-v0).magnitude<.00001,
                "unsafe vectors "+kind);
            if(kind=="rollback" || kind=="wide-rollback")
                Require(u.orbit.updates==3,"failed correction did not roll back");
            if(kind=="no-anchor") Require(u.restarts==1 && u.orbit.updates==1,"preparation failure skipped baseline");
            Require(!LunaLog.warnings.Any(x=>x.Contains("arrival failed")||x.Contains("meridian failed")),"hidden exception "+kind);
            Console.WriteLine("PASS phase49 "+kind);
        }
        public static void RunMeridian()
        {
            foreach(string kind in new[]{"pair","second-row","single","truncated","risk","peer-risk","landing","epoch",
                "update","spectating","no-data","dynamic","bad-center","rollback","no-anchor","expired",
                "wide-forward","wide-reverse","wide-close","wide-expired","wide-disagree","wide-no-shift",
                "wide-epoch","wide-drift","wide-loss","wide-update","wide-rollback","wide-ambiguous"}) MeridianCase(kind);
        }

        private static void Labels()
        {
            Start(false);
            u.vesselName="NSP Tandem Lab";
            v.vesselName="NSP Tandem Lab\n\u202e Probe";
            Draw(0,EventType.MouseDown);
            Require(GUI.labels.Any(s=>s.Contains("2 alertas de desconexão") && s.Contains("perda da missão")) &&
                GUI.labels.Any(s=>s.EndsWith("NSP Tandem Lab  ·  "+u.id.ToString("N").Substring(0,8))) &&
                GUI.labels.Any(s=>s.EndsWith("NSP Tandem Lab Probe  ·  "+v.id.ToString("N").Substring(0,8))),
                "misidentified pilots or vessels");
            u.vesselName=" \r\t ";
            v.vesselName=new string('X',20)+"\ud83d\ude80 demais";
            Draw(0,EventType.MouseDown);
            Require(GUI.labels.Any(s=>s.Contains("Nave  ·  "+u.id.ToString("N").Substring(0,8))) &&
                GUI.labels.Any(s=>s.Contains(new string('X',20)+"…  ·  ")),"fallback or truncation");
            Release(false);
            Console.WriteLine("PASS incident count, vessel labels, control characters and long names");
        }

        public static void Run()
        {
            // F9 waits for the new clients. No ship was lost in this hold.
            Start(false);
            EmergencyPanel.Release(false);
            paused.Total=0; paused.Warning=long.MaxValue; paused.Losses=Array.Empty<Wire.Loss>();
            var data=paused.Encode();
            var restored=Wire.Frame.Parse(data,data.Length);
            ClockClient.frame=restored;
            EmergencyPanel.Show(restored);
            Call("Update"); Draw(0,EventType.Repaint);
            Require(EmergencyPanel.Visible && Get<long>("selection")==0 &&
                    Time.timeScale==0 && ClockClient.resumes==0,"F9 wait without a lost vehicle");
            EmergencyPanel.Release(false);
            Require(Time.timeScale==1 && InputLockManager.Blocks.Count==0,"F9 did not release");
            Console.WriteLine("PASS T10 F9 wait, no missing vessel, release");
            Labels();
            Occupied();
            NoBurn();
            SecondPauseInFlight();
            SuspendedSwitch();
            foreach(string phase in new[]{"press","queue"})
                foreach(string kind in new[]{"warning","focus","expiry","control","update"})Stale(phase,kind);
            Risk();
            foreach(string kind in new[]{"control","update","focus","session","revision","ut","altitude",
                "dynamic","missing","invalid","spectating","live","stale-pause"})UnsafeRelease(kind);
            RejectedSwitch();
        }
    }
}
