using System;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using Wire = global::Nsp.Time.Wire;
using Watch = System.Diagnostics.Stopwatch;

namespace LmpClient.Nsp
{
    // Preserve spectator tracking for split/ignition handoff only. KSP reads
    // the local pilot's controls under Luna's ordinary spectator input lock.
    internal static class FlightKeys
    {
        internal static Guid Joined { get; set; }
        internal static int Crew { get; private set; }

        internal static void Reset(bool shutdown = false)
        {
            Joined = Guid.Empty;
            Crew = 0;
        }

        internal static void Tick(Wire.Frame clock)
        {
            var v = HighLogic.LoadedSceneIsFlight && FlightGlobals.ready ? FlightGlobals.ActiveVessel : null;
            Reset();
            if (v == null || v.id == Guid.Empty || !v.loaded || v.packed || v.isEVA ||
                clock == null || clock.Incident != 0 || clock.Rate > 4) return;

            var player = SettingsSystem.CurrentSettings.PlayerName;
            var owner = LockSystem.LockQuery.GetControlLockOwner(v.id);
            if (string.IsNullOrEmpty(owner)) return;
            if (VesselCommon.IsSpectating)
            {
                if (owner == player || clock.Players < 2) return;
                // The two participants here are the observer and the pilot.
                Joined = v.id;
                Crew = 2;
            }
            else if (owner == player)
            {
                Crew = 1;
                // Send visual ignition state for late observers even if the
                // pilot cannot tell which other players are watching.
                EngineHandoff.Refresh(v, clock.Players, Watch.GetTimestamp() / (double)Watch.Frequency);
            }
        }
    }
}
