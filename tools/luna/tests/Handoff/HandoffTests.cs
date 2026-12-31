using System;
using System.Collections.Generic;
using System.Linq;
using Nsp.Tests.Handoff;
using static Nsp.Tests.Handoff.Result;

public static class HandoffTests
{
    static int checks;
    static void Check(bool ok,string why)
    {
        if(!ok)throw new Exception(why);
        checks++;
    }
    const long World=42,Epoch=9;
    const ulong Shift=1,Ctrl=2;
    static readonly Guid VesselId=Guid.Parse("00000000-1000-2000-3000-400000000005");
    static readonly uint[] Hull={101,102,103,104,105,106,
        107,108,109,110,111,112};
    static readonly uint Root=Hull[1];
    const double Mass=4.812861014157534;
    const double StartVelocity=330.6127577609209;
    static Piece[] Manifest()=>Hull.Select(id=>new Piece(id,id==Hull[0]?137:0,id==Hull[0]?167:0,
        id==Hull[8]?999:0,300)).ToArray();
    sealed class Sim
    {
        internal long Clock;
        internal readonly Connection B=new Connection(9007199254740993L),C=new Connection(9007199254740994L),
            D=new Connection(9007199254740995L);
        internal readonly Authority Host;
        internal readonly Seat b,c,d;
        internal readonly Receiver Receiver;
        internal Sim(long world=World)
        {
            // Initial k212 of 119. Real ticks, reduced vertical fixture.
            var initial=new Snapshot(world,Epoch,B.Session,212,147913438800,VesselId,1,Root,
                new V3(0,26933.300035270513,0),new V3(0,StartVelocity,0),new V3(0,.3036,0),new V3(),1,Manifest(),0);
            Host=new Authority(()=>Clock,initial,B,B,C,D);
            b=Host.Focus(B,world,Epoch,VesselId);
            c=Host.Focus(C,world,Epoch,VesselId);
            d=Host.Focus(D,world,Epoch,VesselId);
            Receiver=new Receiver(C);
        }
        internal void Freeze()
        {
            Check(Host.Request(C,c,Epoch,4)==Accepted,"first claim");
            var p=Host.Offer();
            Check(Host.Start(B,p)&&Host.Post(B,p,Next(p))==Accepted,"final post from B");
            Check(Host.Frozen!=null&&Host.State==Phase.AwaitingReadback,"freeze");
        }
    }
    static Snapshot Next(Step p,bool jet=false)
    {
        var s=p.Start;
        const double dt=.02;
        // Simplified integration of vertical acceleration only. The total
        // vertical impulse is from the observed k213..234. No KSP simulation.
        double vy=s.Velocity.Y-9.87*dt-(jet?26.26399707444758/22/Mass:0);
        var parts=s.ReadPieces();
        if(jet)parts[3]=new Piece(parts[3].Id,0,0,0,parts[3].SkinK+.1);
        return new Snapshot(s.World,p.Epoch,p.Writer.Session,p.Tick,p.UtNs,s.Vessel,s.Body,s.Root,
            new V3(0,s.Position.Y+vy*dt,0),new V3(0,vy,0),s.Spin,s.QuaternionXYZ,s.QuaternionW,parts,
            s.EffectSequence+(jet?1:0),true,jet);
    }
    static Snapshot Copy(Snapshot s,string change="")
    {
        var parts=s.ReadPieces();
        if(change=="missing")parts=parts.Take(11).ToArray();
        if(change=="duplicate")parts[0]=parts[2];
        if(change=="foreign")parts[5]=new Piece(45,0,0,0,300);
        if(change=="thermal")parts[3]=new Piece(parts[3].Id,0,0,0,500);
        if(change=="power")parts[8]=new Piece(parts[8].Id,0,0,998,300);
        if(change=="negative")parts[8]=new Piece(parts[8].Id,0,0,-1,300);
        if(change=="tank")parts[0]=new Piece(parts[0].Id,136,167,0,300);
        return new Snapshot(s.World+(change=="world"?1:0),s.Epoch+(change=="epoch"?1:0),
            s.Source+(change=="source"?1:0),s.Tick+(change=="tick"?1:0),s.UtNs+(change=="ut"?1:0),
            change=="vessel"?Guid.Empty:s.Vessel,s.Body+(change=="body"?1:0),change=="root"?Hull[0]:s.Root,
            change=="position"?new V3(0,10,0):s.Position,change=="velocity"?new V3(0,0,0):s.Velocity,
            change=="nan"?new V3(double.NaN,0,0):s.Spin,s.QuaternionXYZ,change=="rotation"?0:s.QuaternionW,
            parts,change=="effects"?-1:s.EffectSequence,change!="pre",s.InteractionOpen);
    }
    static void From119()
    {
        var f=new Sim(); var h=f.Host;
        var points=new HashSet<long>();
        Check(h.Request(f.C,f.c,Epoch,11)==Accepted,"request");
        Check(h.Request(f.C,f.c,Epoch,11)==Duplicate,"request retry");
        Check(h.Request(f.D,f.d,Epoch,12)==Denied,"concurrent physical claim");
        for(int k=213;k<=235;k++){
            var p=h.Offer();
            Check(p==h.Offer() && p.Tick==k && !h.Start(f.C,p),"single offered ticket");
            Check(!h.Start(new Connection(f.B.Session),p),"forged transport");
            Check(h.Post(f.B,p,Next(p))==Denied,"out of order post");
            Check(h.Start(f.B,p)&&points.Add(p.UtNs)&&!h.Start(f.B,p),"only B starts once");
            var s=Next(p,k<235);
            Check(h.Post(f.C,p,s)==Denied,"wrong transport on seal");
            Check(h.Post(f.B,p,s)==Accepted&&h.Post(f.B,p,Copy(s))==Duplicate,"idempotent post");
            Check(h.Post(f.B,p,Copy(s,"tank"))==Denied,"conflicting duplicate");
            if(k<235)Check(h.State==Phase.Draining&&h.Frozen==null,"contact still open");
            f.Clock+=20;
        }
        var barrier=h.Frozen;
        Check(barrier!=null && barrier.Image.EffectSequence==22 && barrier.Image.Tick==235,"closed after last interaction");
        Check(h.Offer()==null&&h.Owner==f.B,"no authorizations while staging");
        var observed=barrier.Image.ReadPieces();
        observed[3]=new Piece(0,0,0,0,0);
        Check(barrier.Image.Valid()&&barrier.Image.ReadPieces()[3].Id==Hull[3],"defensive copy");
        Check(new Receiver(f.D).Install(h,barrier,s=>Copy(s))==Denied,"not the recipient");
        var spoof=new Delivery(barrier.Image,barrier.Attempt,f.C);
        Check(f.Receiver.Install(h,spoof,s=>Copy(s))==Denied,"unregistered delivery");
        int applies=0;
        Func<Snapshot,Snapshot> apply=s=>{applies++;return Copy(s);};
        Check(f.Receiver.Install(h,barrier,apply)==Accepted&&f.Receiver.Install(h,barrier,apply)==Duplicate&&
            applies==1,"load once despite lost receipt");
        Check(h.Ack(f.C,spoof,f.Receiver.Confirmation)==Denied,"fake transfer id");
        Check(h.Ack(f.D,barrier,f.Receiver.Confirmation)==Denied,"third party ack");
        Check(h.Ack(f.C,barrier,new Receipt(barrier,f.Receiver,Copy(f.Receiver.Readback,"thermal")))==Denied,"mismatched readback");
        Check(h.Offer()==null && h.Last.Same(barrier.Image),"wait through retries");
        Check(h.Ack(f.C,barrier,f.Receiver.Confirmation)==Accepted && h.Ack(f.C,barrier,f.Receiver.Confirmation)==Duplicate,
            "idempotent ownership");
        Check(h.Owner==f.C && h.Epoch==Epoch+1 && h.State==Phase.Live,"single epoch change");
        var ticket=h.Offer();
        Check(ticket.Tick==236 && ticket.UtNs==barrier.Image.UtNs+Step.DtNs && ticket.Start.Same(f.Receiver.Readback),
            "no skipped step or state change");
        Check(!h.Start(f.B,ticket) && h.Start(f.C,ticket)&&points.Add(ticket.UtNs)&&
            !h.Start(f.C,ticket)&&points.Count==24,"exclusive disjoint UT ranges");
        var after=Next(ticket);
        Check(h.Post(f.C,ticket,after)==Accepted&&h.Last.EffectSequence==22,"no repeated jet");
        double residual=StartVelocity-9.87*.02*24-after.Velocity.Y;
        Check(Math.Abs(residual-26.26399707444758/Mass)<1e-9,"single impulse in the image");
        Check(f.Receiver.Install(h,barrier,apply)==Denied&&applies==1,"late replay after commit");
        Console.WriteLine("119 reduced model. B k213..235, boundary {0} ns, C k236, hits {1}, dv {2:F6} m/s",
            barrier.Image.UtNs,after.EffectSequence,-residual);
    }
    static void Joint(bool reverse)
    {
        var f=new Sim();var h=f.Host;
        if(reverse)Check(h.Key(f.C,f.c,Epoch,1,Ctrl),"C first");
        Check(h.Key(f.B,f.b,Epoch,1,Shift),"B key");
        if(!reverse)Check(h.Key(f.C,f.c,Epoch,1,Ctrl),"C last");
        Check(!h.Key(f.D,f.c,Epoch,2,0)&&!h.Key(f.C,f.c,Epoch,1,0),"foreign and duplicate input");
        var p=h.Offer();
        Check(p.Held==(Shift|Ctrl),"opposite simultaneous commands");
        Check(h.Key(f.D,f.d,Epoch,1,Shift)&&h.Key(f.B,f.b,Epoch,2,0),"independent held keys");
        Check(h.Request(f.C,f.c,Epoch,9)==Accepted&&h.Start(f.B,p)&&h.Post(f.B,p,Next(p))==Accepted,
            "claim during issued step");
        Check(h.State==Phase.Draining && h.Offer().Held==(Shift|Ctrl),"do not retroactively seal a step");
        var q=h.Offer();
        Check(h.Start(f.B,q)&&h.Post(f.B,q,Next(q))==Accepted,"closed boundary");
        Check(h.Key(f.C,f.c,Epoch,2,0)&&h.Offer()==null,"release while frozen");
        Check(f.Receiver.Install(h,h.Frozen,s=>Copy(s))==Accepted&&h.Ack(f.C,h.Frozen,f.Receiver.Confirmation)==Accepted,
            "handoff with keys");
        Check(!h.Key(f.B,f.b,Epoch,3,Ctrl)&&!h.Key(f.C,f.c,Epoch+1,1,Ctrl),"old generation or reordered sample");
        var t=h.Offer();
        Check(t.Held==Shift,"D remains down");
        h.Disconnect(f.D);
        Check(h.Start(f.C,t)&&h.Post(f.C,t,Next(t))==Accepted&&h.Offer().Held==0,"clear disconnected keys next tick");
        Check(h.Leave(f.B,f.b)&&!h.Key(f.B,f.b,Epoch+1,3,Ctrl),"focus revoked");
    }
    static void Faults()
    {
        foreach(var defect in new[]{"missing","duplicate","foreign","root","vessel","body","pre","nan","rotation","negative","effects"}){
            var f=new Sim();var h=f.Host;var p=h.Offer();
            Check(h.Start(f.B,p)&&h.Post(f.B,p,Copy(Next(p),defect))==Denied&&h.State==Phase.Suspended&&
                h.Last==p.Start&&h.Offer()==null,"fail closed "+defect);
        }
        foreach(var defect in new[]{"world","epoch","source","ut","tick"}){
            var f=new Sim();var h=f.Host;var p=h.Offer();
            Check(h.Start(f.B,p)&&h.Post(f.B,p,Copy(Next(p),defect))==Denied&&h.Post(f.B,p,Next(p))==Accepted,
                "do not consume outstanding permit on mismatch "+defect);
        }
        foreach(var defect in new[]{"tank","power","thermal","velocity","position","throw"}){
            var f=new Sim();f.Freeze();var h=f.Host;
            Check(f.Receiver.Install(h,h.Frozen,s=>defect=="throw"?throw new Exception("adapter"):Copy(s,defect))==Denied&&
                h.State==Phase.Suspended&&h.Offer()==null&&h.Last.Tick==213,"readback fails "+defect);
        }
        foreach(var defect in new[]{"lost B","lost C","expired","clock","focus"}){
            var f=new Sim();f.Freeze();var h=f.Host;var d=h.Frozen;
            if(defect=="lost B")h.Disconnect(f.B);
            if(defect=="lost C")h.Disconnect(f.C);
            if(defect=="focus")h.Leave(f.C,f.c);
            if(defect=="expired"){f.Clock=2499;Check(h.Request(f.C,f.c,Epoch,4)==Duplicate,"retry before timeout");f.Clock=2500;}
            if(defect=="clock")f.Clock=-1;
            Check(h.Ack(f.C,d,new Receipt(d,f.Receiver,d.Image))==Denied && h.Offer()==null && h.State==Phase.Suspended&&
                h.Last==d.Image,"no implicit grant "+defect);
        }
        {
            var f=new Sim();var h=f.Host;var t=h.Offer();
            Check(h.Start(f.B,t),"ticket started");f.Clock=2500;
            Check(h.Post(f.B,t,Next(t))==Denied&&h.Offer()==null&&h.Last.Tick==212,"in-doubt step cannot be reissued");
        }
        {
            var f=new Sim();var h=f.Host;
            Check(h.Request(f.C,f.c,Epoch,17)==Accepted,"drain");
            var t=h.Offer();Check(h.Start(f.B,t)&&h.Post(f.B,t,Next(t,true))==Accepted,"contact active");
            f.Clock=2500;
            Check(h.Offer()==null&&h.State==Phase.Suspended,"persistent contact timeout");
        }
        {
            var old=new Sim();old.Freeze();var fresh=new Sim(World+1);fresh.Freeze();
            Check(fresh.Host.Ack(fresh.C,old.Host.Frozen,new Receipt(old.Host.Frozen,old.Receiver,old.Host.Last))==Denied &&
                !fresh.Host.Key(fresh.B,old.b,Epoch,99,Ctrl),"world and connection fencing");
        }
        {
            var f=new Sim();Check(f.Host.Key(f.B,f.b,Epoch,1,Shift),"key received");
            f.Clock=1010;Check(f.Host.Offer().Held==0&&!f.Host.Key(f.B,f.b,Epoch,1,Shift),"expired packet cannot revive");
        }
    }
    static void ReturnTrip()
    {
        var f=new Sim();var h=f.Host;
        f.Freeze();
        var outbound=h.Frozen;
        Check(f.Receiver.Install(h,outbound,s=>Copy(s))==Accepted,"stage at C");
        Check(h.Ack(f.C,outbound,f.Receiver.Confirmation)==Accepted,"activate C");
        Check(h.Request(f.B,f.b,Epoch,4)==Denied,"same attempt with old epoch");
        Check(h.Request(f.B,f.b,Epoch+1,4)==Accepted,"reused number in new epoch");
        var t=h.Offer();
        Check(!h.Start(f.B,t)&&h.Start(f.C,t)&&h.Post(f.C,t,Next(t))==Accepted,"C seals next step");
        var inbound=h.Frozen;
        Check(h.Ack(f.C,outbound,f.Receiver.Confirmation)==Duplicate&&h.State==Phase.AwaitingReadback&&
            h.Frozen==inbound&&h.Last.Tick==214&&h.Owner==f.C,"late outbound acknowledgement cannot release return");
        Check(h.Ack(f.B,inbound,f.Receiver.Confirmation)==Denied,"cross-route payload");
        var b=new Receiver(f.B);
        Check(b.Install(h,inbound,s=>Copy(s))==Accepted&&h.Ack(f.B,inbound,b.Confirmation)==Accepted,"restore B");
        Check(h.Ack(f.C,outbound,f.Receiver.Confirmation)==Denied&&h.Owner==f.B&&h.Epoch==Epoch+2,"old delivery retired");
        var next=h.Offer();
        Check(!h.Start(f.C,next)&&!h.Start(f.B,t)&&h.Start(f.B,next)&&next.Tick==215,"return at successor only");
    }
    static void DeliveryFaults()
    {
        // Never put assertions inside callbacks. A thrown assertion would
        // exercise the adapter exception path instead of failing the test.
        foreach(var fault in new[]{"nested","timeout","leave","source lost","receiver lost",
                                   "instance lost","clock","bad read","null","throw after write"}){
            var f=new Sim();f.Freeze();var h=f.Host;var m=h.Frozen;
            var local=f.Receiver;
            int effects=0;
            Result nested=Accepted;
            Func<Snapshot,Snapshot> second=s=>{effects++;return Copy(s);};
            var first=local.Install(h,m,s=>{
                effects++; // the adapter may already have mutated a local craft
                switch(fault){
                    case "nested":nested=local.Install(h,m,second);break;
                    case "timeout":f.Clock=2500;break;
                    case "leave":h.Leave(f.C,f.c);break;
                    case "source lost":h.Disconnect(f.B);break;
                    case "receiver lost":h.Disconnect(f.C);break;
                    case "instance lost":new Receiver(f.C);break;
                    case "clock":f.Clock=-1;break;
                    case "bad read":return Copy(s,"tank");
                    case "null":return null;
                    case "throw after write":throw new InvalidOperationException("uncertain side effect");
                }
                return Copy(s);
            });
            Check(first==Denied && local.Confirmation==null && local.Readback==null &&
                (fault!="nested" || nested==Denied),"do not publish after "+fault);
            Check(h.State==Phase.Suspended && h.Frozen==m && h.Last==m.Image &&
                h.Epoch==Epoch && h.Owner==f.B && h.Offer()==null,"preserve terminal image after "+fault);
            Check(local.Install(h,m,second)==Denied && new Receiver(f.C).Install(h,m,second)==Denied &&
                effects==1,"retry cannot repeat rejected or ambiguous installation "+fault);
            Check(h.Ack(f.C,m,new Receipt(m,f.C.Current,Copy(m.Image)))==Denied &&
                !h.Poll() && h.Offer()==null,"forged late receipt after "+fault);
        }
        {
            var f=new Sim();f.Freeze();var h=f.Host;var m=h.Frozen;
            int effects=0;
            Func<Snapshot,Snapshot> stage=s=>{effects++;return Copy(s);};
            var fake=new Receipt(m,f.Receiver,Copy(m.Image));
            Check(h.Ack(f.C,m,fake)==Denied && h.State==Phase.AwaitingReadback,"no echoed image before installation");
            Result early=Accepted;
            Check(f.Receiver.Install(h,m,s=>{early=h.Ack(f.C,m,fake);return stage(s);})==Accepted &&
                early==Denied && h.Owner==f.B,"no confirmation from inside callback");
            var proof=f.Receiver.Confirmation;
            Check(proof!=null && h.Ack(f.C,m,fake)==Denied && h.Ack(f.C,m,
                new Receipt(m,f.Receiver,proof.Readback))==Denied,"receipt looked up by registered identity");
            f.Clock=2499;
            Check(f.Receiver.Install(h,m,stage)==Duplicate && proof==f.Receiver.Confirmation &&
                effects==1,"intact receiver can retransmit lost ack");
            f.Clock=2500;
            Check(h.Ack(f.C,m,proof)==Denied && h.Failure=="deadline" && h.Offer()==null,
                "receipt retry never extends deadline");
        }
        foreach(bool delivered in new[]{false,true}){
            foreach(bool ackFirst in new[]{false,true}){
                var f=new Sim();f.Freeze();var h=f.Host;var m=h.Frozen;
                int effects=0;
                Func<Snapshot,Snapshot> stage=s=>{effects++;return Copy(s);};
                Check(f.Receiver.Install(h,m,stage)==Accepted,"original receiver staged");
                var proof=f.Receiver.Confirmation;
                if(delivered)Check(h.Ack(f.C,m,proof)==Accepted,"server committed, response lost");
                var replacement=new Receiver(f.C); // same transport and numeric session
                if(ackFirst)Check(h.Ack(f.C,m,proof)==Denied,"old ack arrived first");
                Check(replacement.Install(h,m,stage)==Denied && f.Receiver.Install(h,m,stage)==Denied &&
                    replacement.Confirmation==null && effects==1,"lost receiver cannot replay installation");
                Check(h.Ack(f.C,m,proof)==Denied && h.State==Phase.Suspended &&
                    h.Failure=="receiver instance lost" && h.Offer()==null,"instance loss fences late ack");
                Check(h.Owner==(delivered?f.C:f.B) && h.Epoch==Epoch+(delivered?1:0) &&
                    h.Last==m.Image,"preserve only known decision after lost ack");
            }
        }
        {
            var f=new Sim();f.Freeze();var h=f.Host;var m=h.Frozen;
            int effects=0;
            Func<Snapshot,Snapshot> stage=s=>{effects++;return Copy(s);};
            var forged=new Receiver(new Connection(f.C.Session));
            Check(forged.Install(h,m,stage)==Denied && effects==0 && h.State==Phase.AwaitingReadback,
                "fake session cannot poison real reservation");
            Check(f.Receiver.Install(h,m,stage)==Accepted,"real receipt");
            var proof=f.Receiver.Confirmation;
            Check(h.Ack(f.C,m,proof)==Accepted,"first commit");
            var permit=h.Offer();
            Check(h.Ack(f.C,m,proof)==Duplicate && h.Offer()==permit && effects==1,"lost commit response");
            new Receiver(f.C);
            Check(!h.Start(f.C,permit) && h.State==Phase.Suspended && h.Last==m.Image,
                "new instance cannot consume old outstanding permit");
        }
    }
    static void DeliveryOrder()
    {
        // Sender post, a duplicate and a competing request can straddle the
        // acknowledgement. Try every event ordering. A repeated request
        // cannot transfer control or renew a deadline on its own.
        foreach(int[] order in Permute(new[]{1,2,3,4})){
            var f=new Sim();var h=f.Host;f.Freeze();
            var m=h.Frozen;
            int installs=0;
            foreach(int action in order){
                switch(action){
                    case 1:f.Receiver.Install(h,m,s=>{installs++;return Copy(s);});break;
                    case 2:h.Ack(f.C,m,f.Receiver.Confirmation);break;
                    case 3:h.Request(f.D,f.d,Epoch,4);break;
                    case 4:h.Ack(f.B,m,new Receipt(m,f.Receiver,h.Last));break;
                }
                Check(h.Owner!=f.D && (h.Owner!=f.C||installs==1),"no release before receiver readback");
            }
            if(h.State==Phase.AwaitingReadback)
                Check(h.Ack(f.C,m,f.Receiver.Confirmation)==Accepted,"retry acknowledgement");
            var t=h.Offer();
            Check(installs==1&&h.Owner==f.C&&!h.Start(f.B,t)&&h.Start(f.C,t)&&!h.Start(f.C,t),
                "exclusive start after reorder");
        }
    }
    static IEnumerable<int[]> Permute(int[] input)
    {
        if(input.Length==0){yield return input;yield break;}
        foreach(int item in input)
            foreach(var tail in Permute(input.Where(x=>x!=item).ToArray()))
                yield return new[]{item}.Concat(tail).ToArray();
    }
    public static int Main()
    {
        checks=0;
        From119();Joint(false);Joint(true);Faults();ReturnTrip();DeliveryOrder();DeliveryFaults();
        Console.WriteLine("PASS {0} controls",checks);
        return 0;
    }
}
