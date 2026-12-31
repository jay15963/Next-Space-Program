using System;
using System.Collections.Generic;
using System.Linq;

namespace Nsp.Tests.Handoff
{
    // A single serialized server actor. No Unity, Luna, networking or wall
    // clock APIs. The caller supplies monotonic milliseconds, never client time.
    internal enum Phase { Live, Draining, AwaitingReadback, Suspended }
    internal enum Result { Denied, Accepted, Duplicate }

    // Objects denote bindings made by the authenticated server transport.
    // A caller supplying the same numeric session in another object is not
    // authenticated. The real adapter must map the transport, not a payload.
    internal sealed class Connection
    {
        internal readonly long Session;
        internal Connection(long session) { Session=session; }
        // A trusted adapter reports receiver restarts even when the transport
        // session survives. This is volatile and is not a field on the wire.
        internal Receiver Current { get; private set; }
        internal void Bind(Receiver receiver) { Current=receiver; }
    }
    internal sealed class Seat
    {
        internal readonly Connection Peer;
        internal readonly Guid Vessel;
        internal readonly long World;
        internal Seat(Connection c,Guid vessel,long world) { Peer=c;Vessel=vessel;World=world; }
    }

    // Synthetic body-fixed SI frame. The simulator below uses deltas along Y.
    internal readonly struct V3
    {
        internal readonly double X,Y,Z;
        internal V3(double x,double y,double z) { X=x;Y=y;Z=z; }
        internal bool Finite => Math.Abs(X)<double.PositiveInfinity &&
            Math.Abs(Y)<double.PositiveInfinity && Math.Abs(Z)<double.PositiveInfinity;
    }
    internal readonly struct Piece
    {
        internal readonly uint Id;
        internal readonly double Fuel,Ox,Charge,SkinK;
        internal readonly bool Lit;
        internal Piece(uint id,double fuel,double ox,double charge,double skinK,bool lit=false)
        { Id=id;Fuel=fuel;Ox=ox;Charge=charge;SkinK=skinK;Lit=lit; }
        internal bool Valid => Id!=0 && Fuel>=0 && Ox>=0 && Charge>=0 && SkinK>0 &&
            Fuel+Ox+Charge+SkinK<double.PositiveInfinity;
    }
    internal sealed class Snapshot
    {
        internal readonly long World,Epoch,Source,Tick,UtNs;
        internal readonly Guid Vessel;
        internal readonly int Body;
        internal readonly uint Root;
        internal readonly V3 Position,Velocity,Spin,QuaternionXYZ;
        internal readonly double QuaternionW;
        internal readonly bool PostPhysics,InteractionOpen;
        // All events through EffectSequence are reflected in this exact image.
        internal readonly long EffectSequence;
        private readonly Piece[] parts;
        internal Piece[] ReadPieces() => (Piece[])parts.Clone();
        internal Snapshot(long world,long epoch,long source,long tick,long utNs,Guid vessel,int body,uint root,
            V3 position,V3 velocity,V3 spin,V3 quaternionXYZ,double quaternionW,Piece[] pieces,
            long effectSequence,bool postPhysics=true,bool interactionOpen=false)
        {
            World=world;Epoch=epoch;Source=source;Tick=tick;UtNs=utNs;Vessel=vessel;Body=body;Root=root;
            Position=position;Velocity=velocity;Spin=spin;QuaternionXYZ=quaternionXYZ;QuaternionW=quaternionW;
            PostPhysics=postPhysics;InteractionOpen=interactionOpen;EffectSequence=effectSequence;
            parts=(Piece[])pieces.Clone();
        }
        internal bool Valid()
        {
            var q=QuaternionXYZ;
            var norm=q.X*q.X+q.Y*q.Y+q.Z*q.Z+QuaternionW*QuaternionW;
            return World>0 && Epoch>0 && Source>0 && Tick>=0 && UtNs>=0 && Body>=0 &&
                Vessel!=Guid.Empty && PostPhysics && EffectSequence>=0 && Position.Finite &&
                Velocity.Finite && Spin.Finite && Math.Abs(norm-1)<1e-7 &&
                parts.Length>0 && parts.Length<=4096 && parts.Any(p=>p.Id==Root) &&
                parts.All(p=>p.Valid) && parts.Select(p=>p.Id).Distinct().Count()==parts.Length;
        }
        internal bool SameHull(Snapshot s) => Vessel==s.Vessel && Body==s.Body && Root==s.Root &&
            parts.Select(p=>p.Id).SequenceEqual(s.parts.Select(p=>p.Id));
        internal bool Same(Snapshot s) => s!=null && World==s.World && Epoch==s.Epoch &&
            Source==s.Source && Tick==s.Tick && UtNs==s.UtNs && SameHull(s) &&
            Position.Equals(s.Position) && Velocity.Equals(s.Velocity) && Spin.Equals(s.Spin) &&
            QuaternionXYZ.Equals(s.QuaternionXYZ) && QuaternionW==s.QuaternionW &&
            EffectSequence==s.EffectSequence && PostPhysics==s.PostPhysics &&
            InteractionOpen==s.InteractionOpen && parts.SequenceEqual(s.parts);
    }

    // Only the actor can register a step. Repeated network deliveries refer
    // to the original registered entry, never to a newly minted permission.
    internal sealed class Step
    {
        internal const long DtNs=20000000;
        internal readonly Snapshot Start;
        internal readonly long Epoch,Tick,UtNs,Attempt;
        internal readonly Connection Writer;
        internal readonly ulong Held;
        internal Step(Snapshot start,long epoch,Connection writer,ulong keys,long attempt)
        {
            Start=start;Epoch=epoch;Writer=writer;Held=keys;Attempt=attempt;
            Tick=checked(start.Tick+1);UtNs=checked(start.UtNs+DtNs);
        }
    }
    internal sealed class Delivery
    {
        internal readonly Snapshot Image;
        internal readonly long Attempt;
        internal readonly Connection Destination;
        internal Delivery(Snapshot s,long attempt,Connection destination)
        { Image=s;Attempt=attempt;Destination=destination; }
    }
    // Models a lookup in the server's volatile registry of completed installs.
    // Returning a copy of the original image alone is never a confirmation.
    internal sealed class Receipt
    {
        internal readonly Delivery Message;
        internal readonly Receiver Instance;
        internal readonly Snapshot Readback;
        internal Receipt(Delivery message,Receiver instance,Snapshot readback)
        { Message=message;Instance=instance;Readback=readback; }
    }

    internal sealed class Authority
    {
        private readonly Func<long> clock;
        private readonly HashSet<Connection> peers;
        private readonly Dictionary<Connection,Seat> seats=new Dictionary<Connection,Seat>();
        private readonly Dictionary<Seat,(long Seq,ulong Mask,long Until)> keys=new Dictionary<Seat,(long,ulong,long)>();
        private long observed,deadline,attempt;
        private const long Timeout=2500;
        private Connection next;
        private Step issued,completed;
        private bool started;
        private Receiver receiving,active;
        private Receipt ready,committed;
        internal Snapshot Last { get; private set; }
        internal Connection Owner { get; private set; }
        internal long Epoch { get; private set; }
        internal Delivery Frozen { get; private set; }
        internal Phase State { get; private set; }
        internal string Failure { get; private set; }
        internal Authority(Func<long> now,Snapshot initial,Connection source,params Connection[] roster)
        {
            clock=now;observed=now();
            peers=new HashSet<Connection>(roster);
            if(observed<0 || !initial.Valid() || source==null || source.Session!=initial.Source ||
               !peers.Contains(source) || peers.Count!=roster.Length ||
               peers.Any(p=>p==null||p.Session<=0) || peers.Select(p=>p.Session).Distinct().Count()!=peers.Count)
                throw new ArgumentException("Invalid initial state or authenticated roster");
            Last=initial;Owner=source;Epoch=initial.Epoch;State=Phase.Live;
        }
        // The caller polls even in the absence of messages. Every mutating
        // entry point also checks the deadline before handling a late message.
        internal bool Poll()
        {
            if(State==Phase.Suspended)return false;
            long now=clock();
            if(now<observed || (deadline!=0 && now>=deadline)){
                Suspend(now<observed?"clock regression":"deadline");return false;
            }
            if((receiving!=null && next.Current!=receiving) || (active!=null && Owner.Current!=active)){
                Suspend("receiver instance lost");return false;
            }
            observed=now;
            return true;
        }
        private void Suspend(string why)
        {
            Failure=why;State=Phase.Suspended;
            // Do not issue another ticket, elect a writer or rewind on timeout.
            // A started step may be in doubt. Preserve the latest proven post.
            keys.Clear();
        }
        private void ArmDeadline(){deadline=checked(observed+Timeout);}
        private bool Current(Connection sender,long world,long epoch) =>
            Poll() && peers.Contains(sender) && world==Last.World && epoch==Epoch;
        internal Seat Focus(Connection sender,long world,long epoch,Guid vessel)
        {
            if(!Current(sender,world,epoch) || vessel!=Last.Vessel)return null;
            if(seats.TryGetValue(sender,out var previous))return previous;
            return seats[sender]=new Seat(sender,vessel,world);
        }
        internal bool Leave(Connection sender,Seat seat)
        {
            if(!Poll() || sender==null || seat==null || !seats.TryGetValue(sender,out var current) || current!=seat)return false;
            seats.Remove(sender);keys.Remove(current);
            if(sender==next)Suspend("recipient changed focus");
            return true;
        }
        internal bool Key(Connection sender,Seat seat,long epoch,long sequence,ulong mask)
        {
            if(seat==null || !Current(sender,seat.World,epoch) || !seats.TryGetValue(sender,out var current) ||
               seat!=current || sequence<=0 || (keys.TryGetValue(seat,out var old) && sequence<=old.Seq))return false;
            keys[seat]=(sequence,mask,checked(observed+1000));
            return true;
        }
        // A request is bound to the world, the physical epoch and the actual
        // target seat. Co-pilots retain independent keys throughout a move.
        internal Result Request(Connection sender,Seat seat,long epoch,long id)
        {
            if(seat==null || !Current(sender,seat.World,epoch) || !seats.TryGetValue(sender,out var current) ||
               current!=seat || sender==Owner || id<=0)return Result.Denied;
            if(State!=Phase.Live)
                return next==sender && id==attempt?Result.Duplicate:Result.Denied;
            next=sender;attempt=id;State=Phase.Draining;
            // A request arriving during a step cannot extend its existing lease.
            if(deadline==0)ArmDeadline();
            return Result.Accepted;
        }
        internal Step Offer()
        {
            if(!Poll() || State==Phase.AwaitingReadback)return null;
            if(issued!=null)return issued;
            ulong held=0;
            foreach(var k in keys.Values)if(observed<k.Until)held|=k.Mask;
            issued=new Step(Last,Epoch,Owner,held,State==Phase.Draining?attempt:0);
            if(deadline==0)ArmDeadline();
            return issued;
        }
        internal bool Start(Connection sender,Step step)
        {
            if(!Poll() || started || step==null || issued!=step || sender!=Owner || step.Writer!=sender)return false;
            started=true;
            return true;
        }
        internal Result Post(Connection sender,Step step,Snapshot s)
        {
            if(!Poll() || step==null || s==null || sender!=step.Writer || !peers.Contains(sender))return Result.Denied;
            if(step==completed && Last.Same(s))return Result.Duplicate;
            if(step!=issued || sender!=Owner || !started || step.Epoch!=Epoch ||
               s.World!=Last.World || s.Epoch!=Epoch || s.Source!=sender.Session ||
               s.Tick!=step.Tick || s.UtNs!=step.UtNs)return Result.Denied;
            if(!s.Valid() || !Last.SameHull(s) || s.EffectSequence<Last.EffectSequence){
                Suspend("invalid physical image or composition");return Result.Denied;
            }
            Last=s;completed=issued;issued=null;started=false;
            if(State==Phase.Draining && step.Attempt==attempt && !s.InteractionOpen){
                Frozen=new Delivery(s,attempt,next);
                State=Phase.AwaitingReadback;
                ArmDeadline();
            } else if(State==Phase.Live)deadline=0;
            return Result.Accepted;
        }
        // Only sent after installation with physics still disabled. The
        // comparison is exact because this model uses lossless test frames.
        private bool Expecting(Connection sender,Delivery message) =>
            Poll() && State==Phase.AwaitingReadback && message!=null && message==Frozen &&
            next==sender && sender==message.Destination && seats.ContainsKey(sender);
        // The trusted staging adapter reserves the delivery before any local
        // side effect. A pending callback is not a completed retry.
        internal Result BeginInstall(Connection sender,Delivery message,Receiver instance)
        {
            if(!Expecting(sender,message) || instance==null || sender.Current!=instance)return Result.Denied;
            if(receiving==null){receiving=instance;return Result.Accepted;}
            if(ready!=null && ready.Instance==instance && ready==instance.Confirmation)return Result.Duplicate;
            Suspend("unresolved installation");return Result.Denied;
        }
        internal Receipt FinishInstall(Connection sender,Delivery message,Receiver instance,Snapshot readback)
        {
            if(!Expecting(sender,message) || instance==null || instance!=receiving)return null;
            if(ready!=null || !message.Image.Same(readback)){
                Suspend("recipient failed to restore");return null;
            }
            return ready=new Receipt(message,instance,readback);
        }
        internal Result Ack(Connection sender,Delivery message,Receipt receipt)
        {
            if(!Poll() || message==null || sender!=message.Destination || !peers.Contains(sender) ||
               receipt==null || receipt.Message!=message || receipt.Instance!=sender.Current ||
               !message.Image.Same(receipt.Readback))return Result.Denied;
            if(receipt==committed)return Result.Duplicate;
            if(receipt!=ready || State!=Phase.AwaitingReadback || message!=Frozen || next!=sender || message.Attempt!=attempt ||
               !seats.ContainsKey(sender) || issued!=null || started)return Result.Denied;
            committed=ready;active=receiving;ready=null;receiving=null;Frozen=null;Owner=next;next=null;
            Epoch=checked(Epoch+1);
            State=Phase.Live;ArmDeadline();
            return Result.Accepted;
        }
        internal void Disconnect(Connection sender)
        {
            if(!Poll() || !peers.Remove(sender))return;
            if(seats.TryGetValue(sender,out var seat)){seats.Remove(sender);keys.Remove(seat);}
            if(sender==Owner || sender==next)Suspend("participant lost");
        }
        internal void Reject(Connection sender,Delivery message)
        {
            if(Poll() && message!=null && Frozen==message && sender==next)Suspend("recipient failed to restore");
        }
    }

    // Local staging model. Delivery references are looked up against the
    // server offer. The recipient never advances physics in this method.
    internal sealed class Receiver
    {
        private readonly Connection self;
        private bool installing;
        internal Receipt Confirmation { get; private set; }
        internal Snapshot Readback => Confirmation?.Readback;
        internal Receiver(Connection peer){self=peer;self.Bind(this);}
        internal Result Install(Authority host,Delivery delivery,Func<Snapshot,Snapshot> applyThenRead)
        {
            var start=host.BeginInstall(self,delivery,this);
            if(start!=Result.Accepted)return start;
            if(installing){host.Reject(self,delivery);return Result.Denied;}
            installing=true;
            Confirmation=null;
            try {
                var result=applyThenRead(delivery.Image);
                // Revalidate expiry, participant/focus and receiver identity
                // after arbitrary adapter code, before publishing a receipt.
                Confirmation=host.FinishInstall(self,delivery,this,result);
                return Confirmation==null?Result.Denied:Result.Accepted;
            }
            catch(Exception){host.Reject(self,delivery);return Result.Denied;}
            finally { installing=false; }
        }
    }
}
