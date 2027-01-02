using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using Server.System;
using Hull = Server.System.Vessel.Classes.Vessel;
using Store = Server.System.VesselStoreSystem;

namespace Nsp.Server
{
    // One original vessel can shed several boosters before KSP sends its
    // delayed parent proto. No staged object is visible to Luna or backups.
    public static class SplitPublication
    {
        private sealed class Change
        {
            internal Guid Parent;
            internal Hull Original;
            internal ClientStructure Pilot;
            internal HashSet<uint> Parts;
            internal long Started = Environment.TickCount64;
            internal readonly Dictionary<Guid,VesselBaseMsgData> Signals = new();
            internal readonly Dictionary<Guid,Image> Images = new();
        }

        private sealed class Image
        {
            internal HashSet<uint> Ids;
            internal VesselProtoMsgData Message;
        }

        // A legit docking proto may race its Couple message. Keep the bytes
        // off the live fleet until Luna actually removes that specific partner.
        private sealed class Joined
        {
            internal Guid Partner;
            internal Hull Main, Other;
            internal ClientStructure Pilot;
            internal VesselProtoMsgData Proto;
            internal long Started = Environment.TickCount64;
        }

        private static readonly Dictionary<Guid,Joined> EarlyJoins = new();
        private static readonly Dictionary<Guid,Change> Pending = new();
        private static readonly Dictionary<Guid,double> Published = new();
        // One-shot, session-bound recovery tickets exist only for proven physical
        // splits. A restart, F9 or departure discards them, including despawned craft.
        private sealed record SplitStage(Guid Parent, ClientStructure Pilot, string Image);
        private static readonly Dictionary<Guid,SplitStage> Stages=new();
        public static string RecoverySource(ClientStructure pilot,Guid parent,Guid booster)
        {
            if (!Monitor.IsEntered(Gate) || !StableForSave() ||
                !Stages.TryGetValue(booster,out var held) || held.Parent!=parent ||
                !ReferenceEquals(held.Pilot,pilot)) return null;
            return held.Image;
        }
        public static void CloseRecovery(Guid booster,double ut)
        {
            if (!Monitor.IsEntered(Gate)) throw new InvalidOperationException();
            Stages.Remove(booster);
            Published[booster]=ut;
        }
        private static readonly object Gate = typeof(Store).GetField("BackupLock",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);

        public static bool StableForSave()
        {
            if (!Monitor.IsEntered(Gate)) throw new InvalidOperationException("Snapshot requires BackupLock");
            return Pending.Count == 0 && EarlyJoins.Count == 0 && !CrewPublication.InTransit;
        }

        public static void Reset()
        {
            lock (Gate) { Pending.Clear(); Published.Clear(); EarlyJoins.Clear(); Stages.Clear(); CrewPublication.Reset(); }
        }

        // Endpoint equality is not connection identity. The same address can
        // already belong to a new pilot by the time this callback fires.
        public static void Depart(object pilot)
        {
            lock (Gate)
            {
                CrewPublication.Depart(pilot);
                foreach (var id in Stages.Where(s=>ReferenceEquals(s.Value.Pilot,pilot)).Select(s=>s.Key).ToArray())
                    Stages.Remove(id);
                foreach (var key in EarlyJoins.Where(e => ReferenceEquals(e.Value.Pilot,pilot)).Select(e=>e.Key).ToArray())
                    EarlyJoins.Remove(key);
                foreach (var entry in Pending.Values.Where(p => ReferenceEquals(p.Pilot,pilot)).ToArray())
                    Pending.Remove(entry.Parent);
            }
        }

        private static void Cancel(Guid id)
        {
            CrewPublication.Cancel(id);
            foreach (var p in Pending.Values.Where(x => x.Parent == id || x.Signals.ContainsKey(id)
                || x.Images.ContainsKey(id)).ToArray()) Pending.Remove(p.Parent);
        }

        // Called inside the same monitor that protects raw writes, removals,
        // sync and backup. A true result consumes the message before Luna's
        // individual insertion or immediate broadcast.
        public static bool Handle(object sender, object data)
        {
            if (!(sender is ClientStructure client) || !(data is VesselBaseMsgData msg)) return false;
            if (PilotAuthority.Reject(client,msg)) return true;
            if (!(data is VesselProtoMsgData or VesselUndockMsgData or VesselDecoupleMsgData
                or VesselRemoveMsgData or VesselCoupleMsgData)) return false;
            if (!Monitor.IsEntered(Gate)) throw new InvalidOperationException("Split publication requires BackupLock");
            foreach (var p in Pending.Values.Where(x => Environment.TickCount64-x.Started > 15000 ||
                !Store.CurrentVessels.TryGetValue(x.Parent,out var hull) || !ReferenceEquals(hull,x.Original)).ToArray())
                Pending.Remove(p.Parent);
            foreach (var key in EarlyJoins.Where(e=>Environment.TickCount64-e.Value.Started > 15000).Select(e=>e.Key).ToArray())
                EarlyJoins.Remove(key);
            if (msg is VesselRemoveMsgData removal && CrewPublication.Remove(client,removal)) return true;
            if (msg is VesselRemoveMsgData || msg is VesselCoupleMsgData)
            {
                Cancel(msg.VesselId);
                if (msg is VesselCoupleMsgData pair)
                {
                    Cancel(pair.CoupledVesselId);
                    if (EarlyJoins.TryGetValue(pair.VesselId,out var j) &&
                        (j.Partner != pair.CoupledVesselId || !ReferenceEquals(client,j.Pilot) ||
                         !Store.CurrentVessels.TryGetValue(j.Partner,out var other) || !ReferenceEquals(other,j.Other) ||
                         Math.Abs(pair.GameTime-j.Proto.GameTime)>2)) EarlyJoins.Remove(pair.VesselId);
                }
                else EarlyJoins.Remove(msg.VesselId);
                return false;
            }
            if (msg.VesselId == Guid.Empty || !double.IsFinite(msg.GameTime) ||
                VesselContext.RemovedVessels.ContainsKey(msg.VesselId)) return true;
            if (Published.TryGetValue(msg.VesselId,out var floor) && msg.GameTime <= floor) return true;
            if (msg is VesselProtoMsgData proto) return Stage(client,proto);

            Guid child;
            uint port;
            VesselBaseMsgData copy;
            if (msg is VesselDecoupleMsgData d)
            {
                var signal = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselDecoupleMsgData>();
                child = signal.NewVesselId = d.NewVesselId;
                port = signal.PartFlightId = d.PartFlightId;
                signal.BreakForce = d.BreakForce;
                copy = signal;
            }
            else
            {
                var u = (VesselUndockMsgData)msg;
                var signal = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselUndockMsgData>();
                child = signal.NewVesselId = u.NewVesselId;
                port = signal.PartFlightId = u.PartFlightId;
                signal.DockedInfoName = u.DockedInfoName;
                signal.DockedInfoRootPartUId = u.DockedInfoRootPartUId;
                signal.DockedInfoVesselType = u.DockedInfoVesselType;
                copy = signal;
            }
            if (child == Guid.Empty || child == msg.VesselId || Store.VesselExists(child) ||
                VesselContext.RemovedVessels.ContainsKey(child)) return true;
            if (!Store.CurrentVessels.TryGetValue(msg.VesselId,out var original)) return false;
            var change = Open(client,msg.VesselId,original);
            if (change == null || !change.Parts.Contains(port) || change.Signals.ContainsKey(child)) return true;
            copy.VesselId = msg.VesselId;
            copy.GameTime = msg.GameTime;
            change.Signals.Add(child,copy);
            Publish(change);
            return true;
        }

        internal static HashSet<uint> Parts(Hull v)
        {
            var ids = new HashSet<uint>();
            foreach (var part in v.Parts.GetAllValues())
                if (!uint.TryParse(part.Fields.GetSingle("uid")?.Value,out var id) || id == 0 || !ids.Add(id))
                    return null;
            return ids;
        }

        private static Change Open(ClientStructure client, Guid parent, Hull original)
        {
            if (Pending.TryGetValue(parent,out var found))
                return ReferenceEquals(found.Pilot,client) ? found : null;
            var parts = Parts(original);
            if (parts == null || parts.Count < 2 || Pending.Count >= 64) return null;
            return Pending[parent] = new Change { Parent=parent, Original=original, Pilot=client, Parts=parts };
        }

        private static bool Stage(ClientStructure client,VesselProtoMsgData proto)
        {
            var id = proto.VesselId;
            bool known = Store.CurrentVessels.TryGetValue(id,out var hull);
            bool tagged = proto.Reason == "Part decoupled" || proto.Reason == "Part undocked" ||
                proto.Reason == "Part decoupled (new vessel)" || proto.Reason == "Part undocked (new vessel)";
            var p = Pending.Values.FirstOrDefault(x => x.Parent == id || x.Signals.ContainsKey(id) ||
                x.Images.ContainsKey(id));
            if (p != null && !ReferenceEquals(client,p.Pilot)) return true;

            if (proto.Data == null || proto.NumBytes <= 0 || proto.NumBytes > proto.Data.Length ||
                proto.NumBytes > VesselCheckpoint.MaxRecord) return true;
            var bytes = new byte[proto.NumBytes];
            Buffer.BlockCopy(proto.Data,0,bytes,0,bytes.Length);
            if (!VesselCheckpoint.Inspect(id,bytes,out var parts,out _)) return true;
            var ids = new HashSet<uint>(parts);
            if (ids.Count != parts.Count) return true;

            if (p == null && known)
            {
                var mine = Parts(hull);
                if (mine == null) return true;
                if (!tagged)
                {
                    if (ids.IsSubsetOf(mine))
                        return CrewPublication.Proto(client,proto,bytes,hull,ids.Count == mine.Count);
                    // Session watermarks disappear at restart. A stale pre-split
                    // parent still cannot claim parts that now belong to a child.
                    foreach (var other in Store.CurrentVessels)
                    {
                        if (other.Key == id) continue;
                        var theirs = Parts(other.Value);
                        if (theirs == null || !theirs.Overlaps(ids)) continue;
                        if (proto.Reason == "Parts coupled" && !mine.Overlaps(theirs) &&
                            mine.Count+theirs.Count == ids.Count && mine.IsSubsetOf(ids) &&
                            theirs.IsSubsetOf(ids) && EarlyJoins.Count < 32)
                        {
                            EarlyJoins[id] = new Joined { Main=hull, Other=other.Value, Partner=other.Key,
                                Pilot=client, Proto=Copy(proto,bytes) };
                        }
                        return true;
                    }
                    return CrewPublication.Proto(client,proto,bytes,hull,false);
                }
                if (!ids.IsProperSubsetOf(mine)) return true;
                p = Open(client,id,hull);
            }
            else if (p == null)
            {
                // Serialization is asynchronous. A child can beat its signal.
                // Never publish an already owned set under a second vessel ID.
                foreach (var entry in Store.CurrentVessels)
                {
                    var owned = Parts(entry.Value);
                    if (owned == null || !owned.Overlaps(ids)) continue;
                    if (!ids.IsProperSubsetOf(owned)) return true;
                    p = Open(client,entry.Key,entry.Value);
                    if (p == null) return true;
                    break;
                }
                if (p == null) return CrewPublication.Proto(client,proto,bytes,null,false);
            }
            if (p == null || !ids.IsProperSubsetOf(p.Parts)) return true;
            if (p.Images.TryGetValue(id,out var old) && old.Message.GameTime >= proto.GameTime) return true;
            if (p.Images.Where(k => k.Key != id).Sum(k => (long)k.Value.Message.NumBytes)
                + bytes.Length > 2L*VesselCheckpoint.MaxRecord) return true;
            p.Images[id] = new Image { Ids=ids, Message=Copy(proto,bytes) };
            Publish(p);
            return true;
        }

        internal static VesselProtoMsgData Copy(VesselProtoMsgData proto,byte[] bytes)
        {
            var copy = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselProtoMsgData>();
            copy.VesselId = proto.VesselId;
            copy.GameTime = proto.GameTime;
            copy.Data = bytes;
            copy.NumBytes = bytes.Length;
            copy.Reason = proto.Reason;
            copy.ForceReload = proto.ForceReload;
            return copy;
        }

        public static void AfterCouple(object sender,object data)
        {
            var pair = (VesselCoupleMsgData)data;
            if (!EarlyJoins.Remove(pair.VesselId,out var j) || !ReferenceEquals(j.Pilot,sender) ||
                Store.VesselExists(j.Partner) || VesselContext.RemovedVessels.ContainsKey(j.Partner) ||
                !Store.CurrentVessels.TryGetValue(pair.VesselId,out var current) ||
                !ReferenceEquals(current,j.Main)) return;
            // Re-enter the original reader, including mod control and kill list.
            var message = ServerContext.ClientMessageFactory.CreateNew<LmpCommon.Message.Client.VesselCliMsg>(j.Proto);
            new global::Server.Message.VesselMsgReader().HandleMessage(j.Pilot,message);
        }

        private static void Publish(Change p)
        {
            if (p.Signals.Count == 0 || !p.Images.ContainsKey(p.Parent) ||
                p.Images.Count != p.Signals.Count+1) return;
            foreach (var entry in p.Signals)
            {
                if (!p.Images.TryGetValue(entry.Key,out var child)) return;
                uint part = entry.Value is VesselDecoupleMsgData d ? d.PartFlightId :
                    ((VesselUndockMsgData)entry.Value).PartFlightId;
                if (!child.Ids.Contains(part)) return;
            }
            var current = Store.CurrentVessels;
            if (!current.TryGetValue(p.Parent,out var original) || !ReferenceEquals(original,p.Original)) return;
            var remaining = new HashSet<uint>(p.Parts);
            foreach (var entry in p.Images)
            {
                if (VesselContext.RemovedVessels.ContainsKey(entry.Key) ||
                    (entry.Key != p.Parent && current.ContainsKey(entry.Key))) return;
                foreach (var id in entry.Value.Ids)
                    if (!remaining.Remove(id)) return;
            }
            if (remaining.Count != 0) return;
            foreach (var entry in current)
                if (entry.Key != p.Parent && Parts(entry.Value)?.Overlaps(p.Parts) == true) return;

            // Parse and validate every replacement before the only publication.
            // Unrelated vessels retain their live references and writer locks.
            var next = new ConcurrentDictionary<Guid,Hull>(current);
            foreach (var entry in p.Images)
            {
                var v = new Hull(Encoding.UTF8.GetString(entry.Value.Message.Data));
                if (Parts(v)?.SetEquals(entry.Value.Ids) != true) return;
                if (GeneralSettings.SettingsStore.ModControl && v.Parts.GetAllValues()
                    .Select(part => part.Fields.GetSingle("name").Value)
                    .Except(ModFileSystem.ModControl.AllowedParts).Any()) return;
                next[entry.Key] = v;
            }
            if (!CrewPublication.SplitSafe(original,p.Images.Keys.Select(id => next[id]))) return;
            Interlocked.Exchange(ref Store.CurrentVessels,next);
            Pending.Remove(p.Parent);
            Stages.Remove(p.Parent);
            foreach (var signal in p.Signals)
            {
                if (!(signal.Value is VesselDecoupleMsgData)) continue;
                if (Stages.Count>=32) Stages.Remove(Stages.Keys.First());
                Stages[signal.Key]=new SplitStage(p.Parent,p.Pilot,next[signal.Key].ToString());
            }
            foreach (var entry in p.Images) Published[entry.Key] = entry.Value.Message.GameTime;
            CheckpointBridge.Capture();
            foreach (var signal in p.Signals.Values) MessageQueuer.RelayMessage<VesselSrvMsg>(p.Pilot,signal);
            foreach (var entry in p.Images)
            {
                var packet = entry.Value.Message;
                if (entry.Key != p.Parent)
                    CraftCreationAndRemovalLog.LogCreated(entry.Key,
                        CraftCreationAndRemovalLog.ExtractVesselName(Encoding.UTF8.GetString(packet.Data)),
                        p.Pilot.PlayerName,packet.Reason);
                MessageQueuer.RelayMessage<VesselSrvMsg>(p.Pilot,packet);
            }
        }
    }
}
