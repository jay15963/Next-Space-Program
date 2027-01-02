using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace LmpClient.Nsp
{
    // The only state crossing the branch boundary is an intact, uncrewed landed
    // vessel. Neither FMRS_main_save nor the history recovered by FMRS is imported.
    internal sealed class SoloWorld : IFmrsFork
    {
        internal static readonly SoloWorld Instance=new SoloWorld();
        private Game present;
        private long owner, ticket;
        private Guid primary, stage;
        private double time;
        private ConfigNode result;
        private ProtoVessel touchdown;
        private Dictionary<uint,string> parts;
        private HashSet<Guid> others;
        internal Guid Primary => primary;
        internal Guid Stage => stage;
        internal ConfigNode Landed => result;
        internal double Time => time;

        private static Dictionary<uint,string> Parts(ProtoVessel v)
        {
            if (v==null || v.protoPartSnapshots==null || v.protoPartSnapshots.Count==0 ||
                v.protoPartSnapshots.Any(p=>p==null || p.flightID==0 || p.protoModuleCrew?.Count>0)) return null;
            var keys=new Dictionary<uint,string>();
            foreach (var p in v.protoPartSnapshots)
            {
                if (keys.ContainsKey(p.flightID)) return null;
                keys.Add(p.flightID,p.partName);
            }
            return keys;
        }

        private static bool Same(Dictionary<uint,string> a, Dictionary<uint,string> b) =>
            a!=null && b!=null && a.Count==b.Count &&
            a.All(p=>b.TryGetValue(p.Key,out var name) && name==p.Value);

        // KSP's ConfigNode constructors see the still-active scene's registry
        // and assign fresh persistent IDs. Repair only the detached clone, never
        // the live registry. Match the exact ordered hull before copying any ID.
        private static bool PreserveIdentity(ProtoVessel from,ProtoVessel to)
        {
            if (from==null || to==null || from.vesselID!=to.vesselID ||
                from.protoPartSnapshots.Count!=to.protoPartSnapshots.Count) return false;
            for (var i=0;i<from.protoPartSnapshots.Count;i++)
            {
                var a=from.protoPartSnapshots[i];
                var b=to.protoPartSnapshots[i];
                if (a.flightID!=b.flightID || a.partName!=b.partName) return false;
                b.persistentId=a.persistentId;
            }
            to.persistentId=from.persistentId;
            return true;
        }

        public bool TryIsolate(long session,long token,Guid id)
        {
            var v=FlightGlobals.ActiveVessel;
            if (v==null || !v.loaded || v.packed || v.id!=id || !v.orbitDriver.Ready ||
                v.situation!=Vessel.Situations.ORBITING || v.orbit.PeR<=v.mainBody.Radius+v.mainBody.atmosphereDepth ||
                v.ctrlState.mainThrottle>0.001f || HighLogic.CurrentGame.Mode!=Game.Modes.SANDBOX)
            {
                ScreenMessages.PostScreenMessage("FMRS • Deixe a nave principal em órbita estável, com o motor em repouso.",5f);
                return false;
            }
            var original=HighLogic.CurrentGame.Updated();
            var vessels=original.flightState.protoVessels;
            var saved=Game.GetCloneOf(original);
            var list=saved?.flightState?.protoVessels;
            if (list==null || list.Count(p=>p.vesselID==id)!=1 ||
                list.Count!=vessels.Count || list.GroupBy(p=>p.vesselID).Any(g=>g.Count()!=1)) return false;
            var byId=list.ToDictionary(p=>p.vesselID);
            foreach (var current in vessels)
                if (!byId.TryGetValue(current.vesselID,out var copy) || !PreserveIdentity(current,copy)) return false;
            owner=session; ticket=token; primary=id; stage=FmrsHooks.Selected;
            present=saved;
            time=saved.flightState.universalTime;
            parts=null; result=null; touchdown=null;
            others=new HashSet<Guid>(list.Select(p=>p.vesselID).Where(g=>g!=stage));
            Debug.Log("[NSP.FMRS] isolated primary ut="+time+" vessels="+list.Count);
            return stage!=Guid.Empty && stage!=primary && time>0;
        }

        internal bool Enter(Game replay,int index)
        {
            if (present==null || parts!=null || replay==present ||
                replay.flightState.universalTime>time) return false;
            var booster=replay.flightState.protoVessels[index];
            if (booster.vesselID!=stage || booster.landed || booster.splashed) return false;
            var keys=Parts(booster);
            if (keys==null) return false;
            foreach (var v in present.flightState.protoVessels)
            {
                if (v.vesselID==stage)
                {
                    if (v.landed || v.splashed || !Same(keys,Parts(v))) return false;
                }
                else if (v.protoPartSnapshots.Any(p=>keys.ContainsKey(p.flightID))) return false;
            }
            parts=keys;
            Debug.Log("[NSP.FMRS] replay ut="+replay.flightState.universalTime+" parts="+parts.Count);
            return true;
        }

        internal bool Capture()
        {
            if (result!=null) return true;
            var v=FlightGlobals.ActiveVessel;
            if (v==null || v.id!=stage || !FlightGlobals.ready || v.packed || !v.loaded ||
                !v.Landed || v.situation!=Vessel.Situations.LANDED || v.srfSpeed>0.5 ||
                v.GetCrewCount()!=0 || !v.IsControllable)
            {
                ScreenMessages.PostScreenMessage("FMRS • Pouse e pare o estágio antes de voltar.",4f);
                return false;
            }
            var pv=v.BackupVessel();
            if (!Same(parts,Parts(pv)) || !pv.landed || pv.splashed) return false;
            var node=new ConfigNode("VESSEL");
            pv.Save(node);
            touchdown=pv;
            result=node;
            Debug.Log("[NSP.FMRS] landing captured speed="+v.srfSpeed+" parts="+parts.Count);
            return true;
        }

        internal bool Restore(ref Game game,ref int index)
        {
            if (result==null || present==null || present.flightState.universalTime!=time) return false;
            var list=present.flightState.protoVessels;
            var landed=new ProtoVessel(result.CreateCopy(),present);
            if (landed.vesselID!=stage || !landed.landed || !Same(parts,Parts(landed)) ||
                !PreserveIdentity(touchdown,landed)) return false;
            int i=list.FindIndex(p=>p.vesselID==stage);
            if (i<0) list.Add(landed);
            else list[i]=landed;
            index=list.FindIndex(p=>p.vesselID==primary);
            if (index<0 || !others.SetEquals(list.Where(p=>p.vesselID!=stage).Select(p=>p.vesselID))) return false;
            present.flightState.activeVesselIdx=index;
            game=present;
            Debug.Log("[NSP.FMRS] preserved present ut="+time+" vessels="+list.Count);
            return true;
        }

        public bool TryReconcile(long session,long token)
        {
            if (session!=owner || token!=ticket || result==null || present==null ||
                !FlightGlobals.ready || FlightGlobals.ActiveVessel?.id!=primary ||
                Planetarium.GetUniversalTime()+0.001<time) return false;
            var found=FlightGlobals.Vessels.Where(v=>v!=null && v.id==stage).ToList();
            if (found.Count!=1 || !found[0].Landed || !Same(parts,Parts(found[0].protoVessel))) return false;
            Debug.Log("[NSP.FMRS] returned to primary ut="+Planetarium.GetUniversalTime());
            return true;
        }

        internal void Clear()
        {
            present=null; result=null; touchdown=null; parts=null; others=null;
            primary=stage=Guid.Empty; owner=ticket=0;
        }
    }
}
