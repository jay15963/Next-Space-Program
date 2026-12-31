using System;
using System.Collections.Generic;
using LmpCommon.Time;
using LmpCommon.Message.Data;
using LmpClient.Nsp;
using Nsp.Time;

namespace InputFixture
{
    public static class Tests
    {
        const ulong Stage = 1UL << 22;
        const ulong Continuous = (1UL<<1)|(1UL<<6)|(1UL<<7)|(1UL<<20)|(1UL<<26);
        static int serial;
        static void Check(bool ok, string error) { if (!ok) throw new Exception(error); }
        sealed class Sim
        {
            internal Wire.Frame clock = new Wire.Frame{Session=4,Revision=2};
            internal long seq;
            internal double t;
            readonly long epoch = TimeSpan.TicksPerSecond * (100L + (++serial)*10L);
            ulong local, down, up;
            internal Sim(int crew=2)
            {
                FlightKeys.Reset(true);
                FlightGlobals.ActiveVessel=new Vessel{id=new Guid(7,0,0,new byte[8])};
                ClockClient.Current=clock;
                Step(0);
                Feed(0,crew);
                Check(FlightKeys.Crew==crew && !Read(22),"startup");
            }
            internal void Step(double time,ulong raw=0,bool freeze=false,bool tick=true)
            {
                t=time;
                Monotonic.Ticks=epoch+(long)Math.Round(time*TimeSpan.TicksPerSecond);
                LunaNetworkTime.UtcNow=new DateTime(639000000000000000L+Monotonic.Ticks, DateTimeKind.Utc);
                if (!freeze) clock.Ticks=LunaNetworkTime.UtcNow.Ticks;
                ++UnityEngine.Time.frameCount;
                down=raw & ~local; up=local & ~raw; local=FlightBindings.Local=raw;
                if(tick) FlightKeys.Tick(clock);
            }
            internal KeySample Sample(ulong keys,int crew=2,long? stamp=null)
            {
                return new KeySample{Session=clock.Session,Seq=++seq,Revision=clock.Revision,Focus=FlightKeys.Focus,
                    Vessel=FlightGlobals.ActiveVessel.id,Stamp=stamp??LunaNetworkTime.UtcNow.Ticks,Crew=crew,Keys=keys};
            }
            internal void Feed(ulong keys,int crew=2,long? stamp=null) { Receive(Sample(keys,crew,stamp)); }
            internal void Receive(KeySample s)
            {
                byte[] bytes=s.Encode();
                FlightKeys.Receive(new ModMsgData {Reliable=true,ModName=KeySample.Channel,
                    Data=bytes,NumBytes=bytes.Length},clock);
            }
            internal bool Read(int idx=22,int edge=1)
            {
                bool value=false;
                if (FlightKeys.Substitute(idx,edge,ref value)) return value;
                return ((edge==1?down:edge==2?up:local)&(1UL<<idx))!=0;
            }
            internal void Rearm()
            {
                Step(t+.02);Feed(0);Check(!Read(),"release triggered stage");
                Step(t+.02);Feed(Stage);Check(Read(),"lost new press following release");
                Step(t+.02);Feed(Stage);Check(!Read(),"held down repeated");
            }
            internal void Active(ulong mask)
            {
                for(int i=0;i<41;i++) if((mask & (1UL<<i))!=0) Check(Read(i,0),"missing continuous input "+i);
            }
        }
        static void Replay(bool stale)
        {
            var s=new Sim();
            s.Step(.05,Stage); s.Feed(Stage); Check(s.Read(),"first stage absent");
            long then=s.clock.Ticks;
            s.Step(.23,0,true); Check(!s.Read(),"second stage on local release");
            s.Step(.70,0,true); Check(FlightKeys.Crew==0 && !s.Read(),"not solo at +650ms");
            s.Step(.9577,0,true); s.Feed(Stage,2,stale?then:LunaNetworkTime.UtcNow.Ticks);
            Check(!s.Read(),"SECOND STAGE +907.7ms (Crew="+FlightKeys.Crew+")");
            if(stale) Check(FlightKeys.Crew==0,"expired sample restored dual crew");
            s.Step(.98); s.Feed(Stage); Check(FlightKeys.Crew==2 && !s.Read(),"reentry from outage");
            s.Rearm();
        }
        static void Gap(bool receiveFirst)
        {
            var s=new Sim(); s.Step(.05); s.Feed(Stage); Check(s.Read(),"first");
            s.Step(.7,0,false,!receiveFirst); s.Feed(Stage);
            if(receiveFirst) FlightKeys.Tick(s.clock);
            Check(FlightKeys.Crew==2 && !s.Read(),"SECOND STAGE +650ms"); s.Rearm();
        }
        static void Three()
        {
            var s=new Sim(3);
            var pilots=new[]{new Contribution(),new Contribution(),new Contribution()};
            Action<int,ulong> send=(n,keys)=>{
                var k=s.Sample(keys,0);
                Check(pilots[n].Accept(k,k.Session,0,k.Revision,k.Stamp,s.t),"send refused");
            };
            Action<int,bool> read=(crew,press)=>{
                ulong keys=0;int active=0;
                foreach(var pilot in pilots) {pilot.Expire(s.t);pilot.Combine(FlightGlobals.ActiveVessel.id,ref keys,ref active);}
                s.Feed(keys,active);
                Check(active==crew && FlightKeys.Crew==crew && s.Read()==press,"3-pilot contribution at "+s.t+"s, crew="+active);
            };
            s.Step(.05);send(0,0);send(1,0);send(2,Stage|Continuous);read(3,true);
            s.Step(.35);send(0,0);send(1,0);read(3,false);
            s.Step(.55);read(2,false);
            s.Step(.70);send(2,Stage|Continuous);read(3,false);s.Active(Continuous);
            s.Step(.72);send(2,0);read(3,false);
            s.Step(.74);send(2,Stage);read(3,true);
        }
        public static string[] Run()
        {
            var lines=new List<string>();
            Action<string,Action> test=(name,run)=>{try {run();lines.Add("PASS "+name);}
                catch(Exception e){lines.Add("FAIL "+name+" - "+e.Message);}};
            test("Return80 stale",()=>Replay(true));
            test("Return80 fresh hold",()=>Replay(false));
            test("650 ms after Tick",()=>Gap(false));
            test("650 ms before Tick",()=>Gap(true));
            test("frozen clock, obsolete continuous",()=>{
                var s=new Sim(); long old=s.clock.Ticks;
                s.Step(.70,0,true);s.Feed(Continuous,2,old);
                Check(!s.Read(6,0) && FlightKeys.Crew==0,"old throttle restored with frozen clock");
                s.Step(.72);s.Feed(Continuous);s.Active(Continuous);s.Rearm();
            });
            test("solo to pair",()=>{
                var s=new Sim(1);s.Step(.05,Stage);s.Feed(Stage,1);Check(s.Read(),"first");
                s.Step(.15,Stage);s.Feed(Stage);Check(!s.Read(),"repeat on join");s.Rearm();
            });
            test("pair to solo to pair",()=>{
                var s=new Sim();s.Step(.05);s.Feed(Stage);Check(s.Read(),"first");
                s.Step(.13);s.Feed(0,1);Check(!s.Read(),"repeat in solo");
                s.Step(.22);s.Feed(Stage);Check(!s.Read(),"repeat on rejoin");s.Rearm();
            });
            test("continuous held on entry",()=>{
                var s=new Sim();s.Step(.05);s.Feed(Continuous);s.Active(Continuous);
                s.Step(.65);s.Feed(Continuous|Stage);s.Active(Continuous);Check(!s.Read(),"stage during reentry");s.Rearm();
            });
            test("three pilots with one expired",Three);
            test("overlapping presses",()=>{
                var s=new Sim(3);s.Step(.05);s.Feed(Stage,3);Check(s.Read(),"first");
                s.Step(.1);s.Feed(Stage,3);Check(!s.Read(),"overlap");
                s.Step(.2);s.Feed(Stage,2);Check(!s.Read(),"leaving");s.Rearm();
            });
            test("each action and continuous slot after expiry",()=>{
                // Explicit slots from FlightBindings, independent of implementation's constants.
                for(int index=0;index<=40;index++){
                    bool action=index==8 || index==9 || (index>=21 && index<=25) || index>=27;
                    ulong key=1UL<<index;
                    var s=new Sim();s.Step(.66);s.Feed(key);
                    Check(!s.Read(index,0)==action && !s.Read(index)==action,"reentry slot "+index);
                    s.Step(.72);s.Feed(0);Check(!s.Read(index),"release slot "+index);
                    s.Step(.76);s.Feed(key);Check(s.Read(index),"new press slot "+index);
                }
            });
            test("solo control during expiry and delayed local echo",()=>{
                var s=new Sim();s.Step(.66,Stage);Check(FlightKeys.Crew==0 && s.Read(),"native solo press");
                s.Step(.74);Check(!s.Read(),"solo release");
                s.Step(.78);s.Feed(Stage);Check(!s.Read(),"duplicate after solo echo");s.Rearm();
            });
            test("stale release does not rearm",()=>{
                var s=new Sim();s.Step(.01);s.Feed(Stage);Check(s.Read(),"first");
                long old=s.clock.Ticks;
                s.Step(.70,0,true);s.Feed(0,2,old);Check(!s.Read(),"obsolete zero");
                s.Step(.74);s.Feed(Stage);Check(!s.Read(),"obsolete zero rearmed");s.Rearm();
            });
            test("tap in one frame and replay",()=>{
                var s=new Sim();s.Step(.02);var old=s.Sample(Stage);s.Receive(old);s.Feed(0);
                Check(s.Read() && s.Read(22,2) && !s.Read(22,0),"tap");
                s.Step(.04);s.Receive(old);Check(!s.Read(),"sequence replay");s.Rearm();
            });
            test("stage released before Advance then rejoin",()=>{
                var s=new Sim();s.Step(.01);s.Feed(Stage);Check(s.Read(),"first");
                s.Step(.08,0,false,false);
                s.Feed(0); // accepted full pair release
                s.Feed(0,1); // solo before the game consumes that release
                FlightKeys.Tick(s.clock);Check(!s.Read(),"stage on release");
                s.Step(.19);s.Feed(Stage);Check(s.Read(),"new press ignored although paired release was accepted");
                s.Step(.21);s.Feed(Stage);Check(!s.Read(),"second stage");
            });
            test("stage native pilot without rejoin",()=>{
                var s=new Sim();s.Step(.01);s.Feed(Stage);Check(s.Read(),"first");
                s.Step(.08);s.Feed(0);s.Feed(0,1);Check(!s.Read(),"stage on solo transition");
                s.Step(.12,Stage);Check(s.Read(),"native stage ignored");
                s.Step(.77,Stage);Check(!s.Read(),"native repeat");
                s.Step(.82);Check(!s.Read(),"native release repeated");
                s.Step(.87,Stage);Check(s.Read(),"native second press lost");
            });
            foreach(int index in new[]{20,26})
            {
                ulong bit=1UL<<index;
                test("held "+index+" release in solo",()=>{
                    var s=new Sim();s.Step(.01);s.Feed(bit);Check(s.Read(index),"initial key down absent");
                    s.Step(.66);Check(s.Read(index,2),"lost up in solo");
                    s.Step(.67);s.Feed(0);Check(!s.Read(index,2),"repeat release");
                });
                test("held "+index+" release on first post-gap reply",()=>{
                    var s=new Sim();s.Step(.01);s.Feed(bit);Check(s.Read(index),"initial key down absent");
                    s.Step(.66);s.Feed(0);Check(s.Read(index,2),"lost up without solo read");
                    s.Step(.67);s.Feed(0);Check(!s.Read(index,2),"repeat release");
                });
                test("held "+index+" remains down across gap",()=>{
                    var s=new Sim();s.Step(.01);s.Feed(bit);Check(s.Read(index),"initial key down absent");
                    s.Step(.66);s.Feed(bit);Check(!s.Read(index) && s.Read(index,0),"duplicate down without intervening up");
                    s.Step(.67);s.Feed(0);Check(s.Read(index,2),"missing final release");
                });
                test("held "+index+" release with Receive first",()=>{
                    var s=new Sim();s.Step(.01);s.Feed(bit);Check(s.Read(index),"initial key down absent");
                    s.Step(.66,0,false,false);s.Feed(0);FlightKeys.Tick(s.clock);
                    Check(s.Read(index,2),"lost up before Tick");
                });
                test("held "+index+" pair-solo-pair two replies before read",()=>{
                    var s=new Sim();s.Step(.01);s.Feed(bit);Check(s.Read(index),"initial key down absent");
                    s.Step(.06);s.Feed(0,1);s.Feed(0);Check(s.Read(index,2),"lost up on rapid rejoin");
                });
                test("held "+index+" aggregate release before Advance and solo",()=>{
                    var s=new Sim();s.Step(.01);s.Feed(bit);Check(s.Read(index),"initial key down absent");
                    s.Step(.08,0,false,false);s.Feed(0);s.Feed(0,1);FlightKeys.Tick(s.clock);
                    Check(s.Read(index,2),"lost unconsumed release");
                    s.Step(.11);Check(!s.Read(index,2),"double release");
                    s.Step(.12,bit);Check(s.Read(index),"native press blocked");
                    s.Step(.76,bit);Check(!s.Read(index) && !s.Read(index,2) && s.Read(index,0),"native hold changed");
                    s.Step(.88);Check(s.Read(index,2),"native up lost");
                });
                test("held "+index+" local hold continues natively",()=>{
                    var s=new Sim();s.Step(.01,bit);s.Feed(bit);Check(s.Read(index),"initial key down absent");
                    s.Step(.08,bit,false,false);s.Feed(bit,1);FlightKeys.Tick(s.clock);
                    Check(s.Read(index,0) && !s.Read(index,2) && !s.Read(index),"solo local changed");
                    s.Step(.12);Check(s.Read(index,2),"missing native release");
                    s.Step(.17);Check(!s.Read(index,2),"double native release");
                });
            }
            return lines.ToArray();
        }
    }
}
