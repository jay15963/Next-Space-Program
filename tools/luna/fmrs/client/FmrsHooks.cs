using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LmpClient.Nsp
{
    // Experimental client only. All hooks run on the Unity thread. No FMRS,
    // ToolbarControl or RecoveryController assembly is needed at build time.
    internal static partial class FmrsHooks
    {
        private const BindingFlags Own = BindingFlags.DeclaredOnly | BindingFlags.Public |
            BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private static MethodInfo addButton, removeButton, start;
        private static FieldInfo button, main, dropped, kick, queuedGame, queuedIndex;
        private static UnityEngine.Object flight;
        private static bool initialized, waitingStart;
        internal static bool Installed { get; private set; }
        internal static bool Ready { get; private set; }

        internal static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            try
            {
                var mods = AppDomain.CurrentDomain.GetAssemblies()
                    .Where(a => a.GetName().Name == "FMRSContinued" || a.GetType("FMRS.FMRS") != null).ToArray();
                Installed = mods.Length != 0;
                if (Installed)
                {
                    var mod = mods.Single();
                    // The recovery path is identified by IL inspection, not just by name.
                    if (mod.ManifestModule.ModuleVersionId != new Guid("4a8f6ca3-b55c-43c1-a444-8788ef1b38d1"))
                        throw new NotSupportedException(mod.FullName);
                    Install(mod);
                }
                Ready = true;
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static void Fail(Exception ex)
        {
            Ready = false;
            Debug.LogError("[NSP] FMRS integration unavailable: " + ex);
        }

        private static void Install(Assembly mod)
        {
            var h = new HarmonyLib.Harmony("NextSpaceProgram.Experimental.FMRS");
            var save = mod.GetType("FMRS.FMRS_SAVE_Util", true);
            var util = mod.GetType("FMRS.FMRS_Util", true);
            var core = mod.GetType("FMRS.FMRS_Core", true);
            var ui = mod.GetType("FMRS.FMRS", true);
            main = Field(util, "_SAVE_Main_Vessel");
            dropped = Field(util, "_SAVE_Switched_To_Dropped");
            kick = Field(util, "_SAVE_Kick_To_Main");
            queuedGame = Field(save, "gameToLoad");
            queuedIndex = Field(save, "vesselToFocus");
            button = Field(ui, "toolbarControl");
            addButton = Method(ui, "add_toolbar_button");
            removeButton = Method(ui, "remove_toolbar_button");
            start = Method(ui, "Start");

            // Guard the final delayed callback first, including jumps scheduled by the KSC.
            h.Patch(Method(save, "doStartAndFocusVessel"), Hook(nameof(BeforeFocus)));
            h.Patch(Method(save, "StartAndFocusVessel"), Hook(nameof(BeforeQueue)));
            foreach (var type in new[] { "FMRS.FMRS_Space_Center", "FMRS.FMRS_TrackingStation" })
                h.Patch(Method(mod.GetType(type, true), "FixedUpdate"), Hook(nameof(AutomaticReturn)));
            foreach (var m in core.GetMethods(Own).Where(m => m.Name == "jump_to_vessel"))
            {
                var args = m.GetParameters();
                // (Guid,string) loads "before_launch". Full reverts belong to global F9.
                var name = args.Length == 1 ? nameof(ReturnButton) :
                    args[1].ParameterType == typeof(bool) ? nameof(BeforeStage) : nameof(Offline);
                h.Patch(m, Hook(name));
            }
            h.Patch(Method(core, "flight_scene_start_routine"), Hook(nameof(Visible)), Hook(nameof(SceneStarted)));
            h.Patch(addButton, Hook(nameof(BeforeAdd)));
            h.Patch(removeButton, Hook(nameof(HasButton)));
            h.Patch(start, Hook(nameof(BeforeStart)));
            h.Patch(Method(ui, "OnDestroy"), Hook(nameof(Destroying)));
            Guard(h, ui, nameof(Visible), "ShowUI HideUI OnGUI Update FixedUpdate");
            Guard(h, core, nameof(Visible), "toolbar_button_clicked toolbar_open drawGUI MainGUI " +
                "staging_routine launch_routine crash_handler vessel_change_handler scene_change_handler " +
                "contract_routine science_sent_routine crew_killed_handler rep_changed building_destroyed " +
                "vessel_state_changed vessel_create_routine vessel_on_rails vessel_off_rails");
            Guard(h, core, nameof(LocalBranch), "save_landed_vessel recover_vessel recovery_requested_handler");
            h.Patch(Method(core, "write_recovered_values_to_save"), Hook(nameof(BeforeMerge)), Hook(nameof(Merged)));
            Guard(h, mod.GetType("FMRS_THL.FMRS_THL_Rep", true), nameof(LocalBranch), "start_replay flybywire");
        }

        private static MethodInfo Method(Type t, string name) =>
            t.GetMethod(name, Own) ?? throw new MissingMethodException(t.FullName, name);
        private static FieldInfo Field(Type t, string name) =>
            t.GetField(name, Own) ?? throw new MissingFieldException(t.FullName, name);
        private static HarmonyMethod Hook(string name) => new HarmonyMethod(Method(typeof(FmrsHooks), name));
        private static void Guard(HarmonyLib.Harmony h, Type type, string hook, string methods)
        {
            foreach (var name in methods.Split(' ')) h.Patch(Method(type, name), Hook(hook));
        }

        private static bool Visible() => Offline() || (Ready && FmrsClient.Multiplayer &&
            (Recovering ? LocalBranch() : FmrsClient.CanRequest || FmrsClient.Allowed));
        private static bool HasButton() => (UnityEngine.Object)button.GetValue(null) != null;
        private static bool BeforeAdd(object __instance)
        {
            flight = (UnityEngine.Object)__instance;
            return Offline() || (Visible() && !HasButton());
        }

        private static bool BeforeStart()
        {
            waitingStart = !Visible();
            return !waitingStart;
        }

        private static void Destroying(object __instance)
        {
            if (!ReferenceEquals(flight, __instance)) return;
            flight = null;
            waitingStart = false;
        }

        internal static void Tick()
        {
            if (!Installed || !Ready) return;
            try
            {
                if (!FmrsClient.Multiplayer && !Recovering && flight == null &&
                    HighLogic.LoadedScene == GameScenes.MAINMENU) networkWorld = false;
                if (Offline()) return;
                CheckReturn();
                if (flight == null) return;
                if (!Visible())
                {
                    if (HasButton()) removeButton.Invoke(flight, null);
                    return;
                }
                if (!HasButton()) addButton.Invoke(flight, null);
                if (waitingStart) start.Invoke(flight, null);
            }
            catch (Exception ex) { Fail(ex); }
        }
    }
}
