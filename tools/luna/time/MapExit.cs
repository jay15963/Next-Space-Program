using System;
using HarmonyLib;
using KSP.UI.Screens;

namespace LmpClient.Nsp
{
    // A normal scene change detaches this listener in KnowledgeBase.Cleanup.
    // On process shutdown the planet UI can disappear first, then destruction
    // of the active vessel moves the map focus and reactivates the dead UI.
    [HarmonyPatch(typeof(MainSystem), nameof(MainSystem.OnApplicationQuit))]
    internal static class MapExit
    {
        internal static bool Quitting { get; private set; }

        [HarmonyPrefix]
        private static void BeforeQuit()
        {
            Quitting = true;
            var view = KnowledgeBase.Instance;
            var targets = GameEvents.onPlanetariumTargetChanged;
            if (view == null || targets == null) return;

            // Bind the stock private listener on this instance only. A game
            // build without the expected signature keeps its own teardown.
            var listener = Delegate.CreateDelegate(typeof(EventData<MapObject>.OnEvent),
                view, "OnMapFocusChange", false, false) as EventData<MapObject>.OnEvent;
            if (listener == null) return;
            targets.Remove(listener);
            UnityEngine.Debug.Log("[NSP] Map focus listener detached on application quit");
        }
    }

    [HarmonyPatch(typeof(CrewHatchController), "HideTooltip")]
    internal static class HatchExit
    {
        [HarmonyPrefix]
        private static bool CanHide(KSP.UI.TooltipTypes.Tooltip_Text ___crewHatchTooltip)
        {
            // The stock getter creates a missing tooltip and parents it to the
            // dialog canvas. During teardown that canvas may already be gone.
            if (!MapExit.Quitting || ___crewHatchTooltip != null) return true;
            UnityEngine.Debug.Log("[NSP] No hatch tooltip to hide on application quit");
            return false;
        }
    }

    [HarmonyPatch(typeof(FlightCamera), "SetDistanceImmediate")]
    internal static class MapCameraExit
    {
        [HarmonyPrefix]
        private static bool CanRestore(FlightCamera __instance)
        {
            // A managed reference to a destroyed camera still exists when
            // MapView resets the distance. Use Unity's native lifetime check.
            if (!MapExit.Quitting || __instance != null) return true;
            UnityEngine.Debug.Log("[NSP] Flight camera already destroyed on application quit");
            return false;
        }
    }
}
