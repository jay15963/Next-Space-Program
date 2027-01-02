using System;

namespace LmpClient.Nsp
{
    internal static partial class FmrsHooks
    {
        // A grant is not a load, and a load request is not proof of arrival.
        // Missing scenes, wrong targets and revoked isolation never imply success.
        private enum Phase { Idle, ToStage, OnStage, ToMain, OnMain, Applied, Reconciling }
        private static Phase phase;
        private static Guid original, stage;
        private static Game pending;
        private static object previousFlight;
        private static bool dispatched;
        internal static bool Recovering => phase != Phase.Idle;
        internal static Guid Selected { get; private set; }

        // A network disconnect precedes teardown of Luna's flight scene. Never
        // treat those remaining frames as an offline save.
        private static bool networkWorld;
        private static bool Offline()
        {
            if (FmrsClient.Multiplayer) networkWorld = true;
            return !networkWorld && !Recovering;
        }
        private static bool Authorized() => Ready && FmrsClient.Multiplayer && FmrsClient.Allowed &&
            FmrsClient.Isolated && Recovering && phase != Phase.Reconciling;
        private static bool LocalBranch() => Offline() || Authorized();

        private static bool BeforeStage(object __instance, Guid __0)
        {
            if (Offline()) return true;
            if (!Visible() || Recovering || __0 == Guid.Empty || !FlightGlobals.ready ||
                FlightGlobals.ActiveVessel == null || (bool)dropped.GetValue(__instance)) return false;
            var id = (Guid)main.GetValue(__instance);
            if (id == Guid.Empty || id == __0 || FlightGlobals.ActiveVessel.id != id) return false;
            Selected=__0;
            if (!FmrsClient.Allowed)
            {
                // Never replay a click after an asynchronous grant or scene change.
                if (FmrsClient.CanRequest) FmrsClient.Request();
                return false;
            }
            if (!FmrsClient.BeginIsolation()) return false;
            original = id;
            stage = __0;
            phase = Phase.ToStage;
            return Authorized();
        }

        private static bool AutomaticReturn(object __instance) =>
            Offline() || ((bool)kick.GetValue(__instance) && BeforeReturn(__instance));

        private static bool ReturnButton(object __instance, string __0) =>
            Offline() || (__0 == "Main" && (bool)dropped.GetValue(__instance) && BeforeReturn(__instance));

        private static bool BeforeReturn(object instance)
        {
            // The KSC and tracking station call this every FixedUpdate. They may
            // only resume a known trip, never bootstrap one from a stale save.
            if (!Authorized() || (phase != Phase.OnStage && phase != Phase.ToMain) ||
                pending != null || dispatched || (Guid)main.GetValue(instance) != original) return false;
#if !NSP_TEST_FMRS_HOOKS
            if (!SoloWorld.Instance.Capture()) return false;
#endif
            phase = Phase.ToMain;
            return true;
        }

        private static bool Matches(Game game, int index)
        {
            var list = game?.flightState?.protoVessels;
            if (list == null || index < 0 || index >= list.Count || list[index] == null) return false;
            return list[index].vesselID == (phase == Phase.ToStage ? stage : original);
        }

        private static bool BeforeQueue(ref Game __0, ref int __1)
        {
            if (Offline()) return true;
            if (!Authorized() || (phase != Phase.ToStage && phase != Phase.ToMain) ||
                pending != null || dispatched || !Matches(__0, __1)) return false;
#if !NSP_TEST_FMRS_HOOKS
            if (phase==Phase.ToStage ? !SoloWorld.Instance.Enter(__0,__1) :
                !SoloWorld.Instance.Restore(ref __0,ref __1)) return false;
#endif
            pending = __0;
            return true;
        }

        private static bool BeforeFocus(object __instance)
        {
            if (Offline()) return true;
            // FMRS delays FlightDriver.StartAndFocusVessel by a coroutine and/or a
            // save completion. Recheck both the lease and the exact queued object.
            if (!Authorized() || pending == null || dispatched ||
                !ReferenceEquals(pending, queuedGame.GetValue(__instance)) ||
                !Matches(pending, (int)queuedIndex.GetValue(__instance))) return false;
            previousFlight = flight;
            dispatched = true;
            pending = null;
            return true;
        }

        private static void SceneStarted(object __instance)
        {
            if (!dispatched || !Authorized() || ReferenceEquals(previousFlight, __instance) ||
                !ReferenceEquals(flight, __instance) || (Guid)main.GetValue(__instance) != original ||
                FlightGlobals.ActiveVessel == null) return;
            var target = FlightGlobals.ActiveVessel.id;
            var switched = (bool)dropped.GetValue(__instance);
            if (phase == Phase.ToStage && switched && target == stage) phase = Phase.OnStage;
            else if (phase == Phase.ToMain && !switched && target == original)
            {
#if NSP_TEST_FMRS_HOOKS
                phase = Phase.OnMain;
#else
                // The original world already contains the validated stage. Do
                // not run a delayed FMRS payout or load its merged world.
                phase = Phase.Applied;
#endif
            }
            else return;
            dispatched = false;
            previousFlight = null;
        }

        // FMRS applies recovery values later, after its scene startup timer.
        // Do not reconcile the branch while that write is still pending.
        private static bool BeforeMerge(object __instance, out bool __state) =>
            __state = Offline() || (phase == Phase.OnMain && Authorized() && ReferenceEquals(flight, __instance) &&
            FlightGlobals.ActiveVessel != null && FlightGlobals.ActiveVessel.id == original &&
            !(bool)dropped.GetValue(__instance) && (Guid)main.GetValue(__instance) == original);

        private static void Merged(bool __state)
        {
            if (__state && phase == Phase.OnMain && Authorized()) phase = Phase.Applied;
        }

        private static void CheckReturn()
        {
            if (phase == Phase.Reconciling && !FmrsClient.Isolated && !FmrsClient.Allowed)
            {
                phase = Phase.Idle;
                original = stage = Guid.Empty;
            }
            if (phase != Phase.Applied || !Authorized() || !FlightGlobals.ready ||
                FlightGlobals.ActiveVessel == null || FlightGlobals.ActiveVessel.id != original ||
                flight == null || (bool)dropped.GetValue(flight) || (Guid)main.GetValue(flight) != original) return;
            phase = Phase.Reconciling;
            // Only the protocol may release admission after reconciling the result.
            FmrsClient.Finish();
        }
    }
}
