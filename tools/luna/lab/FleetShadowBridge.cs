using System;
using System.IO;
using System.Text;
using LmpCommon.Message.Data.Vessel;
using Server.Context;
using Server.System;

namespace Nsp.Server
{
    // Read-only tap on the lab server. No access to client identities,
    // message queues or actual event authorization. No replay into Luna.
    public static class FleetShadowBridge
    {
        private static readonly object Gate = new object();
        private static volatile FleetShadow current;

        // Called once at the end of LoadExistingVessels, after any projection.
        public static void Start()
        {
            lock (Gate)
            {
                current=null;
                try
                {
                    if (!File.Exists(Path.Combine(ServerContext.UniverseDirectory,"NSP-Fleet.shadow"))) return;
                    var shadow = new FleetShadow(Console.WriteLine);
                    foreach (var entry in VesselStoreSystem.CurrentVessels.ToArray())
                    {
                        var bytes = Encoding.UTF8.GetBytes(entry.Value.ToString());
                        shadow.Proto(entry.Key,0,bytes,bytes.Length);
                    }
                    current=shadow;
                    Console.WriteLine("[NSP.Fleet] memory observer ready");
                }
                catch (Exception) { Disable(); }
            }
        }

        // Capture detached structural fields before the queued Task.Run mutates
        // the stock store or the message factory recycles the byte buffer.
        public static void Observe(object data)
        {
            if (current==null || !(data is VesselProtoMsgData or VesselCoupleMsgData or
                VesselUndockMsgData or VesselDecoupleMsgData)) return;
            lock (Gate)
            {
                try
                {
                    var s=current;
                    if (s==null) return;
                    switch (data)
                    {
                        case VesselProtoMsgData p:
                            s.Proto(p.VesselId,p.GameTime,p.Data,p.NumBytes);
                            break;
                        case VesselCoupleMsgData c:
                            s.Signal(FleetShadow.Kind.Couple,c.VesselId,c.CoupledVesselId,
                                c.PartFlightId,c.CoupledPartFlightId,c.GameTime);
                            break;
                        case VesselUndockMsgData u:
                            s.Signal(FleetShadow.Kind.Undock,u.VesselId,u.NewVesselId,u.PartFlightId,0,u.GameTime);
                            break;
                        case VesselDecoupleMsgData d:
                            s.Signal(FleetShadow.Kind.Decouple,d.VesselId,d.NewVesselId,d.PartFlightId,0,d.GameTime);
                            break;
                    }
                }
                catch (Exception) { Disable(); }
            }
        }

        private static void Disable()
        {
            current=null;
            try { Console.WriteLine("[NSP.Fleet] observer disabled after internal error"); }
            catch (Exception) { /* Console failure must not interrupt Luna. */ }
        }
    }
}
