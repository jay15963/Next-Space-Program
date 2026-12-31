// Extra fixture only for the actual Luna VesselUpdate source, compiled in memory.
using System;
using System.Collections.Generic;
using LmpClient.Systems.Lock;
using LmpClient.Systems.VesselUpdateSys;

class Vec { public float x,y,z; }
enum VesselType { Probe }
enum KSPActionGroup { SAS=1 }
class Groups
{
    public bool[] groups=new bool[17];
    public bool this[KSPActionGroup key]=>false;
    public void ToggleGroup(KSPActionGroup key) { throw new Exception("unexpected action group"); }
}
class OrbitDriver
{
    public enum UpdateMode { IDLE,UPDATE }
    public UpdateMode updateMode=UpdateMode.IDLE;
    public void SetOrbitMode(UpdateMode m)=>updateMode=m;
    public static implicit operator bool(OrbitDriver d)=>d!=null;
}
partial class Vessel
{
    public string vesselName, landedAt, displaylandedAt;
    public VesselType vesselType;
    public double distanceTraveled,missionTime,launchTime,lastUT;
    public bool Landed,Splashed,isPersistent;
    public uint referenceTransformId;
    public Vec localCoM=new Vec();
    public Groups ActionGroups=new Groups();
    public OrbitDriver orbitDriver=new OrbitDriver();
    public static implicit operator bool(Vessel v)=>v!=null;
    public void SetAutoClean(string reason) { }
}
partial class ProtoVessel
{
    public string vesselName,landedAt,displaylandedAt,autoCleanReason;
    public VesselType vesselType;
    public Vessel.Situations situation;
    public double distanceTraveled,missionTime,launchTime,lastUT;
    public bool landed,splashed,persistent,autoClean,wasControllable;
    public uint refTransform;
    public int stage;
    public Vec CoM=new Vec();
}
namespace KSP.UI.Screens
{
    static class StageManager
    {
        internal static int calls;
        internal static void RecalculateVesselStaging(Vessel v){++calls;}
    }
}
namespace LmpClient.VesselUtilities
{
    static partial class VesselCommon
    {
        internal static bool DoVesselChecks(Guid id)=>!LockSystem.LockQuery.ControlLockBelongsToPlayer(id,"B")
            && LockSystem.LockQuery.GetUpdateLockOwner(id)!="B";
    }
}
namespace LmpClient.Systems.TimeSync
{
    static class TimeSyncSystem { public static double UniversalTime=>Planetarium.ut; }
}
namespace LmpClient.Systems.VesselUpdateSys
{
    class VesselUpdateQueue : Queue<VesselUpdate>
    {
        public int recycled;
        internal void Recycle(VesselUpdate value){ ++recycled; }
    }
    class VesselUpdateSystem
    {
        public static VesselUpdateSystem Singleton=new VesselUpdateSystem();
        public bool VesselUpdateSystemReady=true;
        public Dictionary<Guid,VesselUpdateQueue> VesselUpdates=new Dictionary<Guid,VesselUpdateQueue>();
        public VesselUpdateSystem MessageSender=>this;
        public void SendVesselUpdate(Vessel v){throw new Exception("unexpected transmission");}
    }
}
namespace LmpClient.Nsp
{
    static class FarSurface
    {
        public static void Reset(){}
        public static void Protect(VesselUpdate u){}
    }
}
