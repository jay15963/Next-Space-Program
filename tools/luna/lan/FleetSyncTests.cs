// Run only as an offline entry point beside a freshly built test server.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Message;
using Server.System;
using Vessel = Server.System.Vessel.Classes.Vessel;

internal static class FleetSyncTests
{
    private static Vessel Hull(Guid id, int start, int count)
    {
        var s = new StringBuilder("pid = " + id.ToString("N") + "\nname = Órbita\n");
        foreach (string tag in new[] {"ORBIT","ACTIONGROUPS","DISCOVERY","FLIGHTPLAN","CTRLSTATE","VESSELMODULES"})
            s.Append(tag + "\n{\n\tn = 1\n}\n");
        for (int n = start; n < start + count; ++n)
            s.Append("PART\n{\n\tname = unit\n\tuid = " + n + "\n}\n");
        return new Vessel(s.ToString());
    }

    public static void Main()
    {
        var store = VesselStoreSystem.CurrentVessels;
        if (!store.IsEmpty) throw new InvalidOperationException("Expected a fresh process");
        var client = (ClientStructure)FormatterServices.GetUninitializedObject(typeof(ClientStructure));
        var queue = new ConcurrentQueue<IServerMessageBase>();
        typeof(ClientStructure).GetField("<SendMessageQueue>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(client, queue);
        var sync = typeof(VesselMsgReader).GetMethod("HandleVesselsSync", BindingFlags.NonPublic | BindingFlags.Static);
        var request = (VesselSyncMsgData)Activator.CreateInstance(typeof(VesselSyncMsgData), true);
        void Check(Guid[] known, params Guid[] expected)
        {
            request.VesselsCount = known.Length;
            request.VesselIds = known;
            sync.Invoke(null, new object[] { client, request });
            var missing = new HashSet<Guid>(expected);
            while (queue.TryDequeue(out var msg))
            {
                var proto = (VesselProtoMsgData)msg.Data;
                if (!missing.Remove(proto.VesselId) || proto.NumBytes != proto.Data.Length ||
                    Encoding.UTF8.GetString(proto.Data) != store[proto.VesselId].ToString())
                    throw new InvalidOperationException("Unexpected sync payload");
            }
            if (missing.Count != 0) throw new InvalidOperationException("Missing sync payload");
        }

        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
        var all = Array.Empty<Guid>();
        store[a] = Hull(a,1,17);
        store[c] = Hull(c,90,1);
        Check(all,a,c);
        store[b] = Hull(b,6,12);
        Check(all,c);
        Check(new[]{a},c);
        Check(new[]{b,c});
        if (store.Count != 3) throw new Exception("Sync changed server state");
        store[a] = Hull(a,1,5);
        Check(all,a,b,c);
        Check(new[]{a,c},b);
        store[a] = Hull(a,1,17);
        Check(all,c);
        store.TryRemove(b, out _);
        Check(all,a,c);
        Console.WriteLine("PASS 8 Radmin vessel sync cases, including cached parent, recovery, UTF-8 and merge");
    }
}
