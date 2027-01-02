using System;
using System.Linq;
using System.IO;
using System.Text;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using Nsp.Server;
using Server.Client;
using Server.System;
using Store=Server.System.VesselStoreSystem;
using Hull=Server.System.Vessel.Classes.Vessel;
using L=Nsp.Time.LandingWire;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private L replay;
        private bool committed;

        private void EndReplay()
        {
            if (replay!=null && clock!=null) clock.Replay(false,Now);
            replay=null; committed=false;
        }

        private bool FilterReplay(ClientStructure client,IClientMessageBase message)
        {
            lock (gate)
            {
                if (replay==null || !ReferenceEquals(client,fmrsOwner?.Connection)) return false;
                // Keep transport alive. No position, kerbal, scenario, lock change
                // or ordinary vessel message from the historical flight can leak.
                message.Handled=true;
                return true;
            }
        }

        private bool LandingMessage(ClientStructure client,IClientMessageBase message)
        {
            if (!(message.Data is ModMsgData data) || data.ModName!=L.Channel) return false;
            message.Handled=true;
            if (!client.Authenticated || message.VersionMismatch || data.Relay || !data.Reliable) return true;
            var m=L.Read(data.Data,data.NumBytes);
            if (m==null || (m.Op!=L.Check && m.Op!=L.Freeze && m.Op!=L.Land)) return true;
            lock (publication)
            lock (gate)
            {
                if (clock==null || !fmrsActive || !ReferenceEquals(client,fmrsOwner?.Connection) ||
                    m.Session!=fmrsOwner.Session || m.Token!=fmrsToken) return true;
                byte response=L.Denied;
                try { response=HandleLanding(client,m); }
                catch (Exception e) { Log($"FMRS landing refused: {e.GetType().Name}"); }
                if (response!=0)
                    Deliver(client,L.Channel,new L { Op=response, Primary=m.Primary, Booster=m.Booster,
                        Session=m.Session, Token=m.Token }.Encode());
            }
            return true;
        }

        private byte HandleLanding(ClientStructure client,L m)
        {
            if (seats.Count!=1 || quickClosing || !IsHost(client) || clock.Paused ||
                clock.Rate!=1 || !SplitPublication.StableForSave()) return L.Denied;
            if (replay!=null && (m.Booster!=replay.Booster || m.Primary!=replay.Primary)) return L.Denied;
            if (committed) return m.Op==L.Land && m.Vessel==replay.Vessel ? L.Committed : L.Denied;
            var source=SplitPublication.RecoverySource(client,m.Primary,m.Booster);
            var fleet=Store.CurrentVessels;
            if (source==null || !fleet.ContainsKey(m.Primary) || !OwnsBoth(client,m.Primary) ||
                fmrsOwner.ActiveVessel!=m.Primary) return L.Denied;
            if (m.Op==L.Check) return replay==null ? L.Eligible : L.Denied;
            if (m.Op==L.Freeze)
            {
                if (replay==null)
                {
                    clock.Replay(true,Now);
                    replay=m;
                    clock.Flush(Now);
                    Log($"FMRS isolated at UT={clock.Ut:R}");
                }
                return 0;
            }
            if (replay==null || !LandingProof.Valid(m.Primary,m.Booster,source,m.Vessel,
                    fleet.ToDictionary(p=>p.Key,p=>p.Value.ToString()),clock.Ut)) return L.Denied;

            var replacement=new Hull(m.Vessel);
            // A backup must see one complete stage or the pre-landing fleet.
            // A rejected stage cannot evict the live object or clear its tombstone.
            var path=Path.Combine(Store.VesselsPath,m.Booster+".txt");
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            var bytes=Encoding.UTF8.GetBytes(replacement.ToString());
            try
            {
                using (var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    f.Write(bytes);
                    f.Flush(true);
                }
                File.Move(temp,path,true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            fleet[m.Booster]=replacement;
            VesselContext.RemovedVessels.TryRemove(m.Booster,out _);
            SplitPublication.CloseRecovery(m.Booster,clock.Ut);
            replay.Vessel=m.Vessel;
            committed=true;
            Log($"FMRS landed one stage at UT={clock.Ut:R}");
            return L.Committed;
        }
    }
}
