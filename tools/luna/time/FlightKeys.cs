using System;
using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data;
using UnityEngine;
using Wire = global::Nsp.Time.Wire;
using KeySample = global::Nsp.Time.KeySample;
using JointKeyboard = global::Nsp.Time.JointKeyboard;
using Watch = System.Diagnostics.Stopwatch;

namespace LmpClient.Nsp
{
    internal static class FlightKeys
    {
        private static readonly JointKeyboard Board = new JointKeyboard();
        private static readonly global::Nsp.Time.KeyReentry Return = new global::Nsp.Time.KeyReentry();
        private static double Now => Watch.GetTimestamp() / (double)Watch.Frequency;
        private static long sequence, focus, lastReply;
        private static Guid ship;
        private static bool simulator;
        private static int latched = -1;
        private static ulong sent, releasing;
        private static double next, validUntil;
        internal static Guid Joined { get; set; }
        internal static int Crew { get; private set; }
        internal static long Focus => focus;

        internal static void Reset(bool shutdown = false)
        {
            ship = Guid.Empty;
            simulator = false;
            FlightBindings.Disarm();
            Return.Reset();
            Board.Reset();
            releasing = 0;
            Crew = 0;
            if (shutdown)
            {
                Joined = Guid.Empty;
                lastReply = sequence = focus = 0;
            }
        }

        private static void Send(Wire.Frame clock, ulong keys)
        {
            var s = new KeySample {
                Session = clock.Session, Seq = ++sequence, Focus = focus,
                Revision = clock.Revision, Stamp = clock.Ticks, Vessel = ship, Keys = keys
            };
            var msg = NetworkMain.CliMsgFactory.CreateNewMessageData<ModMsgData>();
            msg.ModName = KeySample.Channel;
            msg.Relay = false; msg.Reliable = true;
            msg.Data = s.Encode(); msg.NumBytes = msg.Data.Length;
            NetworkSender.QueueOutgoingMessage(NetworkMain.CliMsgFactory.CreateNew<ModCliMsg>(msg));
            if (simulator && Crew < 2) Return.Remember(keys);
            sent = keys;
            next = Now + 0.1;
        }

        internal static void Tick(Wire.Frame clock)
        {
            var vessel = HighLogic.LoadedSceneIsFlight && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
            if (vessel != null && Joined != Guid.Empty && Joined != vessel.id) Joined = Guid.Empty;
            bool controlled = vessel != null && !VesselCommon.IsSpectating &&
                LockSystem.LockQuery.ControlLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName);
            bool copilot = vessel != null && VesselCommon.IsSpectating && Joined == vessel.id;
            Guid id = (controlled || copilot) && !vessel.isEVA && clock.Rate <= 4 &&
                !vessel.packed && vessel.loaded ? vessel.id : Guid.Empty;
            if (ship != id || (id != Guid.Empty && simulator != controlled))
            {
                Reset();
                ++focus;
                if (id == Guid.Empty) { Send(clock, 0); return; }
                ship = id;
                simulator = controlled;
                next = 0;
            }
            if (ship == Guid.Empty) return;
            Expire();
            if (simulator) EngineHandoff.Refresh(vessel, Crew, Now);
            ulong keys = FlightBindings.Read(copilot);
            if (keys != sent || Now >= next) Send(clock, keys);
        }

        private static void Expire()
        {
            if (Crew == 0 || Now <= validUntil) return;
            if (Crew >= 2) releasing = Board.Held & ~sent;
            Return.Timeout();
            Crew = 0;
            Board.Reset();
        }

        internal static void Receive(ModMsgData msg, Wire.Frame clock)
        {
            if (clock == null || clock.Incident != 0 || ship == Guid.Empty || msg.Relay || !msg.Reliable) return;
            var s = KeySample.Parse(msg.Data, msg.NumBytes, true);
            if (s == null || s.Session != clock.Session || s.Seq <= lastReply || s.Focus != focus ||
                s.Vessel != ship || clock.Ticks - s.Stamp > TimeSpan.TicksPerSecond / 2) return;
            // The last clock frame may itself be queued behind the outage.
            long age = LmpCommon.Time.LunaNetworkTime.UtcNow.Ticks - s.Stamp;
            if (age > TimeSpan.TicksPerSecond / 2 || age < -TimeSpan.TicksPerSecond) return;
            Expire(); // Receive can run before Tick after a stalled frame.
            lastReply = s.Seq;
            validUntil = Now + KeySample.Lease;
            // Avoid a second rising edge for a key already held by a solo
            // pilot when the first copilot joins.
            if (s.Crew < 2 && Crew >= 2)
            {
                releasing = Board.Held & ~sent;
                // A release may already be in the queue before the
                // next rendered frame consumes it.
                Return.Remember(Board.Held & Board.Received);
            }
            if (s.Crew < 2 || Crew < 2)
            {
                // A delayed reply can arrive before KSP consumes the solo
                // release. Preserve that edge for brakes and held SAS only.
                const ulong momentary = (1UL << 20) | (1UL << 26);
                Board.Reset((simulator ? sent : 0) | (releasing & momentary));
            }
            if (s.Crew >= 2)
            {
                releasing = 0;
                Board.Set(Return.Filter(s.Keys));
            }
            Crew = s.Crew;
        }

        // Only KSP's flight input code consumes the combined keyboard. Neither
        // a menu nor a spectator simulates a second stage, throttle or attitude.
        internal static bool Substitute(int index, int edge, ref bool result)
        {
            if (!simulator || !ClockClient.HasClock || ClockClient.Paused ||
                VesselCommon.IsSpectating || FlightGlobals.ActiveVessel == null ||
                FlightGlobals.ActiveVessel.id != ship) return false;
            if (Crew < 2)
            {
                // Release remote brakes and held SAS on the return to solo.
                ulong bit = 1UL << index;
                if (edge != 2 || (releasing & bit) == 0) return false;
                releasing &= ~bit;
                result = true;
                return true;
            }
            if (Now > validUntil) return false;
            if (latched != UnityEngine.Time.frameCount)
            {
                latched = UnityEngine.Time.frameCount;
                Board.Advance();
            }
            ulong bits = edge == 1 ? Board.Down : edge == 2 ? Board.Up : Board.Held;
            result = (bits & (1UL << index)) != 0;
            return true;
        }
    }
}
