using System;
using System.Collections.Generic;

namespace Nsp.Time
{
    internal static class Wire
    {
        internal sealed class Frame
        {
            internal long Incident;
            internal int Rate=1, Players=2;
        }
    }
}

public static class HighLogic { public static bool LoadedSceneIsFlight=true; }
public static class FlightGlobals { public static bool ready=true; public static Vessel ActiveVessel; }
public sealed class Vessel
{
    public Guid id=Guid.NewGuid();
    public bool isEVA, packed, loaded=true;
    public List<Part> parts=new List<Part>();
    public Vessel ctrlState => this;
    public float mainThrottle;
}
public sealed class Part { public Vessel vessel; public uint flightID; }
public sealed class UIPartActionButton { public Part Part; public bool IsModule; }
public class PartModule { public Part part; }
public sealed class BaseEvent { public string name; }
public sealed class ModuleDockingNode : PartModule { public BaseEvent evtSetAsTarget, evtUnsetTarget; }
public sealed class UIPartActionFieldItem { public Part Part; }
public sealed class UIPartActionController
{
    internal static UIPartActionController Instance=new UIPartActionController();
    internal bool displayDirty;
    internal UIPartActionController ItemListGet(Part part) => this;
}
namespace HarmonyLib
{
    internal class HarmonyPatch : Attribute { public HarmonyPatch(Type t,string name){} }
    internal class HarmonyPrefix : Attribute {}
}

namespace LmpClient.VesselUtilities
{
    internal static class VesselCommon { internal static bool IsSpectating; }
}
namespace LmpClient.Systems.SettingsSys
{
    internal sealed class SettingsSystem
    {
        internal static SettingsSystem CurrentSettings = new SettingsSystem();
        internal string PlayerName="pilot";
    }
}
namespace LmpClient.Systems.Lock
{
    internal class LockSystem
    {
        internal static LockSystem LockQuery=new LockSystem();
        internal Dictionary<Guid,string> Owners=new Dictionary<Guid,string>();
        internal string GetControlLockOwner(Guid id) => Owners.TryGetValue(id,out var name) ? name : null;
        internal bool ControlLockExists(Guid id) => Owners.ContainsKey(id);
    }
}

namespace LmpClient.Nsp
{
    internal static class ClockClient
    {
        internal static bool Active=true,HasClock=true,Paused;
        private static double Now => 1;
        //RESOURCE-GUARD
    }
    internal static class FlightChannel
    {
        internal static bool Own(Guid id) => !VesselUtilities.VesselCommon.IsSpectating &&
            Systems.Lock.LockSystem.LockQuery.GetControlLockOwner(id)==Systems.SettingsSys.SettingsSystem.CurrentSettings.PlayerName;
    }
    internal static class EngineHandoff
    {
        internal static int Calls;
        internal static void Refresh(Vessel v,int crew,double now) { ++Calls; }
    }
}
