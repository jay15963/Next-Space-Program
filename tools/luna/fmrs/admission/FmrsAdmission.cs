using System;
using System.Collections.Generic;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Handshake;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Context;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private const string FmrsRefusal =
            "O host está recuperando um estágio com FMRS. Aguarde o aviso dele e tente entrar de novo.";

        // Luna compares endpoints, which can be reused by a manual retry.
        // All changes, including promotion to a seat, are under the clock's gate.
        private readonly HashSet<ClientStructure> fmrsHandshakes =
            new HashSet<ClientStructure>(ReferenceEqualityComparer.Instance);

        private bool FmrsHandshakePending => fmrsHandshakes.Count != 0;
        private void ResetFmrsHandshakes() => fmrsHandshakes.Clear();
        private void FinishFmrsHandshake(ClientStructure client) => fmrsHandshakes.Remove(client);

        // ReceiveCallback calls this before the native reader. OnClientAuthenticated
        // alone is too late: Luna unconditionally replies and announces the join.
        private bool HandleFmrsHandshake(ClientStructure client, IClientMessageBase message)
        {
            if (!(message.Data is HandshakeRequestMsgData) || message.VersionMismatch) return false;
            if (message.Handled) return true;

            message.Handled = true;
            try
            {
                lock (gate)
                {
                    if (client.Authenticated || client.DisconnectClient ||
                        client.ConnectionStatus != ConnectionStatus.Connected ||
                        !ServerContext.Clients.TryGetValue(client.Endpoint, out var current) ||
                        !ReferenceEquals(client, current) || fmrsHandshakes.Contains(client)) return true;

                    if (!FmrsAdmissionBlocked)
                    {
                        // Native validation ends in authentication or disconnect (also
                        // on invalid names). Never expire a still-admissible handshake.
                        fmrsHandshakes.Add(client);
                        message.Handled = false;
                        return false;
                    }
                    client.DisconnectClient = true;
                }
                // The native close calls OnClientDisconnect synchronously.
                ClientConnectionHandler.DisconnectClient(client, FmrsRefusal);
            }
            catch (Exception ex)
            {
                // Luna discards a plugin's Handled flag if the callback throws.
                Log($"FMRS handshake suppressed: {ex.GetType().Name}");
            }
            return true;
        }
    }
}
