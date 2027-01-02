using System;
using System.Reflection;
using System.Collections.Generic;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using LmpCommon.Time;
using Server.Client;
using Server.System;
using Locks = Server.System.LockSystem;
using Store = Server.System.VesselStoreSystem;

namespace Nsp.Time
{
    // Only included in the ordered host build. On an unchanged server the
    // asynchronous vessel writers are not safe to race, even with TryUpdate.
    public sealed partial class ClockPlugin
    {
        private static readonly object publication = OrderedStore();

        private static object OrderedStore()
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            var marker = typeof(Store).GetField("NspOrderedWriters",flags);
            var mutex = typeof(Store).GetField("BackupLock",flags);
            if (marker == null || !marker.IsLiteral || marker.FieldType != typeof(bool) ||
                !true.Equals(marker.GetRawConstantValue()) || mutex == null || !mutex.IsInitOnly ||
                mutex.FieldType != typeof(object)) return null;
            return mutex.GetValue(null);
        }

        partial void AwaitExitApproval(ref bool required) { required = publication != null; }

        partial void ClearExitGuards()
        {
            Log($"ordered exit enabled={publication != null}");
        }

        private static bool OwnsBoth(ClientStructure client, Guid id)
        {
            var name = client.PlayerName;
            return id != Guid.Empty && !string.IsNullOrEmpty(name) &&
                Locks.LockQuery.ControlLockBelongsToPlayer(id,name) &&
                Locks.LockQuery.UpdateLockBelongsToPlayer(id,name);
        }

        private sealed partial class Seat
        {
            internal object ExitVessel, ExitControl, ExitUpdate;
            internal FuelState ExitPrior;
        }

        // Called under gate. Never acquire the publication lock in this direction.
        // Pin the instances, not just the vessel ID or player name. A full proto
        // replacement or a release/reacquire invalidates the pending exit.
        partial void PinExit(ClientStructure client, Seat seat, FuelState incoming, double received)
        {
            var prior = seat.Fuel;
            var priorVessel = seat.ExitVessel;
            var priorControl = seat.ExitControl;
            var priorUpdate = seat.ExitUpdate;
            seat.ExitPrior = null;
            seat.ExitVessel = seat.ExitControl = seat.ExitUpdate = null;
            if (publication == null || !OwnsBoth(client,incoming.Vessel) ||
                !Store.CurrentVessels.TryGetValue(incoming.Vessel,out var vessel)) return;
            try
            {
                seat.ExitControl = Locks.LockQuery.GetControlLock(incoming.Vessel);
                seat.ExitUpdate = Locks.LockQuery.GetUpdateLock(incoming.Vessel);
                seat.ExitVessel = vessel;
                // Only the last live reading under uninterrupted ownership can
                // corroborate a burn. A replacement still permits the EC-only path.
                // Keep it for live readings too. A pause can make any of them the
                // last one, because a stopped client never sends a final reading.
                if (prior != null && !prior.Final && prior.Vessel == incoming.Vessel &&
                    prior.Session == incoming.Session && prior.Revision <= incoming.Revision &&
                    prior.Ut <= incoming.Ut && incoming.Ut - prior.Ut <= 2 &&
                    prior.Revision >= keyFloor && prior.Seq == seat.LastFuel &&
                    received >= seat.FuelTime && received - seat.FuelTime <= 2 &&
                    ReferenceEquals(priorVessel,vessel) && ReferenceEquals(priorControl,seat.ExitControl) &&
                    ReferenceEquals(priorUpdate,seat.ExitUpdate))
                    seat.ExitPrior = prior;
            }
            catch (KeyNotFoundException) { } // a concurrent release leaves the pin invalid
        }

        // Retire the connection, never the hull. The peer can still dock
        // with a passive ship, remove the weak vessel or take control.
        partial void GuardExitTraffic(ClientStructure client, IClientMessageBase message, ref bool reject)
        {
            if (publication == null || !(message.Data is VesselBaseMsgData) ||
                client == null || !client.Authenticated || message.VersionMismatch) return;
            lock (gate)
            {
                if (clock == null ||
                    !seats.TryGetValue(client,out var s) || !ReferenceEquals(s.Connection,client) || s.Leaving)
                    reject = true;
            }
        }

        // During an emergency pause the universe is stopped and the client
        // sends no final reading. CapturePauseSamples has already checked the
        // owner, sequence, revision and age of the last live one. Copy it: the
        // seat and the pause sources must keep the original.
        private static FuelState FrozenExit(FuelState live) => new FuelState {
            Session = live.Session, Seq = live.Seq, Revision = live.Revision,
            Vessel = live.Vessel, Ut = live.Ut, Tanks = live.Tanks,
            Final = true, Transfer = -1, Released = LunaNetworkTime.UtcNow.Ticks
        };

        // No commands, player-provided paths, file writes or numerical
        // integration. Luna's normal backup and sync read the same image.
        partial void CommitExit(ClientStructure client, Seat departing)
        {
            if (publication == null) return;
            FuelState live, f;
            bool frozenExit;
            lock (gate)
            {
                f = live = departing.Fuel;
                frozenExit = live != null && !live.Final && live.Transfer == 0 &&
                    clock != null && clock.Paused && departing.PauseSource == live.Vessel;
                if (frozenExit) f = FrozenExit(live);
            }
            if (f == null || !f.Final || f.Transfer != -1 || f.Released <= 0) return;
            var id = f.Vessel;
            try
            {
                lock (publication)
                {
                    bool authorized() =>
                        // A pause can outlast any reading. Resuming clears its source.
                        clock != null && client.Authenticated && departing.Linked && (frozenExit ?
                            clock.Paused && departing.PauseSource == id :
                            !clock.Paused && Now >= departing.FuelTime && Now - departing.FuelTime <= 6) &&
                        departing.Leaving && !departing.Interrupted &&
                        seats.TryGetValue(client,out var current) && ReferenceEquals(current,departing) &&
                        ReferenceEquals(departing.Connection,client) && ReferenceEquals(live,departing.Fuel) &&
                        f.Session == departing.Session && f.Seq == departing.LastFuel &&
                        f.Revision >= keyFloor && f.Revision <= clock.Revision && departing.ActiveVessel == id &&
                        departing.ExitVessel != null && departing.ExitControl != null && departing.ExitUpdate != null &&
                        !VesselContext.RemovedVessels.ContainsKey(id) && OwnsBoth(client,id) &&
                        ReferenceEquals(Locks.LockQuery.GetControlLock(id),departing.ExitControl) &&
                        ReferenceEquals(Locks.LockQuery.GetUpdateLock(id),departing.ExitUpdate);
                    lock (gate)
                    {
                        if (!authorized()) { Log($"exit declined authority session={f.Session}"); return; }
                    }
                    if (!Store.CurrentVessels.TryGetValue(id,out var previous) || !ReferenceEquals(previous,departing.ExitVessel))
                    {
                        Log($"exit declined missing vessel={id:N}");
                        return;
                    }
                    var sample = departing.ExitPrior;
                    Log($"exit inventory vessel={id:N} paused={frozenExit} seq={f.Seq} prior={sample?.Seq} priorUT={sample?.Ut:R} priorLF={sample?.Total("LiquidFuel"):R} priorOx={sample?.Total("Oxidizer"):R} LF={f.Total("LiquidFuel"):R} Ox={f.Total("Oxidizer"):R}");
                    var next = ExitImage.Prepare(id,previous,f,sample);
                    lock (gate)
                    {
                        if (next == null || ReferenceEquals(next,previous) || !authorized() ||
                            !Store.CurrentVessels.TryUpdate(id,next,previous))
                        {
                            Log($"exit declined changed vessel={id:N}");
                            return;
                        }
                        if (!frozenExit) RelayAcceptedExit(client,f);
                    }
                }
                Log($"exit committed vessel={id:N} session={f.Session} seq={f.Seq} ut={f.Ut:R} EC={f.Total("ElectricCharge"):R}");
            }
            catch (Exception ex)
            {
                var detail = ex.Data["NspExit"] as string;
                var suffix = detail == null ? "" : " check=" + detail;
                Log($"exit declined vessel={id:N} reason={ex.GetType().Name}{suffix}");
            }
        }
    }
}
