using HarmonyLib;

namespace LmpClient.Nsp
{
    // Spectators see confirmed ignition without overriding any PAW locks.
    [HarmonyPatch(typeof(UIPartActionLabel), "UpdateItem")]
    internal static class EngineMenuStatus
    {
        [HarmonyPostfix]
        private static void Status(UIPartActionLabel __instance)
        {
            if (__instance.Field?.name != "status" || !(__instance.PartModule is ModuleEngines) ||
                !PartMenu.Observing || __instance.labelText == null) return;
            var armed = EngineHandoff.Armed(__instance.Part);
            if (armed.HasValue)
                __instance.labelText.text = armed.Value ? "NSP · Ignição ligada" : "NSP · Ignição desligada";
        }
    }
}
