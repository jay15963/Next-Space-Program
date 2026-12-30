using System;
using LmpClient.Extensions;

namespace LmpClient.Utilities
{
    internal static class NspRetooled
    {
        private static bool? tested;

        internal static bool Supports(Version v)
        {
            if (v != new Version(1, 13, 0) || Versioning.BuildID != 11134) return false;
            if (tested.HasValue) return tested.Value;
            tested = false;
            try
            {
                // Exercise the actual Luna delegates, including the pooled write path.
                var root = new ConfigNode();
                root.AddNode("NSP_PROBE").AddValue("payload", "orbita-123");
                var exact = root.Serialize();
                var pooled = new byte[4096];
                root.SerializeToArray(pooled, out var length);
                tested = Check(exact, exact.Length) && Check(pooled, length);
                UnityEngine.Debug.Log("[NSP] Retooled 1.13.0.11134 ConfigNode round trip: " + tested);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("[NSP] Retooled serializer unavailable: " + e);
            }
            return tested.Value;
        }

        private static bool Check(byte[] data, int length)
        {
            if (length <= 0 || length > data.Length) return false;
            var copy = data.DeserializeToConfigNode(length);
            return copy?.GetNode("NSP_PROBE")?.GetValue("payload") == "orbita-123";
        }
    }
}
