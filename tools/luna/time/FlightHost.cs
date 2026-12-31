using System;
using System.Collections.Generic;
using System.Linq;
using LmpCommon.Message.Data;
using LmpCommon.Message.Server;
using LmpCommon.Time;
using Server.Client;
using Server.Context;
using Server.Server;
using Locks = Server.System.LockSystem;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private readonly PartGate partGate = new PartGate();
        private readonly Dictionary<long, PartOrder> pendingParts = new Dictionary<long, PartOrder>();
        private FuelState frozen;

        private static void Deliver(ClientStructure to, string channel, byte[] bytes)
        {
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<ModMsgData>();
            msg.ModName = channel;
            msg.Relay = false; msg.Reliable = true;
            msg.Data = bytes; msg.NumBytes = bytes.Length;
            MessageQueuer.SendToClient<ModSrvMsg>(to, msg);
        }

        private void RecordFuel(ClientStructure client, ModMsgData data)
        {
            var state = FuelState.Parse(data.Data, data.NumBytes, false);
            lock (gate)
            {
                if (state == null || clock == null || clock.Paused ||
                    !seats.TryGetValue(client, out var seat) || seat.Leaving || !seat.Ready ||
                    state.Session != seat.Session || state.Revision < keyFloor ||
                    state.Revision > clock.Revision || state.Seq <= seat.LastFuel ||
                    !Locks.LockQuery.ControlLockBelongsToPlayer(state.Vessel, client.PlayerName)) return;
                seat.LastFuel = state.Seq;
                seat.Fuel = state;
                seat.FuelTime = Now;
            }
        }

        private void TransferFuel(ClientStructure client, Seat from, long incident)
        {
            if (incident > 0) frozen = null;
            var f = from.Fuel;
            if (f == null || Now - from.FuelTime > 6 || f.Transfer != 0 || f.Revision < keyFloor ||
                (incident < 0 && (clock.Paused || !f.Final || from.ActiveVessel != f.Vessel)) ||
                (incident > 0 && f.Vessel != vessel) ||
                !Locks.LockQuery.ControlLockBelongsToPlayer(f.Vessel,client.PlayerName)) return;
            f.Transfer = incident;
            f.Released = LunaNetworkTime.UtcNow.Ticks;
            if (incident > 0) frozen = f;
            Log($"fuel freeze transfer={incident} seq={f.Seq} ut={f.Ut:F6} tanks={f.Tanks.Length} LF={f.Total("LiquidFuel"):R}");
            if (f.Landing != null)
                Log($"landing freeze transfer={incident} seq={f.Seq} alt={f.Landing.Alt:F3} agl={f.Landing.Hagl:F3} throttle={f.Landing.Throttle:F6} ox={f.Total("Oxidizer"):R}");
            var bytes = f.Encode();
            foreach (var peer in seats.Keys)
                if (peer != client && (incident > 0 || seats[peer].ActiveVessel == f.Vessel))
                    Deliver(peer,FuelState.Channel,bytes);
        }

        private void RoutePart(ClientStructure client, ModMsgData data)
        {
            var c = PartOrder.Parse(data.Data,data.NumBytes);
            lock (gate)
            {
                if (clock == null || clock.Paused || c == null ||
                    !seats.TryGetValue(client, out var seat) || c.Session != seat.Session ||
                    seat.ActiveVessel != c.Vessel || c.Focus != seat.Input.Current?.Focus ||
                    seat.Input.Current?.Vessel != c.Vessel || !seat.Ready || seat.Leaving ||
                    c.Revision < keyFloor || c.Revision > clock.Revision) return;
                long ticks = LunaNetworkTime.UtcNow.Ticks;
                if (c.Stamp > ticks || ticks - c.Stamp > TimeSpan.TicksPerSecond) return;
                var id = c.Vessel;
                var owner = Locks.LockQuery.GetControlLockOwner(id);
                if (string.IsNullOrEmpty(owner)) return;
                if (c.Result)
                {
                    // Only a response to a live request from the simulator can
                    // update a follower's displayed fields. Never invoke it again.
                    if (client.PlayerName != owner || !pendingParts.TryGetValue(c.Ticket,out var request) ||
                        request.Vessel != id || request.Part != c.Part || request.Slot != c.Slot ||
                        request.Name != c.Name || request.Module != c.Module || request.Kind != c.Kind ||
                        request.Session != c.Session || request.Focus != c.Focus) return;
                    pendingParts.Remove(c.Ticket);
                    foreach (var pair in seats)
                    {
                        var to = pair.Value;
                        if (pair.Key == client || !to.Ready || to.Leaving ||
                            to.Input.Current?.Vessel != id) continue;
                        c.Session = to.Session; c.Focus = to.Input.Current.Focus;
                        Deliver(pair.Key,PartOrder.Channel,c.Encode());
                    }
                    return;
                }
                if (c.Ticket != 0 || c.Seq <= seat.LastPart || (client.PlayerName != owner &&
                    !Locks.LockQuery.SpectatorLockExists(client.PlayerName))) return;
                seat.LastPart = c.Seq;
                var pilot = seats.FirstOrDefault(p => p.Key.PlayerName == owner && p.Value.Ready &&
                    !p.Value.Leaving && p.Value.Input.Current?.Vessel == id);
                if (pilot.Key == null) return;
                c.Ticket = partGate.Admit(c,Now);
                if (c.Ticket == 0) return;
                c.Session = pilot.Value.Session;
                c.Focus = pilot.Value.Input.Current.Focus;
                if (pendingParts.Count >= 256)
                {
                    foreach (var key in pendingParts.Where(p => ticks - p.Value.Stamp > TimeSpan.TicksPerSecond)
                        .Select(p => p.Key).ToArray()) pendingParts.Remove(key);
                    if (pendingParts.Count >= 256) return;
                }
                pendingParts[c.Ticket] = c;
                Deliver(pilot.Key, PartOrder.Channel, c.Encode());
            }
        }
    }
}
