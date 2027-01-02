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

namespace Nsp.Time
{
    internal static class TrialPeers
    {
        internal static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
        }
        internal const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
        internal static ClientStructure Connect(int port)
        {
            var c = (ClientStructure)FormatterServices.GetUninitializedObject(typeof(ClientStructure));
            var link = (NetConnection)FormatterServices.GetUninitializedObject(typeof(NetConnection));
            var config = new NetPeerConfiguration("T11");
            config.DisableMessageType(NetIncomingMessageType.StatusChanged);
            typeof(NetConnection).GetField("m_peerConfiguration", Fields).SetValue(link, config);
            typeof(NetConnection).GetField("m_status", Fields).SetValue(link, NetConnectionStatus.Connected);
            typeof(NetConnection).GetField("m_remoteEndPoint", Fields).SetValue(link, new IPEndPoint(port == 15701 ? IPAddress.Loopback : IPAddress.Parse("127.0.0.2"), port));
            typeof(ClientStructure).GetField("<Connection>k__BackingField", Fields).SetValue(c, link);
            typeof(ClientStructure).GetField("<SendMessageQueue>k__BackingField", Fields)
                .SetValue(c, new ConcurrentQueue<IServerMessageBase>());
            c.PlayerName = "Unknown";
            c.ConnectionStatus = ConnectionStatus.Connected;
            Check(ServerContext.Clients.TryAdd(c.Endpoint, c), "fixture endpoint");
            return c;
        }
        internal static HandshakeCliMsg Request(string name)
        {
            var data = ServerContext.ClientMessageFactory.CreateNewMessageData<HandshakeRequestMsgData>();
            data.PlayerName = name;
            data.UniqueIdentifier = "fixture";
            data.KspVersion = "1.12.5";
            return ServerContext.ClientMessageFactory.CreateNew<HandshakeCliMsg>(data);
        }
        internal static void Send(ClientStructure peer, string name)
        {
            var source = (NetOutgoingMessage)Activator.CreateInstance(typeof(NetOutgoingMessage), true);
            source.Data = new byte[512];
            Request(name).Serialize(source);
            var packet = (NetIncomingMessage)Activator.CreateInstance(typeof(NetIncomingMessage), true);
            packet.Data = source.Data;
            packet.LengthBytes = source.LengthBytes;
            new MessageReceiver().ReceiveCallback(peer, packet);
        }

    }
}
