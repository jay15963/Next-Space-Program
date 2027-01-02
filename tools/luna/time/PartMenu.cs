using System.Linq;
using HarmonyLib;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;

namespace LmpClient.Nsp
{
    [HarmonyPatch(typeof(UIPartActionFieldItem), "SetFieldValue")]
    internal static class PartMenu
    {
        internal static bool Observing => ClockClient.HasClock && HighLogic.LoadedSceneIsFlight &&
            FlightGlobals.ready && VesselCommon.IsSpectating && FlightGlobals.ActiveVessel != null;

        // A cached window may still point at the old vessel after a focus
        // switch. Check the target afresh on each click and field change.
        private static bool CanEdit(Part part)
        {
            if (!HighLogic.LoadedSceneIsFlight || !ClockClient.Active) return true;
            if (ClockClient.Paused || VesselCommon.IsSpectating) return false;
            var vessel = part?.vessel;
            if (vessel == null) return false;
            if (vessel == FlightGlobals.ActiveVessel) return FlightChannel.Own(vessel.id);
            // Preserve local EVA interactions with unattended hardware.
            return !LockSystem.LockQuery.ControlLockExists(vessel.id);
        }

        internal static bool AllowButton(UIPartActionButton row) => CanEdit(row?.Part);

        [HarmonyPrefix]
        private static bool Change(UIPartActionFieldItem __instance) => CanEdit(__instance?.Part);

        internal static void RefreshButtons(Vessel v, uint partId)
        {
            if (v == null || !v.loaded) return;
            var part = v.parts.FirstOrDefault(p => p != null && p.flightID == partId);
            if (part == null) return;
            var window = UIPartActionController.Instance?.ItemListGet(part);
            if (window != null) window.displayDirty = true;
        }
    }
}
