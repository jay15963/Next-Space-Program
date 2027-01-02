using System;
using System.Reflection;
using LmpCommon.Enums;
using LmpCommon.Message.Data;
using UnityEngine;
using P = global::Nsp.Time.ManeuverWire;
using Watch = System.Diagnostics.Stopwatch;

namespace LmpClient.Nsp
{
    // All solver accesses, including the Radmin ModApi callback, run on
    // Unity's main thread. A replica never sends its local solver as a plan.
    internal static class ManeuverClient
    {
        private static readonly FieldInfo Limit=typeof(PatchedConicSolver).GetField(
            "patchLimit",BindingFlags.NonPublic|BindingFlags.Instance);
        private static double Now => Watch.GetTimestamp()/(double)Watch.Frequency;
        private static long session, visit, sequence;
        private static Guid vessel;
        private static bool pilot, install;
        private static PatchedConicSolver solver;
        private static P head, pending;
        private static double retry, sampleAt, checkAt, warnAt;
        private static int originalLimit, previewLimit;
        private static CelestialBody originalTarget, previewTarget;

        private static int Patches(PatchedConicSolver s) =>
            Limit==null ? 0 : Math.Max(1,Math.Min(128,(int)Limit.GetValue(s)));

        private static void RestoreProjection()
        {
            if(solver!=null && previewLimit>=0)
            {
                if(Limit!=null && Patches(solver)==previewLimit) Limit.SetValue(solver,originalLimit);
                if(solver.targetBody==previewTarget) solver.targetBody=originalTarget;
            }
            previewLimit=-1;
            previewTarget=originalTarget=null;
        }

        private static void Reset()
        {
            RestoreProjection();
            solver=null;
            vessel=Guid.Empty;
            head=pending=null;
            session=sequence=0;
            retry=sampleAt=checkAt=0;
            install=false;
        }

        private static void Send(P packet) => FlightChannel.Send(P.Channel,packet.Encode());

        private static P Packet(byte op) => new P { Op=op, Session=session, Visit=visit,
            Revision=head?.Revision??0, Vessel=vessel };

        private static void Warn(string label)
        {
            if(Now<warnAt) return;
            warnAt=Now+8;
            Debug.LogWarning("[NSP] Flight plan: "+label);
            LunaScreenMsg.PostScreenMessage("NSP • Sincronização da manobra pendente.",
                4f,ScreenMessageStyle.UPPER_CENTER);
        }

        internal static bool Receive(ModMsgData data)
        {
            if(data.ModName!=P.Channel) return false;
            if(!data.Reliable || data.Relay || session==0) return true;
            var packet=P.Read(data.Data,data.NumBytes);
            if(packet==null || packet.Session!=session || packet.Visit!=visit ||
               packet.Vessel!=vessel || (packet.Seq!=0 && packet.Seq!=pending?.Seq)) return true;
            if(packet.Op==P.Error) { Warn("server I/O"); return true; }
            if((packet.Op!=P.State && packet.Op!=P.Refused) ||
               (head!=null && packet.Revision<head.Revision)) return true;
            if(packet.Seq==0 && head!=null && packet.Revision==head.Revision) return true;
            bool ack=packet.Seq!=0 && packet.Op==P.State && packet.SamePlan(pending);
            head=packet;
            pending=null;
            // Do not erase further local drag updates while our ACK was in flight.
            install=!ack;
            sampleAt=0;
            return true;
        }

        private static P Capture(PatchedConicSolver s)
        {
            var list=s.maneuverNodes;
            if(list==null || list.Count>P.MaxNodes) return null;
            var p=Packet(P.Set);
            p.Seq=sequence+1;
            if(list.Count==0) return p;
            p.Patches=Patches(s);
            p.Target=s.targetBody==null ? -1 : s.targetBody.flightGlobalsIndex;
            p.Nodes=new P.Node[list.Count];
            for(int i=0;i<list.Count;i++)
            {
                var n=list[i];
                if(n==null) return null;
                p.Nodes[i]=new P.Node(n.UT,n.DeltaV.x,n.DeltaV.y,n.DeltaV.z);
            }
            return p.Valid()?p:null;
        }

        // Recompute the pilot's patched conics, including SOI transitions, on
        // the local orbit. Do not call SetVesselTarget or switch map focus:
        // the spectator can still select a docking port or another vessel.
        private static bool Projection(P state)
        {
            if(state.Nodes.Length==0) { RestoreProjection(); return true; }
            CelestialBody body=null;
            if(state.Target>=0)
            {
                if(FlightGlobals.Bodies==null) return false;
                foreach(var item in FlightGlobals.Bodies)
                    if(item!=null && item.flightGlobalsIndex==state.Target) { body=item; break; }
                if(body==null) return false;
            }
            if(previewLimit<0)
            {
                originalLimit=Patches(solver);
                originalTarget=solver.targetBody;
            }
            previewTarget=body;
            previewLimit=Math.Min(state.Patches,Math.Max(1,solver.maxTotalPatches-1));
            if(Limit!=null && previewLimit>0) Limit.SetValue(solver,previewLimit);
            solver.targetBody=body;
            return true;
        }

        private static bool Apply(P state)
        {
            if(!Projection(state)) return false;
            var nodes=solver.maneuverNodes;
            while(nodes.Count>state.Nodes.Length)
            {
                int before=nodes.Count;
                nodes[before-1].RemoveSelf();
                if(nodes.Count>=before) return false;
            }
            for(int i=0;i<state.Nodes.Length;i++)
            {
                var input=state.Nodes[i];
                var node=i<nodes.Count?nodes[i]:solver.AddManeuverNode(input.UT);
                if(node==null || nodes.Count<=i) return false;
                if(node.attachedGizmo!=null) node.DetachGizmo();
                node.UT=input.UT;
                node.DeltaV=new Vector3d(input.X,input.Y,input.Z);
            }
            solver.UpdateFlightPlan();
            return nodes.Count==state.Nodes.Length;
        }

        // Refuse a stale F5 rather than silently snapshotting a previous edit.
        internal static bool CanSnapshot(Vessel v)
        {
            if(v==null) return false;
            if(v.isEVA) return true;
            try
            {
                var native=v.patchedConicSolver;
                if(native==null || native.maneuverNodes==null)
                    return vessel!=v.id || (pending==null && !install);
                if(v.id!=vessel || !pilot || native!=solver || head==null || install || pending!=null)
                    return native.maneuverNodes.Count==0 && (v.id!=vessel || (pending==null && !install));
                return head.SamePlan(Capture(native));
            }
            catch(Exception) { return false; }
        }

        private static void UpdatePlan()
        {
            if(MainSystem.NetworkState!=ClientState.Running || !ClockClient.HasClock ||
               !HighLogic.LoadedSceneIsFlight) { Reset(); return; }
            if(!FlightGlobals.ready || ClockClient.Paused || ClockClient.SecondsSinceFrame>2) return;
            var v=FlightGlobals.ActiveVessel;
            if(v==null || v.isEVA || v.id==Guid.Empty || v.state==Vessel.State.DEAD)
            { Reset(); return; }
            var s=v.patchedConicSolver;
            if(!v.loaded || v.vesselSpawning || s==null || s.maneuverNodes==null ||
               s.patches==null || s.patches.Count==0 || !s.patches[0].activePatch) return;
            bool own=FlightChannel.Own(v.id);
            if(v.id!=vessel || s!=solver || pilot!=own || session!=ClockClient.Current.Session)
            {
                Reset();
                ++visit;
                session=ClockClient.Current.Session;
                vessel=v.id;
                pilot=own;
                solver=s;
                checkAt=Now+2;
            }
            double now=Now;
            if(head==null || pending!=null)
            {
                if(now>=retry)
                {
                    Send(pending??Packet(P.Open));
                    retry=now+.55;
                }
                return;
            }
            if(now>=checkAt) { Send(Packet(P.Check)); checkAt=now+2; }
            if(now<sampleAt) return;
            sampleAt=now+.10;
            var live=Capture(s);
            if(live==null) { Warn("invalid or oversized plan"); return; }
            if(install || !pilot)
            {
                // A local replica may lose its nodes on a proto refresh. Check
                // the solver as well as the revision, even without a new packet.
                if(!head.SamePlan(live) && !Apply(head)) return;
                install=false;
                return;
            }
            if(head.SamePlan(live)) return;
            if(live.Nodes.Length==0) RestoreProjection();
            sequence=live.Seq;
            pending=live;
            retry=now+.55;
            Send(live);
        }

        internal static void Tick()
        {
            try { UpdatePlan(); }
            catch(Exception e) { Warn(e.GetType().Name); }
        }
    }
}
