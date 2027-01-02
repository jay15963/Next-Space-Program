// Compile with the actual CrewClient.cs and only framework references.
// Drive KSP event order and frames without loading Unity or starting Luna.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using LmpClient.Nsp;
using LmpClient.Systems.Lock;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;

internal static class CrewClientTests
{
    private static readonly List<string> Messages = new();
    internal static void Sent(string name) => Messages.Add(name);
    private static void Expect(params string[] expected)
    {
        if (!Messages.SequenceEqual(expected))
            throw new Exception("T05 client expected " + string.Join(",",expected) +
                " received " + string.Join(",",Messages));
        Messages.Clear();
    }

    private static void Transfer(Part from,Part to,ProtoCrewMember crew)
    {
        from.protoModuleCrew.Remove(crew);
        to.protoModuleCrew.Add(crew);
        GameEvents.onCrewTransferred.Fire(new() { from=from, to=to, host=crew });
        CrewClient.Modified(from.vessel);
        CrewClient.Modified(to.vessel);
        FlightGlobals.ActiveVessel = to.vessel;
    }

    public static void Main()
    {
        CrewClient.Enable();
        CrewClient.Enable();
        Vessel a = new Vessel("A"), b = new Vessel("B"), eva = new Vessel("E") { isEVA=true };
        Part seat = new Part(a), left = new Part(b), right = new Part(b), suit = new Part(eva);
        var crew = new ProtoCrewMember();
        seat.protoModuleCrew.Add(crew);
        FlightGlobals.ActiveVessel = a;
        Transfer(seat,suit,crew);
        MainSystem.Frame();
        Expect();
        // ForceSetActiveVessel clears ready until KSP completes the change of focus.
        suit.module.Ready = true;
        FlightGlobals.ready = false;
        MainSystem.Frame();
        Expect();
        FlightGlobals.ready = true;
        MainSystem.Frame();
        Expect("A Crew modified","E Kerbal EVA","roster");
        const string confirmed = "Kerbal boarded vessel";
        if (CrewClient.ProtectActive(eva.id,true,confirmed) ||
            !CrewClient.ProtectActive(eva.id,false,confirmed) ||
            !CrewClient.ProtectActive(eva.id,true,"Destroyed") ||
            CrewClient.ProtectActive(a.id,true,confirmed))
            throw new Exception("active EVA after handover");
        VesselCommon.IsSpectating = true;
        if (CrewClient.ProtectActive(eva.id,true,confirmed))
            throw new Exception("spectator kept the retired EVA");
        VesselCommon.IsSpectating = false;
        HighLogic.LoadedSceneIsFlight = false;
        if (CrewClient.ProtectActive(eva.id,true,"Destroyed"))
            throw new Exception("inactive scene incorrectly protects an EVA");
        HighLogic.LoadedSceneIsFlight = true;
        var kit = new ModuleInventoryPart { part=suit, kerbalReference=crew };
        GameEvents.onModuleInventorySlotChanged.Send(kit,0);
        GameEvents.onModuleInventorySlotChanged.Send(kit,0);
        GameEvents.onPartRepaired.Fire(left);
        GameEvents.onWheelRepaired.Fire(left);
        MainSystem.Frame();
        Expect("save inventory","roster","E EVA inventory","B EVA repair");
        LockSystem.LockQuery.Other = b.id;
        GameEvents.onPartRepair.Fire(left);
        MainSystem.Frame();
        Expect();
        LockSystem.LockQuery.Other = Guid.Empty;
        CrewClient.Board(eva.id,b);
        Expect();
        Transfer(suit,left,crew);
        if (!CrewClient.IsBoarding(eva) || CrewClient.IsBoarding(a)) throw new Exception("boarding guard");
        FlightGlobals.ready = false;
        CrewClient.Board(eva.id,b);
        CrewClient.Board(eva.id,b);
        FlightGlobals.ready = true;
        MainSystem.Frame();
        Expect("B Crew boarded","roster","Kerbal boarded vessel","unlock","kill");
        if (CrewClient.IsBoarding(eva)) throw new Exception("stale guard");
        if (!CrewClient.ProtectActive(b.id,true,confirmed))
            throw new Exception("a boarding packet may not remove a cabin");
        // Reject an attempted transfer in a different session, an unrelated
        // target, or by an observer even if the switch leaves ready false.
        var late = new Vessel("Late") { isEVA=true };
        var oldSeat = new Part(late);
        var target = new Vessel("Land");
        var cabin = new Part(target);
        var bob = new ProtoCrewMember { name="Bob" };
        for (int i=0; i<5; ++i)
        {
            oldSeat.protoModuleCrew.Add(bob);
            FlightGlobals.ActiveVessel=late;
            VesselCommon.IsSpectating=i==0;
            Transfer(oldSeat,cabin,bob);
            FlightGlobals.ready=false;
            if (i==1) ClockClient.Current.Session++;
            if (i==2) FlightGlobals.ActiveVessel=a;
            if (i==3) cabin.protoModuleCrew.Remove(bob);
            if (i==4) ClockClient.Paused=true;
            CrewClient.Board(late.id,target);
            cabin.protoModuleCrew.Clear();
            FlightGlobals.ready=true;
            ClockClient.Paused=false;
            VesselCommon.IsSpectating=false;
            MainSystem.Frame();
            Expect();
        }
        FlightGlobals.ActiveVessel=b;
        Transfer(left,right,crew);
        MainSystem.Frame();
        Expect("roster","B Crew modified");
        VesselCommon.IsSpectating = true;
        Transfer(right,left,crew);
        MainSystem.Frame();
        Expect();
        VesselCommon.IsSpectating = false;
        ClockClient.Paused = true;
        CrewClient.Modified(b);
        MainSystem.Frame();
        Expect();
        ClockClient.Paused = false;
        Transfer(left,suit,crew);
        ClockClient.Current.Session++;
        MainSystem.Frame();
        Expect();
        CrewClient.Disable();
        GameEvents.onPartRepaired.Fire(suit);
        MainSystem.Frame();
        Expect();
        Console.WriteLine("PASS T05 cliente com eventos simulados, troca de foco com ready=false, inventário, reparo, assento, bloqueio, pausa e sessão");
    }
}

class ProtoCrewMember
{
    public string name = "Ana Kerman";
    public void SaveInventory(ModuleInventoryPart module) => CrewClientTests.Sent("save inventory");
}
class Part
{
    public List<ProtoCrewMember> protoModuleCrew = new();
    public Vessel vessel;
    public KerbalEVA module;
    public Part(Vessel v) { vessel=v; v.parts.Add(this); module=new() { vessel=v }; }
    public T FindModuleImplementing<T>() where T:class => module as T;
}
class KerbalEVA { public bool Ready; public Vessel vessel; }
class ModuleInventoryPart { public Part part; public ProtoCrewMember kerbalReference; }
class Vessel
{
    public enum State { LIVE, DEAD }
    public State state = State.LIVE;
    public string name;
    public Guid id = Guid.NewGuid();
    public List<Part> parts = new();
    public bool loaded=true, isEVA, packed=false;
    public Vessel(string label) { name=label; }
    public List<ProtoCrewMember> GetVesselCrew() => parts.SelectMany(p=>p.protoModuleCrew).ToList();
}
class Event<T>
{
    private event Action<T> callback;
    public void Add(Action<T> fn)
    {
        if (fn.Target == null) throw new Exception("Retooled requires an event owner");
        callback+=fn;
    }
    public void Remove(Action<T> fn) => callback-=fn;
    public void Fire(T data) => callback?.Invoke(data);
}
class InventoryEvent
{
    private event Action<ModuleInventoryPart,int> callback;
    public void Add(Action<ModuleInventoryPart,int> fn)
    {
        if (fn.Target == null) throw new Exception("Retooled requires an inventory listener");
        callback+=fn;
    }
    public void Remove(Action<ModuleInventoryPart,int> fn) => callback-=fn;
    public void Send(ModuleInventoryPart part,int slot) => callback?.Invoke(part,slot);
}
static class GameEvents
{
    public class HostedFromToAction<T,U> { public T host; public U from,to; }
    public static Event<HostedFromToAction<ProtoCrewMember,Part>> onCrewTransferred = new();
    public static InventoryEvent onModuleInventorySlotChanged = new();
    public static Event<Part> onPartRepair = new(), onPartRepaired = new(), onWheelRepaired = new();
}
namespace UnityEngine { static class Time { public static int frameCount = 1; } }
static class HighLogic { public static bool LoadedSceneIsFlight = true; }
static class FlightGlobals { public static bool ready = true; public static Vessel ActiveVessel; }
namespace LmpCommon.Enums { enum ClientState { Running } }
class MainSystem
{
    public static ClientState NetworkState = ClientState.Running;
    public static MainSystem Singleton = new();
    private static List<IEnumerator> jobs = new();
    public void StartCoroutine(IEnumerator job) { if (job.MoveNext()) jobs.Add(job); }
    public static void Frame()
    {
        UnityEngine.Time.frameCount++;
        foreach (var job in jobs.ToArray()) if (!job.MoveNext()) jobs.Remove(job);
    }
}
class ClockClient
{
    public static bool Paused, HasClock=true;
    public static ClockClient Current = new();
    public long Session=1;
}
namespace LmpClient.VesselUtilities { static class VesselCommon { public static bool IsSpectating; } }
namespace LmpClient.Systems.SettingsSys
{
    class SettingsSystem { public static SettingsSystem CurrentSettings = new(); public string PlayerName="local"; }
}
namespace LmpClient.Systems.Lock
{
    class LockSystem
    {
        public static LockSystem Singleton = new(), LockQuery = new();
        public Guid Other;
        public bool ControlLockExists(Guid id) => id == Other;
        public bool ControlLockBelongsToPlayer(Guid id,string name) => id == FlightGlobals.ActiveVessel.id && id != Other;
        public bool UpdateLockBelongsToPlayer(Guid id,string name) => true;
        public void ReleaseAllVesselLocks(string[] names,Guid id)
        {
            if (names != null || id == FlightGlobals.ActiveVessel.id)
                throw new Exception("boarding unlocked the destination crew or vessel");
            CrewClientTests.Sent("unlock");
        }
    }
}
namespace LmpClient.Systems.KerbalSys
{
    class KerbalSystem
    {
        public static KerbalSystem Singleton = new();
        public KerbalSystem MessageSender => this;
        public void SendKerbal(ProtoCrewMember member) => CrewClientTests.Sent("roster");
    }
}
namespace LmpClient.Systems.VesselProtoSys
{
    class VesselProtoSystem
    {
        public static VesselProtoSystem Singleton = new();
        public VesselProtoSystem MessageSender => this;
        public void SendVesselMessage(Vessel v,bool force,string reason) => CrewClientTests.Sent(v.name+" "+reason);
    }
}
namespace LmpClient.Systems.VesselRemoveSys
{
    class VesselRemoveSystem
    {
        public static VesselRemoveSystem Singleton = new();
        public VesselRemoveSystem MessageSender => this;
        public void SendVesselRemove(Guid id,bool permanent,string reason) => CrewClientTests.Sent(reason);
        public void KillVessel(Guid id,bool local,string reason) => CrewClientTests.Sent("kill");
    }
}
