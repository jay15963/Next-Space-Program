using System.Runtime.CompilerServices;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.Systems.VesselUpdateSys;
using LmpClient.VesselUtilities;

namespace LmpClient.Nsp
{
    // Unity thread only. On a packed, unloaded craft KSP computes CoMD from
    // worldSurfacePos when Landed/Splashed. UPDATE skips SetLandedPosRot.
    // Change mode with the position sample and let KSP calculate the pose.
    internal sealed class FarSurface
    {
        private static ConditionalWeakTable<Vessel,FarSurface> frames = new ConditionalWeakTable<Vessel,FarSurface>();
        private readonly long session;
        private readonly CelestialBody body;
        private double stamp = -1;
        private bool landed, splashed;

        private FarSurface(Vessel v) { body=v.mainBody; session=ClockClient.Current.Session; }
        internal static void Reset() => frames = new ConditionalWeakTable<Vessel,FarSurface>();
        private static bool Eligible(Vessel v) =>
            v != null && !v.loaded && v.packed && v != FlightGlobals.ActiveVessel && v.mainBody != null &&
            v.orbitDriver != null && (v.orbitDriver.updateMode == OrbitDriver.UpdateMode.IDLE ||
                v.orbitDriver.updateMode == OrbitDriver.UpdateMode.UPDATE) &&
            (v.situation==Vessel.Situations.FLYING || v.situation==Vessel.Situations.LANDED ||
                v.situation==Vessel.Situations.SPLASHED) &&
            HighLogic.LoadedSceneIsFlight && ClockClient.HasClock && !ClockClient.Paused &&
            ClockClient.Current.Rate==1 && VesselCommon.DoVesselChecks(v.id);

        private static FarSurface GetFrame(Vessel v)
        {
            if (!frames.TryGetValue(v,out var state) || state.body!=v.mainBody || state.session!=ClockClient.Current.Session)
            {
                frames.Remove(v);
                frames.Add(v,state=new FarSurface(v));
            }
            return state;
        }

        // Called immediately after Luna sets the two surface flags.
        internal static void Position(Vessel v,VesselPositionUpdate sample)
        {
            if (!Eligible(v) || sample==null || sample.SubspaceId!=0 || sample.VesselId!=v.id ||
                sample.Body!=v.mainBody || !(sample.GameTimeStamp>=0 && sample.GameTimeStamp<double.PositiveInfinity))
            {
                if (v!=null) frames.Remove(v);
                return;
            }
            var state=GetFrame(v);
            if (sample.GameTimeStamp >= state.stamp)
            {
                state.stamp=sample.GameTimeStamp;
                state.landed=v.Landed;
                state.splashed=v.Splashed;
            }
            else
            {
                v.Landed=state.landed;
                v.Splashed=state.splashed;
            }
            var mode = v.LandedOrSplashed ? OrbitDriver.UpdateMode.IDLE : OrbitDriver.UpdateMode.UPDATE;
            if (v.orbitDriver.updateMode!=mode) v.orbitDriver.SetOrbitMode(mode);
        }

        // Keep the slower update's other metadata (including stage), correcting
        // just the out-of-date surface fields. The position channel wins ties.
        internal static void Protect(VesselUpdate update)
        {
            if (update==null || !ClockClient.HasClock || !(update.GameTime>=0 && update.GameTime<double.PositiveInfinity)) return;
            var v=FlightGlobals.FindVessel(update.VesselId);
            if (v==null) return;
            if (!Eligible(v) ||
                !(update.Situation=="LANDED" || update.Situation=="SPLASHED" || update.Situation=="FLYING"))
            {
                frames.Remove(v);
                return;
            }
            // Slow metadata can be the first observation after load or reconnect.
            var state=GetFrame(v);
            if (update.GameTime>state.stamp)
            {
                state.stamp=update.GameTime;
                state.landed=update.Landed;
                state.splashed=update.Splashed;
            }
            update.Landed=state.landed;
            update.Splashed=state.splashed;
            update.Situation=state.landed ? "LANDED" : state.splashed ? "SPLASHED" : "FLYING";
        }
    }
}
