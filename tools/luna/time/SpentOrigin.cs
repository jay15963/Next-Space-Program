using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using LmpClient.Systems.Lock;

namespace LmpClient.Nsp
{
    // Only the prelaunch in-place swap can authorize a wire/live PID difference.
    // The raw node is read on the Unity thread before KSP's constructor. The
    // swap, load and split must all reference the same complete batch. Neither
    // table keeps a Part, snapshot, Vessel, Packet or ProtoVessel alive.
    internal sealed class SpentOrigin
    {
        private const double MaxAge = 300;
        private static ConditionalWeakTable<ProtoPartSnapshot, Entry> snapshots = new ConditionalWeakTable<ProtoPartSnapshot, Entry>();
        private static ConditionalWeakTable<Part, Entry> live = new ConditionalWeakTable<Part, Entry>();
        private static object generation = new object();

        private sealed class Entry
        {
            internal Batch Batch;
            internal uint Flight, Wire, Local;
        }
        private sealed class Batch
        {
            internal long Session;
            internal object Generation;
            internal Guid Parent;
            internal WeakReference<ProtoVessel> Swapped;
            internal WeakReference<Vessel> Bound;
            internal string Owner;
            internal uint Root;
            internal int Count;
            internal double Stamp, Real;
            internal bool Loaded, Used;
        }

        // A capture exists for just one call to UpdateProtoInPlace.
        private Batch batch;
        private Vessel existing;
        private Entry[] entries;
        private bool captured, committed;
        private SpentOrigin() {}

        internal static void Reset()
        {
            generation = new object();
            snapshots = new ConditionalWeakTable<ProtoPartSnapshot, Entry>();
            live = new ConditionalWeakTable<Part, Entry>();
        }

        private static bool Refuse(string reason)
        {
            SpentDecoupler.Trace("origin skip " + reason);
            return false;
        }

        private static bool Fresh(Batch b,string phase)
        {
            double age = UnityEngine.Time.realtimeSinceStartup - b.Real;
            if (b.Generation != generation) return Refuse(phase+".generation");
            if (!ClockClient.HasClock || b.Session<=0 || ClockClient.Current.Session!=b.Session)
                return Refuse(phase+".session");
            if (!(age>=0 && age<=MaxAge)) return Refuse(phase+".age");
            // Loading a scene can stall the main thread. This step only binds
            // object references. Resolve rechecks both locks and clock freshness.
            if (phase=="load") return true;
            if (!(ClockClient.SecondsSinceFrame<1)) return Refuse(phase+".clock");
            if (ClockClient.Paused || ClockClient.Warping || ClockClient.Current.Rate!=1)
                return Refuse(phase+".rate");
            if (string.IsNullOrEmpty(b.Owner) || LockSystem.LockQuery.GetControlLockOwner(b.Parent)!=b.Owner)
                return Refuse(phase+".control");
            if (LockSystem.LockQuery.GetUpdateLockOwner(b.Parent)!=b.Owner)
                return Refuse(phase+".update");
            return true;
        }

        private static SpentOrigin Skip(string why) { Refuse("open."+why); return null; }

        internal static SpentOrigin Open(Vessel v, double time, string reason)
        {
            if (HighLogic.LoadedScene != GameScenes.SPACECENTER || v == null) return null;
            if (v.situation != Vessel.Situations.PRELAUNCH) return null;
            if (v.loaded || v.id == Guid.Empty) return Skip("live");
            if (v.protoVessel == null || v.protoVessel.vesselID != v.id) return Skip("proto");
            if (!ReferenceEquals(v.protoVessel.vesselRef,v) || !ReferenceEquals(FlightGlobals.FindVessel(v.id),v))
                return Skip("reference");
            if (!(time >= 0) || double.IsInfinity(time)) return Skip("time");
            if (!ClockClient.HasClock) return Skip("clock");
            // Periodic roster sync carries neither a reason nor an event UT.
            // It can prove only an exact repeat of an existing prelaunch tree.
            // Bound its age by our current session's observed time instead.
            if (time == 0)
            {
                if (!string.IsNullOrEmpty(reason)) return Skip("periodic-reason");
                time=ClockClient.Current.Ut;
                if (!(time > 0) || double.IsInfinity(time)) return Skip("periodic-ut");
                SpentDecoupler.Trace("origin periodic");
            }
            var b = new Batch { Parent=v.id, Session=ClockClient.Current.Session,
                Generation=generation, Stamp=time, Real=UnityEngine.Time.realtimeSinceStartup,
                Owner=LockSystem.LockQuery.GetControlLockOwner(v.id) };
            if (!Fresh(b,"open")) return null;
            return new SpentOrigin { batch=b, existing=v };
        }

        private static string One(ConfigNode n,string key)
        {
            var values=n?.GetValues(key);
            return values != null && values.Length == 1 ? values[0] : null;
        }

        // Require that the prior actual vessel already had the exact wire tree.
        // No inference from a single UID or from another vessel with the same PID.
        internal void Capture(ConfigNode raw)
        {
            if (captured) { entries=null; return; }
            captured=true;
            if(!Fresh(batch,"capture")) return;
            var before=existing?.protoVessel;
            var prior=before?.protoPartSnapshots;
            if (existing == null || existing.loaded || existing.id != batch.Parent ||
                !ReferenceEquals(FlightGlobals.FindVessel(batch.Parent),existing) ||
                before == null || !ReferenceEquals(before.vesselRef,existing) || before.vesselID != batch.Parent ||
                prior == null || prior.Count<2) { Refuse("capture.vessel"); return; }
            if (
                !Guid.TryParse(One(raw,"pid"),out var pid) || pid!=batch.Parent) { Refuse("capture.pid"); return; }
            if (!int.TryParse(One(raw,"root"),out var root) || root<0 || root>=prior.Count ||
                root!=before.rootIndex) { Refuse("capture.root"); return; }
            if(One(raw,"sit")!="PRELAUNCH") { Refuse("capture.situation"); return; }
            var nodes=raw.GetNodes("PART");
            if (nodes==null || nodes.Length!=prior.Count) { Refuse("prior-count"); return; }
            var all=new Entry[nodes.Length];
            var uids=new HashSet<uint>();
            var ids=new HashSet<uint>();
            for(int i=0;i<nodes.Length;i++)
            {
                var p=prior[i];
                if (!uint.TryParse(One(nodes[i],"uid"),out var uid) || uid==0 || !uids.Add(uid) ||
                    !uint.TryParse(One(nodes[i],"persistentId"),out var wire) || wire==0 || !ids.Add(wire) ||
                    p==null || p.flightID!=uid || p.persistentId!=wire || !ReferenceEquals(p.pVesselRef,before))
                    { Refuse("prior-part"); return; }
                all[i]=new Entry {Batch=batch, Flight=uid, Wire=wire};
            }
            batch.Count=all.Length;
            batch.Root=all[root].Flight;
            entries=all;
            SpentDecoupler.Trace($"origin captured n={batch.Count}");
        }

        // Called only after both Luna validation passes and UpdateProtoInPlace returned true.
        internal void Swapped(Vessel v, ProtoVessel proto)
        {
            if (committed || entries == null) return;
            committed=true;
            if(!Fresh(batch,"swap")) return;
            var list=proto?.protoPartSnapshots;
            if (!ReferenceEquals(v,existing) || v==null || v.loaded || v.id!=batch.Parent ||
                !ReferenceEquals(FlightGlobals.FindVessel(v.id),v) || !ReferenceEquals(v.protoVessel,proto) ||
                list==null || !ReferenceEquals(proto.vesselRef,v) || proto.vesselID!=v.id ||
                list.Count!=batch.Count || proto.rootIndex<0 || proto.rootIndex>=list.Count ||
                entries[proto.rootIndex].Flight!=batch.Root) { Refuse("swap"); return; }
            var wire=new HashSet<uint>();
            foreach(var e in entries) wire.Add(e.Wire);
            var local=new HashSet<uint>();
            int changed=0;
            for(int i=0;i<list.Count;i++)
            {
                var s=list[i];
                var e=entries[i];
                if(s==null || s.flightID!=e.Flight || s.persistentId==0 || !local.Add(s.persistentId) ||
                    !ReferenceEquals(s.pVesselRef,proto) || snapshots.TryGetValue(s,out _) ||
                    (s.persistentId!=e.Wire && wire.Contains(s.persistentId)))
                    { Refuse("swap-part"); return; }
                e.Local=s.persistentId;
                if(e.Local!=e.Wire) ++changed;
            }
            if(changed==0) { SpentDecoupler.Trace("origin unchanged"); return; }
            batch.Swapped=new WeakReference<ProtoVessel>(proto);
            for(int i=0;i<list.Count;i++) snapshots.Add(list[i],entries[i]);
            SpentDecoupler.Trace($"origin swap n={batch.Count} changed={changed}");
        }

        // Stock may replace part.protoPartSnapshot again during BackupVessel.
        // Promote the association once, while both references still agree.
        internal static void Loaded(Vessel v)
        {
            if(v==null || !HighLogic.LoadedSceneIsFlight) return;
            var proto=v.protoVessel;
            var list=proto?.protoPartSnapshots;
            if(list==null || !ReferenceEquals(proto.vesselRef,v) || v.id!=proto.vesselID ||
                list.Count==0 || list[0]==null || !snapshots.TryGetValue(list[0],out var first)) return;
            var b=first.Batch;
            if(b.Loaded) return;
            b.Loaded=true;
            if(!Fresh(b,"load")) return;
            if(!b.Swapped.TryGetTarget(out var source) || !ReferenceEquals(source,proto))
                { Refuse("load.proto"); return; }
            if(v.id!=b.Parent || v.rootPart==null || v.rootPart.flightID!=b.Root)
                { Refuse("load.root"); return; }
            if(list.Count!=b.Count || v.parts==null || v.parts.Count!=b.Count)
                { Refuse("load.count"); return; }
            if(!ReferenceEquals(FlightGlobals.FindVessel(v.id),v)) { Refuse("load.vessel"); return; }
            var keys=new HashSet<uint>();
            foreach(var s in list)
            {
                var p=s?.partRef;
                if(s==null || !snapshots.TryGetValue(s,out var e) || e.Batch!=b ||
                    !ReferenceEquals(s.pVesselRef,proto)) { Refuse("load.snapshot-ref"); return; }
                if(e.Flight!=s.flightID || e.Local!=s.persistentId) { Refuse("load.snapshot-id"); return; }
                if(p==null || !ReferenceEquals(p.protoPartSnapshot,s) || !ReferenceEquals(p.vessel,v))
                    { Refuse("load.part-ref"); return; }
                if(p.flightID!=e.Flight || p.persistentId!=e.Local)
                    { Refuse("load.part-id"); return; }
                if(!keys.Add(p.flightID) || live.TryGetValue(p,out _)) { Refuse("load.reuse"); return; }
            }
            foreach(var p in v.parts)
                if(p==null || !keys.Remove(p.flightID) || !ReferenceEquals(p.protoPartSnapshot?.partRef,p) ||
                    !snapshots.TryGetValue(p.protoPartSnapshot,out var e) || e.Batch!=b)
                    { Refuse("load-fleet"); return; }
            foreach(var s in list)
            {
                snapshots.TryGetValue(s,out var e);
                live.Add(s.partRef,e);
                snapshots.Remove(s);
            }
            b.Bound=new WeakReference<Vessel>(v);
            SpentDecoupler.Trace($"origin loaded n={b.Count} stale={!(ClockClient.SecondsSinceFrame<1)}");
        }

        // Freeze both identities at Begin. A split can never receive evidence
        // from a later proto, a different clock session or a subset of the batch.
        internal static bool Resolve(Vessel v,Part cut,double time,Dictionary<uint,uint> wire)
        {
            Batch b=null;
            foreach(var p in v.parts)
                if(live.TryGetValue(p,out var first)){ b=first.Batch; break; }
            if(b==null) { SpentDecoupler.Trace("origin exact-only"); return true; }
            if(b.Used) return Refuse("consumed");
            b.Used=true;
            if(!b.Loaded || !Fresh(b,"resolve")) return false;
            if(b.Bound==null || !b.Bound.TryGetTarget(out var bound) || !ReferenceEquals(bound,v))
                return Refuse("resolve.vessel");
            if(b.Parent!=v.id || b.Root!=v.rootPart.flightID || b.Count!=v.parts.Count)
                return Refuse("resolve.partition");
            if(!(time>b.Stamp && time-b.Stamp<=MaxAge)) return Refuse("resolve.ut");
            foreach(var p in v.parts)
            {
                if(!live.TryGetValue(p,out var e) || e.Batch!=b || e.Flight!=p.flightID ||
                    e.Local!=p.persistentId || !ReferenceEquals(p.vessel,v)) return Refuse("member");
                wire[p.flightID]=e.Wire;
            }
            SpentDecoupler.Trace($"origin linked n={b.Count} part={cut.flightID} wire={wire[cut.flightID]} local={cut.persistentId}");
            return true;
        }
    }
}
