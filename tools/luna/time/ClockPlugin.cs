using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using LmpCommon.Message.Data;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Server;
using LmpCommon.Time;
using Server.Client;
using Server.Context;
using Server.Plugin;
using Server.Server;

namespace Nsp.Time
{
    // The Luna connection is the identity. A reconnect always gets a fresh session.
    public sealed class ClockPlugin : LmpPlugin
    {
        private sealed class Seat
        {
            internal long Session, Ack;
            internal double LastSeen;
            internal bool Ready;
            internal string Key => Session.ToString(CultureInfo.InvariantCulture);
        }
        private readonly object gate = new object();
        private readonly Dictionary<ClientStructure, Seat> seats = new Dictionary<ClientStructure, Seat>();
        private UniverseClock clock;
        private long session = DateTime.UtcNow.Ticks, serial, sent = -1;
        private double next;
        private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        private static void Log(FormattableString line) =>
            Console.WriteLine("[NSP.Clock] " + line.ToString(CultureInfo.InvariantCulture));

        public override void OnServerStart()
        {
            lock (gate)
            {
                seats.Clear();
                try { clock = new UniverseClock(ServerContext.UniverseDirectory, 0, Now); }
                catch (Exception ex)
                {
                    Log($"clock startup failed: {ex.GetType().Name}");
                    ServerContext.Shutdown("NSP clock unavailable");
                    return;
                }
                WarpContext.Subspaces.Clear();
                WarpContext.Subspaces[0] = new Subspace(0);
                WarpContext.NextSubspaceId = 1;
                foreach (var client in ClientRetriever.GetAuthenticatedClients()) OnClientAuthenticated(client);
                Publish(Now);
            }
        }

        public override void OnServerStop()
        {
            lock (gate)
            {
                if (clock == null) return;
                foreach (var seat in seats.Values) clock.Leave(seat.Key, Now);
                clock.Flush(Now);
                seats.Clear();
                clock = null;
            }
        }

        public override void OnClientAuthenticated(ClientStructure client)
        {
            lock (gate)
            {
                if (clock == null || seats.ContainsKey(client)) return;
                var seat = new Seat { Session = ++session, LastSeen = Now };
                CheckTimeout(Now);
                seats.Add(client, seat);
                clock.Join(seat.Key, Now);
                Publish(Now);
            }
        }

        public override void OnClientDisconnect(ClientStructure client)
        {
            lock (gate)
            {
                if (clock == null || !seats.TryGetValue(client, out var seat)) return;
                CheckTimeout(Now);
                seats.Remove(client);
                clock.Leave(seat.Key, Now);
                Publish(Now);
            }
        }

        private bool Ready(double now) => seats.Values.All(s => s.Ready && now - s.LastSeen <= 2);

        private void CheckTimeout(double now)
        {
            if (clock.Rate <= 1 || Ready(now)) return;
            clock.SafetyStop(Math.Min(now, seats.Values.Min(s => s.LastSeen) + 2));
            Log($"safety stop, unresponsive client");
        }

        public override void OnUpdate()
        {
            lock (gate)
            {
                if (clock == null || seats.Count == 0) return;
                var now = Now;
                CheckTimeout(now);
                clock.Tick(now);
                if (sent != clock.Revision || now >= next) Publish(now);
            }
        }

        public override void OnMessageReceived(ClientStructure client, IClientMessageBase message)
        {
            if (message.Data is WarpNewSubspaceMsgData ||
                (message.Data is WarpChangeSubspaceMsgData change && change.Subspace != 0))
            {
                message.Handled = true;
                return;
            }
            if (!(message.Data is ModMsgData data) || data.ModName != Wire.Channel) return;
            message.Handled = true;
            if (!client.Authenticated || message.VersionMismatch || data.Relay || !data.Reliable) return;
            var c = Wire.Command.Parse(data.Data, data.NumBytes);
            lock (gate)
            {
                if (clock == null || c == null || !seats.TryGetValue(client, out var seat) ||
                    c.Session != seat.Session) return;
                double now = Now;
                CheckTimeout(now);
                if (c.Seq <= seat.Ack)
                {
                    if (c.Reason != 0 || c.Rate == 1 || (c.Rate > 1 && c.Rate < clock.Rate))
                    {
                        clock.Command(seat.Key, c.Seq, c.Revision, c.Rate, c.Alarm, c.Reason != 0, now);
                        if (sent != clock.Revision) Publish(now);
                    }
                    return;
                }
                seat.Ack = c.Seq;
                seat.LastSeen = now;
                seat.Ready = c.Reason != 5;
                bool stop = c.Reason != 0 || (c.Rate > 1 && !Ready(now));
                clock.Command(seat.Key, c.Seq, c.Revision, c.Rate, c.Alarm, stop, now);
                if (c.Rate != 0 || stop || sent != clock.Revision)
                {
                    Log($"command rate={c.Rate} reason={c.Reason} acceptedRate={clock.Rate} seq={c.Seq}");
                    Publish(now);
                }
            }
        }

        private void Publish(double now)
        {
            long ticks = LunaNetworkTime.UtcNow.Ticks - (long)((Now - now) * 10000000d);
            // Keep the initial handshake and any Luna subspace consumers on UT.
            WarpContext.Subspaces[0].Time = clock.Ut - (ticks - TimeContext.StartTime.Ticks) / 10000000d;
            if (sent != clock.Revision)
                Log($"r={clock.Revision} n={clock.Count} ut={clock.Ut:F6} rate={clock.Rate} alarm={clock.NextAlarmUt:F6} stop={clock.LastStopUt:F6}");
            sent = clock.Revision;
            next = now + (clock.Rate > 1 ? 0.05 : 0.25);
            serial++;
            foreach (var pair in seats)
            {
                var f = new Wire.Frame {
                    Session = pair.Value.Session, Serial = serial, Revision = sent, Ack = pair.Value.Ack,
                    Ticks = ticks, Ut = clock.Ut, Alarm = clock.NextAlarmUt, LastStop = clock.LastStopUt,
                    Rate = clock.Rate, Players = clock.Count
                };
                var data = ServerContext.ServerMessageFactory.CreateNewMessageData<ModMsgData>();
                data.ModName = Wire.Channel;
                data.Relay = false; data.Reliable = true;
                data.Data = f.Encode(); data.NumBytes = data.Data.Length;
                MessageQueuer.SendToClient<ModSrvMsg>(pair.Key, data);
            }
        }
    }
}
