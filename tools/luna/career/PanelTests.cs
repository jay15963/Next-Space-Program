#if NSP_TEST_AGENCY
using System;
using System.Collections.Generic;
using System.Linq;
using LmpCommon.Message.Data;
using UnityEngine;
using W=Nsp.Career.CareerWire;

// Execute the real panel methods without loading Unity, resolving clicks by label.
namespace LmpCommon.Enums { enum ClientState { Running } }
namespace LmpCommon.Message.Data
{
    class ModMsgData { public string ModName=W.Channel; public byte[] Data;
        public int NumBytes; public bool Reliable=true, Relay=false; }
}
namespace UnityEngine
{
    static class Time { public static int frameCount=1; public static float realtimeSinceStartup=0; }
    static class Screen { public static int width=1280; }
    struct Rect { public float xMax; public Rect(float x,float y,float w,float h) { xMax=x+w; }
        public bool Contains(int p)=>true; }
    static class Event { public static class current { public static int mousePosition=1; } }
    static class GUI
    {
        public static readonly List<string> Seen=new List<string>();
        public static string Click;
        public static Queue<string> Fields=new Queue<string>();
        public static void Label(Rect r,string text)=>Seen.Add(text);
        public static bool Button(Rect r,string label) { Seen.Add(label); return Click==label; }
        public static string TextField(Rect r,string text,int max)=>Fields.Count>0 ? Fields.Dequeue() : text;
        public static void Box(Rect r,string t) { }
        public static void BeginGroup(Rect r) { }
        public static void EndGroup() { }
        public static void FocusControl(string t) { }
    }
}
namespace LmpClient.Nsp
{
    enum GameScenes { SPACECENTER }
    enum ControlTypes { KSC_FACILITIES }
    static class InputLockManager
    {
        public static bool Locked;
        public static void SetControlLock(ControlTypes t,string name)=>Locked=true;
        public static void RemoveControlLock(string name)=>Locked=false;
    }
    static class PauseMenu { public static bool exists=false, isOpen=false; }
    static class HighLogic { public static GameScenes LoadedScene=GameScenes.SPACECENTER; }
    static class MainSystem { public static LmpCommon.Enums.ClientState NetworkState=LmpCommon.Enums.ClientState.Running; }
    static class ClockClient
    {
        public static bool HasClock=true, Paused=false;
        public static class Current { public static long Session=11; }
    }
    static class FlightChannel
    {
        public static List<byte[]> Messages=new List<byte[]>();
        public static void Send(string id,byte[] data)
        {
            if (id!=W.Channel) throw new Exception("channel");
            Messages.Add(data);
        }
    }
    static class PanelTests
    {
        static void Check(bool b,string label) { if(!b) throw new Exception(label); }
        static void Draw(string click="",params string[] fields)
        {
            GUI.Click=click; GUI.Fields=new Queue<string>(fields); GUI.Seen.Clear();
            CareerClient.Tick(); CareerClient.Draw();
        }
        static void Receive(W msg)
        {
            var bytes=msg.Encode();
            Check(CareerClient.Receive(new ModMsgData { Data=bytes,NumBytes=bytes.Length }),"channel");
        }
        public static void Main()
        {
            var msgs=FlightChannel.Messages;
            Draw(); Check(GUI.Seen.Count==0,"sandbox");
            var balance=new W { Op=W.Balance, Session=11, Generation=Guid.NewGuid(), Agency="A", Funds=50, Science=5 };
            Receive(balance); Draw("Agência • Laboratório");
            const string review="Revisar transferência", confirm="Confirmar envio";
            Draw(review,"A","1","1"); Draw(confirm);
            Draw(review,"B","51","1"); Draw(confirm);
            Draw(review,"B","1","0,0000001"); Draw(confirm);
            Draw(review,"B","1,5","2,25");
            Check(msgs.Count==0,"invalid or premature debit");
            balance.Revision=1; Receive(balance); Draw(confirm);
            Check(msgs.Count==0,"stale confirmation");
            Draw(review,"B","1,5","2,25"); Draw(confirm);
            var first=msgs.Single(); var req=W.Read(first,first.Length);
            Check(req.Op==W.Transfer && req.Funds==1.5m && req.Science==2.25m && req.Revision==1 &&
                req.Agency=="B" && req.Generation==balance.Generation,"invalid draft");
            Time.realtimeSinceStartup=9;
            Draw("Sem confirmação • Repetir pedido");
            Check(msgs.Count==2 && msgs.Last().SequenceEqual(first),"retry changed intent");
            balance.Id=req.Id; balance.Op=W.Duplicate; balance.Funds=48.5m; balance.Science=2.75m;
            balance.Revision=2; Receive(balance); Draw();
            Check(GUI.Seen.Any(s=>s.Contains("48,5")) && GUI.Seen.Any(s=>s.Contains("confirmada")),"receipt");
            balance.Op=W.Balance; balance.Id=Guid.Empty; balance.Revision=1; balance.Funds=50; Receive(balance); Draw();
            Check(GUI.Seen.Any(s=>s.Contains("48,5")),"stale balance");
            ClockClient.Paused=true; Draw(); Check(!InputLockManager.Locked,"mouse held");
            ClockClient.Paused=false; ClockClient.Current.Session++; Receive(balance); Draw();
            Check(GUI.Seen.Count==0,"previous session");
            Console.WriteLine("PASS T06 agency panel with simulated GUI, decimal input, confirmation, retry, receipt and reset");
        }
    }
}
#endif
