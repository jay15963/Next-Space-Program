using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Data.Vessel;
using LunaConfigNode.CfgNode;
using Server.Client;
using Server.Context;
using Server.System;
using Hull = Server.System.Vessel.Classes.Vessel;
using Store = Server.System.VesselStoreSystem;

namespace Nsp.Server
{
    // Called from KerbalMsgReader while holding the same monitor as the
    // vessel reader, sync, F5 and disconnect. Never retain Luna's pooled data.
    public static class InventoryPublication
    {
        public static bool Handle(object sender,object data)
        {
            if (!(sender is ClientStructure pilot)) return false;
            if (data is KerbalRemoveMsgData remove)
            {
                CrewPublication.ForgetPersonal(remove.KerbalName);
                return false;
            }
            if (!(data is KerbalProtoMsgData msg)) return false;
            var k=msg.Kerbal;
            if (k?.KerbalData==null || k.NumBytes<1 || k.NumBytes>k.KerbalData.Length ||
                k.NumBytes>VesselCheckpoint.MaxRecord || !ValidName(k.KerbalName)) return true;
            var path=PathFor(k.KerbalName);
            if (!File.Exists(path)) return false; // First roster entry, no previous inventory.
            return CrewPublication.Personal(pilot,k.KerbalName,
                File.ReadAllBytes(path),k.KerbalData.AsSpan(0,k.NumBytes).ToArray());
        }

        private static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) &&
            name.Length<=240 && name.IndexOfAny(Path.GetInvalidFileNameChars())<0 &&
            name.IndexOfAny(new[]{'/','\\',':'})<0 && name==name.Trim() && name!="." && name!="..";
        internal static string PathFor(string name) => Path.Combine(KerbalSystem.KerbalsPath,name+".txt");
        internal static bool ValidRecord(string name,byte[] bytes) =>
            ValidName(name) && bytes!=null && bytes.Length<=VesselCheckpoint.MaxRecord &&
            CrewPublication.ReadPersonal(name,bytes)!=null;
    }

    internal static partial class CrewPublication
    {
        // A stack is keyed by its own part name and variant. Nested PART nodes
        // describe the carried item and must not be counted a second time.
        internal sealed class Stock : Dictionary<(string,string),long>
        {
            internal bool Seed, Assigned;

            internal bool Include(ConfigNode module)
            {
                foreach (var slots in module.GetNodes("STOREDPARTS"))
                foreach (var item in slots.Value.GetNodes("STOREDPART"))
                {
                    var name=item.Value.GetValue("partName")?.Value;
                    if (string.IsNullOrWhiteSpace(name) ||
                        !int.TryParse(item.Value.GetValue("quantity")?.Value,out int n) || n<1) return false;
                    var key=(name,item.Value.GetValue("variantName")?.Value ?? "");
                    this[key]=this.GetValueOrDefault(key)+n;
                }
                return true;
            }
            internal Stock Minus(Stock before)
            {
                foreach (var pair in before)
                {
                    long n=this.GetValueOrDefault(pair.Key)-pair.Value;
                    if (n==0) Remove(pair.Key);
                    else this[pair.Key]=n;
                }
                return this;
            }
            internal bool Same(Stock other) => other!=null && Count==other.Count &&
                this.All(pair=>other.TryGetValue(pair.Key,out long n) && n==pair.Value);
            internal bool Balances(Stock other) => Count==other.Count &&
                this.All(pair=>other.TryGetValue(pair.Key,out long n) && n==-pair.Value);
        }

        private static Stock Cargo(Hull h)
        {
            var stock=new Stock();
            foreach (var part in h.Parts.GetAllValues())
            foreach (var module in part.Modules.GetAll())
                if (module.Key=="ModuleInventoryPart" && !stock.Include(module.Value)) return null;
            return stock;
        }

        internal static Stock ReadPersonal(string name,byte[] bytes)
        {
            try
            {
                var node=new ConfigNode(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
                if (node.GetValue("name")?.Value!=name) return null;
                var inventories=node.GetNodes("INVENTORY");
                var state=node.GetValue("state")?.Value;
                var stock=new Stock { Seed=state=="Available" && inventories.Count==0,
                    Assigned=state=="Assigned" && inventories.Count==1 };
                foreach (var inventory in inventories)
                    if (!stock.Include(inventory.Value)) return null;
                return stock;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or
                FormatException or NullReferenceException or IndexOutOfRangeException) { return null; }
        }

        private sealed record Bag(ClientStructure Pilot,Guid Owner,string Name,byte[] Before,byte[] After,Stock Delta)
        {
            internal readonly long Started=Environment.TickCount64;
        }
        private sealed record Hold(Half Change,Stock Delta);
        private static readonly List<Bag> Bags=new();
        private static readonly List<Hold> Holds=new();
        private const int Window=5000;

        private static void ClearInventory(object pilot=null,Guid? vessel=null)
        {
            Bags.RemoveAll(b=>(pilot==null || ReferenceEquals(b.Pilot,pilot)) &&
                              (!vessel.HasValue || b.Owner==vessel.Value));
            Holds.RemoveAll(h=>(pilot==null || ReferenceEquals(h.Change.Pilot,pilot)) &&
                              (!vessel.HasValue || h.Change.Packet.VesselId==vessel.Value));
        }

        internal static void ForgetPersonal(string name) => Bags.RemoveAll(b=>b.Name==name);

        private static bool PendingInventory()
        {
            long now=Environment.TickCount64;
            Bags.RemoveAll(b=>now-b.Started>Window);
            Holds.RemoveAll(h=>now-h.Change.Started>Window);
            return Bags.Count+Holds.Count>0;
        }

        private static bool TracksHold(ClientStructure pilot,Hull h) =>
            h!=null && (Seats(h)?.Count>0 ||
                LockSystem.LockQuery.GetAllControlLocks(pilot.PlayerName).Any(l=>
                    Store.CurrentVessels.TryGetValue(l.VesselId,out var suit) && Suit(suit)));

        private static bool Connected(ClientStructure pilot) =>
            !pilot.DisconnectClient && pilot.ConnectionStatus==LmpCommon.Enums.ConnectionStatus.Connected &&
            ServerContext.Clients.TryGetValue(pilot.Endpoint,out var current) && ReferenceEquals(current,pilot);

        private static bool CanReach(Bag bag,Guid id)
        {
            var who=bag.Pilot.PlayerName;
            if (!Connected(bag.Pilot) || LockSystem.LockQuery.SpectatorLockExists(who) ||
                !Store.CurrentVessels.TryGetValue(bag.Owner,out var from) ||
                Seats(from)?.ContainsKey(bag.Name)!=true || !Authorized(bag.Pilot,bag.Owner)) return false;
            return bag.Owner==id || (Suit(from) &&
                LockSystem.LockQuery.ControlLockBelongsToPlayer(bag.Owner,who) &&
                LockSystem.LockQuery.UpdateLockBelongsToPlayer(id,who));
        }

        internal static bool Personal(ClientStructure pilot,string name,byte[] before,byte[] after)
        {
            var owner=Store.CurrentVessels.FirstOrDefault(p=>Seats(p.Value)?.ContainsKey(name)==true);
            if (owner.Value==null) return false; // Crew selection or roster edit outside flight.
            if (!Connected(pilot) || !Authorized(pilot,owner.Key) || LockSystem.LockQuery.SpectatorLockExists(pilot.PlayerName)) return true;
            var old=ReadPersonal(name,before);
            var next=ReadPersonal(name,after);
            if (old==null || next==null) return true;
            // Stock Luna's initial roster is Available with no INVENTORY.
            // Its first assigned loadout can arrive after the launch proto.
            if (old.Seed && next.Assigned)
            {
                ClearInventory(pilot);
                return false;
            }
            var delta=next.Minus(old);
            PendingInventory();
            if (delta.Count==0)
            {
                if (Bags.Any(b=>b.Name==name && ReferenceEquals(b.Pilot,pilot))) ClearInventory(pilot);
                return false;
            }
            Bags.RemoveAll(b=>b.Name==name && ReferenceEquals(b.Pilot,pilot));
            if (Bags.Count<32)
            {
                var bag=new Bag(pilot,owner.Key,name,before,after,delta);
                Bags.Add(bag);
                ResolveInventory(pilot);
            }
            return true;
        }

        // Called for an existing, structurally unchanged vessel only. Periodic
        // protos cannot reapply a rejected slot edit. Attach/detach and repair
        // use their own publication path and are not cross-inventory transfers.
        private static bool StageHold(ClientStructure pilot,VesselProtoMsgData msg,Hull before,Hull after,
            byte[] bytes,bool moved)
        {
            if (!TracksHold(pilot,before)) return false;
            var current=Cargo(before);
            var change=Cargo(after);
            if (current==null || change==null) return true;
            var delta=change.Minus(current);
            if (delta.Count==0)
            {
                if (Holds.Any(h=>ReferenceEquals(h.Change.Pilot,pilot) &&
                    h.Change.Packet.VesselId==msg.VesselId && h.Change.Packet.GameTime<=msg.GameTime))
                    ClearInventory(pilot);
                return false;
            }
            if (!Connected(pilot) || msg.Reason!="EVA inventory" || moved ||
                (Last.TryGetValue(msg.VesselId,out double tick) && msg.GameTime<=tick)) return true;
            PendingInventory();
            var seen=Holds.Find(h=>ReferenceEquals(h.Change.Pilot,pilot) && h.Change.Packet.VesselId==msg.VesselId);
            if (seen!=null && seen.Change.Packet.GameTime>=msg.GameTime) return true;
            if (seen!=null) Holds.Remove(seen);
            if (Holds.Count<32)
            {
                var hold=new Hold(new Half { Pilot=pilot, Before=before, After=after, Suit=Suit(before),
                    Packet=SplitPublication.Copy(msg,bytes) },delta);
                Holds.Add(hold);
                ResolveInventory(pilot);
            }
            return true;
        }

        private static bool Matches(Hold h,Bag b) =>
            !h.Change.Suit && ReferenceEquals(h.Change.Pilot,b.Pilot) && h.Delta.Balances(b.Delta) &&
            CanReach(b,h.Change.Packet.VesselId) && Current(h.Change);

        // An EVA suit carries a mirror of the Kerbal's personal inventory.
        // Do not release its proto early, or count its items as a second hold.
        private static void ResolveInventory(ClientStructure pilot)
        {
            foreach (var bag in Bags.Where(b=>ReferenceEquals(b.Pilot,pilot)).ToArray())
            {
                var matching=Holds.Where(h=>Matches(h,bag)).Take(2).ToArray();
                if (matching.Length!=1 || Bags.Count(b=>Matches(matching[0],b))!=1) continue;
                var hold=matching[0];
                Hold mirror=null;
                if (Suit(Store.CurrentVessels[bag.Owner]))
                {
                    mirror=Holds.FirstOrDefault(h=>h.Change.Suit && ReferenceEquals(h.Change.Pilot,pilot) &&
                        h.Change.Packet.VesselId==bag.Owner && Current(h.Change));
                    if (mirror==null || !mirror.Delta.Same(bag.Delta) ||
                        Math.Abs(mirror.Change.Packet.GameTime-hold.Change.Packet.GameTime)>5 ||
                        !ReadPersonal(bag.Name,bag.After).Same(Cargo(mirror.Change.After))) continue;
                }
                Pair(hold,bag,mirror);
                return;
            }
        }

        private static void Pair(Hold hold,Bag bag,Hold mirror)
        {
            Holds.Remove(hold);
            if (mirror!=null) Holds.Remove(mirror);
            ForgetPersonal(bag.Name);
            var path=InventoryPublication.PathFor(bag.Name);
            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(bag.Before)) return;
            var packet=ServerContext.ServerMessageFactory.CreateNewMessageData<KerbalProtoMsgData>();
            packet.Kerbal.KerbalName=bag.Name;
            packet.Kerbal.KerbalData=bag.After;
            packet.Kerbal.NumBytes=bag.After.Length;
            hold.Change.Roster=packet;
            if (mirror==null) Commit(hold.Change);
            else Commit(hold.Change,mirror.Change);
        }
    }
}
