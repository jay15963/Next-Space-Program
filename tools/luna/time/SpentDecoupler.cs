using System;
using System.Collections.Generic;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;

namespace LmpClient.Nsp
{
    // Unity thread. One spectator, one fresh binary split. No KSP actions.
    // Observe only the validated snapshots. Do not retain pointers to Luna's queue.
    internal sealed class SpentDecoupler
    {
        private const string ChildReason = "Part decoupled (new vessel)";
        private const string ParentReason = "Part decoupled";
        private const string DriftReason = "Part count drift (active vessel)";
        private static SpentDecoupler pending;
        private object ticket;
        private readonly Dictionary<uint,Part> parts = new Dictionary<uint,Part>();
        private readonly Dictionary<uint,uint> persistent = new Dictionary<uint,uint>();
        private readonly Dictionary<uint,uint> wire = new Dictionary<uint,uint>();
        private readonly HashSet<uint> lower = new HashSet<uint>();
        private HashSet<uint> childIds, parentIds;
        private Dictionary<uint,uint> driftOwners;
        private Dictionary<uint,uint> childOwners, inventoryOwners;
        private ChildShape acceptedShape;
        private Guid parentId, childId;
        private Vessel parent, child;
        private Part root;
        private ModuleDecouple module;
        private EngineWitness engine;
        private bool stageWitness, disabledWitness;
        private string owner;
        private double splitTime, childTime = -1, parentTime = -1, driftTime = -1;
        private long session, revision;

        internal static void Clear() => pending = null;
        internal static void EngineField(Vessel v,uint part,string module,string field,bool value) =>
            EngineWitness.Field(pending?.engine,v,part,module,field,value);

        // A flag in an ordinary installation alone must not enable diagnostics.
        // Called only on event transitions, never on an idle frame.
        internal static bool Tracing =>
            System.IO.File.Exists(System.IO.Path.Combine(KSPUtil.ApplicationRootPath,"lab.test")) &&
            System.IO.File.Exists(System.IO.Path.Combine(KSPUtil.ApplicationRootPath,"nsp-spent.trace"));
        internal static void Trace(string reason)
        {
            if (Tracing) LunaLog.Log("NSP spent " + reason);
        }

        private static SpentDecoupler Reject(string reason)
        {
            Clear();
            Trace("reject " + reason);
            return null;
        }

        internal static void Expire()
        {
            if (pending == null) return;
            string reason = pending.Context();
            if (reason != null) Reject(reason);
        }

        private static bool Ready(Vessel v)
        {
            return v != null && v.loaded && !v.packed && !v.isEVA && v.state != Vessel.State.DEAD &&
                v.parts != null && v.rootPart != null;
        }

        private string Context()
        {
            double age = Planetarium.GetUniversalTime() - splitTime;
            if (!(age >= 0 && age <= 8 && ClockClient.SecondsSinceFrame < 1)) return "time.window";
            if (!ClockClient.HasClock || ClockClient.Current.Session != session || session <= 0 ||
                ClockClient.Current.Revision != revision || ClockClient.Current.Rate != 1 ||
                ClockClient.Paused || ClockClient.Warping) return "authority.session";
            if (!HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || !VesselCommon.IsSpectating ||
                FlightKeys.Joined != parentId || !Ready(parent) || parent != FlightGlobals.ActiveVessel ||
                parent.id != parentId || FlightGlobals.FindVessel(parentId) != parent) return "authority.parent";
            if (string.IsNullOrEmpty(owner) || LockSystem.LockQuery.GetControlLockOwner(parentId) != owner ||
                LockSystem.LockQuery.GetUpdateLockOwner(parentId) != owner ||
                LockSystem.LockQuery.ControlLockExists(childId)) return "authority.locks";
            string lowerOwner = LockSystem.LockQuery.GetUpdateLockOwner(childId);
            if (!string.IsNullOrEmpty(lowerOwner) && lowerOwner != owner) return "authority.child";
            return null;
        }

        // No effect on the underlying event even when this optional witness fails.
        internal static SpentDecoupler Begin(Vessel v, Part cut, uint id, Guid remote, double time)
        {
            Clear();
            if (!ClockClient.HasClock || !Ready(v) || v.parts.Count < 2 || cut == null ||
                id == 0 || cut.flightID != id || cut.vessel != v || cut == v.rootPart ||
                remote == Guid.Empty || remote == v.id || FlightGlobals.FindVessel(remote) != null ||
                v.id == Guid.Empty) return Reject("event.identity");
            if (!(time > 0) || Planetarium.GetUniversalTime() - time > 1) return Reject("time.event");
            var w = new SpentDecoupler {
                parent = v, parentId = v.id, childId = remote, splitTime = time, root = cut,
                owner = LockSystem.LockQuery.GetControlLockOwner(v.id),
                session = ClockClient.Current.Session, revision = ClockClient.Current.Revision
            };
            var reason = w.Context();
            if (reason != null) return Reject(reason);
            var distinct = new HashSet<uint>();
            foreach (var p in v.parts)
            {
                if (p == null || p.vessel != v || p.flightID == 0 || w.parts.ContainsKey(p.flightID) ||
                    p.persistentId == 0 || !distinct.Add(p.persistentId)) return Reject("event.parts");
                w.parts.Add(p.flightID,p);
                w.persistent.Add(p.flightID,p.persistentId);
                w.wire.Add(p.flightID,p.persistentId);
            }
            if (!w.parts.TryGetValue(id,out var original) || original != cut) return Reject("event.cut");
            if (!w.UniqueModule(true) || w.module.isDecoupled) return Reject("module.initial");
            if (!SpentOrigin.Resolve(v,cut,time,w.wire)) return Reject("origin.invalid");
            return w;
        }

        private bool UniqueModule(bool capture)
        {
            if (root == null || root.Modules == null) return false;
            ModuleDecouple one = null;
            for (int i=0; i<root.Modules.Count; ++i)
            {
                var m = root.Modules[i];
                if (m == null) return false;
                if (!(m is ModuleDecouplerBase)) continue;
                if (m.GetType() != typeof(ModuleDecouple) || one != null || m.part != root) return false;
                one = (ModuleDecouple)m;
            }
            if (capture) module = one;
            return one != null && one == module;
        }

        internal void Separated(Vessel result)
        {
            var reason = Context();
            if (reason != null) { Reject(reason); return; }
            if (result == null || result.id != childId || result == parent ||
                result.parts == null || result.parts.Count == 0 || parent.parts.Count == 0 ||
                result.parts.Count + parent.parts.Count != parts.Count || root == null ||
                result.rootPart != root || root.vessel != result) { Reject("event.partition"); return; }
            child = result;
            foreach (var p in child.parts)
                if (p == null || !lower.Add(p.flightID)) { Reject("event.childIds"); return; }
            if (!MatchLive(child,true) || !MatchLive(parent,false)) { Reject("event.fleet"); return; }
            pending = this;
            engine=EngineWitness.Start(parent,child,owner,session,revision,splitTime);
            Trace($"split part={root.flightID} count={parts.Count}->{parent.parts.Count}+{lower.Count}");
        }

        private int Count(bool isChild) => isChild ? lower.Count : parts.Count - lower.Count;

        private bool MatchLive(Vessel v, bool isChild)
        {
            if (v.parts.Count != Count(isChild)) return false;
            var seen = new HashSet<uint>();
            foreach (var p in v.parts)
            {
                if (p == null || p.vessel != v || !seen.Add(p.flightID) ||
                    !parts.TryGetValue(p.flightID, out var original) || original != p ||
                    p.persistentId != persistent[p.flightID] || lower.Contains(p.flightID) != isChild) return false;
            }
            return v.rootPart != null && seen.Contains(v.rootPart.flightID) && parts[v.rootPart.flightID] == v.rootPart;
        }

        private string Both()
        {
            var reason = Context();
            if (reason != null) return reason;
            if (!Ready(child) || child.id != childId || FlightGlobals.FindVessel(childId) != child ||
                child.rootPart != root || !MatchLive(parent,false) || !MatchLive(child,true)) return "event.fleet";
            return UniqueModule(false) ? null : "module.changed";
        }

        // This receipt lives in one Unity queue iteration, never in the recycled
        // VesselProto. KSP may legitimately replace persistentId during new
        // ProtoVessel when an existing live part already owns the original id.
        internal sealed class Packet : IDisposable
        {
            private readonly struct Pair
            {
                internal readonly uint Flight, Persistent;
                internal Pair(uint flight, uint persistent) { Flight=flight; Persistent=persistent; }
            }
            private readonly Guid id;
            private readonly double time;
            private readonly bool force;
            private readonly string reason;
            private readonly object token = new object();
            private Pair[] pairs;
            internal ChildShape Shape;
            private bool finished;

            internal static Packet Open(Guid id, double time, bool force, string reason)
            {
                var w = pending;
                if (w == null || (id != w.parentId && id != w.childId)) return null;
                if (w.ticket != null) { Reject("proto.overlap"); return null; }
                return new Packet(w,id,time,force,reason);
            }

            private Packet(SpentDecoupler w, Guid id, double time, bool force, string reason)
            {
                this.id=id;
                this.time=time;
                this.force=force;
                this.reason=reason;
                w.ticket=token;
            }

            private static string One(ConfigNode node,string key)
            {
                var values = node?.GetValues(key);
                return values != null && values.Length == 1 ? values[0] : null;
            }

            internal void Capture(ConfigNode raw)
            {
                var w = pending;
                if (finished || w == null || w.ticket != token) return;
                if (pairs != null) { Reject("proto.duplicate-capture"); return; }
                if (!Guid.TryParse(One(raw,"pid"),out var pid) || pid != id ||
                    !int.TryParse(One(raw,"root"),out var rootIndex))
                    { Reject("proto.raw-identity"); return; }

                bool child = id == w.childId;
                var nodes = raw.GetNodes("PART");
                if (nodes == null || nodes.Length != w.Count(child) || rootIndex < 0 || rootIndex >= nodes.Length)
                    { Reject("proto.raw-count"); return; }
                var original = new Pair[nodes.Length];
                var seen = new HashSet<uint>();
                for (int i=0; i<nodes.Length; ++i)
                {
                    if (!uint.TryParse(One(nodes[i],"uid"),out var flight) ||
                        !uint.TryParse(One(nodes[i],"persistentId"),out var persistent) ||
                        !seen.Add(flight) || !w.wire.TryGetValue(flight,out var old) ||
                        w.lower.Contains(flight) != child)
                        { Reject("proto.raw-parts"); return; }
                    if (old != persistent)
                    {
                        Trace($"origin mismatch part={flight} wire={persistent} expected={old} local={w.persistent[flight]}");
                        Reject("proto.raw-pid"); return;
                    }
                    original[i]=new Pair(flight,persistent);
                }
                Part cut = child ? w.root : w.parent?.rootPart;
                if (cut == null || cut.flightID != original[rootIndex].Flight)
                    { Reject("proto.raw-root"); return; }
                pairs=original;
                if (child)
                {
                    Shape = new ChildShape(raw,nodes);
                    if (time != 0) w.engine?.Capture(nodes);
                }
            }

            internal bool Matches(int index,uint flight,uint original)
            {
                return pairs != null && index >= 0 && index < pairs.Length &&
                    pairs[index].Flight == flight && pairs[index].Persistent == original;
            }

            internal void Accept(ProtoVessel proto)
            {
                var w = pending;
                if (finished || w == null || w.ticket != token) return;
                finished=true;
                w.ticket=null;
                if (pairs == null || proto == null) { Reject("proto.incomplete"); return; }
                Observe(id,proto,time,force,reason,this);
            }

            public void Dispose()
            {
                if (!finished && pending?.ticket == token) Reject("proto.creation-or-validation");
                finished=true;
                pairs=null;
            }
        }

        // The periodic inventory reply has no event time or reason. It
        // cannot stand in for either side of a split. Recognize one copy
        // of the child only after its timestamped image was validated.
        // Snapshot values, never references to Luna's recycled ConfigNodes.
        internal sealed class ChildShape
        {
            private readonly List<string> fields = new List<string>();
            private bool complete = true;
            internal void Count(int n) => fields.Add(n.ToString(System.Globalization.CultureInfo.InvariantCulture));
            private void Add(ConfigNode node, params string[] keys)
            {
                foreach (var key in keys)
                {
                    var values = node.GetValues(key);
                    if (values == null) { complete=false; return; }
                    Count(values.Length);
                    fields.AddRange(values);
                }
            }

            internal ChildShape(ConfigNode vessel, ConfigNode[] nodes)
            {
                Add(vessel,"root","stg","type","sit");
                foreach (var p in nodes)
                {
                    Add(p,"uid","persistentId","name","parent","attN","srfN","istg","dstg","sqor","sepI");
                    var modules = p.GetNodes("MODULE");
                    if (modules == null) { complete=false; return; }
                    Count(modules.Length);
                    foreach (var m in modules)
                    {
                        var names = m?.GetValues("name");
                        AddModule(names != null && names.Length == 1 ? names[0] : null,m);
                    }
                }
            }

            internal void AddModule(string name, ConfigNode data)
            {
                if (string.IsNullOrEmpty(name) || data == null) { complete=false; return; }
                fields.Add(name);
                if (name == "ModuleDecouple" || name == "ModuleAnchoredDecoupler")
                    Add(data,"isDecoupled","stagingEnabled");
                if (name == "ModuleEngines" || name == "ModuleEnginesFX")
                    Add(data,"EngineIgnited","engineShutdown","flameout","stagingEnabled","thrustPercentage");
            }

            internal bool Same(ChildShape other)
            {
                if (!complete || other == null || !other.complete || fields.Count != other.fields.Count) return false;
                for (int i=0;i<fields.Count;i++)
                    if (fields[i] != other.fields[i]) return false;
                return true;
            }
        }

        private string CheckWire(ProtoVessel proto, bool isChild, Packet packet, bool drift, bool inventory = false)
        {
            var list = proto?.protoPartSnapshots;
            if (list == null || list.Count != Count(isChild) ||
                proto.vesselID != (isChild ? childId : parentId) || proto.rootIndex < 0 ||
                proto.rootIndex >= list.Count || list[proto.rootIndex]?.flightID != (isChild ? root : parent.rootPart).flightID)
                return "proto.identity";
            var seen = new HashSet<uint>();
            var used = new HashSet<uint>();
            var known = new HashSet<uint>(persistent.Values);
            known.UnionWith(wire.Values);
            int index=0, remapped=0;
            bool spent = false, staged = false, disabled = false;
            foreach (var p in list)
            {
                if (p == null || !seen.Add(p.flightID) || !parts.ContainsKey(p.flightID) ||
                    lower.Contains(p.flightID) != isChild || p.modules == null ||
                    !packet.Matches(index++,p.flightID,wire[p.flightID])) return "proto.parts";
                if (p.persistentId == 0 || !used.Add(p.persistentId)) return "proto.remapped-id";
                // The first parent image may have its own constructor remaps.
                // A later snapshot may never reuse one for a different part.
                if (driftOwners != null && driftOwners.TryGetValue(p.persistentId,out var ownerId) &&
                    ownerId != p.flightID) return "proto.remapped-drift";
                if ((childOwners != null && childOwners.TryGetValue(p.persistentId,out var canonicalId) &&
                     canonicalId != p.flightID) ||
                    (inventoryOwners != null && inventoryOwners.TryGetValue(p.persistentId,out var syncId) &&
                     syncId != p.flightID)) return "proto.remapped-inventory";
                if (isChild)
                {
                    // Include reconstructed module state after validation.
                    packet.Shape.Count(p.modules.Count);
                    foreach (var m in p.modules) packet.Shape.AddModule(m?.moduleName,m?.moduleValues);
                }
                if (wire[p.flightID] != p.persistentId)
                {
                    if (known.Contains(p.persistentId)) return "proto.remapped-alias";
                    ++remapped;
                }
                if (!isChild || p.flightID != root.flightID) continue;
                foreach (var m in p.modules)
                {
                    if (m == null || string.IsNullOrEmpty(m.moduleName) ||
                        m.moduleName == "ModuleAnchoredDecoupler") return "module.type";
                    if (m.moduleName != "ModuleDecouple") continue;
                    if (spent) return "module.duplicate";
                    var flags = m.moduleValues?.GetValues("isDecoupled");
                    if (flags == null || flags.Length != 1 || !bool.TryParse(flags[0],out spent))
                        return "module.flag-invalid";
                    if (!spent) return "module.flag-false";
                    // The stock module sets isDecoupled immediately, then
                    // clears stagingEnabled on its next LateUpdate. The
                    // validated child packet can describe either frame.
                    var stage = m.moduleValues.GetValues("stagingEnabled");
                    staged = stage != null && stage.Length == 1 &&
                        bool.TryParse(stage[0], out _);
                    disabled = staged && bool.TryParse(stage[0],out var enabled) && !enabled;
                    Trace("wire staging=" + (staged ? stage[0] : "unknown"));
                }
            }
            if (spent != isChild) return "module.missing";
            // Both protos may get fresh local IDs from the KSP constructor.
            // Keep the latest canonical set per side and, independently, the
            // intermediate mapping until the event is consumed or discarded.
            if ((isChild ? parentIds : childIds)?.Overlaps(used) == true) return "proto.remapped-pair";
            if (drift)
            {
                driftOwners = new Dictionary<uint,uint>();
                foreach (var p in list) driftOwners.Add(p.persistentId,p.flightID);
            }
            else if (isChild)
            {
                if (inventory || inventoryOwners != null)
                    if (acceptedShape == null || !acceptedShape.Same(packet.Shape) ||
                        stageWitness != staged || disabledWitness != disabled) return "inventory.shape";
                var owners = new Dictionary<uint,uint>();
                foreach (var p in list) owners.Add(p.persistentId,p.flightID);
                if (inventory)
                {
                    inventoryOwners = owners;
                    return null;
                }
                childOwners = owners;
                childIds = used;
                acceptedShape = packet.Shape;
                stageWitness = staged;
                disabledWitness = disabled;
            }
            else parentIds = used;
            if (remapped > 0) Trace($"validated remaps count={remapped}");
            return null;
        }

        // Luna drains one FIFO per GUID in unspecified dictionary order. The
        // child must be stamped no later than the parent regardless of drain
        // order. A replay cannot replace either stamp or extend the deadline.
        private static void Observe(Guid id, ProtoVessel proto, double time, bool force, string reason, Packet packet)
        {
            var w = pending;
            if (w == null || (id != w.parentId && id != w.childId)) return;
            bool childPacket = id == w.childId;
            double prior = childPacket ? w.childTime : w.parentTime;
            double other = childPacket ? w.parentTime : w.childTime;
            bool ordered = (prior < 0 || prior == time) &&
                (other < 0 || (childPacket ? time <= other : other <= time));
            var why = w.Both();
            if (why != null) { Reject(why); return; }
            if (childPacket && time == 0 && !force && string.IsNullOrEmpty(reason) &&
                prior >= w.splitTime && w.inventoryOwners == null &&
                Planetarium.GetUniversalTime() <= w.splitTime + 2)
            {
                why = w.CheckWire(proto,true,packet,false,true);
                if (why != null) { Reject(why + " inventory"); return; }
                Trace("verified child inventory copy");
                return;
            }
            if (!ordered) { Reject("order.pair"); return; }
            if (!(time >= w.splitTime && time <= w.splitTime+2 && time <= Planetarium.GetUniversalTime()))
                { Reject("time.proto"); return; }
            // The active-vessel count check can publish the same upper tree
            // before the delayed parent split. Its own FIFO must still deliver
            // the canonical parent. The child FIFO may drain on either side.
            bool drift = !childPacket && reason == DriftReason;
            bool canonical = reason == (childPacket ? ChildReason : ParentReason);
            if (force || (!canonical && !drift) || (drift && (w.parentTime >= 0 || w.driftTime >= 0)))
                { Reject("proto.origin"); return; }
            if (w.driftTime >= 0 && (childPacket ? time > w.driftTime : time < w.driftTime))
                { Reject("order.drift"); return; }
            why = w.CheckWire(proto,childPacket,packet,drift);
            if (why != null) { Reject(why + (childPacket ? " child" : " parent")); return; }
            if (drift)
            {
                w.driftTime = time;
                Trace("validated parent drift");
                return;
            }
            if (childPacket) { w.childTime = time; w.engine?.Accepted(proto,time); }
            else w.parentTime = time;
            Trace(childPacket ? "accepted child" : "accepted parent");
        }

        private bool FleetIsUnique()
        {
            foreach (var other in FlightGlobals.Vessels)
            {
                if (other == null || other == parent || other == child) continue;
                if (other.id == parentId || other.id == childId) return false;
                if (other.loaded && other.parts != null)
                {
                    foreach (var p in other.parts)
                        if (p != null && parts.ContainsKey(p.flightID)) return false;
                }
                else if (other.protoVessel?.protoPartSnapshots != null)
                {
                    foreach (var p in other.protoVessel.protoPartSnapshots)
                        if (p != null && parts.ContainsKey(p.flightID)) return false;
                }
            }
            return true;
        }

        // Last gate inside SplitSeat.Take, after Eligible and before changing focus.
        // Never infer a spent flag from physical separation alone.
        internal static bool TryApply(Vessel target, HashSet<uint> shared, bool taking = false)
        {
            var w = pending;
            Clear();
            if (w == null) { Trace("reject event.missing"); return false; }
            var why = w.ticket == null ? w.Both() : "proto.pending";
            if (why == null && (target != w.child || shared == null || !shared.SetEquals(w.parts.Keys) ||
                !w.FleetIsUnique())) why = "event.partition";
            if (why == null && (w.childTime < 0 || w.parentTime < w.childTime)) why = "order.incomplete";
            if (why == null && LockSystem.LockQuery.GetUpdateLockOwner(w.childId) != w.owner)
                why = "authority.child";
            if (why != null) { Reject(why); return false; }

            var events = w.module.Events;
            BaseEvent menu = null;
            if (events != null)
            {
                foreach (var entry in events)
                {
                    if (entry == null || entry.name != "Decouple") continue;
                    if (menu != null || entry.listParent != events) { Reject("module.menu"); return false; }
                    menu = entry;
                }
            }
            if (menu == null) { Reject("module.menu"); return false; }
            bool disable = w.stageWitness && w.module.stagingEnabled;
            bool changed = !w.module.isDecoupled || menu.active || disable;
            // The replica did not run OnDecouple. Mirror only the stock
            // spent flags, never fire an action or rebuild stage groups.
            if (changed)
            {
                if (disable) w.module.stagingEnabled = false;
                w.module.isDecoupled = true;
                menu.active = false;
                Trace($"applied part={w.root.flightID}");
            }
            if (taking && w.disabledWitness)
            {
                StageHandoff.Begin(target,w.module,w.owner,w.splitTime);
                w.engine?.Taking(target);
            }
            return changed;
        }
    }
}
