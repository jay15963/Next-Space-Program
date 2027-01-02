using System;
using System.Linq;
using System.Collections.Generic;
class ModuleEnginesFX:ModuleEngines {}
namespace LmpClient.Extensions {
    static class EngineExtensions {
        internal static List<T> FindModulesImplementing<T>(this Part p)=>p.Modules.OfType<T>().ToList();
        internal static List<T> FindPartModulesImplementing<T>(this Vessel v)=>v.parts.SelectMany(p=>p.Modules).OfType<T>().ToList();
        internal static ProtoPartSnapshot GetProtoPart(this ProtoVessel v,uint id)=>v.protoPartSnapshots.SingleOrDefault(p=>p.flightID==id);
        internal static SnapshotModule FindProtoPartModuleInProtoPart(this ProtoPartSnapshot p,string name)=>p.modules.SingleOrDefault(m=>m.moduleName==name);
    }
}
namespace LmpClient.Nsp {
    static class PartMenu {
        internal static bool Observing=>true;
        internal static void RefreshButtons(Vessel v,uint id){}
    }
}
namespace LmpClient.Systems.VesselPartSyncFieldSys {
    class VesselPartSyncFieldSystem {
        public static VesselPartSyncFieldSystem Singleton=new VesselPartSyncFieldSystem();
        internal bool PartSyncSystemReady=>true;
        internal VesselPartSyncFieldSystem MessageSender=>this;
        internal void SendVesselPartSyncFieldBoolMsg(Vessel v,Part p,string module,string field,bool value){throw new Exception("unexpected send");}
    }
}
