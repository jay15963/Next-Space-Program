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
            // A resume click refreshes LastSeen. It cannot double as the
            // heartbeat confirming the continuing pilot's frozen focus.
            if (s.Pair != null)
            {
                var p = s.Pair;
                p.Until = 0;
                if (c.Reason == 0 && c.Rate == 0 && c.InAtmosphere &&
                    c.Warning == warning && s.Notice == warning && c.Revision == clock.Revision &&
                    s.PauseVessel == p.Identity.Vessel)
                {
                    p.Warning = warning;
                    p.Revision = c.Revision;
                    p.Until = now + 2;
                }
                else if (c.Warning == warning && s.PauseVessel != p.Identity.Vessel) s.Pair = null;
            }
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

        // Optional, server-only witness for a running pair that never rejoined.
        // Physics, clearance, parts and the dynamic step remain local checks.
        private sealed class PairPilot
        {
            internal EmergencyPilot Identity;
            internal object Control, Update;
            internal long Session, Incident, Warning, Revision;
            internal double Until;
            internal Wire.Frame Manifest;
        }

        private static bool BothLocks(Guid id, string name) =>
            id != Guid.Empty && Locks.LockQuery.ControlLockBelongsToPlayer(id,name) &&
            Locks.LockQuery.UpdateLockBelongsToPlayer(id,name) &&
            Locks.LockQuery.GetAllControlLocks(name).Count() == 1;

        private void PinPair()
        {
            foreach (var seat in seats.Values) seat.Pair = null;
            if (seats.Count != 2 || clock.Count != 2 || pausedLosses.Count != 1 ||
                !pausedLosses.TryGetValue(clock.EmergencyId,out var loss) ||
                !loss.HasSample || loss.HasLanding) return;
            try
            {
                foreach (var s in seats.Values)
                {
                    var c = s.Connection;
                    var id = s.ActiveVessel;
                    if (s.JoinedDuring != 0 || s.Leaving || !s.Ready || !s.Linked ||
                        !c.Authenticated || !BothLocks(id,c.PlayerName)) return;
                    s.Pair = new PairPilot {
                        Session=s.Session, Incident=clock.EmergencyId,
                        Identity=new EmergencyPilot(clock.EmergencyId,c.PlayerName,c.UniqueIdentifier,id),
                        Control=Locks.LockQuery.GetControlLock(id), Update=Locks.LockQuery.GetUpdateLock(id)
                    };
                }
            }
            catch (Exception)
            {
                // A lock can disappear between query and indexer. Never delay a pause.
                foreach (var seat in seats.Values) seat.Pair = null;
            }
        }

        private bool SamePilot(Seat s, long incident, double now)
        {
            var p=s.Pair;
            var c=s.Connection;
            var id=s.ActiveVessel;
            return p != null && p.Incident == incident && p.Session == s.Session &&
                p.Warning == warning && p.Revision == clock.Revision-1 && now < p.Until &&
                s.Linked && s.Ready && !s.Leaving && s.JoinedDuring == 0 && !s.ControlledOther &&
                s.Notice == warning && s.Delivered.Contains(incident) &&
                s.LastSeen <= now && now-s.LastSeen < 2 && c.Authenticated &&
                s.PauseVessel == id && id == p.Identity.Vessel &&
                p.Identity.Matches(c.PlayerName,c.UniqueIdentifier) && BothLocks(id,c.PlayerName) &&
                p.Control != null && p.Update != null &&
                ReferenceEquals(p.Control,Locks.LockQuery.GetControlLock(id)) &&
                ReferenceEquals(p.Update,Locks.LockQuery.GetUpdateLock(id));
        }

        // Called under gate only after a successful Resume, before clearing
        // the frozen manifest. Deliver on the same ordered path as Publish.
        private void SendResumePair(Seat clicker, Wire.Command click, double now)
        {
            string stage = "incident";
            try
            {
                long incident=click.Revision;
                if (clock.Paused || clock.Rate != 1 || clock.Count != 2 || seats.Count != 2 ||
                    pausedLosses.Count != 1 || !pausedLosses.TryGetValue(incident,out var loss) ||
                    loss.Claimed != incident || !loss.HasSample || loss.HasLanding ||
                    click.Warning != warning || click.Session != clicker.Session ||
                    click.Vessel != clicker.PauseVessel || !click.InAtmosphere || click.Rate != 1 ||
                    sent != clock.Revision-1 || serial <= 0 || serial == long.MaxValue) return;
                stage = "recovery";
                var source = seats.Values.SingleOrDefault(s=>s.Session==loss.SourceSession);
                if (source == null || !source.Interrupted || source.ActiveVessel != loss.Pilot.Vessel ||
                    source.ReadyTransfer != incident || source.ReadyWarning != warning ||
                    !(now < source.ReadyUntil) || !Authorized(source,incident)) return;
                var other=seats.Values.Single(s=>s!=source);
                // A local lab can share SystemInfo.deviceUniqueIdentifier.
                // Validate each pinned identity, not one device per seat.
                stage = "roster";
                if (other.Interrupted || other.ReadyTransfer != 0 ||
                    other.Connection.PlayerName == source.Connection.PlayerName) return;
                stage = source.Pair == null ? "source-pin" : "source-proof";
                if (!SamePilot(source,incident,now)) return;
                stage = other.Pair == null ? "other-pin" : "other-proof";
                if (!SamePilot(other,incident,now)) return;
                stage = "manifest";

                var notice=new Wire.PairNotice {
                    SourceSession=source.Session, OtherSession=other.Session, Incident=incident,
                    Warning=warning, Transfer=incident, SourceSeq=loss.SourceSeq,
                    Serial=serial+1, Revision=clock.Revision, Ut=clock.Ut,
                    Vessel=source.ActiveVessel, Other=other.ActiveVessel, Session=source.Session
                };
                if (!notice.Matches(source.Pair.Manifest)) return;
                var first=notice.Encode();
                notice.Session=other.Session;
                if (!notice.Matches(other.Pair.Manifest)) return;
                var second=notice.Encode();
                stage = "send";
                Deliver(source.Connection,Wire.PairNotice.Channel,first);
                Deliver(other.Connection,Wire.PairNotice.Channel,second);
                stage = "sent";
            }
            catch (Exception)
            {
                // An absent notice is a fallback, not a failed resume.
            }
            finally
            {
                foreach (var s in seats.Values) s.Pair=null;
                Log($"pair notice hold={serial} stage={stage}");
            }
        }
    }
}
