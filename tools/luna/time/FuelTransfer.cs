using System;
using System.Collections.Generic;
using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselResourceSys;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data;
using UnityEngine;
using FuelState = global::Nsp.Time.FuelState;
using Wire = global::Nsp.Time.Wire;

namespace LmpClient.Nsp
{
    internal static class FlightChannel
    {
        internal static void Send(string channel, byte[] bytes)
        {
            var msg = NetworkMain.CliMsgFactory.CreateNewMessageData<ModMsgData>();
            msg.ModName = channel;
            msg.Relay = false; msg.Reliable = true;
            msg.Data = bytes; msg.NumBytes = bytes.Length;
            NetworkSender.QueueOutgoingMessage(NetworkMain.CliMsgFactory.CreateNew<ModCliMsg>(msg));
        }

        internal static bool Own(Guid id) => !VesselCommon.IsSpectating &&
            LockSystem.LockQuery.ControlLockBelongsToPlayer(id,SettingsSystem.CurrentSettings.PlayerName);
    }

    internal static class FuelTransfer
    {
        // Unity thread. Only advertised source/recipient pairs may reach a vessel.
        // Early messages have a separate bound and cannot displace an active loss.
        private sealed class Slot
        {
            internal Wire.Recovery Delivery;
            internal Vessel Applied;
        }
        private static readonly List<Slot> active = new List<Slot>(Wire.MaxLosses);
        private static readonly List<Wire.Recovery> early = new List<Wire.Recovery>(Wire.MaxLosses);
        private static readonly List<FuelState> voluntary = new List<FuelState>(Wire.MaxLosses);
        private static Wire.Frame lastPause;
        private static long seq, session, retired, lastIncident;
        private static double next, previousUt;
        // Ownership events can arrive after the local player switched focus.
        private static readonly Dictionary<Guid, long> lastControl = new Dictionary<Guid, long>();
        private static long LastControl(Guid id) => lastControl.TryGetValue(id, out var ticks) ? ticks : 0;
        private static Guid sampled;
        private static bool burning;
        private static double Now => UnityEngine.Time.realtimeSinceStartup;

        // Released, the replay fence and the age check must share the same
        // clock. Project the last authoritative frame with monotonic elapsed
        // time, never the spectator's independent NTP reading.
        private static long HostNow
        {
            get
            {
                var frame = ClockClient.Current;
                double elapsed = ClockClient.SecondsSinceFrame;
                if (frame == null || frame.Ticks <= 0 || !(elapsed >= 0 && elapsed < 2)) return 0;
                return frame.Ticks + (long)(elapsed * TimeSpan.TicksPerSecond);
            }
        }

        internal static void Reset()
        {
            active.Clear();
            early.Clear();
            voluntary.Clear();
            lastPause = null;
            sampled = Guid.Empty;
            seq = session = retired = lastIncident = 0;
            lastControl.Clear();
            next = 0;
        }

        // The last sample actually accepted by the host defines this handoff.
        // A disconnect is not evidence that a burn lasted until timeout.
        internal static byte[] Sample(long session, long revision, bool final)
        {
            var v = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
            if (v == null || !v.loaded || ClockClient.Paused || !FlightChannel.Own(v.id)) return null;
            bool powered = v.ctrlState != null && v.ctrlState.mainThrottle > .001f;
            double now = Now;
            double ut = Planetarium.GetUniversalTime();
            if (!final && v.id == sampled && powered == burning &&
                (now < next || ut == previousUt)) return null;
            previousUt = ut;
            sampled = v.id;
            burning = powered;
            // Small rockets can send once per physics step. Cap the work on large vessels.
            next = now + (powered ? Math.Min(.15, Math.Max(0, v.parts.Count - 16) * .0005) : .4);
            var tanks = FuelTanks.Capture(v);
            if (tanks == null || tanks.Length == 0 || tanks.Length > FuelState.MaxTanks) return null;
            var f = new FuelState { Session = session, Revision = revision, Seq = ++seq,
                Vessel = v.id, Ut = ut, Tanks = tanks, Final = final };
            if (!final && powered) f.Landing = LandingRecovery.Capture(v);
            var bytes = f.Encode();
            return bytes.Length <= Wire.Recovery.MaxStateBytes ? bytes : null;
        }

        // Ordinary handoffs are consumed once, including if a different pilot
        // got the lock. They never compete with emergency samples.
        internal static void Receive(ModMsgData msg)
        {
            if (msg == null || msg.Relay || !msg.Reliable || msg.ModName != FuelState.Channel ||
                !ClockClient.HasClock || ClockClient.Paused || !HighLogic.LoadedSceneIsFlight ||
                !VesselCommon.IsSpectating) return;
            var f = FuelState.Parse(msg.Data,msg.NumBytes,true);
            long now = HostNow;
            if (now == 0 || f == null || f.Transfer != -1 || FlightGlobals.ActiveVessel?.id != f.Vessel ||
                (lastIncident > 0 && f.Revision <= lastIncident) ||
                !f.CanTake(LastControl(f.Vessel),now)) return;
            for (int i=0; i<voluntary.Count; i++)
            {
                var old = voluntary[i];
                if (old.Vessel != f.Vessel) continue;
                if (old.Released >= f.Released || (old.Session == f.Session && old.Seq >= f.Seq)) return;
                voluntary.RemoveAt(i);
                break;
            }
            if (voluntary.Count < Wire.MaxLosses) voluntary.Add(f);
        }

        private static bool Future(Wire.Recovery r, Wire.Frame frame)
        {
            if (frame == null) return true;
            if (r.Session != frame.Session || r.State.Transfer <= retired) return false;
            if (r.State.Transfer > frame.Revision) return true;
            // An earlier warning may have known the vessel via an update lock
            // only. A later verified loss can authorize its original transfer.
            var loss = frame.Find(r.State.Vessel);
            return loss != null && !loss.HasSample && loss.Transfer == r.State.Transfer;
        }

        private static Slot Find(Guid id, Wire.Frame frame)
        {
            if (frame == null || frame.Incident == 0 || frame.Session != session) return null;
            foreach (var slot in active)
                if (slot.Delivery.State.Vessel == id && slot.Delivery.Matches(frame)) return slot;
            return null;
        }

        private static void Bind(Wire.Recovery r, Wire.Frame frame)
        {
            if (active.Count < Wire.MaxLosses && Find(r.State.Vessel,frame) == null)
                active.Add(new Slot { Delivery = r });
        }

        // Re-check every entry, even if only the warning changed. Transfers
        // remain valid across later drops while explicitly on the roster.
        private static void Sync(Wire.Frame frame)
        {
            if (session != 0 && session != frame.Session) Reset();
            session = frame.Session;
            if (frame.Incident == 0) retired = Math.Max(retired,frame.Revision);
            else
            {
                lastIncident = Math.Max(lastIncident,frame.Incident);
                voluntary.Clear();
            }
            for (int i=active.Count-1; i>=0; i--)
                if (!active[i].Delivery.Matches(frame)) active.RemoveAt(i);
            for (int i=early.Count-1; i>=0; i--)
            {
                var r = early[i];
                if (r.Matches(frame) && r.State.Transfer > retired) Bind(r,frame);
                else if (Future(r,frame)) continue;
                early.RemoveAt(i);
            }
        }

        internal static void ReceiveRecovery(ModMsgData msg)
        {
            if (msg == null || msg.Relay || !msg.Reliable || msg.ModName != Wire.Recovery.Channel) return;
            var r = Wire.Recovery.Parse(msg.Data,msg.NumBytes);
            if (r == null) return;
            var frame = ClockClient.Current;
            if (frame != null)
            {
                if (frame.Session != r.Session) return;
                // A late packet can arrive between Receive(running frame)
                // and EmergencyPanel.Release. Retire only on the regular Tick.
                if (frame.Incident != 0) Sync(frame);
                if (r.State.Transfer <= retired) return;
                if (r.Matches(frame)) { Bind(r,frame); return; }
                if (!Future(r,frame)) return;
            }
            int oldest = 0;
            for (int i=0; i<early.Count; i++)
            {
                var x = early[i];
                if (x.Session == r.Session && x.State.Transfer == r.State.Transfer &&
                    x.State.Vessel == r.State.Vessel && x.State.Session == r.State.Session &&
                    x.State.Seq == r.State.Seq) return;
                if (x.State.Transfer < early[oldest].State.Transfer) oldest = i;
            }
            if (early.Count == Wire.MaxLosses)
            {
                if (early[oldest].State.Transfer >= r.State.Transfer) return;
                early.RemoveAt(oldest);
            }
            early.Add(r);
        }

        internal static void Control(Guid id, bool own)
        {
            if (!ClockClient.HasClock || id == Guid.Empty) return;
            long now = HostNow;
            long consumed = Math.Max(LastControl(id), now);
            var slot = Find(id,ClockClient.Current);
            if (own && slot != null)
                Reconcile(FlightGlobals.FindVessel(id),slot.Delivery.State,slot,true);
            for (int i=voluntary.Count-1; i>=0; i--)
            {
                var f = voluntary[i];
                if (f.Vessel != id) continue;
                voluntary.RemoveAt(i);
                // Even a decision in favour of another pilot consumes the sample.
                consumed = Math.Max(consumed, f.Released);
                if (own && now != 0 && !ClockClient.Paused && f.CanTake(LastControl(id),now))
                    Reconcile(FlightGlobals.FindVessel(id),f,null,true);
            }
            lastControl[id] = consumed;
        }

        internal static FuelState Checkpoint(Guid id, long transfer) =>
            Landing(Find(id,ClockClient.Current),transfer);

        // Release is called after the first running frame replaces Current,
        // but before the next Tick. Only the actual last paused frame qualifies.
        internal static FuelState Checkpoint(Guid id, long transfer, Wire.Frame pausedFrame)
        {
            var now = ClockClient.Current;
            return now != null && now.Incident == 0 && now.Session == session &&
                ReferenceEquals(lastPause,pausedFrame) && pausedFrame != null &&
                now.Revision > pausedFrame.Revision ? Landing(Find(id,pausedFrame),transfer) : null;
        }

        private static FuelState Landing(Slot slot,long transfer)
        {
            var f = slot?.Delivery.State;
            return f?.Landing != null && f.Transfer == transfer ? f : null;
        }

        // Block ordinary Luna resource writes while waiting for the advertised
        // sample too. Missing data alone does not authorize an inventory reset.
        internal static bool Frozen(Guid id) => ClockClient.Paused && ClockClient.Current?.Find(id)?.HasSample == true;

        // A bound delivery can be available at the space center before a
        // physical vessel exists. Receipt alone does not imply reconciliation.
        internal static bool Received(Guid id, long transfer) =>
            transfer > 0 && Find(id,ClockClient.Current)?.Delivery.State.Transfer == transfer;

        internal static bool ReconciledAtRelease(Vessel v, long transfer, Wire.Frame paused)
        {
            if (v == null || !v.loaded || !ReferenceEquals(paused,lastPause)) return false;
            var slot = Find(v.id,paused);
            return slot != null && slot.Applied == v && slot.Delivery.State.Transfer == transfer &&
                Exact(v,slot.Delivery.State);
        }

        internal static bool Reconciled(Vessel v, long transfer)
        {
            if (v == null || !v.loaded) return false;
            var slot = Find(v.id,ClockClient.Current);
            return slot != null && slot.Applied == v && slot.Delivery.State.Transfer == transfer &&
                Exact(v,slot.Delivery.State);
        }

        internal static void Tick(Wire.Frame frame)
        {
            if (frame == null || !ReferenceEquals(frame,ClockClient.Current)) return;
            Sync(frame);
            lastPause = frame.Incident != 0 ? frame : null;
            if (frame.Incident != 0)
            {
                if (HighLogic.LoadedSceneIsFlight)
                    foreach (var slot in active)
                    {
                        var f = slot.Delivery.State;
                        var v = FlightGlobals.FindVessel(f.Vessel);
                        if (v == null || !v.loaded) { slot.Applied = null; continue; }
                        if (slot.Applied != v)
                            Reconcile(v,f,slot,v == FlightGlobals.ActiveVessel && FlightChannel.Own(v.id));
                    }
                return;
            }
            long hostNow = HostNow;
            for (int i=voluntary.Count-1; i>=0; i--)
                if (hostNow == 0 || ClockClient.Paused || !voluntary[i].CanTake(LastControl(voluntary[i].Vessel),hostNow))
                    voluntary.RemoveAt(i);
            if (frame.Rate > 4) return;
            var bytes = Sample(frame.Session, frame.Revision, false);
            if (bytes != null) FlightChannel.Send(FuelState.Channel, bytes);
        }

        private static bool Exact(Vessel v, FuelState f)
        {
            var live = FuelTanks.Capture(v);
            if (live == null || live.Length != f.Tanks.Length) return false;
            for (int i=0; i<live.Length; ++i)
                if (live[i].Part != f.Tanks[i].Part || live[i].Name != f.Tanks[i].Name ||
                    live[i].Capacity != f.Tanks[i].Capacity || live[i].Amount != f.Tanks[i].Amount) return false;
            return true;
        }

        private static void Reconcile(Vessel v, FuelState f, Slot slot, bool acquiring)
        {
            if (v == null || v.id != f.Vessel || !v.loaded ||
                (!FlightGlobals.ready && !(slot != null && v.packed && HighLogic.LoadedSceneIsFlight))) return;
            bool applied = slot == null || slot.Applied != v;
            if (applied)
            {
                if (!FuelTanks.Apply(v,f.Tanks)) return;
                VesselResourceSystem.Singleton.RemoveVessel(v.id);
                if (slot != null) slot.Applied = v;
            }
            bool exact = Exact(v,f);
            LunaLog.Log(FormattableString.Invariant($"NSP fuel matched={exact} acquired={acquiring} transfer={f.Transfer} seq={f.Seq} ut={f.Ut:F6} tanks={f.Tanks.Length} LF={f.Total("LiquidFuel"):R} vessel={v.id:N} EC={f.Total("ElectricCharge"):R} applied={applied}"));
        }
    }
}
