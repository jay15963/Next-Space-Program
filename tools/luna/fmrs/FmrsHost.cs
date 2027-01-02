using System;
using System.Linq;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Server;
using F = Nsp.Time.FmrsWire;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private sealed partial class Seat { internal long LastFmrs; }
        private Seat fmrsOwner;
        private long fmrsToken;
        private double fmrsExpiry;
        private bool fmrsActive;

        // Called under gate, including from admission, disconnect and F5/F9.
        // A reservation can time out. An *active* recovery cannot time out in flight.
        private bool FmrsAdmissionBlocked
        {
            get
            {
                if (fmrsOwner != null && !fmrsActive && Now >= fmrsExpiry) ClearFmrs();
                return fmrsOwner != null;
            }
        }

        private void ClearFmrs()
        {
            EndReplay();
            fmrsOwner=null;
            fmrsActive=false;
            fmrsToken=0;
            fmrsExpiry=0;
        }

        private bool FmrsSolo(Seat seat) => IsHost(seat.Connection) &&
            !seat.Interrupted && !seat.Connection.DisconnectClient && seats.Count==1 &&
            !FmrsHandshakePending && !ClientRetriever.GetAuthenticatedClients()
                .Any(c=>!ReferenceEquals(c,seat.Connection)) &&
            quick==null && !quickClosing && returning==0 && !clock.Paused &&
            clock.Rate==1 && Ready(Now);

        private byte FmrsTransition(Seat seat, byte op, long token)
        {
            bool busy=FmrsAdmissionBlocked;
            if (busy && ReferenceEquals(seat,fmrsOwner) && token==fmrsToken)
            {
                if (op==F.Release)
                {
                    if (replay!=null && !committed) return F.Refused;
                    ClearFmrs();
                    return F.Released;
                }
                if (fmrsActive) return F.Active;
                if (!FmrsSolo(seat)) { ClearFmrs(); return F.Refused; }
                if (op==F.Start) fmrsActive=true;
                return fmrsActive ? F.Active : F.Reserved;
            }
            if (token<=seat.LastFmrs) return F.Refused;
            // Even a refused or cancelled request is terminal. A late copy cannot
            // acquire the room when the guest leaves or the global save ends.
            seat.LastFmrs=token;
            if (busy || op!=F.Reserve || !FmrsSolo(seat)) return F.Refused;
            fmrsOwner=seat;
            fmrsToken=token;
            fmrsExpiry=Now+12;
            return F.Reserved;
        }

        private bool FmrsMessage(ClientStructure client, IClientMessageBase message)
        {
            if (!(message.Data is ModMsgData data) || data.ModName!=F.Channel) return false;
            message.Handled=true;
            if (!client.Authenticated || message.VersionMismatch || data.Relay || !data.Reliable ||
                !F.TryRead(data.Data,data.NumBytes,out var op,out var id,out var token) || op>F.Release)
                return true;
            lock (gate)
            {
                if (clock==null || quickClosing || !seats.TryGetValue(client,out var seat) ||
                    !ReferenceEquals(client,seat.Connection) || !seat.Linked || seat.Leaving ||
                    seat.Session!=id) return true;
                var status=FmrsTransition(seat,op,token);
                Deliver(client,F.Channel,F.Encode(status,id,token));
            }
            return true;
        }
    }
}
