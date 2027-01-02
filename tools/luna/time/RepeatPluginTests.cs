// Standalone read-only callback harness. Compile against ClockPlugin, UniverseClock,
// Wire, FlightWire and FlightHost with the in-memory doubles below.
// No game, Luna runtime or network resources are started.
using System;
using System.Collections.Generic;
using System.Linq;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Context;
using Server.System;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private void RouteFx(ClientStructure c, ModMsgData m) { }

        private static void Require(bool pass, string why)
        {
            if (!pass) throw new InvalidOperationException(why);
        }

        private static ClientStructure Pilot(string name) => new ClientStructure {
            Endpoint = name, PlayerName = name, UniqueIdentifier = "identity-" + name
        };

        private void Send(ClientStructure client, long seq, long revision, int reason, Guid vesselId)
        {
            var cmd = new Wire.Command { Session=seats[client].Session, Seq=seq, Rate=reason==0?0:1, Revision=revision,
                Warning=reason==Wire.Resume?Math.Max(1,warning):reason==0?warning:0,
                Alarm=double.PositiveInfinity, Reason=reason, Vessel=vesselId };
            OnMessageReceived(client,new TestMessage(Wire.Channel,cmd.Encode()));
        }

        private void RejectLegacyControls(ClientStructure observer)
        {
            var sent = seats.Values.Sum(s => s.Connection.Received.Count);
            var before = seats[observer].Ack;
            foreach (string channel in new[] { "NSP.Keys.1", "NSP.Part.1" })
            foreach (bool relay in new[] { false, true })
            {
                var packet = new TestMessage(channel,new byte[68]);
                ((ModMsgData)packet.Data).Relay = relay;
                OnMessageReceived(observer,packet);
                Require(packet.Handled, "legacy command left for Luna to relay");
            }
            Require(before == seats[observer].Ack && sent == seats.Values.Sum(s => s.Connection.Received.Count),
                "legacy flight controls changed the clock or triggered a delivery");
        }

        private void CheckPresence(ClientStructure viewer, ClientStructure pilot, long incident)
        {
            var seat = seats[pilot];
            var start = seat.LastSeen;
            bool Banner(double dt)
            {
                Publish(start+dt);
                var msg = viewer.Received.Last(m => m.ModName == Wire.Channel);
                return Wire.Frame.Parse(msg.Data,msg.NumBytes).Losses.Single().Returned;
            }
            pilot.LastReceiveTime = ServerContext.ServerClock.ElapsedMilliseconds;
            Require(!Banner(0), "transport alone admitted a new guest");
            Send(pilot,1,incident,0,Guid.Empty);
            start=seat.LastSeen;
            Require(Banner(0), "first clock heartbeat not visible");
            Require(Banner(2.5) && !Ready(start+2.5), "scene load confused presence and readiness");
            Require(seat.LastSeen==start && seat.Deadline==start+8, "presence moved the deadline");
            Require(!Banner(8), "transport alone kept a stalled guest alive");
            pilot.LastReceiveTime -= 2000;
            Require(!Banner(2.5), "stale transport shown as present");
            pilot.LastReceiveTime = ServerContext.ServerClock.ElapsedMilliseconds;
            Send(pilot,2,incident,0,vessel);
            start=seat.LastSeen;
            Require(Banner(.25) && !Banner(2.5) && seat.ActiveVessel==Guid.Empty,
                "extra grace or live flight change after a paused vessel report");
            seat.Leaving=true;
            Require(!Banner(.25), "leaving guest still shown as present");
            seat.Leaving=false;
        }

        private static void SharedClock(string folder)
        {
            var h = new ClockPlugin { clock = new UniverseClock(System.IO.Path.Combine(folder, "shared"),100,Now) };
            var a = Pilot("Host");
            var b = Pilot("Guest");
            var ship = Guid.NewGuid();
            h.OnClientAuthenticated(a);
            h.OnClientAuthenticated(b);
            LockSystem.LockQuery.Owners[ship] = a.PlayerName;
            void Request(ClientStructure client, Guid vesselId, int rate, int reason = 0, bool air = false,
                         double alarm = double.PositiveInfinity)
            {
                var s = h.seats[client];
                var cmd = new Wire.Command { Session=s.Session, Seq=s.Ack+1, Rate=rate, Revision=h.clock.Revision,
                    Reason=reason, Alarm=alarm, InAtmosphere=air, Vessel=vesselId };
                h.OnMessageReceived(client,new TestMessage(Wire.Channel,cmd.Encode()));
                Require(s.Ack == cmd.Seq, "clock request not acknowledged");
            }
            Request(a,ship,0,air:true);
            Request(b,ship,0);
            Request(b,ship,4);
            Require(h.clock.Rate == 4, "spectator cannot request physics warp");
            Request(b,ship,5);
            Require(h.clock.Rate == 4, "spectator exceeded pilot's atmospheric limit");
            Request(a,ship,1);
            Require(h.clock.Rate == 1, "pilot cannot stop spectator");
            Request(a,ship,50);
            Require(h.clock.Rate == 50, "pilot cannot accelerate");
            Request(b,ship,1);
            Require(h.clock.Rate == 1 && LockSystem.LockQuery.Owners[ship] == a.PlayerName,
                "guest cannot stop warp without taking controls");
            Request(b,ship,1,5);
            Request(a,Guid.Empty,10);
            Require(h.clock.Rate == 1, "loading guest marked ready");
            Request(b,Guid.Empty,0);
            Request(a,Guid.Empty,10);
            Require(h.clock.Rate == 10, "ready editor blocked KSC");
            Request(b,Guid.Empty,1);
            Require(h.clock.Rate == 1, "editor cannot stop KSC");
            Request(b,Guid.Empty,100);
            Require(h.clock.Rate == 100, "guest in editor cannot accelerate");
            Request(a,Guid.Empty,1);
            Require(h.clock.Rate == 1, "KSC cannot stop editor");
            Request(a,Guid.Empty,50);
            Request(b,Guid.Empty,1,1);
            Require(h.clock.Rate == 1, "guest alarm did not stop warp");
            double alarm = h.clock.Ut + 100;
            Request(b,Guid.Empty,0,alarm:alarm);
            Request(a,Guid.Empty,10);
            Require(h.clock.Rate == 10 && h.clock.NextAlarmUt == alarm, "editor alarm missing");
            h.clock.Tick(Now + 11);
            Require(h.clock.Rate == 1 && h.clock.LastStopUt == alarm, "missed editor alarm deadline");
            LockSystem.LockQuery.Owners.Remove(ship);
            Console.WriteLine("PASS shared warp through plugin: spectator, atmosphere, KSC/editor, loading, 1x and guest alarms");
        }

        public static int Main(string[] args)
        {
            SharedClock(args[0]);
            var h = new ClockPlugin { clock = new UniverseClock(args[0],100,Now) };
            var a = Pilot("A");
            var b = Pilot("B");
            var c = Pilot("C");
            Guid vesselId = Guid.NewGuid(), other = Guid.NewGuid();
            h.OnClientAuthenticated(a);
            h.OnClientAuthenticated(b);
            h.OnClientAuthenticated(c);
            h.Send(a,1,h.clock.Revision,0,vesselId);
            h.Send(c,1,h.clock.Revision,0,other);
            LockSystem.LockQuery.Owners[vesselId] = "B";
            LockSystem.LockQuery.Owners[other] = "C";
            h.Send(b,1,h.clock.Revision,0,vesselId);
            var source = new FuelState {
                Session=h.seats[b].Session, Seq=42, Ut=h.clock.Ut, Revision=h.clock.Revision,
                Vessel=vesselId, Tanks=new[] {
                    new FuelState.Tank{ Part=42, Name="ElectricCharge", Capacity=10, Amount=9.9123 }
                },
                Landing=new LandingState { Body=1, EnginePart=10, Ignited=true, Throttle=.58,
                    Alt=578, ComAlt=572, Hagl=513, Velocity=new[] { 0d,-129d,0d },
                    Rotation=new[] {0d,0d,0d,1d}, Angular=new double[3] }
            };
            h.RejectLegacyControls(a);
            source.Session=h.seats[a].Session;
            h.OnMessageReceived(a,new TestMessage(FuelState.Channel,source.Encode()));
            Require(h.seats[a].Fuel==null, "spectator wrote fuel");
            source.Session=h.seats[b].Session;
            h.OnMessageReceived(b,new TestMessage(FuelState.Channel,source.Encode()));
            Require(h.seats[b].Fuel?.Vessel==vesselId, "owner could not publish fuel");
            Console.WriteLine("PASS observer cannot relay keys, PAW or write fuel, owner can publish");
            h.OnClientDisconnect(b);
            var checkpoint = h.frozen;
            long first = h.clock.EmergencyId;
            double stop=h.clock.Ut;
            Require(first>0 && checkpoint?.Transfer==first, "no checkpoint");
            LockSystem.LockQuery.Owners.Remove(vesselId);
            for(int i=0; i<2; ++i)
            {
                var current = Pilot("B");
                h.OnClientAuthenticated(current);
                Require(!current.Received.Any(x=>x.ModName==Wire.Recovery.Channel),"data before handshake");
                if (i==0) h.CheckPresence(a,current,first);
                else h.Send(current,1,h.clock.Revision,0,Guid.Empty);
                var got=current.Received.Single(x=>x.ModName==Wire.Recovery.Channel);
                var recovery=Wire.Recovery.Parse(got.Data,got.NumBytes);
                Require(recovery.Session==h.seats[current].Session &&
                    recovery.State.Encode().SequenceEqual(checkpoint.Encode()),"checkpoint bytes changed");
                h.OnClientDisconnect(b); // late callback, same endpoint, previous client
                Require(h.seats.Count==3 && h.clock.EmergencyId==first,"stale client evicted replacement");
                if(i==1) LockSystem.LockQuery.Owners[vesselId]="B";
                h.OnClientDisconnect(current);
                Require(h.clock.Ut==stop && h.clock.EmergencyId==first && h.frozen==checkpoint,
                    "same pilot dropped again, lost pause");
                b=current;
            }
            h.OnClientDisconnect(c);
            long second=h.clock.EmergencyId;
            Require(second>first && h.vessel==other && h.frozen==null, "wrong vessel retained");
            h.Send(a,2,first,Wire.Resume,Guid.Empty);
            Require(h.clock.EmergencyId==second,"old resume cleared new incident");
            h.Send(a,3,second,Wire.Resume,Guid.Empty);
            Require(!h.clock.Paused,"current resume failed");
            Console.WriteLine("PASS actual plugin callbacks with fake transports, checkpoint bytes, lock release, repeated loss, new loss and old resume");
            return 0;
        }
    }
    internal static class FxSample { internal const string Channel = "Fx"; }
}

namespace LmpCommon.Message.Data
{
    public class ModMsgData
    {
        public string ModName;
        public bool Reliable, Relay;
        public byte[] Data;
        public int NumBytes;
    }
}
namespace LmpCommon.Message.Data.Warp
{
    public class WarpNewSubspaceMsgData {}
    public class WarpChangeSubspaceMsgData { public int Subspace; }
}
namespace LmpCommon.Message.Interface
{
    public interface IClientMessageBase
    {
        object Data {get;}
        bool VersionMismatch {get;}
        bool Handled {get;set;}
    }
    public sealed class TestMessage : IClientMessageBase
    {
        public object Data {get;}
        public bool VersionMismatch => false;
        public bool Handled {get;set;}
        public TestMessage(string channel, byte[] data)
        {
            Data = new ModMsgData { ModName=channel, Reliable=true, Data=data, NumBytes=data.Length };
        }
    }
}
namespace LmpCommon.Message.Server { public sealed class ModSrvMsg {} }
namespace LmpCommon.Time { public static class LunaNetworkTime { public static DateTime UtcNow=>DateTime.UtcNow; } }
namespace Server.Client
{
    public sealed class ClientStructure
    {
        public string Endpoint, PlayerName, UniqueIdentifier;
        public long LastReceiveTime;
        public bool Authenticated=true;
        public List<ModMsgData> Received=new List<ModMsgData>();
        public override bool Equals(object value)=>Endpoint==(value as ClientStructure)?.Endpoint;
        public override int GetHashCode()=>Endpoint.GetHashCode();
    }
    public static class ClientRetriever
    {
        public static ClientStructure[] GetAuthenticatedClients()=>Array.Empty<ClientStructure>();
    }
}
namespace Server.Plugin
{
    public abstract class LmpPlugin
    {
        public virtual void OnServerStart(){}
        public virtual void OnServerStop(){}
        public virtual void OnUpdate(){}
        public virtual void OnClientAuthenticated(ClientStructure c){}
        public virtual void OnClientDisconnect(ClientStructure c){}
        public virtual void OnMessageReceived(ClientStructure c,IClientMessageBase m){}
    }
}
namespace Server.Context
{
    public sealed class Factory { public T CreateNewMessageData<T>() where T:new()=>new T(); }
    public static class ServerContext
    {
        public static readonly TestClock ServerClock=new TestClock();
        public sealed class TestClock { public long ElapsedMilliseconds => 9000; }
        public static string UniverseDirectory=>throw new InvalidOperationException();
        public static Factory ServerMessageFactory=new Factory();
        public static void Shutdown(string reason)=>throw new InvalidOperationException();
    }
    public sealed class Subspace { public double Time; public Subspace(int n){} }
    public static class WarpContext
    {
        public static Dictionary<int,Subspace> Subspaces=new Dictionary<int,Subspace>{{0,new Subspace(0)}};
        public static int NextSubspaceId;
    }
    public static class TimeContext {public static DateTime StartTime=DateTime.UtcNow;}
}
namespace Server.Server
{
    public static class MessageQueuer
    {
        public static void SendToClient<T>(ClientStructure c, ModMsgData data)=>c.Received.Add(data);
    }
}
namespace Server.System
{
    public sealed class TestLock { public Guid VesselId; }
    public sealed class LockSystem
    {
        public static LockSystem LockQuery=new LockSystem();
        public Dictionary<Guid,string> Owners=new Dictionary<Guid,string>();
        public bool ControlLockBelongsToPlayer(Guid id,string name)=>GetControlLockOwner(id)==name;
        public HashSet<Guid> NoUpdate=new HashSet<Guid>();
        public object ControlVersion=new object(), UpdateVersion=new object();
        public object GetControlLock(Guid id)=>ControlVersion;
        public object GetUpdateLock(Guid id)=>UpdateVersion;
        public bool UpdateLockBelongsToPlayer(Guid id,string name)=>!NoUpdate.Contains(id)&&GetControlLockOwner(id)==name;
        public string GetControlLockOwner(Guid id)=>Owners.TryGetValue(id,out var name)?name:null;
        public bool SpectatorLockExists(string name)=>false;
        public IEnumerable<TestLock> GetAllControlLocks(string name)=>
            Owners.Where(kv=>kv.Value==name).Select(kv=>new TestLock { VesselId=kv.Key });
    }
}
