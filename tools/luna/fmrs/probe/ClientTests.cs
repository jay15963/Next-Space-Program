#if NSP_TEST_FMRS_CLIENT
using System;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using LmpCommon.Message.Data;
using L = global::Nsp.Time.LandingWire;
using LmpCommon.Message.Interface;
using F = global::Nsp.Time.FmrsWire;
using C = LmpClient.Nsp.FmrsClient;

namespace LmpCommon.Enums { enum ClientState { Disconnected, Connected, Running } }
namespace LmpCommon.Message.Interface
{
    interface IMessageData {}
    class IServerMessageBase { public IMessageData Data; }
}
namespace LmpClient.Extensions {}
namespace LmpCommon.Message.Data
{
    class ModMsgData : IMessageData { public string ModName; public byte[] Data; public int NumBytes; public bool Reliable, Relay; }
}
namespace LmpClient.Systems.SettingsSys
{
    static class SettingsSystem { internal static class CurrentSettings { internal static string PlayerName="PilotoA"; } }
}
namespace LmpClient.Nsp
{
    static class MainSystem { public static ClientState NetworkState; }
    enum ScreenMessageStyle { UPPER_CENTER }
    static class LunaScreenMsg
    {
        public static string Last;
        public static void PostScreenMessage(string text, float delay, ScreenMessageStyle style) => Last=text;
    }
    static class ClockClient
    {
        public static bool HasClock=true, Warping=false;
        public static double SecondsSinceFrame=0;
        public static class Current { public static long Session=77; public static int Players=1, Rate=1; }
    }
    sealed class SoloWorld : IFmrsFork
    {
        public static readonly SoloWorld Instance=new SoloWorld();
        public SoloWorld Landed=>this;
        public SoloWorld CreateCopy()=>this;
        public string name;
        public byte[] Serialize()=>System.Text.Encoding.UTF8.GetBytes("stage result");
        public void Clear(){}
        public bool TryIsolate(long s,long t,Guid id)=>false;
        public bool TryReconcile(long s,long t)=>false;
    }
    static class FmrsHooks
    {
        public static Guid Selected=Guid.NewGuid();
        public static bool Ready=true, Installed=true, Recovering=false;
        public static void Initialize() {}
        public static void Tick() {}
    }
    static class FlightGlobals
    {
        public static bool ready=true;
        public class Vessel { public Guid id=Guid.NewGuid(); }
        public static Vessel ActiveVessel=new Vessel();
    }
    static class FlightChannel
    {
        public static bool Owned=true;
        public static bool Own(Guid id) => Owned && id==FlightGlobals.ActiveVessel.id;
        public static byte Last;
        public static long Session, Token;
        public static int Count;
        public static L Stage;
        public static void Send(string name, byte[] bytes)
        {
            if (name==L.Channel)
            {
                Stage=L.Read(bytes,bytes.Length);
                if (Stage==null || Stage.Session!=Session || Stage.Token!=Token ||
                    Stage.Primary!=FlightGlobals.ActiveVessel.id || Stage.Booster!=FmrsHooks.Selected)
                    throw new Exception("invalid outbound stage");
                return;
            }
            if (name!=F.Channel || !F.TryRead(bytes,bytes.Length,out Last,out Session,out Token))
                throw new Exception("bad outbound frame");
            Count++;
        }
    }

    sealed class ClientTests : IFmrsFork
    {
        private string mode;
        private int jumps, reconciles;
        private long session, token;
        public bool TryIsolate(long s,long t,Guid primary)
        {
            if (!C.Isolated || s!=FlightChannel.Session || t!=FlightChannel.Token ||
                primary!=FlightGlobals.ActiveVessel.id) return false;
            session=s; token=t; jumps++;
            if (mode=="isolate-throw") throw new InvalidOperationException();
            return mode!="decline";
        }
        public bool TryReconcile(long s,long t)
        {
            if (!C.Isolated || session!=s || token!=t) return false;
            reconciles++;
            if (mode=="reconcile-throw") throw new InvalidOperationException();
            return mode!="reconcile-false";
        }
        private static void Check(bool ok,string reason)
        {
            if (!ok) throw new Exception(reason);
        }
        private static void Reply(byte op,long offset=0,bool relay=false)
        {
            byte[] bytes=F.Encode(op,FlightChannel.Session,FlightChannel.Token+offset);
            Check(C.Receive(new ModMsgData{ModName=F.Channel,Data=bytes,NumBytes=bytes.Length,
                Reliable=true,Relay=relay}),"channel ignored");
        }
        private static void StageReply(byte op,long offset=0)
        {
            var bytes=new L { Op=op,Session=FlightChannel.Session,Token=FlightChannel.Token+offset,
                Primary=FlightGlobals.ActiveVessel.id,Booster=FmrsHooks.Selected }.Encode();
            var data=new ModMsgData { ModName=L.Channel,Data=bytes,NumBytes=bytes.Length,Reliable=true };
            Check(C.Intercept(new IServerMessageBase { Data=data }),"dedicated receiver");
            C.Tick();
        }
        private static void Grant()
        {
            int count=FlightChannel.Count;
            C.Request();
            Check(FlightChannel.Count==count+1 && FlightChannel.Last==F.Reserve &&
                FlightChannel.Session==ClockClient.Current.Session && !C.Allowed,"reserve");
            Reply(F.Active);
            Reply(F.Reserved,1);
            Reply(F.Reserved,0,true);
            Check(FlightChannel.Count==count+1 && !C.Allowed,"stale, relayed or premature grant");
            Reply(F.Reserved);
            Check(FlightChannel.Last==F.Start && !C.Allowed,"start");
            Reply(F.Active);
            Check(!C.Allowed && FlightChannel.Stage.Op==L.Check,"missing stage check");
            StageReply(L.Eligible,1);
            Check(!C.Allowed,"mismatched ticket");
            StageReply(L.Eligible);
            Check(C.Allowed && !C.Isolated,"grant");
        }
        private static void Run(string mode)
        {
            MainSystem.NetworkState=ClientState.Running;
            C.Request();
            Check(!C.CanRequest && !C.Allowed && !C.BeginIsolation() && FlightChannel.Count==0,"missing backend");
            MainSystem.NetworkState=ClientState.Disconnected;
            var fork=new ClientTests { mode=mode };
            C.Attach(fork);
            MainSystem.NetworkState=ClientState.Running;
            if (mode=="normal")
            {
                ClockClient.Current.Players=2;
                C.Request();
                Check(!C.CanRequest && !C.BeginIsolation() && FlightChannel.Count==0,"two players");
                ClockClient.Current.Players=1;
                SettingsSystem.CurrentSettings.PlayerName="PilotoB";
                Check(!C.CanRequest,"guest alone");
                SettingsSystem.CurrentSettings.PlayerName="PilotoA";
                C.Request();
                Reply(F.Refused);
                Check(FlightChannel.Last==F.Release && !C.Allowed,"refused");
                Grant();
                ClockClient.Current.Players=2;
                C.Tick();
                Check(!C.BeginIsolation() && FlightChannel.Last==F.Release && fork.jumps==0,"cancellation");
                ClockClient.Current.Players=1;
                Grant();
                FlightChannel.Owned=false;
                Check(!C.BeginIsolation() && FlightChannel.Last==F.Release && fork.jumps==0,"lost ownership");
                FlightChannel.Owned=true;
                Grant();
                fork.mode="decline";
                Check(!C.BeginIsolation() && !C.Isolated && FlightChannel.Last==F.Release,"fork refused");
                fork.mode=mode;
                Grant();
                int count=FlightChannel.Count;
                ClockClient.Current.Session++;
                C.Tick();
                Reply(F.Active);
                Check(!C.Allowed && FlightChannel.Count==count && C.ConnectionReady(),"fresh session before jump");
            }
            Grant();
            bool flew=C.BeginIsolation();
            Check(flew==(mode!="isolate-throw") && C.Isolated && !C.ConnectionReady(),"isolation");
            if (flew) Check(FlightChannel.Stage.Op==L.Freeze && C.Block(new ModMsgData()) &&
                !C.Block(new ModMsgData{ModName=L.Channel,Reliable=true}) &&
                C.Intercept(new IServerMessageBase { Data=new ModMsgData() }),"historical traffic escaped");
            if (mode=="disconnected")
            {
                MainSystem.NetworkState=ClientState.Disconnected;
                C.Tick();
                ClockClient.Current.Session++;
                MainSystem.NetworkState=ClientState.Running;
            }
            C.Finish();
            C.Finish();
            C.Tick();
            Check(fork.reconciles==((mode=="isolate-throw" || mode=="disconnected") ? 0 : 1),"reconcile count");
            if (mode=="normal" || mode=="denied")
            {
                Check(C.Isolated && FlightChannel.Stage.Op==L.Land && FlightChannel.Stage.Vessel=="stage result",
                    "premature release");
                StageReply(L.Committed,1);
                Check(C.Isolated,"stale confirmation");
                StageReply(mode=="normal"?L.Committed:L.Denied);
            }
            if (mode=="normal")
                Check(!C.Isolated && C.ConnectionReady() && FlightChannel.Last==F.Release &&
                    LunaScreenMsg.Last.Contains("confirmado") && !C.Block(new ModMsgData()),"successful return");
            else
                Check(C.Isolated && !C.Allowed && !C.ConnectionReady() && FlightChannel.Last==F.Start &&
                    LunaScreenMsg.Last.Contains("sem confirmação"),"unsafe return");
        }
        public static int Main(string[] args)
        {
            try { Run(args[0]); Console.WriteLine("PASS T11 client "+args[0]); return 0; }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
#endif
