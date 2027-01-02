using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using Server.Context;

namespace Nsp.Server
{
    public static class GlobalBoot
    {
        public static int Returning { get; private set; }
        private static string CountPath => Path.Combine(AppContext.BaseDirectory,"NspSaves","returning.txt");
        // Bind F5 to the actual client profile and executable server modules.
        // A loose save from a different build must not replace this Sandbox.
        public static string Profile()
        {
            string root=AppContext.BaseDirectory;
            string fingerprint = File.ReadAllText(Path.Combine(root,"Sandbox.profile")).Trim();
            if (fingerprint.Length != 64 || Convert.FromHexString(fingerprint).Length != 32)
                throw new InvalidDataException("Missing Sandbox fingerprint");
            foreach (string name in new[] { "Server.dll", "Nsp.Checkpoint.dll", "Plugins/Nsp.Clock.dll" })
                fingerprint += "-" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(root,name))));
            return fingerprint;
        }

        public static string Schedule(int count, Action<string> validate = null)
        {
            if (count < 1 || count > 5) throw new InvalidDataException();
            string path=ServerContext.UniverseDirectory;
            if (GlobalSlots.HasPending(path)) throw new InvalidOperationException();
            string temp=CountPath+"."+Guid.NewGuid().ToString("N");
            File.WriteAllText(temp,count.ToString(CultureInfo.InvariantCulture));
            File.Move(temp, CountPath, true);
            return GlobalSlots.Schedule(path,Profile(),validate);
        }

        // First instruction in Main, before CheckUniverse and any cached store.
        public static void Prepare()
        {
            string path=ServerContext.UniverseDirectory;
            if (!GlobalSlots.HasPending(path)) return;
            int expected=int.Parse(File.ReadAllText(CountPath),CultureInfo.InvariantCulture);
            if (expected < 1 || expected > 5 || !GlobalSlots.ApplyPending(path,Profile()))
                throw new InvalidDataException("NSP restore incomplete");
            Returning=expected;
            Console.WriteLine("[NSP] F9 validado. O servidor aguarda os participantes do Sandbox.");
        }
    }
}
