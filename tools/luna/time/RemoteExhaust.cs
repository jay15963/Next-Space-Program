using System;
using System.Collections.Generic;
using System.Reflection;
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
    // Only visual callbacks are intercepted. Never set controls, ignition,
    // thrustForces or resources on the replica.
    [HarmonyPatch]
    internal static class RemoteExhaust
    {
        private sealed class Effect
        {
            internal Guid Vessel;
            internal string Owner;
            internal double Expires;
            internal WaterfallDrive Waterfall;
        }

        // Use module instances so a reload, a stage or a mode switch cannot
        // transfer an override to another engine sharing the same flightID.
        private static readonly Dictionary<PartModule, Effect> visible = new Dictionary<PartModule, Effect>();
        private static readonly List<PartModule> expired = new List<PartModule>();
        private static readonly HashSet<PartModule> burning = new HashSet<PartModule>();
        private static readonly Dictionary<ModuleRCSFX, byte[]> pulses = new Dictionary<ModuleRCSFX, byte[]>();
        private static Vessel source;
        private static long seq, last;
        private static double next;
        private static double Now => System.Diagnostics.Stopwatch.GetTimestamp() /
            (double)System.Diagnostics.Stopwatch.Frequency;
        private static bool Ready => ClockClient.HasClock && !ClockClient.Paused &&
            HighLogic.LoadedSceneIsFlight && FlightGlobals.ready && ClockClient.Current.Rate == 1;
        private static bool Live(Vessel v) => v != null && v.loaded && !v.packed &&
            v.state != Vessel.State.DEAD && !v.isEVA;
        private static PartModule WaterfallModule(Part part)
        {
            foreach (PartModule m in part.Modules)
                if (m != null && m.GetType().FullName == "Waterfall.ModuleWaterfallFX") return m;
            return null;
        }
        private static string WaterfallId(Part p) =>
            p.name == "liquidEngine2.v2" ? "swivelFX" : p.name == "liquidEngine3.v2" ? "terrierFX" : null;
        private static bool Remote(Vessel v) => Live(v) &&
            !string.IsNullOrEmpty(LockSystem.LockQuery.GetControlLockOwner(v.id)) &&
            !LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id, SettingsSystem.CurrentSettings.PlayerName) &&
            !LockSystem.LockQuery.UpdateLockBelongsToPlayer(v.id, SettingsSystem.CurrentSettings.PlayerName) &&
            (v != FlightGlobals.ActiveVessel || VesselCommon.IsSpectating);
        private static bool Own(Vessel v) => Live(v) && v == FlightGlobals.ActiveVessel &&
            !VesselCommon.IsSpectating &&
            LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id, SettingsSystem.CurrentSettings.PlayerName);

        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> Targets()
        {
            yield return AccessTools.Method(typeof(ModuleEngines), "FXUpdate");
            yield return AccessTools.Method(typeof(ModuleEnginesFX), "FXUpdate");
        }

        [HarmonyPrefix]
        private static bool Prefix(ModuleEngines __instance) =>
            !visible.TryGetValue(__instance, out var fx) || fx.Waterfall != null || !Valid(__instance, fx, Now);

        // KSP calls this with the final per-nozzle intensity after checking
        // propellant. Keep short pulses between updates, even a single step.
        [HarmonyPatch(typeof(ModuleRCSFX), "UpdatePowerFX")]
        internal static class RcsPower
        {
            [HarmonyPrefix]
            internal static bool Prefix(ModuleRCSFX __instance, ref bool __0, int __1, float __2)
            {
                var rcs = __instance;
                if (!Ready || rcs == null || rcs.part == null || rcs.GetType() != typeof(ModuleRCSFX)) return true;
                if (Remote(rcs.vessel))
                {
                    if (Held(rcs)) return false;
                    // A delayed local control state must not light an idle jet.
                    __0 = false;
                }
                else if (__0 && __2 > 0 && Own(rcs.vessel))
                {
                    int count = rcs.thrusterTransforms?.Count ?? 0;
                    if (__1 < 0 || __1 >= count || count > FxSample.MaxJets) return true;
                    if (!pulses.TryGetValue(rcs, out var jets) || jets.Length != count)
                        pulses[rcs] = jets = new byte[count];
                    jets[__1] = Math.Max(jets[__1], (byte)Math.Round(255 * Mathf.Clamp01(__2)));
                }
                return true;
            }
        }

        private static bool Held(ModuleRCSFX rcs) =>
            visible.TryGetValue(rcs, out var fx) && Valid(rcs, fx, Now);

        // Both overrides in ModuleRCSFX only turn off the particle/audio
        // group. The base ModuleRCS methods also touch physics; leave them alone.
        [HarmonyPatch]
        private static class RcsStop
        {
            [HarmonyTargetMethods]
            private static IEnumerable<MethodBase> Targets()
            {
                yield return AccessTools.Method(typeof(ModuleRCSFX), "DeactivateFX");
                yield return AccessTools.Method(typeof(ModuleRCSFX), "DeactivatePowerFX");
            }

            [HarmonyPrefix]
            private static bool Prefix(ModuleRCSFX __instance) => !Held(__instance);
        }

        private static bool Valid(PartModule module, Effect fx, double now) => Ready &&
            module != null && module.part != null && now <= fx.Expires && Remote(module.vessel) &&
            module.vessel.id == fx.Vessel && LockSystem.LockQuery.GetControlLockOwner(fx.Vessel) == fx.Owner;

        private static void StockFx(ModuleEnginesFX e, float power)
        {
            if (!string.IsNullOrEmpty(e.runningEffectName)) e.part.Effect(e.runningEffectName, power, -1);
            if (!string.IsNullOrEmpty(e.powerEffectName)) e.part.Effect(e.powerEffectName, power, -1);
        }

        private static void Remove(PartModule module)
        {
            if (!visible.TryGetValue(module, out var fx)) return;
            visible.Remove(module);
            if (fx.Waterfall != null) { fx.Waterfall.Release(); return; }
            if (module == null || module.part == null) return;
            if (module is ModuleRCSFX rcs)
                rcs.part.Effect(rcs.runningEffectName, 0f, -1);
            else if (module is ModuleEngines e)
            {
                if (Own(e.vessel) && e.EngineIgnited && e.finalThrust > 0) return;
                if (e is ModuleEnginesFX stock) StockFx(stock, 0f);
                else e.DeactivateRunningFX();
            }
        }

        internal static void Clear(bool disconnect = false)
        {
            expired.Clear();
            expired.AddRange(visible.Keys);
            foreach (var module in expired) Remove(module);
            expired.Clear();
            burning.Clear();
            pulses.Clear();
            source = null;
            next = 0;
            if (disconnect) last = seq = 0;
        }

        internal static void Tick()
        {
            if (!Ready)
            {
                if (source != null || visible.Count + burning.Count + pulses.Count > 0) Clear();
                return;
            }
            double now = Now;
            expired.Clear();
            foreach (var pair in visible)
                if (!Valid(pair.Key, pair.Value, now)) expired.Add(pair.Key);
            foreach (var module in expired) Remove(module);
            var v = FlightGlobals.ActiveVessel;
            if (!Own(v)) { source = null; pulses.Clear(); burning.Clear(); return; }
            if (source != v) { source = v; burning.Clear(); next = 0; }
            if (now < next) return;
            next = now + .1;
            foreach (var p in v.parts)
            {
                if (p == null || p.flightID == 0 || p.Modules == null) continue;
                int index = 0;
                foreach (PartModule m in p.Modules)
                {
                    if (m == null) continue;
                    if (m is ModuleRCSFX rcs && m.GetType() == typeof(ModuleRCSFX))
                    {
                        if (!pulses.TryGetValue(rcs, out var jets) && !burning.Contains(rcs)) continue;
                        int count = rcs.thrusterTransforms?.Count ?? 0;
                        if (count == 0 || count > FxSample.MaxJets) continue;
                        Send(rcs, 0, 0, jets ?? new byte[count]);
                    }
                    else if (m is ModuleEngines e)
                    {
                        int slot = index++;
                        if (slot >= FxSample.MaxEngines || !(e.maxThrust > 0) ||
                            (e.GetType() != typeof(ModuleEngines) && e.GetType() != typeof(ModuleEnginesFX))) continue;
                        float power = 0;
                        if (e.EngineIgnited && !e.flameout && e.finalThrust > 0)
                            power = e is ModuleEnginesFX ? Mathf.Clamp01(e.currentThrottle) :
                                Mathf.Min(4f, e.finalThrust / e.maxThrust);
                        Send(e, (byte)slot, power, null);
                    }
                }
            }
            pulses.Clear();
            burning.RemoveWhere(m => m == null || m.part == null || m.vessel != source);
        }

        private static void Send(PartModule module, byte index, float power, byte[] jets)
        {
            if (power > 0 || (jets != null && Array.Exists(jets, p => p > 0))) burning.Add(module);
            else if (!burning.Remove(module)) return;
            var clock = ClockClient.Current;
            var sample = new FxSample { Vessel = source.id, Part = module.part.flightID, Engine = index,
                Power = power, Jets = jets, Session = clock.Session, Stamp = clock.Ticks, Seq = ++seq };
            var data = NetworkMain.CliMsgFactory.CreateNewMessageData<ModMsgData>();
            data.ModName = FxSample.Channel;
            data.Relay = false; data.Reliable = true;
            data.Data = sample.Encode(); data.NumBytes = data.Data.Length;
            NetworkSender.QueueOutgoingMessage(NetworkMain.CliMsgFactory.CreateNew<ModCliMsg>(data));
        }

        private static PartModule Resolve(Part part, FxSample sample)
        {
            if (part == null || part.Modules == null) return null;
            int index = 0;
            foreach (PartModule m in part.Modules)
            {
                if (m == null) continue;
                if (sample.Jets != null)
                {
                    if (m is ModuleRCSFX rcs && m.GetType() == typeof(ModuleRCSFX) &&
                        !string.IsNullOrEmpty(rcs.runningEffectName) &&
                        rcs.thrusterTransforms?.Count == sample.Jets.Length) return m;
                }
                else if (m is ModuleEngines && index++ == sample.Engine)
                    return m.GetType() == typeof(ModuleEngines) || m.GetType() == typeof(ModuleEnginesFX) ? m : null;
            }
            return null;
        }

        internal static void Receive(ModMsgData data)
        {
            if (!Ready || data.Relay || !data.Reliable) return;
            var sample = FxSample.Parse(data.Data, data.NumBytes);
            if (sample == null) return;
            var clock = ClockClient.Current;
            double now = Now;
            var v = FlightGlobals.FindVessel(sample.Vessel);
            if (!Remote(v)) return;
            var p = v.parts.Find(part => part != null && part.flightID == sample.Part);
            var m = Resolve(p, sample);
            if (m == null || m.vessel != v) return;
            if (visible.TryGetValue(m, out var fx) && !Valid(m, fx, now))
            {
                Remove(m);
                fx = null;
            }
            bool sustained = fx?.Waterfall != null;
            double lifetime = sample.Lifetime(clock.Session, last, clock.Ticks, ClockClient.SecondsSinceFrame, sustained);
            if (lifetime <= 0) return;
            last = sample.Seq;
            if (!sample.Lit) { Remove(m); return; }
            if (fx == null)
            {
                fx = new Effect { Vessel = v.id, Owner = LockSystem.LockQuery.GetControlLockOwner(v.id) };
                if (m is ModuleEnginesFX && WaterfallModule(p) is PartModule waterfall)
                {
                    string id = WaterfallId(p);
                    if (id == null || (fx.Waterfall = WaterfallDrive.Bind(waterfall, id)) == null) return;
                }
                else if (m.GetType() == typeof(ModuleEngines) && ((ModuleEngines)m).runningGroup == null) return;
                visible[m] = fx;
            }
            fx.Expires = now + lifetime;
            if (m is ModuleRCSFX rcs)
            {
                for (int i = 0; i < sample.Jets.Length; i++)
                    p.Effect(rcs.runningEffectName, sample.Jets[i] / 255f, i);
            }
            else if (fx.Waterfall != null)
            {
                if (!fx.Waterfall.Show(sample.Power)) Remove(m);
            }
            else if (m is ModuleEnginesFX stock) StockFx(stock, Mathf.Clamp01(sample.Power));
            else
            {
                var engine = (ModuleEngines)m;
                engine.ActivateRunningFX();
                float power = Mathf.Clamp(2 * sample.Power, .5f, 1.75f);
                engine.runningGroup.Power = power;
                if (engine.runningGroups != null)
                    foreach (var group in engine.runningGroups) if (group != null) group.Power = power;
            }
        }
    }
}
