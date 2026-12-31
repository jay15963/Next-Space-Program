using System;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;

namespace LmpClient.Nsp
{
    // Passive lab observation for the single stock booster only. Bits are
    // EngineIgnited / engineShutdown / flameout. Never infer them from thrust,
    // a display effect, a stage number or an absent boolean.
    internal sealed class EngineWitness
    {
        private static EngineWitness waiting;
        private Vessel upper, lower;
        private Guid id;
        private Part part;
        private ModuleEngines motor;
        private uint flight, localId, wireId, remap;
        private string writer, raw, canonical, cached, before, conflict;
        private long session, revision;
        private double split, stamp;
        private int updates;

        internal static string Bits(bool? armed,bool? shutdown,bool? flameout)
        {
            string Bit(bool? x) => x.HasValue ? (x.Value ? "1" : "0") : "?";
            return Bit(armed)+Bit(shutdown)+Bit(flameout);
        }

        private static string One(ConfigNode node,string key)
        {
            var values=node?.GetValues(key);
            return values!=null && values.Length==1 ? values[0] : null;
        }

        private static string Flags(ConfigNode node)
        {
            if (!bool.TryParse(One(node,"EngineIgnited"),out var on) ||
                !bool.TryParse(One(node,"engineShutdown"),out var off) ||
                !bool.TryParse(One(node,"flameout"),out var failed)) return null;
            return Bits(on,off,failed);
        }

        private static ModuleEngines Single(Vessel v)
        {
            ModuleEngines found=null;
            foreach (var p in v.parts)
            {
                if (p==null || p.vessel!=v || p.Modules==null) return null;
                for (int j=0;j<p.Modules.Count;++j)
                {
                    var m=p.Modules[j];
                    if (m==null) return null;
                    if (!(m is ModuleEngines e)) continue;
                    if (found!=null || e.GetType()!=typeof(ModuleEngines) || e.part!=p ||
                        p.name!="liquidEngine2.v2" || e.moduleName!="ModuleEngines" ||
                        e.throttleLocked || !e.allowRestart || !e.allowShutdown) return null;
                    found=e;
                }
            }
            return found;
        }

        private string Live() => Bits(motor.EngineIgnited,motor.engineShutdown,motor.flameout);
        private void Reject(string reason) { if(conflict==null)conflict=reason; }
        private void Report(string phase)
        {
            SpentDecoupler.Trace($"engine phase={phase} vessel={id:N} part={flight} wire={wireId} remap={remap} local={localId} raw={raw??"-"} canonical={canonical??"-"} cache={cached} before={before??"-"} live={Live()} fields={updates} issue={conflict??"none"}");
        }

        // Diagnostic errors must not affect the split, eligibility, or pilot.
        internal static EngineWitness Start(Vessel upper,Vessel lower,string owner,long session,long revision,double split)
        {
            try
            {
                if (!SpentDecoupler.Tracing) return null;
                var m=Single(lower);
                if (m==null) { SpentDecoupler.Trace("engine skip unsupported"); return null; }
                var w=new EngineWitness {
                    upper=upper,lower=lower,id=lower.id,part=m.part,motor=m,
                    flight=m.part.flightID,localId=m.part.persistentId,writer=owner,
                    session=session,revision=revision,split=split,
                    cached=EngineHandoff.Cached(upper,m.part.flightID)
                };
                w.Report("split");
                return w;
            }
            catch (Exception) { return null; }
        }

        // Called after the complete raw UID / wire PID partition was checked.
        internal void Capture(ConfigNode[] nodes)
        {
            try
            {
                foreach (var p in nodes)
                {
                    foreach (var m in p.GetNodes("MODULE"))
                    {
                        string name=One(m,"name");
                        if (string.IsNullOrEmpty(name)) { Reject("raw.name"); return; }
                        if (name!="ModuleEngines" && name!="ModuleEnginesFX") continue;
                        if (raw!=null || name!="ModuleEngines" || One(p,"name")!=part.name ||
                            !uint.TryParse(One(p,"uid"),out var uid) || uid!=flight ||
                            !uint.TryParse(One(p,"persistentId"),out wireId) || wireId==0)
                        { Reject("raw.identity"); return; }
                        raw=Flags(m);
                        if (raw==null) { Reject("raw.flags"); return; }
                    }
                }
                if (raw==null) Reject("raw.missing");
            }
            catch (Exception) { Reject("raw.exception"); }
        }

        // CheckWire has already validated all identifiers and their remaps.
        internal void Accepted(ProtoVessel proto,double ut)
        {
            try
            {
                stamp=ut;
                foreach (var p in proto.protoPartSnapshots)
                foreach (var m in p.modules)
                {
                    if (m.moduleName!="ModuleEngines" && m.moduleName!="ModuleEnginesFX") continue;
                    if (m.moduleName!="ModuleEngines" || p.flightID!=flight || canonical!=null)
                    { Reject("proto.identity"); continue; }
                    canonical=Flags(m.moduleValues);
                    remap=p.persistentId;
                    if (canonical==null) Reject("proto.flags");
                }
                if (canonical==null || canonical!=raw) Reject("proto.mismatch");
                if (cached!="???" && raw!=null)
                    for (int i=0;i<3;i++) if(cached[i]!='?' && cached[i]!=raw[i]) Reject("cache.conflict");
                Report("child");
            }
            catch (Exception) { Reject("proto.exception"); }
        }

        // A late field does not carry an atomic snapshot of the three bits.
        // Record it as an ambiguity, never edit the accepted observation.
        internal static void Field(EngineWitness split,Vessel v,uint id,string module,string field,bool value)
        {
            var w=split??waiting;
            if (w==null || w.flight!=id || !ReferenceEquals(v,w.lower) ||
                (module!="ModuleEngines" && module!="ModuleEnginesFX")) return;
            int i=field=="EngineIgnited"?0:field=="engineShutdown"?1:field=="flameout"?2:-1;
            if (i<0) return;
            ++w.updates;
            if (module!="ModuleEngines" || w.raw==null || (w.raw[i]=='1')!=value) w.Reject("field.conflict");
        }

        private bool Identity(Vessel v) => v!=null && ReferenceEquals(v,lower) && v.id==id &&
            ReferenceEquals(v,FlightGlobals.FindVessel(id)) && v.loaded && !v.packed &&
            v.state!=Vessel.State.DEAD && v.situation==Vessel.Situations.FLYING &&
            part!=null && part.flightID==flight && part.persistentId==localId && part.vessel==v &&
            motor!=null && ReferenceEquals(Single(v),motor) && motor.part==part;

        internal void Taking(Vessel v)
        {
            try
            {
                if (!Identity(v) || !ReferenceEquals(upper,FlightGlobals.ActiveVessel) ||
                    !VesselCommon.IsSpectating || LockSystem.LockQuery.GetUpdateLockOwner(id)!=writer ||
                    LockSystem.LockQuery.ControlLockExists(id) || raw==null || canonical!=raw ||
                    !(stamp>=split && stamp<=Planetarium.GetUniversalTime()))
                    Reject("take.context");
                before=Live();
                Report("take");
                waiting=this;
            }
            catch (Exception) { waiting=null; }
        }

        internal static void Clear() => waiting=null;

        internal static void Poll()
        {
            var w=waiting;
            if (w==null) return;
            try
            {
                if (!ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Session!=w.session ||
                    ClockClient.Current.Rate!=1 || !HighLogic.LoadedSceneIsFlight ||
                    !ReferenceEquals(w.lower,FlightGlobals.ActiveVessel) || VesselCommon.IsSpectating ||
                    w.lower==null || w.lower.id!=w.id || w.lower.packed || !w.lower.loaded)
                    w.Reject("grant.context");
                var me=SettingsSystem.CurrentSettings.PlayerName;
                var owner=LockSystem.LockQuery.GetUpdateLockOwner(w.id);
                if ((!string.IsNullOrEmpty(owner) && owner!=me && owner!=w.writer) ||
                    (LockSystem.LockQuery.ControlLockExists(w.id) &&
                     !LockSystem.LockQuery.ControlLockBelongsToPlayer(w.id,me))) w.Reject("grant.owner");
            }
            catch (Exception) { w.Reject("grant.exception"); }
        }

        internal static void Grant(Vessel v)
        {
            var w=waiting;
            Clear();
            if (w==null) return;
            try
            {
                var me=SettingsSystem.CurrentSettings.PlayerName;
                if(!w.Identity(v) || !ReferenceEquals(v,FlightGlobals.ActiveVessel) ||
                    !FlightChannel.Own(w.id) || !LockSystem.LockQuery.ControlLockBelongsToPlayer(w.id,me) ||
                    !LockSystem.LockQuery.UpdateLockBelongsToPlayer(w.id,me)) w.Reject("grant.identity");
                if (ClockClient.Current.Revision!=w.revision) w.Reject("grant.revision");
                if (w.before!=w.Live()) w.Reject("grant.live-change");
                w.Report("grant");
            }
            catch (Exception) { /* Never interfere with a granted seat. */ }
        }
    }
}
