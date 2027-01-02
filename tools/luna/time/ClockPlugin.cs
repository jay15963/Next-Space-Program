using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using LmpCommon.Message.Data;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Server;
using LmpCommon.Time;
using Server.Client;
using Server.Context;
using Server.Plugin;
using Server.Server;

namespace Nsp.Time
{
    // The Luna connection is the identity. A reconnect always gets a fresh session.
    public sealed partial class ClockPlugin : LmpPlugin
    {
        private sealed partial class Seat
        {
            internal long Session, Ack, LastFuel, LastFx, LastFxOut;
            internal FuelState Fuel;
            internal Guid PauseSource;
            internal bool Linked;
            internal long Notice, ReadyTransfer, ReadyWarning;
            internal double ReadyUntil;
            internal readonly HashSet<long> Delivered = new HashSet<long>();
            internal ClientStructure Connection;
            internal long JoinedDuring;
            internal bool ControlledOther;
            internal double FuelTime;
            internal double LastSeen;
            internal bool Ready, Leaving, Interrupted, ReportedFlightDuringPause;
            internal Guid ActiveVessel, PauseVessel;
            internal PairPilot Pair;
            // Loading a flight from KSC blocks the main thread. Keep the
            // short watchdog for a pilot already flying. A real disconnect
            // bypasses both grace periods in OnClientDisconnect.
            internal double Deadline => LastSeen + (ActiveVessel == Guid.Empty ? 8 : 2);
            internal string Key => Session.ToString(CultureInfo.InvariantCulture);
        }
        private readonly object gate = new object();
        private readonly Dictionary<ClientStructure, Seat> seats = new Dictionary<ClientStructure, Seat>();
        private UniverseClock clock;
        private EmergencyPilot missing;
        private Guid vessel => missing?.Vessel ?? Guid.Empty;

        // A pilot may reconnect during either generation of the same pause.
        // A different identity or a newly controlled vessel remains a new loss.
        private bool KnownLoss(Seat seat, Guid[] held)
        {
            if (!clock.Paused || seat.ControlledOther || seat.JoinedDuring <= 0 ||
                seat.JoinedDuring > clock.EmergencyId) return false;
            var c = seat.Connection;
            var known = pausedLosses.Values.Where(p => p.Claimed <= seat.JoinedDuring &&
                p.Pilot.Matches(c.PlayerName,c.UniqueIdentifier));
            return held.Length == 0 ? known.Any() : held.All(id => known.Any(p => p.Pilot.Vessel == id));
        }

        private void Interrupt(ClientStructure client, Seat seat, double now)
        {
#if NSP_GLOBAL
            if (returning > 0) return;
#endif
            if (seat.Interrupted || seat.Leaving || seats.Count < 2) return;
            seat.Interrupted = true;
            var name = client.PlayerName;
            var locks = global::Server.System.LockSystem.LockQuery.GetAllControlLocks(name)
                .Select(l => l.VesselId).Where(id => id != Guid.Empty).Distinct().OrderBy(id => id).ToArray();
            // An update lock alone can identify a vessel without permission
            // to release its sample. A later control lock changes that fact.
            bool promote = locks.Any(id => pauseSources.ContainsKey(id) &&
                pausedLosses.Values.Any(x => x.Pilot.Vessel == id && !x.HasSample));
            if (!promote && ((missing != null && missing.SameLoss(clock.EmergencyId, seat.JoinedDuring,
                name, client.UniqueIdentifier, seat.ControlledOther, locks)) ||
                (pausedLosses.Count > 1 && KnownLoss(seat,locks))))
            {
                Warn();
                Log($"repeat disconnect during incident={clock.EmergencyId}, preserving checkpoint");
                return;
            }
            bool first = !clock.Paused;
            clock.Emergency(now);
            if (first) CapturePauseSamples(Now);
            FreezeLosses(client,seat,locks,now);
            if (first) PinPair();
            Warn();
            Log($"emergency {clock.EmergencyId} vessel={vessel != Guid.Empty} ut={clock.Ut:F6}");
        }
        private long session = DateTime.UtcNow.Ticks, serial, sent = -1;
        private long keyFloor;
        private double next;
        private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        private static void Log(FormattableString line) =>
            Console.WriteLine("[NSP.Clock] " + line.ToString(CultureInfo.InvariantCulture));

        public override void OnServerStart()
        {
            lock (gate)
            {
                ClearEmergency();
                seats.Clear();
                ClearExitGuards();
#if NSP_GLOBAL
                ClearFmrs();
                ResetFmrsHandshakes();
                workshop=null;
                ResetManeuvers();
#endif
                keyFloor = 0;
                try
                {
#if NSP_GLOBAL
                    StartCareer();
#endif
                    clock = new UniverseClock(ServerContext.UniverseDirectory, 0, Now);
                }
                catch (Exception ex)
                {
#if NSP_GLOBAL
                    career?.Dispose();
                    career=null;
#endif
                    Log($"clock startup failed: {ex.GetType().Name}");
                    ServerContext.Shutdown("NSP clock unavailable");
                    return;
                }
                WarpContext.Subspaces.Clear();
                WarpContext.Subspaces[0] = new Subspace(0);
                WarpContext.NextSubspaceId = 1;
                foreach (var client in ClientRetriever.GetAuthenticatedClients()) OnClientAuthenticated(client);
                Publish(Now);
            }
        }

        public override void OnServerStop()
        {
            lock (gate)
            {
                if (clock == null) return;
                try
                {
                    foreach (var seat in seats.Values) clock.Leave(seat.Key, Now);
                    clock.Flush(Now);
                }
                finally
                {
                    ClearEmergency();
                    seats.Clear();
                    clock = null;
#if NSP_GLOBAL
                    career?.Dispose();
                    career=null;
#endif
                }
            }
        }

        public override void OnClientAuthenticated(ClientStructure client)
        {
            lock (gate)
            {
#if NSP_GLOBAL
                FinishFmrsHandshake(client);
#endif
                if (clock == null || seats.ContainsKey(client)) return;
                CheckTimeout(Now);
                var seat = new Seat { Session = ++session, LastSeen = Now,
                    Connection = client, JoinedDuring = clock.EmergencyId };
#if NSP_GLOBAL
                seat.Actor=client.PlayerName;
#endif
                seats.Add(client, seat);
                double joinAt = Now;
                clock.Join(seat.Key, joinAt);
#if NSP_GLOBAL
                if (returning > 0 && !clock.Paused) {
                    clock.Emergency(joinAt);
                    warning = long.MaxValue;
                    returnDeadline = Now + 90;
                }
#endif
                Publish(Now);
            }
        }

        public override void OnClientDisconnect(ClientStructure client)
        {
            lock (gate)
            {
                // Luna compares connections by endpoint. A late departure
                // must not evict the replacement connection at that endpoint.
#if NSP_GLOBAL
                FinishFmrsHandshake(client);
                if (fmrsOwner != null && ReferenceEquals(fmrsOwner.Connection,client)) ClearFmrs();
#endif
                if (clock == null || !seats.TryGetValue(client, out var seat) ||
                    !ReferenceEquals(seat.Connection, client)) return;
                // The transport can disappear after a watchdog pause but
                // before an in-flight pilot has confirmed the new warning.
                // In that case neither Interrupt nor Revoke changes it.
                bool pendingLoss = clock.Paused && seat.Interrupted &&
                    !seat.Leaving && seat.ReadyTransfer == 0;
                CheckTimeout(Now);
                Interrupt(client, seat, Now);
                Revoke(seat);
                if (pendingLoss) Warn();
                seats.Remove(client);
                clock.Leave(seat.Key, Now);
                if (seats.Count == 0) ClearEmergency();
                Publish(Now);
            }
        }

        private bool Ready(double now) => seats.Values.All(s => s.Ready && !s.Leaving && now - s.LastSeen <= 2);

        private void CheckTimeout(double now)
        {
            // A simultaneous scheduling stall must not replace the pilot
            // that triggered the warning. Confirmed disconnects are separate.
            if (clock.Paused) return;
            var overdue = seats.Where(p => p.Value.Ready && !p.Value.Interrupted &&
                !p.Value.Leaving && now > p.Value.Deadline)
                .OrderBy(p => p.Value.Deadline).FirstOrDefault();
            if (overdue.Value != null)
            {
                Interrupt(overdue.Key, overdue.Value, overdue.Value.Deadline);
                if (clock.Paused) return;
            }
            if (clock.Rate <= 1 || Ready(now)) return;
            clock.SafetyStop(Math.Min(now, seats.Values.Min(s => s.LastSeen) + 2));
            Log($"safety stop, unresponsive client");
        }

        public override void OnUpdate()
        {
            lock (gate)
            {
                if (clock == null || seats.Count == 0) return;
                var now = Now;
#if NSP_GLOBAL
                if (quickClosing) return;
                QuickTick(now);
#endif
                CheckTimeout(now);
                clock.Tick(now);
                if (sent != clock.Revision || now >= next) Publish(now);
            }
        }

        // Present only in the optional build for an ordered lab store.
        partial void GuardExitTraffic(ClientStructure client, IClientMessageBase message, ref bool reject);
        partial void CommitExit(ClientStructure client, Seat departing);
        partial void ClearExitGuards();

        public override void OnMessageReceived(ClientStructure client, IClientMessageBase message)
        {
#if NSP_GLOBAL
            if (HandleFmrsHandshake(client,message) || FmrsMessage(client,message) ||
                LandingMessage(client,message) || FilterReplay(client,message) || CareerMessage(client,message)) return;
            if (QuickMessage(client,message) || WorkshopMessage(client,message) || ManeuverMessage(client,message)) return;
#endif
            bool reject = false;
            GuardExitTraffic(client,message,ref reject);
            if (reject) { message.Handled = true; return; }
            if (message.Data is WarpNewSubspaceMsgData ||
                (message.Data is WarpChangeSubspaceMsgData change && change.Subspace != 0))
            {
                message.Handled = true;
                return;
            }
            if (!(message.Data is ModMsgData data)) return;
            if (data.ModName == Wire.Recovery.Channel || data.ModName == Wire.PairNotice.Channel ||
                data.ModName == "NSP.Clock.2" || RetiredControls.Matches(data.ModName))
            {
                message.Handled = true;
                return;
            }
            if (data.ModName != Wire.Channel && data.ModName != FuelState.Channel &&
                data.ModName != FxSample.Channel) return;
            message.Handled = true;
            if (!client.Authenticated || message.VersionMismatch || data.Relay || !data.Reliable) return;
            if (data.ModName != Wire.Channel)
            {
                lock (gate)
                {
                    if (clock == null || !seats.TryGetValue(client,out var bonded) || !bonded.Linked ||
                        !ReferenceEquals(bonded.Connection,client)) return;
                    if (data.ModName == FuelState.Channel) RecordFuel(client,data);
                    else if (data.ModName == FxSample.Channel) RouteFx(client,data);
                }
                return;
            }
            var c = Wire.Command.Parse(data.Data, data.NumBytes);
            Seat departing = null;
            lock (gate)
            {
                if (clock == null || c == null || !seats.TryGetValue(client, out var seat) ||
                    !ReferenceEquals(seat.Connection,client) || c.Session != seat.Session || seat.Leaving) return;
                bool link = !seat.Linked;
                if (link && (c.Reason != 0 || c.Rate != 0 || c.Revision < keyFloor ||
                    c.Revision > clock.Revision || c.ReadyTransfer != 0)) return;
                double now = Now;
                ExpireClaims(now);
                if (c.Seq > seat.Ack && (c.Reason == 5 || c.Reason == Wire.Leaving))
                    seat.Ready = false;
                CheckTimeout(now);
                if (c.Seq <= seat.Ack)
                {
                    if (c.Reason < Wire.Leaving && (c.Reason != 0 || c.Rate == 1 || (c.Rate > 1 && c.Rate < clock.Rate)))
                    {
                        clock.Command(seat.Key, c.Seq, c.Revision, c.Rate, c.Alarm, c.Reason != 0, now, c.InAtmosphere);
                        if (sent != clock.Revision) Publish(now);
                    }
                    return;
                }
                seat.Ack = c.Seq;
                // A delayed click may acknowledge its sequence, never renew
                // presence, change focus or clear a newer checkpoint.
                if ((c.Reason == Wire.Resume && !MayResume(seat,c,now)) ||
                    (c.Reason == 0 && c.Rate == 0 && (c.Revision < keyFloor || c.Revision > clock.Revision ||
                        (c.Warning != 0 && c.Warning != warning))))
                {
                    Publish(now);
                    return;
                }
                seat.Linked = true;
#if NSP_GLOBAL
                if (link) Balance(seat);
#endif
                seat.LastSeen = now;
                seat.Ready = c.Reason != 5;
                bool proofChanged = ObservePaused(seat,c,now);
                if (seat.Ready && !clock.Paused && c.Reason != Wire.Leaving)
                {
                    // Fuel reports can lead the focus heartbeat. The control
                    // lock, session and revision authorize the new sample.
                    if (seat.ActiveVessel != c.Vessel && seat.Fuel?.Vessel != c.Vessel) seat.Fuel = null;
                    seat.ActiveVessel = c.Vessel;
                }
                if (seat.Interrupted && !clock.Paused) seat.Interrupted = false;
                if (c.Reason == Wire.Leaving)
                {
                    TransferFuel(client,seat,-1);
                    seat.Leaving = true;
                    clock.SafetyStop(now);
                    Log($"voluntary departure session={seat.Session}");
                    Publish(now);
                    departing = seat;
                }
                else if (c.Reason == Wire.Resume)
                {
#if NSP_GLOBAL
                    if (returning > 0 && (now < returnDeadline || !IsHost(client))) return;
#endif
                    if (!seat.Leaving && clock.Resume(seat.Key, c.Seq, c.Revision, now))
                    {
#if NSP_GLOBAL
                        returning=0;
#endif
                        SendResumePair(seat,c,now);
                        ClearEmergency();
                        keyFloor = clock.Revision;
                        Log($"resumed incident={c.Revision} ut={clock.Ut:F6}");
                    }
                    Publish(now);
                    return;
                }
                else
                {
                    bool stop = c.Reason != 0 || (c.Rate > 1 && !Ready(now));
                    clock.Command(seat.Key, c.Seq, c.Revision, c.Rate, c.Alarm, stop, now, c.InAtmosphere);
                    if (c.Rate != 0 || stop || sent != clock.Revision || link || proofChanged || next == 0)
                    {
                        Log($"command rate={c.Rate} reason={c.Reason} acceptedRate={clock.Rate} seq={c.Seq}");
                        Publish(now);
                    }
                }
            }
            // Wait for any previous backup outside the clock gate. Commit
            // finishes on the admitting thread before the next sync request.
            if (departing != null) CommitExit(client,departing);
        }

        // Only the emergency banner uses transport liveness during the KSC to
        // flight scene load. It never renews a clock command, lock or deadline.
        private static bool Present(Seat seat, long incident, double now)
        {
            if (seat.Leaving || !seat.Ready || !seat.Connection.Authenticated) return false;
            if (now - seat.LastSeen < 2) return true;
            if (seat.JoinedDuring != incident || seat.Interrupted || seat.ReportedFlightDuringPause ||
                seat.ActiveVessel != Guid.Empty || now >= seat.Deadline) return false;
            long received = seat.Connection.LastReceiveTime;
            long elapsed = ServerContext.ServerClock.ElapsedMilliseconds - received;
            return received > 0 && elapsed >= 0 && elapsed < 2000;
        }

        private void Publish(double now)
        {
            long ticks = LunaNetworkTime.UtcNow.Ticks - (long)((Now - now) * 10000000d);
            // Keep the initial handshake and any Luna subspace consumers on UT.
            WarpContext.Subspaces[0].Time = clock.Ut - (ticks - TimeContext.StartTime.Ticks) / 10000000d;
            if (sent != clock.Revision)
                Log($"r={clock.Revision} n={clock.Count} ut={clock.Ut:F6} rate={clock.Rate} alarm={clock.NextAlarmUt:F6} stop={clock.LastStopUt:F6}");
            sent = clock.Revision;
            next = now + (clock.Rate > 1 ? 0.05 : 0.25);
            serial++;
            ExpireClaims(now);
            var list = ActiveLosses(now);
            foreach (var pair in seats)
            {
                var f = new Wire.Frame {
                    Session = pair.Value.Session, Serial = serial, Revision = sent, Ack = pair.Value.Ack,
                    Ticks = ticks, Ut = clock.Ut, Alarm = clock.NextAlarmUt, LastStop = clock.LastStopUt,
                    Rate = clock.Rate, Players = clock.Count, Incident = clock.EmergencyId,
                    Warning = warning, Total = pausedLosses.Count, Losses = list
                };
                if (pair.Value.Pair != null && f.Incident != 0) pair.Value.Pair.Manifest = f;
                var data = ServerContext.ServerMessageFactory.CreateNewMessageData<ModMsgData>();
                data.ModName = Wire.Channel;
                data.Relay = false; data.Reliable = true;
                data.Data = f.Encode(); data.NumBytes = data.Data.Length;
                MessageQueuer.SendToClient<ModSrvMsg>(pair.Key, data);
                SendRecovery(pair.Value,list);
            }
        }
    }
}
