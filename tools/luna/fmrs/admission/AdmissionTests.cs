using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using System.Runtime.Serialization;
using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Handshake;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Context;
using Server.Plugin;
using Server.Server;
using Server.Settings.Structures;

using static Nsp.Time.TrialPeers;

namespace Nsp.Time
{
    // Test seam: substitute only the recovery state and the seat callbacks.
    // Deserialization, validation, disconnect and join are the Luna server's.
    public sealed partial class ClockPlugin : LmpPlugin
    {
        private readonly object gate = new object();
        private bool FmrsAdmissionBlocked;
        private int authenticated, disconnected, reserved;
        private static void Log(FormattableString line) => Console.WriteLine(line);
        public override void OnMessageReceived(ClientStructure client, IClientMessageBase message)
        {
            if (HandleFmrsHandshake(client, message)) return;
            lock (gate) if (FmrsHandshakePending) reserved++;
        }
        public override void OnClientAuthenticated(ClientStructure client)
        {
            lock (gate) { FinishFmrsHandshake(client); authenticated++; }
        }
        public override void OnClientDisconnect(ClientStructure client)
        {
            lock (gate) { FinishFmrsHandshake(client); disconnected++; }
        }

        public static void Main()
        {
            GeneralSettings.SettingsStore.ModControl = false;
            GeneralSettings.SettingsStore.MaxPlayers = 5;
            var p = new ClockPlugin();
            var handler = typeof(LmpPlugin).Assembly.GetType("Server.Plugin.LmpPluginHandler");
            var plugins = (IList)handler.GetProperty("LoadedPlugins", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            plugins.Add(p);
            var host = Connect(15701);
            host.PlayerName = "Host";
            host.Authenticated = true;

            p.FmrsAdmissionBlocked = true;
            var denied = Connect(15702);
            Send(denied, "Guest");
            Check(!denied.Authenticated && denied.DisconnectClient && p.disconnected == 1, "not closed before authentication");
            Check(!p.FmrsHandshakePending && ServerContext.Clients.Count == 1 && p.authenticated == 0, "partial join");
            Check(denied.SendMessageQueue.IsEmpty && host.SendMessageQueue.IsEmpty, "reply or join leaked");
            var reason = typeof(NetConnection).GetField("m_disconnectMessage", Fields).GetValue(denied.Connection);
            Check((string)reason == "O host está recuperando um estágio com FMRS. Aguarde o aviso dele e tente entrar de novo.", "reason");

            p.FmrsAdmissionBlocked = false;
            Send(denied, "Guest");
            Check(!p.FmrsHandshakePending && p.authenticated == 0, "stale retry");
            var invalid = Connect(15702);
            Send(invalid, "bad name");
            Check(p.reserved == 1 && !p.FmrsHandshakePending && p.disconnected == 2, "invalid name held admission");

            // Stop at the exact boundary between plugin approval and native registration.
            var interrupted = Connect(15702);
            Check(!p.HandleFmrsHandshake(interrupted, Request("Guest")) && p.FmrsHandshakePending, "reservation");
            p.OnClientDisconnect(denied);
            Check(p.FmrsHandshakePending, "stale disconnect erased newer reservation");
            Check(p.HandleFmrsHandshake(interrupted, Request("Guest")), "duplicate request entered reader");
            ClientConnectionHandler.DisconnectClient(interrupted);
            Check(!p.FmrsHandshakePending, "disconnect retained reservation");

            var guest = Connect(15702);
            Send(guest, "Guest");
            Check(p.reserved == 2 && guest.Authenticated && p.authenticated == 1 && !p.FmrsHandshakePending, "manual join");
            Check(host.SendMessageQueue.Count == 1 && guest.SendMessageQueue.Count == 1, "missing join or acknowledgment");
            Send(guest, "Other");
            Check(guest.PlayerName == "Guest" && p.authenticated == 1 && !p.FmrsHandshakePending, "duplicate registration");
            Console.WriteLine("PASS T11 Luna admission: refusal, no partial join, invalid name, reservation, stale callback and manual retry.");
        }
    }
}
