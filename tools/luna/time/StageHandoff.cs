using System;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;

namespace LmpClient.Nsp
{
    // The old secondary's slots are not renumbered until it becomes active.
    // Watch only the confirmed, spent root and one dormant engine during Take.
    internal sealed class StageHandoff
    {
        private static StageHandoff pending;
        private Vessel ship;
        private Guid id;
        private Part[] parts;
        private uint[] ids;
        private int[] normalized;
        private ModuleDecouple spent;
        private ModuleEngines engine;
        private string owner;
        private long session;
        private double since;
        private float start;

        internal static void Reset() => pending = null;

        // Focusing another vessel sends a 1x request even when already at 1x.
        // Validate both clocks and the target instead of rejecting its pending ACK.
        private static bool NormalRate() =>
            ClockClient.HasClock && !ClockClient.Paused && ClockClient.Current.Rate==1 &&
            TimeWarp.fetch!=null && TimeWarp.CurrentRate==1 && TimeWarp.fetch.tgt_rate==1;

        internal static void Begin(Vessel child, ModuleDecouple cut, string writer, double split)
        {
            Reset();
            if (!NormalRate() || child.situation != Vessel.Situations.FLYING ||
                child.currentStage != 2 || child.rootPart != cut.part || cut.part.inverseStage != 1 ||
                !cut.isDecoupled || cut.stagingEnabled || string.IsNullOrEmpty(writer)) return;
            var all = child.parts.ToArray();
            var ids = new uint[all.Length];
            ModuleEngines motor = null;
            for (int i=0; i<all.Length; ++i)
            {
                var p=all[i];
                if (p == null || p.Modules == null || p.vessel != child || p.flightID == 0) return;
                ids[i]=p.flightID;
                for (int j=0; j<p.Modules.Count; ++j)
                {
                    var m=p.Modules[j];
                    if (m is ModuleDecouplerBase && !ReferenceEquals(m,cut)) return;
                    if (!(m is ModuleEngines candidate)) continue;
                    if (motor != null || candidate.part != p || p.inverseStage != 2) return;
                    if (candidate.EngineIgnited || candidate.engineShutdown)
                    {
                        SpentDecoupler.Trace($"stage watch rejected ignition={candidate.EngineIgnited} shutdown={candidate.engineShutdown}");
                        return;
                    }
                    motor=candidate;
                }
                // A third slot (including a dormant command at 0) is outside
                // this two-slot handoff. Leave such layouts entirely to KSP.
                if (p.inverseStage != 1 && (motor == null || motor.part != p)) return;
            }
            if (motor == null) return;
            pending = new StageHandoff {
                ship=child, id=child.id, parts=all, ids=ids, spent=cut, engine=motor,
                owner=writer, since=split, session=ClockClient.Current.Session,
                start=UnityEngine.Time.realtimeSinceStartup
            };
            SpentDecoupler.Trace("observing old stage layout during transfer");
        }

        // Called on the main thread while the request is pending and also
        // synchronously at a received update. A failed observation is final.
        private bool Observe()
        {
            float age=UnityEngine.Time.realtimeSinceStartup-start;
            if (!(age>=0 && age<=2) || !NormalRate() || ClockClient.Current.Session!=session ||
                !HighLogic.LoadedSceneIsFlight || VesselCommon.IsSpectating || ship==null ||
                ship.id!=id || !ReferenceEquals(ship,FlightGlobals.ActiveVessel) ||
                !ReferenceEquals(ship,FlightGlobals.FindVessel(id)) || !ship.loaded || ship.packed ||
                ship.state==Vessel.State.DEAD || ship.situation!=Vessel.Situations.FLYING ||
                ship.parts==null || ship.parts.Count!=parts.Length ||
                LockSystem.LockQuery.ControlLockExists(id) || LockSystem.LockQuery.GetUpdateLockOwner(id)!=owner ||
                spent==null || spent.part==null || spent.part!=ship.rootPart ||
                !spent.isDecoupled || spent.stagingEnabled || engine==null ||
                engine.part==null || engine.part.vessel!=ship || engine.EngineIgnited || engine.engineShutdown)
                return false;

            for (int i=0; i<parts.Length; ++i)
            {
                var p=parts[i];
                if (p==null || !ReferenceEquals(p,ship.parts[i]) || p.vessel!=ship || p.flightID!=ids[i] ||
                    (normalized!=null && normalized[i]!=p.inverseStage)) return false;
            }
            if (normalized==null)
            {
                if (ship.currentStage==2 && spent.part.inverseStage==1 && engine.part.inverseStage==2) return true;
                if (ship.currentStage!=1 || spent.part.inverseStage!=-1 || engine.part.inverseStage!=0) return false;
                normalized=new int[parts.Length];
                for (int i=0; i<parts.Length; ++i) normalized[i]=parts[i].inverseStage;
                SpentDecoupler.Trace("observed compact stage layout during transfer");
            }
            return ship.currentStage==1;
        }

        internal static void Poll()
        {
            if (pending!=null && !pending.Observe())
            {
                SpentDecoupler.Trace($"stage watch ended spectator={VesselCommon.IsSpectating} normal={NormalRate()} shutdown={pending.engine!=null && pending.engine.engineShutdown}");
                Reset();
            }
        }

        // Only skip the redundant live index. The original proto, its stage
        // slots, the packet, and every unrelated metadata field stay on Luna's path.
        internal static bool KeepLive(Vessel v, int incoming, double sample, string situation)
        {
            if (pending==null || !ReferenceEquals(v,pending.ship)) return false;
            Poll();
            if (pending==null || pending.normalized==null) return false;
            if (incoming!=2 || situation!="FLYING" || !(sample>=pending.since && sample<double.PositiveInfinity))
            {
                Reset();
                return false;
            }
            SpentDecoupler.Trace("retained local stage layout during transfer");
            return true;
        }
    }
}
