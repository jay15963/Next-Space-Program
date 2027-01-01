using System;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace LmpClient.Nsp
{
    internal static class LanTarget
    {
        private static IPAddress pinned;

        internal static bool Valid(IPAddress ip)
        {
            if (ip == null || ip.AddressFamily != AddressFamily.InterNetwork) return false;
            byte[] b = ip.GetAddressBytes();
            return b[0] == 26 && (b[1] | b[2] | b[3]) != 0 && (b[1] & b[2] & b[3]) != 255;
        }

        internal static IPAddress Parse(string address)
        {
            IPAddress ip;
            return IPAddress.TryParse(address, out ip) && Valid(ip) && ip.ToString() == address ? ip : null;
        }

        private static IPAddress Adapter()
        {
            try
            {
                var nics = global::Nsp.Lan.RadminGuard.Interfaces();
                return Parse(global::Nsp.Lan.RadminGuard.SelectAddress(nics));
            }
            catch (Exception) { return null; }
        }

        internal static IPAddress Initialize(string root)
        {
            pinned = null;
            try
            {
                var path = Path.Combine(root, "GameData", "LunaMultiplayer", "Data", "nsp-host.txt");
                pinned = Parse(File.ReadAllText(path).Trim());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            // Keep Luna's UI usable when offline. Allowed will reject loopback.
            return Adapter() ?? IPAddress.Loopback;
        }

        internal static bool Match(IPAddress expected, IPAddress bound, IPAddress current, IPEndPoint[] endpoints)
        {
            return Valid(expected) && Valid(bound) && bound.Equals(current) &&
                   endpoints != null && endpoints.Length == 1 && endpoints[0] != null &&
                   endpoints[0].Port == 8800 && expected.Equals(endpoints[0].Address);
        }

        internal static bool Allowed(IPAddress bound, IPEndPoint[] endpoints)
        {
            return Match(pinned, bound, Adapter(), endpoints);
        }
    }
}
