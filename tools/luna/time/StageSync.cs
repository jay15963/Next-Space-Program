using System.Diagnostics;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselUpdateSys;
using LmpClient.VesselUtilities;

namespace LmpClient.Nsp
{
    internal static class StageSync
    {
        private static readonly StageGate Gate = new StageGate();
        internal static void Reset()
        {
            Gate.Reset();
            FarSurface.Reset();
        }

        // Only the selected vessel needs a low-latency queue. The regular
        // sweep still covers all other vessels at the original cadence.
        internal static void PollActiveStage()
        {
            var system = VesselUpdateSystem.Singleton;
            if (!ClockClient.HasClock || ClockClient.Paused || !system.VesselUpdateSystemReady)
            {
                Gate.FocusLost();
                return;
            }
            var v = FlightGlobals.ActiveVessel;
            if (VesselCommon.IsSpectating)
            {
                Gate.FocusLost();
                if (system.VesselUpdates.TryGetValue(v.id, out var queue)) Drain(queue);
                return;
            }
            if (!LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id, SettingsSystem.CurrentSettings.PlayerName))
            {
                Gate.FocusLost();
                return;
            }
            if (Gate.Changed(v.id, v.currentStage, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency))
                system.MessageSender.SendVesselUpdate(v);
        }

        // Both the fast and regular paths consume the same queue on the same
        // thread. Applying a state uses Luna's ordinary stage indicator update,
        // never StageManager.ActivateNextStage or an input event.
        internal static void Drain(VesselUpdateQueue queue)
        {
            if (ClockClient.Paused) return;
            while (queue.TryPeek(out var head))
            {
                if (head.GameTime < double.PositiveInfinity && head.GameTime > TimeSyncSystem.UniversalTime) break;
                if (!queue.TryDequeue(out var update)) break;
                try
                {
                    if (Gate.Accept(update.VesselId, update.GameTime))
                    {
                        FarSurface.Protect(update);
                        update.ProcessVesselUpdate();
                    }
                }
                finally { queue.Recycle(update); }
            }
        }
    }
}
