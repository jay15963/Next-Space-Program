using LmpCommon.Message.Data;
using LmpCommon.Time;
using Server.Client;
using Locks = Server.System.LockSystem;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private void RouteFx(ClientStructure client, ModMsgData data)
        {
            var fx = FxSample.Parse(data.Data, data.NumBytes);
            if (fx == null) return;
            lock (gate)
            {
                if (clock == null || clock.Paused || !seats.TryGetValue(client, out var seat) ||
                    !seat.Ready || seat.Leaving || seat.Interrupted || seat.ActiveVessel != fx.Vessel ||
                    !fx.Current(seat.Session, seat.LastFx, LunaNetworkTime.UtcNow.Ticks) ||
                    !Locks.LockQuery.ControlLockBelongsToPlayer(fx.Vessel, client.PlayerName)) return;
                seat.LastFx = fx.Seq;
                // A recipient can see several different owners, even for the
                // same vessel. Sequence per recipient and keep the original age.
                foreach (var pair in seats)
                {
                    var to = pair.Value;
                    if (pair.Key == client || !to.Ready || to.Leaving || to.Interrupted) continue;
                    fx.Session = to.Session;
                    fx.Seq = ++to.LastFxOut;
                    Deliver(pair.Key, FxSample.Channel, fx.Encode());
                }
            }
        }
    }
}
