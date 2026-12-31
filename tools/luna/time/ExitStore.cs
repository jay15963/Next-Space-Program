using System;
using System.Reflection;
using System.Collections.Generic;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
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
        }

        // Called under gate. Never acquire the publication lock in this direction.
        // Pin the instances, not just the vessel ID or player name. A full proto
        // replacement or a release/reacquire invalidates the pending exit.
        partial void PinExit(ClientStructure client, Seat seat)
        {
            seat.ExitVessel = seat.ExitControl = seat.ExitUpdate = null;
            var f = seat.Fuel;
            if (publication == null || !f.Final || !OwnsBoth(client,f.Vessel) ||
                !Store.CurrentVessels.TryGetValue(f.Vessel,out var vessel)) return;
            try
            {
                seat.ExitControl = Locks.LockQuery.GetControlLock(f.Vessel);
                seat.ExitUpdate = Locks.LockQuery.GetUpdateLock(f.Vessel);
                seat.ExitVessel = vessel;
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

        // No commands, player-provided paths, file writes or numerical
        // integration. Luna's normal backup and sync read the same image.
        partial void CommitExit(ClientStructure client, Seat departing)
        {
            if (publication == null) return;
            var f = departing.Fuel;
            if (f == null || !f.Final || f.Transfer != -1 || f.Released <= 0) return;
            var id = f.Vessel;
            try
            {
                lock (publication)
                {
                    bool authorized() =>
                        clock != null && !clock.Paused && client.Authenticated && departing.Linked &&
                        departing.Leaving && !departing.Interrupted &&
                        seats.TryGetValue(client,out var current) && ReferenceEquals(current,departing) &&
                        ReferenceEquals(departing.Connection,client) && ReferenceEquals(f,departing.Fuel) &&
                        f.Session == departing.Session && f.Seq == departing.LastFuel &&
                        f.Revision >= keyFloor && f.Revision <= clock.Revision &&
                        Now >= departing.FuelTime && Now - departing.FuelTime <= 6 && departing.ActiveVessel == id &&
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
                    var next = ExitImage.Prepare(id,previous,f);
                    lock (gate)
                    {
                        if (next == null || ReferenceEquals(next,previous) || !authorized() ||
                            !Store.CurrentVessels.TryUpdate(id,next,previous))
                        {
                            Log($"exit declined changed vessel={id:N}");
                            return;
                        }
                    }
                }
                Log($"exit committed vessel={id:N} session={f.Session} seq={f.Seq} ut={f.Ut:R} EC={f.Total("ElectricCharge"):R}");
            }
            catch (Exception ex)
            {
                Log($"exit declined vessel={id:N} reason={ex.GetType().Name}");
            }
        }
    }
}
