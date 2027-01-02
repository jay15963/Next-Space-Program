using System;
using System.Collections.Generic;
using System.Linq;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using Server.Client;
using P=Nsp.Time.ManeuverWire;

// Only the KSP/Unity and Luna boundaries are stubbed. The tested controller,
// receiver, publisher, persistence and packet validation are production code.
namespace LmpCommon.Enums { public enum ClientState { Running } }
namespace LmpCommon.Message.Data
{
    public sealed class ModMsgData
    {
        public string ModName=P.Channel;
        public bool Reliable=true,Relay;
        public byte[] Data;
        public int NumBytes;
        public ModMsgData(byte[] bytes) { Data=bytes; NumBytes=bytes.Length; }
    }
}
namespace LmpCommon.Message.Interface
{
    public sealed class IClientMessageBase
    {
        public object Data;
        public bool VersionMismatch,Handled;
    }
}
namespace Server.Client
{
    public sealed class ClientStructure
    {
        public bool Authenticated=true;
        public string PlayerName;
        public List<byte[]> Queue=new List<byte[]>();
    }
}
namespace Server.Context { public static class ServerContext { public static string UniverseDirectory; } }
namespace Server.System
{
    public static class LockSystem
    {
        public static class LockQuery
        {
            public static string Name;
            public static Guid Id;
            public static bool ControlLockBelongsToPlayer(Guid id,string name) => name==Name && id==Id;
        }
    }
}
namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private sealed partial class Seat
        {
            internal long Session;
            internal ClientStructure Connection;
            internal bool Linked=true, Ready=true, Leaving=false, Interrupted=false;
            internal Guid ActiveVessel;
        }
        private readonly object gate=new object();
        private bool quickClosing=false;
        private object quick=null;
        private int returning=0;
        private sealed class Clock { public bool Paused=false; }
        private readonly Clock clock=new Clock();
        private readonly Dictionary<ClientStructure,Seat> seats=new Dictionary<ClientStructure,Seat>();
        private void Log(string message) { }
        private static void Deliver(ClientStructure client,string channel,byte[] packet)
        {
            if(channel!=P.Channel) throw new Exception("outgoing channel");
            client.Queue.Add(packet);
        }
        public void Init(ClientStructure c,long id,Guid ship)
        {
            seats[c]=new Seat { Session=id, ActiveVessel=ship, Connection=c };
        }
        public void Switch(ClientStructure c,Guid id) => seats[c].ActiveVessel=id;
        public void Reopen() => ResetManeuvers();
        internal P ReadPlanForTest(Guid id) => LoadPlan(id);
        internal void Send(ClientStructure c,byte[] data,bool relay=false)
        {
            var message=new IClientMessageBase{Data=new ModMsgData(data){Relay=relay}};
            if(!ManeuverMessage(c,message) || !message.Handled) throw new Exception("incoming channel");
        }
    }
}
namespace UnityEngine
{
    public static class Debug { public static void LogWarning(string message)=>throw new Exception(message); }
}
public static class LunaScreenMsg { public static void PostScreenMessage(string s,float t,ScreenMessageStyle p) { } }
public enum ScreenMessageStyle { UPPER_CENTER }
public static class MainSystem { public static LmpCommon.Enums.ClientState NetworkState=LmpCommon.Enums.ClientState.Running; }
public static class HighLogic { public static bool LoadedSceneIsFlight=true; }
public class CelestialBody { public int flightGlobalsIndex; }
public static class FlightGlobals
{
    public static bool ready=true;
    public static Vessel ActiveVessel;
    public static List<CelestialBody> Bodies=new List<CelestialBody>{
        new CelestialBody{flightGlobalsIndex=0},new CelestialBody{flightGlobalsIndex=1}};
}
public sealed class Vessel
{
    public enum State { ALIVE, DEAD }
    public State state;
    public bool loaded=true,isEVA,vesselSpawning;
    public Guid id;
    public PatchedConicSolver patchedConicSolver=new PatchedConicSolver();
}
public sealed class Orbit { public bool activePatch=true; }
public struct Vector3d
{
    public double x,y,z;
    public Vector3d(double a,double b,double c) { x=a; y=b; z=c; }
}
public class ManeuverNode
{
    public PatchedConicSolver solver;
    public double UT;
    public Vector3d DeltaV;
    public object attachedGizmo;
    public void DetachGizmo() { attachedGizmo=null; }
    public void RemoveSelf() { solver.maneuverNodes.Remove(this); }
}
public class PatchedConicSolver
{
    public int maxTotalPatches=12;
    private int patchLimit=3;
    public int Computations;
    public CelestialBody targetBody;
    public List<Orbit> patches=new List<Orbit>{new Orbit()};
    public List<ManeuverNode> maneuverNodes=new List<ManeuverNode>();
    public ManeuverNode AddManeuverNode(double ut)
    {
        var n=new ManeuverNode { solver=this,UT=ut };
        maneuverNodes.Add(n);
        return n;
    }
    public void UpdateFlightPlan()
    {
        ++Computations;
        maneuverNodes.Sort((a,b)=>a.UT.CompareTo(b.UT));
    }
    public int Limit { get=>patchLimit; set=>patchLimit=value; }
}
namespace LmpClient.Nsp
{
    internal static class OfflineClock { internal static double Now; }
    internal static class ClockClient
    {
        internal sealed class Frame { public long Session; }
        internal static Frame Current=new Frame();
        internal static bool HasClock=true,Paused=false;
        internal static double SecondsSinceFrame=0;
    }
    internal static class FlightChannel
    {
        internal static readonly List<byte[]> Queue=new List<byte[]>();
        internal static bool Owner;
        internal static bool Own(Guid id)=>Owner;
        internal static void Send(string channel,byte[] bytes)
        {
            if(channel!=P.Channel) throw new Exception("wrong channel");
            Queue.Add(bytes);
        }
    }
    public static class Endpoint
    {
        private static PatchedConicSolver Solver=>FlightGlobals.ActiveVessel.patchedConicSolver;
        public static void Enter(long session,Guid id)
        {
            FlightGlobals.ActiveVessel=new Vessel{id=id};
            ClockClient.Current.Session=session;
        }
        public static void Receive(byte[] bytes)
        {
            if(!ManeuverClient.Receive(new ModMsgData(bytes))) throw new Exception("receive");
        }
        public static byte[][] Tick(bool pilot)
        {
            OfflineClock.Now+=.12;
            FlightChannel.Owner=pilot;
            ManeuverClient.Tick();
            var packets=FlightChannel.Queue.ToArray();
            FlightChannel.Queue.Clear();
            return packets;
        }
        public static void Edit(double[] nodes)
        {
            Solver.maneuverNodes.Clear();
            for(int i=0;i<nodes.Length;i+=4)
                Solver.AddManeuverNode(nodes[i]).DeltaV=new Vector3d(nodes[i+1],nodes[i+2],nodes[i+3]);
            Solver.targetBody=nodes.Length>0?FlightGlobals.Bodies[1]:null;
            Solver.Limit=6;
        }
        public static double[] View()=>Solver.maneuverNodes.SelectMany(n=>new[]{n.UT,n.DeltaV.x,n.DeltaV.y,n.DeltaV.z}).ToArray();
        public static bool Projection()=>Solver.Computations>0 && Solver.Limit==6 && Solver.targetBody==FlightGlobals.Bodies[1];
        public static bool Ready()=>ManeuverClient.CanSnapshot(FlightGlobals.ActiveVessel);
    }
}
