using System;
using System.Collections.Generic;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using Server.Client;
using W = Nsp.Editor.WorkshopWire;

// Only the surroundings are mocked. No implementation of the protocol,
// client state transitions, host routing, merge or storage lives here.
namespace LmpCommon.Enums { public enum ClientState { Running, Disconnected } }
namespace LmpCommon.Message.Data
{
    public sealed class ModMsgData
    {
        public string ModName = W.Channel;
        public bool Reliable = true, Relay;
        public byte[] Data;
        public int NumBytes;
        internal ModMsgData(byte[] data) { Data=data; NumBytes=data.Length; }
    }
}
namespace LmpCommon.Message.Interface
{
    public sealed class IClientMessageBase
    {
        public bool Handled, VersionMismatch;
        public object Data;
    }
}
namespace Server.Client
{
    public sealed class ClientStructure
    {
        public bool Authenticated = true;
        public string PlayerName;
        internal readonly List<byte[]> Inbox = new List<byte[]>();
    }
}
namespace Server.Context { public static class ServerContext { public static string UniverseDirectory; } }
namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private readonly object gate=new object();
        private bool quickClosing=false;
        private object quick=null;
        private int returning=0;
        private readonly Clock clock=new Clock();
        private sealed class Clock { public bool Paused=false; }
        private readonly Dictionary<ClientStructure,Seat> seats=new Dictionary<ClientStructure,Seat>();
        private sealed partial class Seat
        {
            internal long Session;
            internal ClientStructure Connection;
            internal bool Linked=true, Leaving=false;
        }
        private void Log(string message) { if(message.Contains("failed")) throw new Exception(message); }
        internal void Add(ClientStructure peer,long session)
        {
            seats[peer]=new Seat{Connection=peer,Session=session};
        }
        internal void Receive(ClientStructure peer,byte[] packet)
        {
            var msg=new IClientMessageBase {Data=new ModMsgData(packet)};
            if (!WorkshopMessage(peer,msg) || !msg.Handled) throw new Exception("Host ignored client");
        }
        internal long Revision => workshop?.Revision ?? 0;
        internal string Craft => workshop?.Current;
        internal bool Editing(ClientStructure peer) => seats[peer].Editing;
        private void Deliver(ClientStructure peer,string channel,byte[] packet)
        {
            if (channel!=W.Channel) throw new Exception("Wrong server channel");
            peer.Inbox.Add(packet);
        }
    }
}

namespace HarmonyLib
{
    class HarmonyPatch : Attribute { public HarmonyPatch(Type t,string method,params Type[] args) {} }
    class HarmonyPrefix : Attribute {}
}
namespace UnityEngine
{
    public static class Debug { public static void LogWarning(string message) => throw new Exception(message); }
    public static class Screen { public const int width=1920, height=1080; }
    public class Rect
    {
        public float x,y;
        public Rect(float x,float y,float width,float height) {this.x=x;this.y=y;}
        public bool Contains(object point) => false;
    }
    public class Event { public static Event current=new Event(); public object mousePosition; }
    public static class GUI
    {
        public static void Box(Rect rect,string text) {}
        public static void Label(Rect rect,string text) {}
        public static bool Button(Rect rect,string text) => false;
    }
}
public enum ControlTypes { EDITOR_LOCK=15, EDITOR_EXIT=1, TIMEWARP=2, EDITOR_PAD_PICK_PLACE=4, EDITOR_PAD_PICK_COPY=8 }
public enum ScreenMessageStyle { UPPER_CENTER }
public class EditorLogic {}
public static class HighLogic { public static bool LoadedSceneIsEditor; }
public static class MainSystem { public static LmpCommon.Enums.ClientState NetworkState=LmpCommon.Enums.ClientState.Running; }
public static class InputLockManager
{
    internal static readonly HashSet<string> Locks=new HashSet<string>();
    public static void SetControlLock(ControlTypes flags,string id)
    {
        if ((flags & (ControlTypes.EDITOR_EXIT | ControlTypes.TIMEWARP))!=0)
            throw new Exception("Workshop intercepted exit or warp controls");
        Locks.Add(id);
    }
    public static void RemoveControlLock(string id) => Locks.Remove(id);
}
public static class LunaScreenMsg
{
    internal static int Conflicts;
    public static void PostScreenMessage(string message,float duration,ScreenMessageStyle style)
    {
        if (message.IndexOf("incompat", StringComparison.OrdinalIgnoreCase)>=0) Conflicts++;
    }
}

namespace LmpClient.Nsp
{
    internal static class OfflineClock { internal static double Now; }
    internal static class ClockClient
    {
        internal class Frame { internal long Session; internal int Rate=1; }
        internal static Frame Current=new Frame();
        internal static bool HasClock=true, Paused;
        internal static double SecondsSinceFrame;
        internal static void MenuWarp(int delta) {}
    }
    internal static class EditorAdapter
    {
        internal static string Craft="";
        internal static bool Busy, Applying=false;
        internal static bool Ready=>HighLogic.LoadedSceneIsEditor;
        internal static string Read()=>Busy || !Ready ? null : Craft;
        internal static bool Apply(string text)
        {
            if (Busy || !Ready) throw new Exception("Attempted to install while busy");
            Craft=text;
            return true;
        }
    }
    internal static class WorkshopPresence
    {
        internal static bool DragEnded=>false;
        internal static global::Nsp.Editor.WorkshopPointer Received;
        internal static void Receive(global::Nsp.Editor.WorkshopPointer p,double now)=>Received=p;
        internal static void Clear()=>Received=null;
        internal static void Release()=>Received=null;
        internal static void Tick(long session,long visit,long revision,double now) {}
        internal static void Draw() {}
    }
    internal static class FlightChannel
    {
        internal static readonly List<byte[]> Outbox=new List<byte[]>();
        internal static void Send(string channel,byte[] bytes)
        {
            if (channel!=W.Channel) throw new Exception("Wrong client channel");
            Outbox.Add(bytes);
        }
    }

    // Each simulated Unity process owns its own static fields.
    public static class Endpoint
    {
        private static long previous;
        private static int choice=1;
        public static void Room(int value) => choice=value;
        public static string Cursor()=>WorkshopPresence.Received?.Author;
        public static void Step(double delta,long session,bool inside,bool busy,bool paused,double age)
        {
            OfflineClock.Now+=delta;
            ClockClient.Current.Session=session;
            ClockClient.HasClock=session!=0;
            ClockClient.SecondsSinceFrame=age;
            ClockClient.Paused=paused;
            HighLogic.LoadedSceneIsEditor=inside;
            EditorAdapter.Busy=busy;
            WorkshopClient.Tick();
            if(inside && session!=previous && choice!=0)
            {
                WorkshopClient.Choose(choice>0);
                WorkshopClient.Tick();
            }
            previous=inside ? session : 0;
            WorkshopClient.Draw();
        }
        public static void Deliver(byte[] packet)
        {
            if (!WorkshopClient.Receive(new ModMsgData(packet))) throw new Exception("Client ignored channel");
        }
        public static byte[][] Drain()
        {
            var result=FlightChannel.Outbox.ToArray();
            FlightChannel.Outbox.Clear();
            return result;
        }
        public static string View()=>EditorAdapter.Craft;
        public static void Edit(string craft)=>EditorAdapter.Craft=craft;
        public static bool Locked()=>InputLockManager.Locks.Count!=0;
        public static int Conflicts()=>LunaScreenMsg.Conflicts;
        public static bool CanLeave(bool launch)=>WorkshopClient.CanLeave(launch);
    }
}
