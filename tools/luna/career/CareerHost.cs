using System;
using System.IO;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using Nsp.Career;
using Server.Client;
using Server.Context;
using C = Nsp.Career.CareerWire;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        // The Sandbox has no ledger. Only an explicitly seeded lab Universe
        // participates. Profile identity and agency membership are host-owned.
        private CareerLedger career;
        private bool careerFailed;
        private sealed partial class Seat { internal string Actor; }

        private static bool HasCareer(string dir)
        {
            try
            {
                var attrs=File.GetAttributes(Path.Combine(dir,CareerLedger.FileName));
                if ((attrs & (FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)
                    throw new InvalidDataException("Unexpected career path");
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        private void StartCareer()
        {
            career?.Dispose();
            career=null;
            careerFailed=false;
            var path=ServerContext.UniverseDirectory;
            if (HasCareer(path)) career=CareerLedger.Open(path);
        }

        private void VerifyCareer()
        {
            if (careerFailed || HasCareer(ServerContext.UniverseDirectory)!=(career!=null))
                throw new IOException("Career changed while playing");
            career?.VerifyLive();
        }

        private void VerifyCampaign(string slot)
        {
            if (HasCareer(slot)!=(career!=null)) throw new InvalidDataException("Different game mode");
            if (career==null) return;
            using var saved=CareerLedger.Open(slot);
            if (saved.Campaign!=career.Campaign) throw new InvalidDataException("Different campaign");
        }

        private void Balance(Seat seat, byte op=C.Balance, Guid id=default)
        {
            if (career==null || !seat.Linked || seat.Leaving || !seat.Connection.Authenticated) return;
            var agency=career.AgencyOf(seat.Actor);
            if (agency==null) return;
            var account=career.Balance(agency);
            Deliver(seat.Connection,C.Channel,new C { Op=op, Session=seat.Session,
                Generation=career.Generation, Revision=career.Revision, Id=id, Agency=agency,
                Funds=account.Funds, Science=account.Science }.Encode());
        }

        private bool CareerMessage(ClientStructure client,IClientMessageBase message)
        {
            if (!(message.Data is ModMsgData data) || data.ModName!=C.Channel) return false;
            message.Handled=true;
            if (!client.Authenticated || message.VersionMismatch || data.Relay || !data.Reliable) return true;
            var request=C.Read(data.Data,data.NumBytes);
            if (request==null || request.Op!=C.Transfer) return true;
            lock (gate)
            {
                if (career==null || quickClosing || clock==null || !seats.TryGetValue(client,out var seat) ||
                    !ReferenceEquals(seat.Connection,client) || !seat.Linked || seat.Leaving ||
                    seat.Session!=request.Session || client.PlayerName!=seat.Actor || career.AgencyOf(seat.Actor)==null)
                    return true;
                byte op=C.Busy;
                if (request.Generation!=career.Generation) op=C.Refused;
                else if (!careerFailed && !FmrsAdmissionBlocked && quick==null && returning==0 &&
                    !clock.Paused && !seat.Interrupted && !client.DisconnectClient)
                {
                    try
                    {
                        var status=career.Transfer(request,seat.Actor);
                        op=status==Outcome.Applied ? C.Applied : status==Outcome.Duplicate ? C.Duplicate : C.Refused;
                    }
                    catch (Exception ex)
                    {
                        careerFailed=true;
                        Log($"career writes halted: {ex.GetType().Name}");
                    }
                }
                Balance(seat,op,request.Id);
                // Revision covers the whole ledger. Every member needs their own
                // current balance and revision, never another agency's receipt.
                if (op==C.Applied)
                    foreach (var s in seats.Values) if (!ReferenceEquals(s,seat)) Balance(s);
            }
            return true;
        }
    }
}
