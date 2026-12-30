using System;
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
        private long keyFloor, keySerial;
        private double nextKeys;

        private void ReceiveKeys(ClientStructure client, ModMsgData data)
        {
            var sample = KeySample.Parse(data.Data, data.NumBytes, false);
            lock (gate)
            {
                if (sample == null || clock == null || clock.Paused ||
                    !seats.TryGetValue(client, out var seat) || !seat.Ready || seat.Leaving) return;
                double now = Now;
                if (sample.Vessel != Guid.Empty && seat.ActiveVessel != sample.Vessel) return;
                var old = seat.Input.Current;
                if (!seat.Input.Accept(sample, seat.Session, keyFloor, clock.Revision,
                                      LunaNetworkTime.UtcNow.Ticks, now)) return;
                if (old == null || old.Focus != sample.Focus || old.Keys != sample.Keys ||
                    old.Vessel != sample.Vessel) PublishKeys(now, true);
            }
        }

        // Run under the same gate as the clock and the authenticated roster.
        // No pilot can write physics packets for another player's vessel.
        private void PublishKeys(double now, bool force)
        {
            if (clock.Paused) return;
            foreach (var pair in seats)
            {
                var seat = pair.Value;
                if (seat.Input.Expire(now)) force = true;
                var input = seat.Input.Current;
                if (input == null) continue;
                if (!seat.Ready || seat.Leaving || seat.ActiveVessel != input.Vessel ||
                    !(Locks.LockQuery.ControlLockBelongsToPlayer(input.Vessel, pair.Key.PlayerName) ||
                      Locks.LockQuery.SpectatorLockExists(pair.Key.PlayerName)))
                {
                    seat.Input.Clear();
                    force = true;
                }
            }
            if (!force && now < nextKeys) return;
            nextKeys = now + 0.1;
            foreach (var pair in seats)
            {
                var input = pair.Value.Input.Current;
                if (input == null) continue;
                var vesselId = input.Vessel;
                string owner = Locks.LockQuery.GetControlLockOwner(vesselId);
                ulong keys = 0;
                int pilots = 0;
                bool simulated = false;
                foreach (var p in seats)
                {
                    p.Value.Input.Combine(vesselId, ref keys, ref pilots);
                    if (p.Value.Input.Current?.Vessel == vesselId && p.Key.PlayerName == owner)
                        simulated = true;
                }
                if (!simulated) continue;
                var reply = new KeySample {
                    Session = pair.Value.Session, Seq = ++keySerial, Focus = input.Focus,
                    Vessel = vesselId, Keys = keys, Crew = pilots, Revision = clock.Revision,
                    Stamp = LunaNetworkTime.UtcNow.Ticks
                };
                var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<ModMsgData>();
                msg.ModName = KeySample.Channel;
                msg.Relay = false; msg.Reliable = true;
                msg.Data = reply.Encode(); msg.NumBytes = msg.Data.Length;
                MessageQueuer.SendToClient<ModSrvMsg>(pair.Key, msg);
            }
        }
    }
}
