using System;
using System.Collections.Generic;
using System.Linq;
using Server.Client;
using Locks = Server.System.LockSystem;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        // Incident belongs to the shared clock. Warning also changes if
        // a repeated disconnect or loss of readiness makes a click stale.
        private long warning, warningSerial;
        private void Warn()
        {
            warning = checked(++warningSerial);
            next = 0;
        }

        private bool MayResume(Seat s, Wire.Command c, double now) =>
            clock.Paused && s.Linked && s.Ready && !s.Leaving &&
            (!s.Interrupted || (s.ReadyTransfer > 0 && s.ReadyWarning == warning &&
                c.Vessel != Guid.Empty && c.Vessel == s.PauseVessel &&
                now < s.ReadyUntil && Authorized(s,s.ReadyTransfer))) &&
            s.Connection.Authenticated && now - s.LastSeen < 2 &&
            c.Revision == clock.EmergencyId && c.Warning == warning &&
            s.Notice == warning && warning > 0;

        private bool Authorized(Seat s, long transfer)
        {
            if (transfer <= 0 || s.Leaving || !s.Linked || !s.Ready ||
                !s.Connection.Authenticated || !s.Delivered.Contains(transfer) ||
                !pausedLosses.TryGetValue(transfer,out var loss) || !loss.HasSample) return false;
            Guid id = loss.Pilot.Vessel;
            string name = s.Connection.PlayerName;
            // A missed heartbeat can pause an intact transport. A proof
            // from that seat must refer to its own frozen flight. Keep the
            // interruption latched until resume so a real disconnect during
            // the proof revokes it without creating a second loss.
            if (s.Interrupted && (loss.SourceSession != s.Session || id != s.ActiveVessel ||
                !loss.Pilot.Matches(name,s.Connection.UniqueIdentifier))) return false;
            return id != Guid.Empty && s.PauseVessel == id &&
                Locks.LockQuery.ControlLockBelongsToPlayer(id,name) &&
                Locks.LockQuery.UpdateLockBelongsToPlayer(id,name);
        }

        private void Revoke(Seat s)
        {
            if (s.ReadyTransfer == 0) return;
            s.ReadyTransfer = s.ReadyWarning = 0;
            s.ReadyUntil = 0;
            Warn();
        }

        // Call before considering a resume, not just on a publication tick.
        private void ExpireClaims(double now)
        {
            if (!clock.Paused) return;
            foreach (var s in seats.Values)
                if (s.ReadyTransfer != 0 && (now >= s.ReadyUntil || !Authorized(s,s.ReadyTransfer)))
                    Revoke(s);
        }

        private bool ObservePaused(Seat s, Wire.Command c, double now)
        {
            if (!clock.Paused || c.Reason == Wire.Resume) return false;
            if (s.JoinedDuring == clock.EmergencyId && c.Vessel != Guid.Empty)
                s.ReportedFlightDuringPause = true;
            bool held = c.Vessel != Guid.Empty &&
                Locks.LockQuery.ControlLockBelongsToPlayer(c.Vessel,s.Connection.PlayerName);
            s.PauseVessel = held ? c.Vessel : Guid.Empty;
            if (held && s.JoinedDuring > 0 && !KnownLoss(s,new[] { c.Vessel }))
                s.ControlledOther = true;
            bool proven = c.Reason == 0 && c.Rate == 0 && c.Warning == warning &&
                s.Notice == warning && c.Revision >= clock.EmergencyId &&
                c.Revision <= clock.Revision && Authorized(s,c.ReadyTransfer);
            if (s.ReadyTransfer != 0 && (!proven || s.ReadyTransfer != c.ReadyTransfer))
            {
                Revoke(s);
                // Require a new proof against the changed warning.
                return true;
            }
            if (!proven) return false;
            bool changed = s.ReadyTransfer == 0;
            s.ReadyTransfer = c.ReadyTransfer;
            s.ReadyWarning = warning;
            s.ReadyUntil = now + 2;
            return changed;
        }

        private Wire.Loss[] ActiveLosses(double now)
        {
            if (!clock.Paused) return Array.Empty<Wire.Loss>();
            return pausedLosses.OrderBy(p => p.Key).Take(Wire.MaxLosses).Select(p => {
                var x = p.Value;
                return new Wire.Loss {
                    Transfer = p.Key, Vessel = x.Pilot.Vessel, Missing = x.Pilot.Name,
                    SourceSession = x.SourceSession, SourceSeq = x.SourceSeq,
                    HasSample = x.HasSample, HasLanding = x.HasLanding,
                    Returned = seats.Values.Any(s => s.Linked &&
                        x.Pilot.Matches(s.Connection.PlayerName,s.Connection.UniqueIdentifier) &&
                        Present(s,clock.EmergencyId,now)),
                    Ready = seats.Values.Any(s => s.ReadyTransfer == p.Key)
                };
            }).ToArray();
        }

        private void SendRecovery(Seat s, Wire.Loss[] list)
        {
            if (!clock.Paused || !s.Linked || !s.Ready || s.Leaving || !s.Connection.Authenticated) return;
            // Only an authenticated v3 session that has sent a heartbeat sees
            // samples. Each stable transfer is sent once using reliable delivery.
            s.Notice = warning;
            foreach (var item in list)
            {
                if (!item.HasSample || s.Delivered.Contains(item.Transfer)) continue;
                var f = pausedLosses[item.Transfer].Read();
                if (f == null || f.Transfer != item.Transfer || f.Vessel != item.Vessel ||
                    f.Session != item.SourceSession || f.Seq != item.SourceSeq) continue;
                var bytes = new Wire.Recovery { Session = s.Session, State = f }.Encode();
                Deliver(s.Connection,Wire.Recovery.Channel,bytes);
                s.Delivered.Add(item.Transfer);
            }
        }
    }
}
