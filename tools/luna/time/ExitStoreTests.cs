// Test doubles for publication only. Test-ExitImage covers the real graph.
using System;
using System.Collections.Concurrent;
using System.Threading;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.System;
using Store = Server.System.VesselStoreSystem;

namespace LmpCommon.Message.Data.Vessel
{
    public class VesselBaseMsgData { public Guid VesselId; }
    public sealed class VesselCoupleMsgData : VesselBaseMsgData { public Guid CoupledVesselId; }
    public sealed class VesselSyncMsgData : VesselBaseMsgData { }
    public sealed class VesselResourceMsgData : VesselBaseMsgData { }
    public sealed class VesselPacket : IClientMessageBase
    {
        public object Data { get; set; }
        public bool VersionMismatch { get; set; }
        public bool Handled { get; set; }
    }
}

namespace Server.System
{
    public static class VesselContext
    {
        public static readonly ConcurrentDictionary<Guid,byte> RemovedVessels = new ConcurrentDictionary<Guid,byte>();
    }
    public static class VesselStoreSystem
    {
#if ORDERED
        public const bool NspOrderedWriters = true;
#endif
        public static readonly object BackupLock = new object();
        public static readonly ConcurrentDictionary<Guid,object> CurrentVessels = new ConcurrentDictionary<Guid,object>();
    }
}

namespace Nsp.Time
{
    internal static class ExitImage
    {
        internal static Func<object> Writer;
        internal static int Count;
        internal static bool Locked;
        internal static FuelState Prior;
        internal static object Prepare(Guid id, object previous, FuelState state, FuelState prior)
        {
            Prior = prior;
            ++Count;
            Locked = Monitor.IsEntered(Store.BackupLock);
            return Writer();
        }
    }

    public sealed partial class ClockPlugin
    {
        public static void CheckExitStore(string dir, bool ordered)
        {
            int checks = 0;
            void Test(bool ok,string reason) { ++checks; Require(ok,reason); }
            Test((publication != null) == ordered, "wrong mode");
            var cases = new[]{"valid","missing","interrupted","stale","no control","no update",
                "not final","replaced","expired","session","deleted","revision","transfer","pause",
                "invalid","same","exception","retired","newer","wrong focus","demoted","reacquire","new image","late update","late control"};
            foreach (var mode in new[]{"old","reacquired","replacement","session","first-final","revision","simulation age"})
            {
                var h=StartHarness(dir,"prior-"+mode);
                var id=Guid.NewGuid();
                h.Connect("A",Guid.Empty);
                var b=h.Connect("B",id);
                Store.CurrentVessels[id]=new object();
                var f=Feed(h,b,id,61,1);
                var s=h.seats[b];
                if(mode=="old") s.FuelTime-=3;
                if(mode=="simulation age") f.Ut+=3;
                if(mode=="reacquired") LockSystem.LockQuery.UpdateVersion=new object();
                if(mode=="replacement") Store.CurrentVessels[id]=new object();
                if(mode=="session") s.Fuel=null;
                if(mode=="first-final") s.Fuel.Final=true;
                if(mode=="revision") s.Fuel.Revision=h.keyFloor-1;
                f.Landing=null; f.Final=true; f.Seq++;
                h.OnMessageReceived(b,new TestMessage(FuelState.Channel,f.Encode()));
                Test(s.Fuel.Final && s.ExitPrior==null,"unsafe prior "+mode);
            }
            foreach (var test in cases)
            {
                var h=StartHarness(dir,"exit-" + test);
                var id=Guid.NewGuid();
                var a=h.Connect("A",Guid.Empty);
                var b=h.Connect("B",id);
                var original=new object(); var next=new object(); var replacement=new object();
                if (test!="missing") Store.CurrentVessels[id]=original;
                var f=Feed(h,b,id,61,1);
                var live = h.seats[b].Fuel;
                if(test=="late update") LockSystem.LockQuery.NoUpdate.Add(id);
                f.Landing=null; f.Final=test!="not final"; f.Seq++;
                h.OnMessageReceived(b,new TestMessage(FuelState.Channel,f.Encode()));
                var seat=h.seats[b];
                var locks=LockSystem.LockQuery;
                if (test=="interrupted") seat.Interrupted=true;
                if (test=="stale") seat.FuelTime-=7;
                if (test=="no control") locks.Owners.Remove(id);
                if (test=="no update") locks.NoUpdate.Add(id);
                if (test=="wrong focus") seat.ActiveVessel=Guid.NewGuid();
                if (test=="transfer") seat.Fuel.Transfer=5;
                bool clockFree=false;
                ExitImage.Count=0;
                ExitImage.Writer=()=>{
                    clockFree=!Monitor.IsEntered(h.gate);
                    switch (test)
                    {
                        case "expired": seat.FuelTime-=7; break;
                        case "session": ++seat.Session; break;
                        case "revision": h.keyFloor=h.clock.Revision+1; break;
                        case "deleted": VesselContext.RemovedVessels.TryAdd(id,1); break;
                        case "replaced": Store.CurrentVessels[id]=replacement; break;
                        case "invalid": return null;
                        case "same": return original;
                        case "exception": throw new FormatException();
                        case "retired": h.seats.Remove(b); break;
                        case "newer": ++seat.LastFuel; break;
                        case "pause": h.clock.Emergency(Now); break;
                        case "demoted": locks.NoUpdate.Add(id); break;
                    }
                    return next;
                };
                if (test=="reacquire") locks.UpdateVersion=new object();
                if (test=="new image") Store.CurrentVessels[id]=replacement;
                if (test=="late control") locks.ControlVersion=new object();
                if (test=="late update") locks.NoUpdate.Remove(id);
                if (test=="interrupted") { h.OnClientDisconnect(b); }
                else h.Send(b,2,h.clock.Revision,Wire.Leaving,id);
                var expected = test=="new image" ? replacement : !ordered ? original : test=="valid" ? next : test=="replaced" ? replacement : original;
                Store.CurrentVessels.TryGetValue(id,out var result);
                Test(ReferenceEquals(result,test=="missing"?null:expected),test+" published wrong vessel");
                if (ExitImage.Count>0)
                    Test(ExitImage.Locked && clockFree && ExitImage.Count==1,"lock order or duplicate");
                if (test!="valid") continue;
                if (ordered) Test(ReferenceEquals(ExitImage.Prior,live),"no pinned prior reading");
                int count=ExitImage.Count;
                h.Send(b,3,h.clock.Revision,Wire.Leaving,id);
                Test(count==(ordered?1:0) && ExitImage.Count==count,"duplicate exit");
                bool Accepted(ClientStructure client, VesselBaseMsgData packet)
                {
                    var m=new VesselPacket{Data=packet};
                    h.OnMessageReceived(client,m);
                    return !m.Handled;
                }
                var update=new VesselResourceMsgData{VesselId=id};
                Test(Accepted(b,update)!=ordered,"delayed packet from retired connection");
                Test(Accepted(a,new VesselCoupleMsgData{VesselId=Guid.NewGuid(),CoupledVesselId=id}),
                     "blocked docking to passive ship");
                h.OnClientDisconnect(b);
                var fresh=h.Connect("B",id);
                Test(Accepted(fresh,new VesselSyncMsgData()),"blocked fresh sync");
                Test(Accepted(fresh,update),"blocked new pilot");
                Test(Accepted(b,update)!=ordered,"old endpoint bypassed");
                Test(ReferenceEquals(Store.CurrentVessels[id],expected),"repeat overwrote exit");
            }
            Console.WriteLine($"PASS ordered={ordered} checks={checks}");
        }
    }
}
