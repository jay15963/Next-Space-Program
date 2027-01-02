namespace Nsp.Lan
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using LmpCommon.Message.Data.Vessel;
    using LmpCommon.Message.Server;
    using global::Server.Client;
    using global::Server.Context;
    using global::Server.Server;
    using global::Server.System;

    // Luna requests missing vessels on entry and again every 10 s. During a
    // split the two protos commit separately. Use the same set of references
    // for checking ownership and encoding. Never fetch by GUID a second time.
    public static class FleetSync
    {
        public static void Send(ClientStructure client, VesselBaseMsgData message)
        {
            var request = (VesselSyncMsgData)message;
            if (request.VesselsCount < 0 || request.VesselsCount > request.VesselIds.Length) return;
            var have = new HashSet<Guid>();
            for (int i=0; i<request.VesselsCount; ++i) have.Add(request.VesselIds[i]);
            var snapshot = VesselStoreSystem.CurrentVessels.ToArray();
            if (Array.TrueForAll(snapshot, pair => have.Contains(pair.Key))) return;

            // Include vessels already known to the client in the ownership
            // check. Otherwise a cached parent would hide the overlap.
            var owners = new Dictionary<uint,Guid>();
            var withheld = new HashSet<Guid>();
            foreach (var pair in snapshot)
            {
                foreach (var part in pair.Value.Parts.GetAllValues())
                {
                    var uid = part.Fields.GetSingle("uid");
                    if (uid == null || !uint.TryParse(uid.Value, out var id) || id == 0)
                    {
                        withheld.Add(pair.Key);
                        continue;
                    }
                    if (owners.TryGetValue(id, out var other))
                    {
                        withheld.Add(other);
                        withheld.Add(pair.Key);
                    }
                    else owners.Add(id, pair.Key);
                }
            }
            if (withheld.Count != 0)
                global::Server.Log.LunaLog.Warning($"[NSP] Sincronização adiada para {withheld.Count} nave(s) com IDs de peças inválidos ou repetidos.");
            foreach (var pair in snapshot)
            {
                if (have.Contains(pair.Key) || withheld.Contains(pair.Key)) continue;
                var text = pair.Value.ToString();
                if (string.IsNullOrEmpty(text)) continue;
                var proto = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselProtoMsgData>();
                proto.VesselId = pair.Key;
                proto.Data = Encoding.UTF8.GetBytes(text);
                proto.NumBytes = proto.Data.Length;
                MessageQueuer.SendToClient<VesselSrvMsg>(client, proto);
            }
        }
    }
}
