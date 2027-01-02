// Compilado junto com o checkpoint. O Luna pode ler um XML inválido e voltar
// aos padrões, incluindo UPnP ativo e escuta em todas as interfaces.
namespace Nsp.Lan
{
    using System;
    using System.Linq;
    using System.Net;
    using System.Net.NetworkInformation;
    using System.Net.Sockets;
    using System.Text.RegularExpressions;
#if !NSP_OFFLINE && !NSP_RADMIN_CLIENT
    using global::Server.Settings.Structures;
#endif

    public sealed class Adapter
    {
        public string Description;
        public bool Up;
        public IPAddress[] Addresses;
    }

    public static class RadminGuard
    {
        public static Adapter[] Interfaces()
        {
            return NetworkInterface.GetAllNetworkInterfaces().Select(nic => new Adapter
            {
                Description = nic.Description,
                Up = nic.OperationalStatus == OperationalStatus.Up,
                Addresses = nic.GetIPProperties().UnicastAddresses.Select(ip => ip.Address).ToArray()
            }).ToArray();
        }

        public static string SelectAddress(Adapter[] interfaces)
        {
            var active = interfaces.Where(nic => nic.Up && Regex.IsMatch(nic.Description,
                @"^Famatech Radmin VPN Ethernet Adapter( #\d+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToArray();
            if (active.Length != 1)
                throw new InvalidOperationException("É preciso um único adaptador Radmin VPN ativo.");
            var ipv4 = active[0].Addresses.Where(ip => ip.AddressFamily == AddressFamily.InterNetwork).ToArray();
            if (ipv4.Length != 1 || ipv4[0].GetAddressBytes()[0] != 26 ||
                ipv4[0].ToString() == "26.0.0.0" || ipv4[0].ToString() == "26.255.255.255" ||
                interfaces.Count(nic => nic.Up && nic.Addresses.Contains(ipv4[0])) != 1)
                throw new InvalidOperationException("O Radmin VPN precisa de um único IPv4 local válido e exclusivo da faixa 26.");
            return ipv4[0].ToString();
        }

#if !NSP_OFFLINE && !NSP_RADMIN_CLIENT
        // Executado antes do primeiro acesso a ListenAddress em SetupLidgrenServer.
        public static IPAddress Verify()
        {
            var link = ConnectionSettings.SettingsStore;
            var general = GeneralSettings.SettingsStore;
            string address = SelectAddress(Interfaces());
            if (link.ListenAddress != address || link.Port != 8800 || link.Upnp ||
                link.HearbeatMsInterval != 500 || link.ConnectionMsTimeout != 5000 ||
                MasterServerSettings.SettingsStore.RegisterWithMasterServer ||
                DebugSettings.SettingsStore.CustomMasterServer != "127.0.0.1:18880" ||
                WebsiteSettings.SettingsStore.EnableWebsite || general.GameMode.ToString() != "Sandbox" ||
                general.MaxPlayers != 5 || general.MaxVesselParts != 65536 ||
                !string.IsNullOrEmpty(general.Password) || !string.IsNullOrEmpty(general.AdminPassword))
                throw new InvalidOperationException("Perfil Radmin alterado ou indisponível. Revise a configuração antes de conectar.");
            return IPAddress.Parse(address);
        }
#endif
    }
}
