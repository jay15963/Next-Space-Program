using System;
using System.Linq;
using System.Collections.Generic;
using LmpClient.Systems.VesselPartSyncFieldSys;
using LmpClient.VesselUtilities;
using LmpClient.Extensions;

namespace LmpClient.Nsp
{
    internal static class EngineHandoff
    {
        private sealed class Ignition
        {
            internal bool? Armed, Shutdown, Failed;
        }

        private static readonly Dictionary<uint, Ignition> confirmed = new Dictionary<uint, Ignition>();
        private static Vessel observing;
        private static double repeatAt;
        private static int seats;

        internal static void Clear()
        {
            confirmed.Clear();
            observing = null;
            seats = 0;
            repeatAt = 0;
        }

        // A local autosave rebuilds the spectator's snapshot from its idle
        // engine. Preserve the remote fields separately for the active vessel.
        internal static void Observe(Vessel v, uint partId, string module, string field, bool value)
        {
            SpentDecoupler.EngineField(v,partId,module,field,value);
            if (v == null || v != FlightGlobals.ActiveVessel || !VesselCommon.IsSpectating ||
                (module != "ModuleEngines" && module != "ModuleEnginesFX") ||
                (field != "EngineIgnited" && field != "engineShutdown" && field != "flameout")) return;
            if (v != observing) { Clear(); observing = v; }
            if (!confirmed.TryGetValue(partId, out var state))
                confirmed[partId] = state = new Ignition();
            if (field == "EngineIgnited")
            {
                bool changed = state.Armed != value;
                state.Armed = value;
                if (changed) PartMenu.RefreshButtons(v,partId);
            }
            if (field == "engineShutdown") state.Shutdown = value;
            if (field == "flameout") state.Failed = value;
        }

        internal static void Changed() => repeatAt = 0;

        // Only for the passive witness. Cached spectator values have no
        // per-field clock, so they cannot authorize an ignition.
        internal static string Cached(Vessel v,uint id) =>
            ReferenceEquals(v,observing) && confirmed.TryGetValue(id,out var state) ?
                EngineWitness.Bits(state.Armed,state.Shutdown,state.Failed) : "???";

        internal static bool? Armed(Part part)
        {
            if (part == null || observing == null || part.vessel != observing || !PartMenu.Observing ||
                !confirmed.TryGetValue(part.flightID, out var state)) return null;
            return state.Armed;
        }

        private static bool Supported(ModuleEngines e) =>
            (e.GetType() == typeof(ModuleEngines) || e.GetType() == typeof(ModuleEnginesFX)) &&
            !e.throttleLocked && e.allowRestart && e.allowShutdown && e.part != null &&
            e.part.flightID != 0 && e.part.FindModulesImplementing<ModuleEngines>().Count == 1;

        // Seed a late spectator via the ordinary Luna fields. The stock event
        // path still handles all changes between these refreshes.
        internal static void Refresh(Vessel v, int crew, double now)
        {
            if (crew < 2) { seats = 0; return; }
            if (seats == crew && now < repeatAt) return;
            var sync = VesselPartSyncFieldSystem.Singleton;
            if (!sync.PartSyncSystemReady) return;
            seats = crew;
            repeatAt = now + 2;
            var tx = sync.MessageSender;
            foreach (var e in v.FindPartModulesImplementing<ModuleEngines>())
            {
                if (!Supported(e)) continue;
                tx.SendVesselPartSyncFieldBoolMsg(v, e.part, e.moduleName, "EngineIgnited", e.EngineIgnited);
                tx.SendVesselPartSyncFieldBoolMsg(v, e.part, e.moduleName, "engineShutdown", e.engineShutdown);
                tx.SendVesselPartSyncFieldBoolMsg(v, e.part, e.moduleName, "flameout", e.flameout);
            }
        }

        // Luna updates the spectator's ProtoPartModuleSnapshot. The live
        // engine may still be disarmed even though staging was replicated.
        // Reconcile only the matching liquid engine at the transfer of the
        // control lock. Never replay a stage or copy the previous throttle.
        internal static void OnControl(Vessel vessel)
        {
            if (!ClockClient.HasClock || vessel == null || vessel != FlightGlobals.ActiveVessel ||
                vessel.protoVessel == null || !vessel.loaded) return;
            FlightInputHandler.state.mainThrottle = 0;
            FlightInputHandler.state.wheelThrottle = 0;
            foreach (var engine in vessel.FindPartModulesImplementing<ModuleEngines>())
            {
                if (!Supported(engine)) continue;
                var part = vessel.protoVessel.GetProtoPart(engine.part.flightID);
                if (part == null || part.modules.Count(m => m.moduleName == engine.moduleName) != 1) continue;
                var saved = part.FindProtoPartModuleInProtoPart(engine.moduleName)?.moduleValues;
                if (saved == null) continue;
                confirmed.TryGetValue(engine.part.flightID, out var remote);
                if (observing != vessel) remote = null;
                bool? Get(string field) => bool.TryParse(saved.GetValue(field), out var b) ? b : (bool?)null;
                var desired = remote?.Armed ?? Get("EngineIgnited");
                if (!desired.HasValue || desired == engine.EngineIgnited) continue;
                bool armed = desired.Value;
                if (armed && ((remote?.Shutdown ?? Get("engineShutdown")) != false ||
                              (remote?.Failed ?? Get("flameout")) != false)) continue;
                try
                {
                    if (armed) engine.Activate();
                    else engine.Shutdown();
                    LunaLog.Log($"NSP engine handoff requested={armed} armed={engine.EngineIgnited}");
                }
                catch (Exception ex)
                {
                    LunaLog.LogWarning($"NSP engine handoff unavailable: {ex.GetType().Name}");
                }
            }
            Clear();
        }
    }
}
