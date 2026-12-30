using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using LmpClient.Systems.VesselLockSys;

namespace LmpClient.Nsp
{
    // Limit the exception to stock PAW controls routed through PartMenu.
    // No change to the player's actual locks, resource transfer or flight.
    [HarmonyPatch]
    internal static class PartMenuAccess
    {
        [HarmonyTargetMethods]
        private static IEnumerable<MethodBase> Targets()
        {
            yield return AccessTools.Method(typeof(UIPartActionWindow), "CanActivateEvent");
            yield return AccessTools.Method(typeof(UIPartActionToggle), "OnTap");
            yield return AccessTools.Method(typeof(UIPartActionCycle), "OnTap");
            yield return AccessTools.Method(typeof(UIPartActionFloatRange), "OnValueChanged");
            yield return AccessTools.Method(typeof(UIPartActionFieldFloatRange), "OnValueChanged");
            foreach (var type in new[] { typeof(UIPartActionChooseOption), typeof(UIPartActionScaleEdit) })
                foreach (var method in new[] { "OnTap_inc", "OnTap_dec", "OnValueChanged" })
                    yield return AccessTools.Method(type, method);
            foreach (var method in new[] { "OnTap_incLarge", "OnTap_decLarge", "OnTap_incSmall",
                                           "OnTap_decSmall", "OnValueChanged" })
                yield return AccessTools.Method(typeof(UIPartActionFloatEdit), method);
        }

        private static bool CanUse(ControlTypes mask, object item)
        {
            if (InputLockManager.IsUnlocked(mask)) return true;
            if ((mask != ControlTypes.ACTIONS_SHIP && mask != ControlTypes.TWEAKABLES_ANYCONTROL &&
                 mask != ControlTypes.TWEAKABLES_FULLONLY) || !HighLogic.LoadedSceneIsFlight ||
                !PartMenu.Sharing || !PartMenu.Copilot) return false;

            var part = item is UIPartActionWindow window ? window.part : (item as UIPartActionFieldItem)?.Part;
            if (part == null || part.vessel == null || part.vessel != FlightGlobals.ActiveVessel) return false;

            // Other mods or CommNet can block the very same bit as the Luna
            // spectator lock. Removing bits from the combined mask loses this.
            bool spectator = false;
            foreach (var entry in InputLockManager.lockStack)
            {
                if (entry.Key == VesselLockSystem.SpectateLock) spectator = true;
                else if ((entry.Value & (ulong)mask) != 0) return false;
            }
            return spectator;
        }

        // ThrustUpdate rewrites the spectator's event flags every physics step.
        // Override only the PAW presentation. The idle engine stays idle.
        private static bool Visible(BaseEvent evt, Part part)
        {
            if (evt.name != "Activate" && evt.name != "Shutdown") return evt.active;
            bool? armed = EngineHandoff.Armed(part);
            if (!armed.HasValue) return evt.active;
            var engines = part.FindModulesImplementing<ModuleEngines>();
            if (engines.Count != 1) return evt.active;
            var e = engines[0];
            if (evt == e.Events["Shutdown"]) return armed.Value && e.allowShutdown;
            if (evt == e.Events["Activate"]) return !armed.Value && (e.allowRestart || !e.engineShutdown);
            return evt.active;
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> ReplaceChecks(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
        {
            var check = AccessTools.Method(typeof(InputLockManager), nameof(InputLockManager.IsUnlocked),
                                           new[] { typeof(ControlTypes) });
            var replacement = AccessTools.Method(typeof(PartMenuAccess), nameof(CanUse));
            var active = AccessTools.Field(typeof(BaseEvent), "active");
            var visible = AccessTools.Method(typeof(PartMenuAccess), nameof(Visible));
            foreach (var instruction in source)
            {
                if (__originalMethod.Name == "CanActivateEvent" &&
                    instruction.opcode == OpCodes.Ldfld && active.Equals(instruction.operand))
                {
                    instruction.opcode = OpCodes.Ldarg_2;
                    instruction.operand = null;
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Call, visible);
                }
                else if (instruction.opcode == OpCodes.Call && check.Equals(instruction.operand))
                {
                    // Both paths of the requireFullControl branch jump here.
                    // Keep the labels on the new first instruction.
                    instruction.opcode = OpCodes.Ldarg_0;
                    instruction.operand = null;
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Call, replacement);
                }
                else yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(UIPartActionLabel), "UpdateItem")]
    internal static class EngineMenuStatus
    {
        [HarmonyPostfix]
        private static void Status(UIPartActionLabel __instance)
        {
            if (__instance.Field?.name != "status" || !(__instance.PartModule is ModuleEngines) ||
                !PartMenu.Sharing || __instance.labelText == null) return;
            var armed = EngineHandoff.Armed(__instance.Part);
            if (armed.HasValue)
                __instance.labelText.text = armed.Value ? "NSP · Ignição ligada" : "NSP · Ignição desligada";
        }
    }
}
