// Only used by the disposable Luna 0.29.2 server in the T04 lab.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Server.Context;
using Server.System;

namespace Nsp.Server
{
    public static class CheckpointBridge
    {
        private static readonly object Gate = new object();
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

        // Do not continue startup on a corrupt checkpoint.
        public static void Restore()
        {
            lock (Gate)
            {
                VesselCheckpoint.Restore(ServerContext.UniverseDirectory);
                CrewPublication.Restore();
            }
        }

        // Explicit lab calls only. Capture never treats a queued network
        // message as permission to mutate the fleet ledger.
        private static string FleetPath => Path.Combine(ServerContext.UniverseDirectory, "NSP-Fleet.bin");

        public static void ImportFleet(Guid session, long generation)
        {
            lock (Gate)
            {
                using (FleetLedger.Store.Import(ServerContext.UniverseDirectory, FleetPath, session, generation)) { }
            }
        }

        // The host owns operation IDs and captures input revisions before a
        // maneuver. It supplies its decision for each input under its own lock.
        // Return the durable receipt revision, or zero if not confirmed.
        public static long ConfirmFleet(Guid session, long generation, Guid operation,
            IDictionary<Guid, long> expected, IDictionary<Guid, uint[]> planned, Func<Guid, long, bool> authorized)
        {
            if (operation == Guid.Empty || authorized == null || expected == null ||
                expected.Count < 1 || expected.Count > 2 ||
                planned == null || expected.Count + planned.Count != 3) return 0;
            lock (Gate)
            {
                if (!File.Exists(FleetPath)) return 0;
                var inputs = new Dictionary<Guid, long>(expected);
                using var store = FleetLedger.Store.Open(FleetPath,session,generation);
                long? previous = store.ReceiptFor(operation,inputs,planned);
                if (previous.HasValue)
                {
                    if (previous.Value == 0) return 0;
                    foreach (var input in inputs)
                        if (!authorized(input.Key,input.Value)) return 0;
                    return previous.Value;
                }
                var checkpoint = VesselCheckpoint.ReadComposition(ServerContext.UniverseDirectory);
                if (inputs.Count + checkpoint.Count != 3) return 0;
                foreach (var id in inputs.Keys)
                    if (!checkpoint.ContainsKey(id) && VesselStoreSystem.CurrentVessels.ContainsKey(id)) return 0;
                var outputs = new Dictionary<Guid, byte[]>();
                foreach (var ship in checkpoint)
                {
                    if (!planned.TryGetValue(ship.Key, out var parts) || parts == null ||
                        parts.Length != ship.Value.Length || !new HashSet<uint>(ship.Value).SetEquals(parts) ||
                        !VesselStoreSystem.CurrentVessels.TryGetValue(ship.Key, out var vessel)) return 0;
                    var bytes = Utf8.GetBytes(vessel.ToString());
                    if (!VesselCheckpoint.Inspect(ship.Key,bytes,out var ids,out var transient) || transient ||
                        ids.Count != ship.Value.Length || !new HashSet<uint>(ids).SetEquals(ship.Value)) return 0;
                    outputs.Add(ship.Key,bytes);
                }
                var result = store.ConfirmAccepted(session,generation,operation,inputs,outputs,authorized);
                return result.Code == FleetLedger.Status.Committed || result.Code == FleetLedger.Status.Replay
                    ? result.Revision : 0;
            }
        }

        // Serialize fresh state under a single ordering lock. A callback waiting
        // behind a newer one must never republish an older, pre-captured snapshot.
        public static void Capture()
        {
            string universe = ServerContext.UniverseDirectory;
            if (!File.Exists(Path.Combine(universe, "NSP-Parts.txt"))) return;
            lock (Gate)
            {
                var image = new Dictionary<Guid, byte[]>();
                foreach (var pair in VesselStoreSystem.CurrentVessels.ToArray())
                {
                    image.Add(pair.Key, Utf8.GetBytes(pair.Value.ToString()));
                }
                VesselCheckpoint.Save(universe, image);
            }
        }
    }
}
