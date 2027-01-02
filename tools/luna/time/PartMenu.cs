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

        // This is a change to the local navigation target, not a remote
        // command. Never publish it as a module action on the other ship.
        internal static bool LocalTarget(UIPartActionButton row, PartModule module, BaseEvent action)
        {
            if (!ClockClient.HasClock || !HighLogic.LoadedSceneIsFlight || ClockClient.Paused ||
                !FlightGlobals.ready || row == null || !row.IsModule ||
                !(module is ModuleDockingNode port) || port == null || action == null ||
                port.part == null || port.part != row.Part || port.part.vessel == null ||
                port.part.vessel == FlightGlobals.ActiveVessel || !port.part.vessel.loaded) return false;
            return (action == port.evtSetAsTarget && action.name == "SetAsTarget") ||
                   (action == port.evtUnsetTarget && action.name == "UnsetTarget");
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
