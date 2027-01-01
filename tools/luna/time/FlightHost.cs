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

        // One immutable payload per lost vessel, held only for this pause.
        // The existing single-vessel wire view (missing/frozen) stays separate.
        private sealed class PausedLoss
        {
            internal EmergencyPilot Pilot { get; private set; }
            internal long Claimed { get; private set; }
            private readonly byte[] encoded;
            internal bool HasSample => encoded != null;
            internal readonly long SourceSession, SourceSeq;
            internal readonly bool HasLanding;

            internal PausedLoss(long incident, EmergencyPilot pilot, FuelState sample)
            {
                Claim(incident,pilot);
                encoded = sample?.Encode();
                SourceSession = sample?.Session ?? 0;
                SourceSeq = sample?.Seq ?? 0;
                HasLanding = sample?.Landing != null;
            }

            internal void Claim(long incident, EmergencyPilot pilot)
            {
                Pilot = pilot;
                Claimed = incident;
            }

            // Never expose a mutable array shared with a live seat or a message.
            internal FuelState Read() => encoded == null ? null :
                FuelState.Parse(encoded, encoded.Length, true);
        }

        private readonly Dictionary<long, PausedLoss> pausedLosses =
            new Dictionary<long, PausedLoss>();

        // Luna can release V while C takes U during a pause. Keep the
        // authenticated source for V private until an actual controller
        // disconnects with the V lock. It is never a delivery by itself.
        private readonly Dictionary<Guid,byte[]> pauseSources = new Dictionary<Guid,byte[]>();

        // RecordFuel stops at pause entry. Validate age and control at this
        // boundary. A later confirmed disconnect may be minutes of wall time away.
        private void CapturePauseSamples(double now)
        {
            foreach (var seat in seats.Values)
            {
                seat.PauseSource = Guid.Empty;
                var f = seat.Fuel;
                if (seat.Leaving || !seat.Ready || f == null || f.Transfer != 0 ||
                    f.Session != seat.Session || f.Seq != seat.LastFuel ||
                    f.Revision < keyFloor || f.Revision > clock.Revision ||
                    now < seat.FuelTime || now - seat.FuelTime > 6 ||
                    (f.Landing != null && (f.Ut > clock.Ut + .25 || clock.Ut - f.Ut > 6)) ||
                    !Locks.LockQuery.ControlLockBelongsToPlayer(f.Vessel,seat.Connection.PlayerName)) continue;
                seat.PauseSource = f.Vessel;
                pauseSources[f.Vessel] = f.Encode();
            }
        }

        private void FreezeLosses(ClientStructure client, Seat from, Guid[] held, double now)
        {
            var name = client.PlayerName;
            Guid source = from.PauseSource;
            from.PauseSource = Guid.Empty;

            // A returning pilot may still have two control locks. Preserve
            // both ships and project the last confirmed focus on the old wire.
            Guid focus = held.Contains(from.PauseVessel) ? from.PauseVessel :
                held.Contains(source) ? source :
                held.Contains(from.ActiveVessel) ? from.ActiveVessel : held.FirstOrDefault();
            if (focus == Guid.Empty && from.ActiveVessel != Guid.Empty &&
                Locks.LockQuery.UpdateLockBelongsToPlayer(from.ActiveVessel,name))
                focus = from.ActiveVessel;

            foreach (var id in held.Where(x => x != focus).Concat(new[] { focus }))
            {
                var prior = pausedLosses.FirstOrDefault(p => id != Guid.Empty && p.Value.Pilot.Vessel == id);
                var loss = prior.Value;
                // Two previously unseen ships may be lost by one pilot. Give
                // each a unique origin without advancing the paused universe.
                if (loss == null && pausedLosses.ContainsKey(clock.EmergencyId)) clock.Emergency(now);
                long incident = clock.EmergencyId;
                var pilot = new EmergencyPilot(incident,name,client.UniqueIdentifier,id);
                bool authorized = held.Contains(id) && Locks.LockQuery.ControlLockBelongsToPlayer(id,name);
                if (loss == null || (!loss.HasSample && authorized && pauseSources.ContainsKey(id)))
                {
                    long origin = loss == null ? incident : prior.Key;
                    FuelState f = null;
                    if (authorized && pauseSources.TryGetValue(id,out var data))
                    {
                        f = FuelState.Parse(data,data.Length,false);
                        if (f != null && f.Vessel == id)
                        {
                            f.Transfer = origin;
                            f.Released = LunaNetworkTime.UtcNow.Ticks;
                            pauseSources.Remove(id);
                        }
                        else f = null;
                    }
                    loss = new PausedLoss(incident,pilot,f);
                    pausedLosses[origin] = loss;
                }
                else loss.Claim(incident,pilot);
                if (id != focus) continue;
                missing = pilot;
                // Diagnostic view only. The immutable transfer is never
                // rebound to a newer warning, even after another takeover.
                frozen = authorized ? loss.Read() : null;
            }
            TransferFuel(client,from,clock.EmergencyId);
        }

        private void ClearEmergency()
        {
            warning = 0;
            missing = null;
            frozen = null;
            pausedLosses.Clear();
            pauseSources.Clear();
            pendingParts.Clear();
            foreach (var seat in seats.Values)
            {
                seat.PauseSource = Guid.Empty;
                seat.PauseVessel = Guid.Empty;
                // A re-confirmed pilot can immediately lose the link again.
                // Unconfirmed seats still need their next running heartbeat.
                if (seat.ReadyTransfer != 0) seat.Interrupted = false;
                seat.Notice = seat.ReadyTransfer = seat.ReadyWarning = 0;
                seat.ReadyUntil = 0;
                seat.Delivered.Clear();
                seat.Fuel = null;
                seat.FuelTime = 0;
                seat.Input.Clear();
                seat.JoinedDuring = 0;
                seat.ControlledOther = seat.ReportedFlightDuringPause = false;
                // Preserve sequence floors and lock state.
            }
        }

        private static void Deliver(ClientStructure to, string channel, byte[] bytes)
        {
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<ModMsgData>();
            msg.ModName = channel;
            msg.Relay = false; msg.Reliable = true;
            msg.Data = bytes; msg.NumBytes = bytes.Length;
            MessageQueuer.SendToClient<ModSrvMsg>(to, msg);
        }

        partial void PinExit(ClientStructure client, Seat seat, FuelState incoming, double received);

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
                double received = Now;
                PinExit(client,seat,state,received);
                seat.LastFuel = state.Seq;
                seat.Fuel = state;
                seat.FuelTime = received;
            }
        }

        // Numeric per-part receipt for cross-checking the final live sample
        // against a later save. Never serialize client-supplied resource names.
        private static string Batteries(FuelState f)
        {
            var values = f.Tanks.Where(t => t.Name == "ElectricCharge").OrderBy(t => t.Part)
                .Select(t => FormattableString.Invariant($"{t.Part}/{t.Amount:R}/{t.Capacity:R}"));
            return string.Join(",",values);
        }

        private void TransferFuel(ClientStructure client, Seat from, long incident)
        {
            var f = incident > 0 ? frozen : from.Fuel;
            if (f == null) return;
            if (incident < 0)
            {
                if (incident != -1 || clock.Paused || !f.Final ||
                    Now - from.FuelTime > 6 || f.Transfer != 0 || f.Revision < keyFloor ||
                    from.ActiveVessel != f.Vessel ||
                    !Locks.LockQuery.ControlLockBelongsToPlayer(f.Vessel, client.PlayerName)) return;
                f.Transfer = incident;
                f.Released = LunaNetworkTime.UtcNow.Ticks;
            }
            Log($"fuel freeze transfer={incident} seq={f.Seq} ut={f.Ut:F6} tanks={f.Tanks.Length} LF={f.Total("LiquidFuel"):R}");
            if (f.Landing != null)
                Log($"landing freeze transfer={incident} seq={f.Seq} alt={f.Landing.Alt:F3} agl={f.Landing.Hagl:F3} throttle={f.Landing.Throttle:F6} ox={f.Total("Oxidizer"):R}");
            if (incident > 0) return; // Published after the per-session manifest.
            Log($"fuel exit vessel={f.Vessel:N} session={f.Session} seq={f.Seq} ut={f.Ut:R} batteries={Batteries(f)}");
            var bytes = f.Encode();
            foreach (var peer in seats.Keys)
                if (peer != client && seats[peer].Linked && seats[peer].ActiveVessel == f.Vessel)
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
