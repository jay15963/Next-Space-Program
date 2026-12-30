using System;
using System.Diagnostics;
using System.Threading;
using Lidgren.Network;
using LmpClient.Network;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data;
using LmpCommon.Time;
using Wire = global::Nsp.Time.Wire;

namespace LmpClient.Nsp
{
    internal static class Departure
    {
        // Called before NetworkConnection.Disconnect changes the state or
        // discards the outbound queue. Only explicit exits on the Unity
        // thread count. Network errors and remote reasons are not consent.
        internal static void Notify(string reason, long session, long seq, long revision)
        {
            if (reason != "Quit" && reason != "Quit game" && reason != "Quit to main menu") return;
            if (!MainSystem.IsUnityThread || session <= 0 || seq <= 0 || revision < 0) return;

            try
            {
                var peer = NetworkMain.ClientConnection;
                var server = peer?.ServerConnection;
                if (server == null || server.Status != NetConnectionStatus.Connected) return;

                var final = FuelTransfer.Sample(session,revision,true);
                if (final != null)
                {
                    var tanks = NetworkMain.CliMsgFactory.CreateNewMessageData<ModMsgData>();
                    tanks.ModName = global::Nsp.Time.FuelState.Channel;
                    tanks.Data = final;
                    tanks.NumBytes = final.Length;
                    tanks.Reliable = true;
                    tanks.Relay = false;
                    tanks.SentTime = LunaNetworkTime.UtcNow.Ticks;
                    var update = NetworkMain.CliMsgFactory.CreateNew<ModCliMsg>(tanks);
                    try
                    {
                        var end = peer.CreateMessage(update.GetMessageSize());
                        update.Serialize(end);
                        peer.SendMessage(end, update.NetDeliveryMethod, update.Channel);
                    }
                    finally { update.Recycle(); }
                }
                var command = new Wire.Command {
                    Session = session, Seq = seq, Revision = revision,
                    Reason = 6, Rate = 1, Alarm = double.PositiveInfinity
                };
                var data = NetworkMain.CliMsgFactory.CreateNewMessageData<ModMsgData>();
                data.ModName = Wire.Channel;
                data.Data = command.Encode();
                data.NumBytes = data.Data.Length;
                data.Reliable = true;
                data.Relay = false;
                data.SentTime = LunaNetworkTime.UtcNow.Ticks;
                var message = NetworkMain.CliMsgFactory.CreateNew<ModCliMsg>(data);
                try
                {
                    var packet = peer.CreateMessage(message.GetMessageSize());
                    message.Serialize(packet);
                    var method = message.NetDeliveryMethod;
                    var channel = message.Channel;
                    var result = peer.SendMessage(packet, method, channel);
                    if (result != NetSendResult.Sent && result != NetSendResult.Queued) return;
                    peer.FlushSendQueue();

                    // Flush only signals Lidgren's worker. Let it drain the
                    // reliable channel without depending on another Unity frame.
                    var wait = Stopwatch.StartNew();
                    while (wait.ElapsedMilliseconds < 250 && server.Status == NetConnectionStatus.Connected)
                    {
                        Thread.Sleep(4);
                        server.GetSendQueueInfo(method, channel, out int window, out int free);
                        if (window > 0 && free == window) return;
                    }
                    LunaLog.LogWarning("NSP departure not confirmed before shutdown");
                }
                finally { message.Recycle(); }
            }
            catch (Exception ex)
            {
                // Never interrupt normal shutdown to retry a lost connection.
                LunaLog.LogWarning("NSP departure unavailable: " + ex.GetType().Name);
            }
        }
    }
}
