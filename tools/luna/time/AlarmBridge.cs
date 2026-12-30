using System;
using System.Collections.Generic;

namespace LmpClient.Nsp
{
    // Unity main thread only. The stock game still owns all alarm actions.
    internal sealed class AlarmBridge
    {
        private static readonly AlarmBridge listener = new AlarmBridge();
        private static Action<string> notify;
        private static readonly Dictionary<uint, double> sent = new Dictionary<uint, double>();

        internal static void Activate(Action<string> stop)
        {
            if (stop == null) throw new ArgumentNullException(nameof(stop));
            if (notify == null)
            {
                GameEvents.onGameSceneLoadRequested.Add(listener.Loading);
                GameEvents.onLevelWasLoadedGUIReady.Add(listener.Ready);
                GameEvents.onAlarmTriggered.Add(listener.Triggered);
                GameEvents.onAlarmRemoved.Add(listener.Removed);
                GameEvents.onVesselSOIChanged.Add(listener.ChangedBody);
            }
            notify = stop;
        }

        internal static void Deactivate()
        {
            if (notify == null) return;
            notify = null;
            GameEvents.onGameSceneLoadRequested.Remove(listener.Loading);
            GameEvents.onLevelWasLoadedGUIReady.Remove(listener.Ready);
            GameEvents.onAlarmTriggered.Remove(listener.Triggered);
            GameEvents.onAlarmRemoved.Remove(listener.Removed);
            GameEvents.onVesselSOIChanged.Remove(listener.ChangedBody);
            sent.Clear();
        }

        internal static double Next(double ut)
        {
            double earliest = double.PositiveInfinity;
            var clock = AlarmClockScenario.Instance;
            if (clock != null && clock.alarms != null)
            {
                foreach (var alarm in clock.alarms.Values)
                {
                    if (alarm == null || alarm.Triggered || alarm.Actioned ||
                        double.IsNaN(alarm.ut) || double.IsInfinity(alarm.ut)) continue;
                    // ut already includes the margin. Keep its identity stable
                    // even after the deadline, until KSP actually fires it.
                    earliest = Math.Min(earliest, Math.Max(0d, alarm.ut));
                }
            }
            var ship = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
            if (ship != null && ship.orbitDriver != null)
            {
                var orbit = ship.orbit;
                if (orbit != null && orbit.EndUT > ut &&
                    (orbit.patchEndTransition == Orbit.PatchTransitionType.ENCOUNTER ||
                     orbit.patchEndTransition == Orbit.PatchTransitionType.ESCAPE))
                    earliest = Math.Min(earliest, orbit.EndUT);
            }
            return earliest;
        }

        private void Loading(GameScenes _) => ClockClient.ChangingScene();
        private void Ready(GameScenes _) => ClockClient.SceneReady();

        private void Removed(uint id) => sent.Remove(id);

        private void Triggered(AlarmTypeBase alarm)
        {
            if (alarm == null || (sent.TryGetValue(alarm.Id, out var last) && last == alarm.ut)) return;
            sent[alarm.Id] = alarm.ut;
            notify?.Invoke("alarm");
        }

        private void ChangedBody(GameEvents.HostedFromToAction<Vessel, CelestialBody> change)
        {
            if (change.host == null || change.from == null || change.to == null ||
                change.from == change.to) return;
            notify?.Invoke("soi");
        }
    }
}
