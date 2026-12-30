using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using LmpClient.Systems.VesselLockSys;
using LmpClient.Windows.Chat;
using UnityEngine;

namespace LmpClient.Nsp
{
    // Patch the flight reader, not Unity input or every caller of KeyBinding.
    // The original controller still evaluates priority, trim, SAS and staging.
    [HarmonyPatch]
    internal static class FlightBindings
    {
        private readonly struct Slot
        {
            internal readonly Func<KeyBinding> Binding;
            internal readonly ulong Mask;

            internal Slot(Func<KeyBinding> binding, ControlTypes mask)
            {
                Binding = binding;
                Mask = (ulong)mask;
            }
        }

        // Wire order. The delegates resolve the current bindings after a rebind.
        // Most stock KeyBindings have a zero inputLockMask. FlightInputHandler
        // checks the corresponding ControlTypes separately before reading them.
        private static readonly Slot[] Slots = {
            new Slot(() => GameSettings.PITCH_DOWN, ControlTypes.PITCH),
            new Slot(() => GameSettings.PITCH_UP, ControlTypes.PITCH),
            new Slot(() => GameSettings.YAW_LEFT, ControlTypes.YAW),
            new Slot(() => GameSettings.YAW_RIGHT, ControlTypes.YAW),
            new Slot(() => GameSettings.ROLL_LEFT, ControlTypes.ROLL),
            new Slot(() => GameSettings.ROLL_RIGHT, ControlTypes.ROLL),
            new Slot(() => GameSettings.THROTTLE_UP, ControlTypes.THROTTLE),
            new Slot(() => GameSettings.THROTTLE_DOWN, ControlTypes.THROTTLE),
            new Slot(() => GameSettings.THROTTLE_CUTOFF, ControlTypes.THROTTLE_CUT_MAX),
            new Slot(() => GameSettings.THROTTLE_FULL, ControlTypes.THROTTLE_CUT_MAX),
            new Slot(() => GameSettings.TRANSLATE_DOWN, ControlTypes.LINEAR),
            new Slot(() => GameSettings.TRANSLATE_UP, ControlTypes.LINEAR),
            new Slot(() => GameSettings.TRANSLATE_LEFT, ControlTypes.LINEAR),
            new Slot(() => GameSettings.TRANSLATE_RIGHT, ControlTypes.LINEAR),
            new Slot(() => GameSettings.TRANSLATE_FWD, ControlTypes.LINEAR),
            new Slot(() => GameSettings.TRANSLATE_BACK, ControlTypes.LINEAR),
            new Slot(() => GameSettings.WHEEL_STEER_LEFT, ControlTypes.WHEEL_STEER),
            new Slot(() => GameSettings.WHEEL_STEER_RIGHT, ControlTypes.WHEEL_STEER),
            new Slot(() => GameSettings.WHEEL_THROTTLE_DOWN, ControlTypes.WHEEL_THROTTLE),
            new Slot(() => GameSettings.WHEEL_THROTTLE_UP, ControlTypes.WHEEL_THROTTLE),
            new Slot(() => GameSettings.SAS_HOLD, ControlTypes.SAS),
            new Slot(() => GameSettings.SAS_TOGGLE, ControlTypes.SAS),
            new Slot(() => GameSettings.LAUNCH_STAGES, ControlTypes.STAGING),
            new Slot(() => GameSettings.RCS_TOGGLE, ControlTypes.RCS),
            new Slot(() => GameSettings.LANDING_GEAR, ControlTypes.GROUP_GEARS),
            new Slot(() => GameSettings.HEADLIGHT_TOGGLE, ControlTypes.GROUP_LIGHTS),
            new Slot(() => GameSettings.BRAKES, ControlTypes.GROUP_BRAKES),
            new Slot(() => GameSettings.PRECISION_CTRL, ControlTypes.MISC),
            new Slot(() => GameSettings.AbortActionGroup, ControlTypes.GROUP_ABORT),
            new Slot(() => GameSettings.CustomActionGroup1, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.CustomActionGroup2, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.CustomActionGroup3, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.CustomActionGroup4, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.CustomActionGroup5, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.CustomActionGroup6, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.CustomActionGroup7, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.CustomActionGroup8, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.CustomActionGroup9, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.CustomActionGroup10, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.AGROUP_SELECT_NEXT, ControlTypes.CUSTOM_ACTION_GROUPS),
            new Slot(() => GameSettings.AGROUP_SELECT_PREV, ControlTypes.CUSTOM_ACTION_GROUPS),
        };

        // A key already down when the window regains focus is not a new press.
        private static ulong inhibit;
        internal static void Disarm() => inhibit = ulong.MaxValue;

        internal static ulong Read(bool spectator)
        {
            if (!Application.isFocused || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready ||
                FlightDriver.Pause || PauseMenu.isOpen || ChatWindow.Singleton.Display ||
                GameSettings.MODIFIER_KEY.GetKey(true))
            {
                Disarm();
                return 0;
            }

            // Never remove the spectator lock. OR the other masks, including
            // overlapping restrictions imposed by chat, menus or another mod.
            ulong blocked = 0;
            foreach (var entry in InputLockManager.lockStack)
                if (!spectator || entry.Key != VesselLockSystem.SpectateLock)
                    blocked |= entry.Value;

            ulong held = 0;
            for (int i = 0; i < Slots.Length; ++i)
            {
                var key = Slots[i].Binding();
                ulong bit = 1UL << i;
                if (key == null || !key.GetKey(true)) inhibit &= ~bit;
                else if ((blocked & (Slots[i].Mask | key.inputLockMask)) != 0) inhibit |= bit;
                else if ((inhibit & bit) == 0) held |= bit;
            }
            return held;
        }

        private static bool Query(KeyBinding key, bool ignore, int edge)
        {
            for (int i = 0; i < Slots.Length; ++i)
            {
                if (!ReferenceEquals(key, Slots[i].Binding())) continue;
                bool result = false;
                if (FlightKeys.Substitute(i, edge, ref result))
                    return result && (ignore || (InputLockManager.LockMask & (Slots[i].Mask | key.inputLockMask)) == 0);
                break;
            }
            return edge == 0 ? key.GetKey(ignore) :
                edge == 1 ? key.GetKeyDown(ignore) : key.GetKeyUp(ignore);
        }

        private static bool Held(KeyBinding key, bool ignore) => Query(key, ignore, 0);
        private static bool Down(KeyBinding key, bool ignore) => Query(key, ignore, 1);
        private static bool Up(KeyBinding key, bool ignore) => Query(key, ignore, 2);

        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> Targets()
        {
            foreach (var name in new[] { "Update", "FixedUpdate", "ProcessAxis" })
                yield return AccessTools.Method(typeof(FlightInputHandler), name);
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpile(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var instruction in instructions)
            {
                if ((instruction.opcode == OpCodes.Callvirt || instruction.opcode == OpCodes.Call) &&
                    instruction.operand is MethodInfo m && m.DeclaringType == typeof(KeyBinding))
                {
                    string wrapper = m.Name == "GetKey" ? nameof(Held) :
                        m.Name == "GetKeyDown" ? nameof(Down) : m.Name == "GetKeyUp" ? nameof(Up) : null;
                    if (wrapper != null && m.GetParameters().Length == 1 &&
                        m.GetParameters()[0].ParameterType == typeof(bool))
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = AccessTools.Method(typeof(FlightBindings), wrapper);
                    }
                }
                yield return instruction;
            }
        }
    }
}
