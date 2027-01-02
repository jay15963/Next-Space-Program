using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Context;
using Locks=Server.System.LockSystem;
using P=Nsp.Time.ManeuverWire;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private sealed partial class Seat
        {
            internal Guid PlanVessel;
            internal long PlanVisit, PlanSeq;
        }

        private readonly Dictionary<Guid,P> maneuvers=new Dictionary<Guid,P>();
        private void ResetManeuvers() => maneuvers.Clear();
        private static string PlanPath(Guid id) =>
            Path.Combine(ServerContext.UniverseDirectory,"NSP-Plan-"+id.ToString("N")+".bin");

        // The stock Luna serializer deliberately clears FLIGHTPLAN. A separate
        // file per vessel survives proto refreshes, switches, restarts and F9.
        // Persist an empty plan too: a deletion must fence an old pilot's edit.
        private P LoadPlan(Guid id)
        {
            if(maneuvers.TryGetValue(id,out var plan)) return plan;
            string path=PlanPath(id);
            if(!File.Exists(path)) return new P { Vessel=id, Op=P.State, Session=1, Visit=1 };
            var info=new FileInfo(path);
            if((info.Attributes&FileAttributes.ReparsePoint)!=0 ||
               info.Length<=32 || info.Length>P.MaxBytes+32) throw new InvalidDataException();
            byte[] bytes=File.ReadAllBytes(path);
            int count=bytes.Length-32;
            if(!SHA256.HashData(bytes.AsSpan(0,count)).AsSpan().SequenceEqual(bytes.AsSpan(count)))
                throw new InvalidDataException();
            plan=P.Read(bytes,count);
            if(plan==null || plan.Op!=P.State || plan.Vessel!=id || plan.Seq!=0 || plan.Revision==0)
                throw new InvalidDataException();
            maneuvers[id]=plan;
            return plan;
        }

        private P StorePlan(P input)
        {
            var state=new P { Op=P.State, Session=1, Visit=1, Vessel=input.Vessel,
                Revision=checked(input.Revision+1), Nodes=input.Nodes,
                Target=input.Target, Patches=input.Patches };
            byte[] bytes=state.Encode();
            string path=PlanPath(state.Vessel);
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                file.Write(bytes,0,bytes.Length);
                file.Write(SHA256.HashData(bytes),0,32);
                file.Flush(true);
            }
            File.Move(tmp,path,true);
            maneuvers[state.Vessel]=state;
            return state;
        }

        private static void PlanReply(Seat s,P plan,byte op,long seq=0)
        {
            var p=new P { Op=op, Session=s.Session, Visit=s.PlanVisit, Seq=seq,
                Revision=plan.Revision, Vessel=plan.Vessel, Nodes=plan.Nodes,
                Target=plan.Target, Patches=plan.Patches };
            Deliver(s.Connection,P.Channel,p.Encode());
        }

        private bool ManeuverMessage(ClientStructure client,IClientMessageBase msg)
        {
            if(!(msg.Data is ModMsgData data) || data.ModName!=P.Channel) return false;
            msg.Handled=true;
            if(!client.Authenticated || msg.VersionMismatch || data.Relay || !data.Reliable) return true;
            var p=P.Read(data.Data,data.NumBytes);
            if(p==null || (p.Op!=P.Open && p.Op!=P.Check && p.Op!=P.Set)) return true;
            lock(gate)
            {
                if(clock==null || quickClosing || returning!=0 || !seats.TryGetValue(client,out var s) ||
                   !ReferenceEquals(s.Connection,client) || s.Session!=p.Session || s.Leaving ||
                   !s.Linked || !s.Ready || s.Interrupted || p.Visit<s.PlanVisit || clock.Paused ||
                   s.ActiveVessel!=p.Vessel) return true;

                if(p.Op==P.Open && p.Visit>s.PlanVisit)
                {
                    s.PlanVisit=p.Visit; s.PlanVessel=p.Vessel; s.PlanSeq=0;
                }
                if(s.PlanVisit!=p.Visit || s.PlanVessel!=p.Vessel) return true;
                try
                {
                    var plan=LoadPlan(p.Vessel);
                    if(p.Op!=P.Set)
                    {
                        if(p.Op==P.Open || p.Revision!=plan.Revision) PlanReply(s,plan,P.State);
                        return true;
                    }
                    if(p.Seq<s.PlanSeq || quick!=null) return true;
                    if(!Locks.LockQuery.ControlLockBelongsToPlayer(p.Vessel,client.PlayerName))
                    {
                        s.PlanSeq=p.Seq;
                        PlanReply(s,plan,P.Refused,p.Seq);
                        return true;
                    }
                    // A lost ACK is harmless. Never write from a previous base,
                    // even if this player regained control since the first edit.
                    if(p.Seq==s.PlanSeq || p.Revision!=plan.Revision || p.SamePlan(plan))
                    {
                        s.PlanSeq=p.Seq;
                        PlanReply(s,plan,p.SamePlan(plan)?P.State:P.Refused,p.Seq);
                        return true;
                    }
                    var next=StorePlan(p);
                    s.PlanSeq=p.Seq;
                    PlanReply(s,next,P.State,p.Seq);
                    foreach(var peer in seats.Values)
                    {
                        if(peer==s || peer.Leaving || !peer.Linked || !peer.Ready ||
                           !peer.Connection.Authenticated || peer.ActiveVessel!=next.Vessel ||
                           peer.PlanVessel!=next.Vessel) continue;
                        PlanReply(peer,next,P.State);
                    }
                    if(plan.Nodes.Length!=next.Nodes.Length)
                        Log($"plan revision={next.Revision} nodes={next.Nodes.Length}");
                }
                catch(Exception e)
                {
                    Log($"flight plan unavailable: {e.GetType().Name}");
                    PlanReply(s,new P { Vessel=p.Vessel },P.Error,p.Seq);
                }
            }
            return true;
        }
    }
}
