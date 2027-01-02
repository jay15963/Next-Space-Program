using System;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Types;
using Server.Client;
using Server.System;

namespace Nsp.Server
{
    // Inside BackupLock, before any write or relay. Sync and the separate
    // clock/alarm channel stay available even to a spectator.
    internal static class PilotAuthority
    {
        internal static bool Reject(ClientStructure client,VesselBaseMsgData msg)
        {
            if (msg.VesselMessageType == VesselMessageType.Sync) return false;
            var name = client.PlayerName;
            var locks = LockSystem.LockQuery;
            var id = msg.VesselId;
            if (string.IsNullOrEmpty(name) || locks.SpectatorLockExists(name) || id == Guid.Empty) return true;
            bool controlled = locks.ControlLockExists(id);
            if (controlled && !locks.ControlLockBelongsToPlayer(id,name))
            {
                // Either participating pilot may detect the capture first.
                return !(msg is VesselCoupleMsgData pair &&
                    locks.ControlLockBelongsToPlayer(pair.CoupledVesselId,name));
            }
            switch (msg.VesselMessageType)
            {
                case VesselMessageType.Flightstate:
                case VesselMessageType.ActionGroup:
                case VesselMessageType.Resource:
                case VesselMessageType.Fairing:
                case VesselMessageType.PartSyncCall:
                case VesselMessageType.PartSyncUiField:
                    if (!controlled) return true;
                    break;
                case VesselMessageType.Position:
                case VesselMessageType.PartSyncField:
                case VesselMessageType.Update:
                    if (!controlled && !locks.UpdateLockBelongsToPlayer(id,name)) return true;
                    break;
            }
            if (msg is VesselResourceMsgData r)
            {
                if (r.Resources == null || r.ResourcesCount <= 0 || r.ResourcesCount > r.Resources.Length ||
                    !VesselStoreSystem.CurrentVessels.TryGetValue(id,out var hull)) return true;
                for (int i=0; i<r.ResourcesCount; i++)
                {
                    var entry = r.Resources[i];
                    if (entry == null || entry.PartFlightId == 0 || string.IsNullOrEmpty(entry.ResourceName) ||
                        !double.IsFinite(entry.Amount) || entry.Amount < 0 ||
                        hull.Parts.GetSingle(entry.PartFlightId)?.Value?.Resources.GetSingle(entry.ResourceName)?.Value == null)
                        return true;
                }
                // Luna reuses arrays. Its writer walks capacity, including
                // obsolete entries beyond the actual payload after staging.
                if (r.Resources.Length != r.ResourcesCount) Array.Resize(ref r.Resources,r.ResourcesCount);
            }
            if (msg is VesselFairingMsgData f)
            {
                if (!VesselStoreSystem.CurrentVessels.TryGetValue(id,out var hull) ||
                    hull.Parts.GetSingle(f.PartFlightId)?.Value?.Modules.GetSingle("ModuleProceduralFairing")?.Value == null)
                    return true;
            }
            return false;
        }
    }
}
