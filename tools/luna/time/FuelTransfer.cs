using System;
using System.Collections.Generic;
using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselResourceSys;
using LmpClient.VesselUtilities;
using LmpCommon.Time;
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
        private static long seq;
        private static FuelState pending;
        private static double next, previousUt;
        // Ownership events can arrive after the local player switched focus.
        private static readonly Dictionary<Guid, long> lastControl = new Dictionary<Guid, long>();
        private static long LastControl(Guid id) => lastControl.TryGetValue(id, out var ticks) ? ticks : 0;
        private static Guid sampled;
        private static bool burning;
        private static Vessel reconciled;
        private static double Now => UnityEngine.Time.realtimeSinceStartup;

        internal static void Reset()
        {
            pending = null;
            sampled = Guid.Empty;
            seq = 0;
            lastControl.Clear();
            next = 0;
            reconciled = null;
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
            return bytes.Length <= 65536 ? bytes : null;
        }

        internal static void Receive(ModMsgData msg)
        {
            if (msg.Relay || !msg.Reliable) return;
            var f = FuelState.Parse(msg.Data,msg.NumBytes,true);
            if (f == null || (pending != null && f.Session == pending.Session && f.Seq <= pending.Seq)) return;
            // Emergency IDs increase across pilots. Never evict a newer
            // checkpoint because a late delivery came from another session.
            var clock = ClockClient.Current;
            if (f.Transfer > 0)
            {
                if (clock != null && f.Transfer <= clock.Revision &&
                    (f.Transfer != clock.Incident || f.Vessel != clock.Vessel)) return;
                if (pending != null && pending.Transfer >= f.Transfer) return;
            }
            // A freeze can arrive before its matching clock frame. A delayed
            // voluntary exit in that window must not replace it.
            else if (pending != null && pending.Transfer > 0 &&
                (clock == null || pending.Transfer > clock.Revision || pending.Transfer == clock.Incident)) return;
            // Auth can deliver a freeze before Start(). Only a matching active incident may apply it.
            if (f.Transfer < 0 && (!ClockClient.HasClock || ClockClient.Paused || !HighLogic.LoadedSceneIsFlight ||
                !VesselCommon.IsSpectating || FlightGlobals.ActiveVessel?.id != f.Vessel ||
                !f.CanTake(LastControl(f.Vessel),LunaNetworkTime.UtcNow.Ticks))) return;
            pending = f;
            reconciled = null;
        }

        // A voluntary delivery is consumed by the first control acquisition,
        // including on the machines that did not gain control. A late packet
        // must never reset fuel that the successor has already burned.
        internal static void Control(Guid id, bool own)
        {
            if (!ClockClient.HasClock || id == Guid.Empty) return;
            long now = LunaNetworkTime.UtcNow.Ticks;
            if (pending != null && pending.Vessel == id)
            {
                if (own && (pending.Transfer > 0 || pending.CanTake(LastControl(id),now)))
                    Reconcile(FlightGlobals.FindVessel(id), true);
                if (pending != null && pending.Transfer < 0) pending = null;
            }
            lastControl[id] = now;
        }

        internal static FuelState Checkpoint(Guid id, long incident) =>
            pending != null && incident > 0 && pending.Transfer == incident &&
            pending.Vessel == id && pending.Landing != null ? pending : null;

        internal static bool Frozen(Guid id) => ClockClient.Paused && pending != null &&
            pending.Transfer > 0 && pending.Transfer == ClockClient.Current?.Incident &&
            pending.Vessel == id && ClockClient.Current.Vessel == id;

        internal static void Tick(Wire.Frame frame)
        {
            if (pending != null)
            {
                if (pending.Transfer > 0 && frame.Incident != pending.Transfer &&
                    frame.Revision >= pending.Transfer || pending.Transfer < 0 &&
                    (ClockClient.Paused || !pending.CanTake(LastControl(pending.Vessel),LunaNetworkTime.UtcNow.Ticks)))
                {
                    pending = null;
                    reconciled = null;
                }
                // The surviving player may be piloting a different stage.
                else if (HighLogic.LoadedSceneIsFlight && Frozen(pending.Vessel))
                    Reconcile(FlightGlobals.FindVessel(pending.Vessel), false);
            }
            if (frame.Incident != 0 || frame.Rate > 4) return;
            var bytes = Sample(frame.Session, frame.Revision, false);
            if (bytes != null) FlightChannel.Send(FuelState.Channel, bytes);
        }

        private static void Reconcile(Vessel v, bool acquiring)
        {
            var f = pending;
            if (v == null || f == null || v.id != f.Vessel || !v.loaded ||
                (!FlightGlobals.ready && !(f.Transfer > 0 && v.packed && HighLogic.LoadedSceneIsFlight)) ||
                (!acquiring && reconciled == v)) return;
            if (f.Transfer > 0 && !Frozen(v.id)) return;
            if (f.Transfer < 0 && (!acquiring || ClockClient.Paused)) return;
            if (!FuelTanks.Apply(v,f.Tanks)) return;
            VesselResourceSystem.Singleton.RemoveVessel(v.id);
            reconciled = v;
            var check = FuelTanks.Capture(v);
            bool exact = check != null && check.Length == f.Tanks.Length;
            for (int i = 0; exact && i < check.Length; ++i)
                exact = check[i].Part == f.Tanks[i].Part && check[i].Name == f.Tanks[i].Name &&
                    check[i].Amount == f.Tanks[i].Amount;
            LunaLog.Log(FormattableString.Invariant($"NSP fuel matched={exact} acquired={acquiring} transfer={f.Transfer} seq={f.Seq} ut={f.Ut:F6} tanks={f.Tanks.Length} LF={f.Total("LiquidFuel"):R} vessel={v.id:N} EC={f.Total("ElectricCharge"):R}"));
            if (f.Transfer < 0) pending = null;
        }
    }
}
