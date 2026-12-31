using System;
using System.Collections.Generic;
using HarmonyLib;
using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data;
using UnityEngine;
using FxSample = global::Nsp.Time.FxSample;

namespace LmpClient.Nsp
{
    // Stock or Stock Waterfall Effects on the tandem fixture. The simulator reports
    // actual thrust, including zero during a shutdown, a coast or a flameout.
    [HarmonyPatch(typeof(ModuleEngines), "FXUpdate")]
    internal static class RemoteExhaust
    {
        private sealed class Effect
        {
            internal ModuleEngines Engine;
            internal Guid Vessel;
            internal double Expires;
            internal WaterfallDrive Waterfall;
        }

        private static readonly Dictionary<uint, Effect> visible = new Dictionary<uint, Effect>();
        private static readonly List<uint> expired = new List<uint>();
        private static readonly HashSet<uint> burning = new HashSet<uint>();
        private static long seq, last;
        private static double next;
        private static double Now => System.Diagnostics.Stopwatch.GetTimestamp() /
            (double)System.Diagnostics.Stopwatch.Frequency;
        private static bool Live(Vessel v) => v != null && v.loaded && !v.packed &&
            v.state != Vessel.State.DEAD && !v.isEVA;
        private static PartModule WaterfallModule(Part part)
        {
            foreach (PartModule m in part.Modules)
                if (m != null && m.GetType().FullName == "Waterfall.ModuleWaterfallFX") return m;
            return null;
        }
        private static bool Supported(Part part) => part != null && part.flightID != 0 &&
            (part.name == "liquidEngine2.v2" || part.name == "liquidEngine3.v2");
        private static bool Remote(Vessel v) => Live(v) &&
            !string.IsNullOrEmpty(LockSystem.LockQuery.GetControlLockOwner(v.id)) &&
            !LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id, SettingsSystem.CurrentSettings.PlayerName) &&
            !LockSystem.LockQuery.UpdateLockBelongsToPlayer(v.id, SettingsSystem.CurrentSettings.PlayerName) &&
            (v != FlightGlobals.ActiveVessel || VesselCommon.IsSpectating);

        // Stock FXUpdate would immediately turn off the running group of
        // an idle spectator. Never intercept ignition, fuel or thrust code.
        [HarmonyPrefix]
        private static bool Prefix(ModuleEngines __instance)
        {
            if (visible.Count == 0 || __instance.part == null ||
                !visible.TryGetValue(__instance.part.flightID, out var fx) || fx.Engine != __instance)
                return true;
            return fx.Waterfall != null || !Valid(fx, Now);
        }

        private static bool Valid(Effect fx, double now) => fx.Engine != null &&
            fx.Engine.part != null && now <= fx.Expires && ClockClient.HasClock && !ClockClient.Paused &&
            Remote(fx.Engine.vessel) && fx.Engine.vessel.id == fx.Vessel;

        private static void Remove(uint id)
        {
            if (!visible.TryGetValue(id, out var fx)) return;
            visible.Remove(id);
            if (fx.Waterfall != null)
            {
                fx.Waterfall.Release();
                return;
            }
            var engine = fx.Engine;
            if (engine != null && engine.part != null && engine.runningGroup != null &&
                !(engine.EngineIgnited && engine.finalThrust > 0)) engine.DeactivateRunningFX();
        }

        internal static void Clear(bool disconnect = false)
        {
            expired.Clear();
            expired.AddRange(visible.Keys);
            foreach (var id in expired) Remove(id);
            expired.Clear();
            burning.Clear();
            next = 0;
            if (disconnect) last = seq = 0;
        }

        internal static void Tick()
        {
            if (!ClockClient.HasClock || ClockClient.Paused || !HighLogic.LoadedSceneIsFlight ||
                !FlightGlobals.ready || ClockClient.Current.Rate != 1)
            {
                if (visible.Count + burning.Count > 0) Clear();
                return;
            }
            double now = Now;
            expired.Clear();
            foreach (var pair in visible)
                if (!Valid(pair.Value, now)) expired.Add(pair.Key);
            foreach (var id in expired) Remove(id);
            if (now < next) return;
            next = now + .1;
            var v = FlightGlobals.ActiveVessel;
            if (!Live(v) || VesselCommon.IsSpectating ||
                !LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id, SettingsSystem.CurrentSettings.PlayerName))
                return;
            foreach (var p in v.parts)
            {
                if (!Supported(p)) continue;
                var e = p.FindModuleImplementing<ModuleEngines>();
                if (e == null || !(e.maxThrust > 0)) continue;
                bool wf = e.GetType() == typeof(ModuleEnginesFX) && WaterfallModule(p) != null;
                if (!wf && e.GetType() != typeof(ModuleEngines)) continue;
                // Waterfall takes normalized throttle, not thrust divided by vacuum thrust.
                float power = 0;
                if (e.EngineIgnited && !e.flameout && e.finalThrust > 0)
                    power = wf ? Mathf.Clamp01(e.currentThrottle) : Mathf.Min(4f, (float)(e.finalThrust / e.maxThrust));
                if (power > 0) burning.Add(p.flightID);
                else if (!burning.Remove(p.flightID)) continue;
                var clock = ClockClient.Current;
                var sample = new FxSample { Vessel = v.id, Part = p.flightID, Power = power,
                    Session = clock.Session, Stamp = clock.Ticks, Seq = ++seq };
                var data = NetworkMain.CliMsgFactory.CreateNewMessageData<ModMsgData>();
                data.ModName = FxSample.Channel;
                data.Relay = false; data.Reliable = true;
                data.Data = sample.Encode(); data.NumBytes = data.Data.Length;
                NetworkSender.QueueOutgoingMessage(NetworkMain.CliMsgFactory.CreateNew<ModCliMsg>(data));
            }
        }

        internal static void Receive(ModMsgData data)
        {
            if (!ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Rate != 1 ||
                !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || data.Relay || !data.Reliable) return;
            var sample = FxSample.Parse(data.Data, data.NumBytes);
            if (sample == null) return;
            var clock = ClockClient.Current;
            double now = Now;
            bool sustained = visible.TryGetValue(sample.Part, out var current) &&
                current.Waterfall != null && current.Vessel == sample.Vessel && Valid(current, now);
            double lifetime = sample.Lifetime(clock.Session, last, clock.Ticks, ClockClient.SecondsSinceFrame, sustained);
            if (lifetime <= 0) return;
            last = sample.Seq;
            var v = FlightGlobals.FindVessel(sample.Vessel);
            if (!Remote(v)) return;
            var p = v.parts.Find(part => part != null && part.flightID == sample.Part);
            if (!Supported(p)) return;
            var engine = p.FindModuleImplementing<ModuleEngines>();
            if (engine == null) return;
            if (visible.TryGetValue(sample.Part, out var old) && old.Engine != engine) Remove(sample.Part);
            if (sample.Power == 0) { Remove(sample.Part); return; }
            if (!visible.TryGetValue(sample.Part, out var fx))
            {
                fx = new Effect { Engine = engine, Vessel = v.id };
                if (engine.GetType() == typeof(ModuleEnginesFX))
                {
                    fx.Waterfall = WaterfallDrive.Bind(WaterfallModule(p),
                        p.name == "liquidEngine2.v2" ? "swivelFX" : "terrierFX");
                    if (fx.Waterfall == null) return;
                }
                else if (engine.GetType() != typeof(ModuleEngines) || engine.runningGroup == null) return;
                visible[sample.Part] = fx;
            }
            fx.Expires = now + lifetime;
            if (fx.Waterfall != null)
            {
                if (!fx.Waterfall.Show(sample.Power)) Remove(sample.Part);
                return;
            }
            engine.ActivateRunningFX();
            float power = Mathf.Clamp(2 * sample.Power, .5f, 1.75f);
            engine.runningGroup.Power = power;
            if (engine.runningGroups != null)
                foreach (var group in engine.runningGroups) if (group != null) group.Power = power;
        }
    }
}
