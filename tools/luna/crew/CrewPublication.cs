using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Data.Kerbal;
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
    // All calls run inside Luna's BackupLock. KSP emits two independent
    // messages per crossing. A new EVA is not a second copy of a pilot.
    internal static partial class CrewPublication
    {
        private sealed class Half
        {
            internal ClientStructure Pilot;
            internal string Name;
            internal bool Boarding, Suit;
            internal Hull Before, After;
            internal VesselBaseMsgData Packet;
            internal KerbalProtoMsgData Roster;
            internal long Started = Environment.TickCount64;
        }

        private static readonly List<Half> Waiting = new();
        private static readonly Dictionary<Guid,double> Last = new();

        internal static bool InTransit => Waiting.Count != 0 || PendingInventory();
        internal static void Reset() { Waiting.Clear(); Last.Clear(); ClearInventory(); }
        internal static void Restore()
        {
            CrewJournal.Finish();
            foreach (var stamp in CrewJournal.LoadTimes()) Last[stamp.Key] = stamp.Value;
        }
        internal static void Depart(object pilot)
        {
            Waiting.RemoveAll(h => ReferenceEquals(h.Pilot,pilot));
            ClearInventory(pilot:pilot);
        }
        internal static void Cancel(Guid vessel)
        {
            Waiting.RemoveAll(h => h.Packet.VesselId == vessel);
            ClearInventory(vessel:vessel);
        }

        private static bool Suit(Hull v) => v?.Fields.GetSingle("type")?.Value == "EVA";

        // Repeated crew fields, in order within each PART, are KSP's seats.
        // Nested PARTs in STOREDPARTS are cargo, never extra seats or craft.
        private static Dictionary<string,(uint,int)> Seats(Hull v)
        {
            var seats = new Dictionary<string,(uint,int)>(StringComparer.Ordinal);
            if (v == null) return seats;
            foreach (var part in v.Parts.GetAllValues())
            {
                if (!uint.TryParse(part.Fields.GetSingle("uid")?.Value,out var uid)) return null;
                int index = 0;
                foreach (var field in part.Fields.GetAll())
                    if (field.Key == "crew" && (string.IsNullOrWhiteSpace(field.Value) ||
                        !seats.TryAdd(field.Value,(uid,index++)))) return null;
            }
            return Suit(v) && seats.Count != 1 ? null : seats;
        }

        private static bool Authorized(ClientStructure client,Guid id) =>
            !LockSystem.LockQuery.ControlLockExists(id) ||
            LockSystem.LockQuery.ControlLockBelongsToPlayer(id,client.PlayerName);

        private static bool Eligible(Hull v) => !GeneralSettings.SettingsStore.ModControl ||
            !v.Parts.GetAllValues().Select(p => p.Fields.GetSingle("name")?.Value)
                .Except(ModFileSystem.ModControl.AllowedParts).Any();

        private static bool Unique(IEnumerable<Hull> fleet,HashSet<string> names)
        {
            foreach (var hull in fleet)
            {
                var seats = Seats(hull);
                if (seats == null || seats.Keys.Any(k => !names.Add(k))) return false;
            }
            return true;
        }

        internal static bool SplitSafe(Hull parent,IEnumerable<Hull> outputs)
        {
            var before = Seats(parent);
            var after = new HashSet<string>(StringComparer.Ordinal);
            return before != null && Unique(outputs,after) && after.SetEquals(before.Keys);
        }

        internal static bool Remove(ClientStructure pilot,VesselRemoveMsgData msg)
        {
            if (msg.Reason != "Kerbal boarded vessel") { Cancel(msg.VesselId); return false; }
            if (msg.AddToKillList || !double.IsFinite(msg.GameTime) ||
                !Store.CurrentVessels.TryGetValue(msg.VesselId,out var old) || !Suit(old)) return true;
            var seats = Seats(old);
            if (seats == null) return true;
            var saved = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselRemoveMsgData>();
            saved.VesselId = msg.VesselId;
            saved.GameTime = msg.GameTime;
            // Only after both halves commit does an observer receive this
            // removal. Ignore queued and late suit protos during Luna's
            // removal window, as on the boarding player's client.
            saved.AddToKillList = true;
            saved.KillOnReceive = msg.KillOnReceive;
            saved.Reason = msg.Reason;
            Stage(new Half { Pilot=pilot, Name=seats.Keys.Single(), Before=old,
                Suit=true, Boarding=true, Packet=saved });
            return true;
        }

        // Called only after SplitPublication has excluded splits, part reuse
        // and early coupling. false preserves Luna's ordinary write and relay.
        internal static bool Proto(ClientStructure client,VesselProtoMsgData msg,byte[] bytes,
            Hull old,bool sameParts)
        {
            var id = msg.VesselId;
            bool previous = Last.TryGetValue(id,out var tick);
            if (previous && msg.GameTime < tick) return true;
            bool crew = msg.Reason is "Crew modified" or "Crew boarded" or "Kerbal EVA";
            bool work = msg.Reason is "EVA inventory" or "EVA repair" or
                "EVA construction: part attached" or "EVA construction: part detached";
            var text = Encoding.UTF8.GetString(bytes);
            if (!crew && !work && !text.Contains("crew",StringComparison.Ordinal) &&
                !text.Contains("EVA",StringComparison.Ordinal) &&
                !Suit(old) && Seats(old)?.Count == 0 && !TracksHold(client,old)) return false;
            Hull image;
            try { image = new Hull(text); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or
                FormatException or OverflowException or NullReferenceException or IndexOutOfRangeException)
            { return true; }
            var before = Seats(old);
            var after = Seats(image);
            if (before == null || after == null || !Eligible(image)) return true;
            if (old != null && msg.Reason == "Kerbal EVA") return true;
            if (old != null && Suit(old) != Suit(image)) return true;
            var gained = after.Keys.Except(before.Keys).ToArray();
            var lost = before.Keys.Except(after.Keys).ToArray();
            if (old == null && !Suit(image))
            {
                // A legitimate launch may already be crewed. It cannot create
                // a Kerbal who is currently in another seat or spacesuit.
                return crew || work || (after.Count != 0 && !Unique(Store.CurrentVessels.Values,
                    new HashSet<string>(after.Keys,StringComparer.Ordinal)));
            }
            if (crew || work || Suit(image))
            {
                if (!Authorized(client,id)) return true;
                if (old != null && !sameParts && (crew || msg.Reason is "EVA inventory" or "EVA repair"))
                    return true;
            }
            if (old == null)
            {
                if (previous || msg.Reason != "Kerbal EVA" || gained.Length != 1) return true;
                var name = gained.Single();
                if (!Store.CurrentVessels.Values.Any(h => !Suit(h) && Seats(h)?.ContainsKey(name) == true))
                    return true;
                Stage(new Half { Pilot=client, Name=name, Suit=true, After=image,
                    Packet=SplitPublication.Copy(msg,bytes) });
                return true;
            }
            if (gained.Length != 0 || lost.Length != 0)
            {
                if (Suit(old)) return true;
                if (msg.Reason == "Crew modified" && lost.Length == 1 && gained.Length == 0)
                    Stage(new Half { Pilot=client, Name=lost[0], Before=old, After=image,
                        Packet=SplitPublication.Copy(msg,bytes) });
                else if (msg.Reason == "Crew boarded" && gained.Length == 1 && lost.Length == 0)
                    Stage(new Half { Pilot=client, Name=gained[0], Before=old, After=image,
                        Boarding=true, Packet=SplitPublication.Copy(msg,bytes) });
                else if (!crew && !work && !sameParts)
                {
                    // KSP can destroy an occupied part, or dock with a crewed
                    // partner. Never import an occupant still in a live craft.
                    if (gained.Length != 0 && msg.Reason != "Parts coupled") return true;
                    return !Unique(Store.CurrentVessels.Where(e => e.Key != id).Select(e => e.Value),
                        new HashSet<string>(after.Keys,StringComparer.Ordinal));
                }
                return true;
            }

            bool moved = before.Any(s => after[s.Key] != s.Value);
            if (sameParts && (msg.Reason == "EVA inventory" || !work) &&
                StageHold(client,msg,old,image,bytes,moved)) return true;
            if (!crew && !work) return moved && sameParts;
            if (crew && (!moved || msg.Reason != "Crew modified")) return true;
            if (work && moved) return true;
            if (work && previous && tick == msg.GameTime && old.ToString() == image.ToString())
                return true;
            Commit(new Half { Pilot=client, Before=old, After=image, Packet=SplitPublication.Copy(msg,bytes) });
            return true;
        }

        private static bool Current(Half h)
        {
            var id = h.Packet.VesselId;
            Store.CurrentVessels.TryGetValue(id,out var v);
            return ReferenceEquals(v,h.Before) && !VesselContext.RemovedVessels.ContainsKey(id) &&
                (!Last.TryGetValue(id,out var tick) || h.Packet.GameTime >= tick) &&
                Environment.TickCount64-h.Started <= 15000 && Authorized(h.Pilot,id);
        }

        private static void Stage(Half half)
        {
            Waiting.RemoveAll(h => !Current(h));
            if (!Current(half)) return;
            bool Match(Half h) => h.Name == half.Name && h.Boarding == half.Boarding &&
                ReferenceEquals(h.Pilot,half.Pilot);
            var same = Waiting.FirstOrDefault(h => Match(h) && h.Suit == half.Suit);
            if (same != null)
            {
                if (same.Packet.VesselId != half.Packet.VesselId || same.Packet.GameTime >= half.Packet.GameTime) return;
                Waiting.Remove(same);
            }
            var other = Waiting.FirstOrDefault(h => Match(h) && h.Suit != half.Suit &&
                Math.Abs(h.Packet.GameTime-half.Packet.GameTime) <= 5);
            if (other == null)
            {
                if (Waiting.Count < 48 && Waiting.Sum(h => (long)((h.Packet as VesselProtoMsgData)?.NumBytes ?? 0))
                    + ((half.Packet as VesselProtoMsgData)?.NumBytes ?? 0) <= 4L*VesselCheckpoint.MaxRecord)
                    Waiting.Add(half);
                return;
            }
            Waiting.Remove(other);
            // Lose the old seat before showing observers the replacement.
            if (half.Suit == half.Boarding) Commit(half,other);
            else Commit(other,half);
        }

        private static void Commit(params Half[] changes)
        {
            var next = new ConcurrentDictionary<Guid,Hull>(Store.CurrentVessels);
            foreach (var h in changes)
            {
                if (!Current(h)) return;
                if (h.After == null) next.TryRemove(h.Packet.VesselId,out _);
                else next[h.Packet.VesselId] = h.After;
            }
            if (!Unique(next.Values,new HashSet<string>(StringComparer.Ordinal))) return;
            if (changes.Length == 2)
            {
                // Two independently queued EVA packets must not reuse the
                // same flight ID even if both passed the initial split guard.
                var suit = changes.Single(h => h.Suit);
                if (suit.After != null)
                {
                    var ids = SplitPublication.Parts(suit.After);
                    if (ids == null || next.Any(e => e.Key != suit.Packet.VesselId &&
                        SplitPublication.Parts(e.Value)?.Overlaps(ids) == true)) return;
                }
            }
            CrewJournal.Save(changes.ToDictionary(h => h.Packet.VesselId,h => h.After?.ToString()),
                changes.ToDictionary(h => h.Packet.VesselId,h => h.Packet.GameTime),changes.SingleOrDefault(h=>h.Roster!=null)?.Roster?.Kerbal);
            Interlocked.Exchange(ref Store.CurrentVessels,next);
            CheckpointBridge.Capture();
            CrewJournal.Finish();
            foreach (var h in changes)
            {
                var id = h.Packet.VesselId;
                Last[id] = h.Packet.GameTime;
                Cancel(id);
                if (h.After == null)
                {
                    VesselContext.RemovedVessels.TryAdd(id,0);
                    CraftCreationAndRemovalLog.LogRemoved(id,h.Name,h.Pilot.PlayerName,
                        ((VesselRemoveMsgData)h.Packet).Reason);
                }
                else if (h.Before == null)
                    CraftCreationAndRemovalLog.LogCreated(id,h.Name,h.Pilot.PlayerName,
                        ((VesselProtoMsgData)h.Packet).Reason);
                if (h.Roster!=null) MessageQueuer.RelayMessage<KerbalSrvMsg>(h.Pilot,h.Roster);
                MessageQueuer.RelayMessage<VesselSrvMsg>(h.Pilot,h.Packet);
            }
        }
    }
}
