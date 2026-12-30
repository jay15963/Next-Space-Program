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
