using System;
using System.IO;

namespace Nsp.Time
{
    // Display only. Zero is an explicit stop, not an omitted sample.
    internal sealed class FxSample
    {
        internal const string Channel = "NSP.Fx.1";
        private const int Size = 48;
        internal const int MaxJets = 32;
        internal const int MaxEngines = 8;
        internal long Session, Seq, Stamp;
        internal Guid Vessel;
        internal uint Part;
        internal float Power;
        // Keep the original 48 bytes for the first engine. An extension
        // carries either another engine ordinal or all jets of a stock RCS
        // block, including zeros for the nozzles that just stopped firing.
        internal byte Engine;
        internal byte[] Jets;

        internal bool Lit => Jets == null ? Power > 0 : Array.Exists(Jets, p => p != 0);

        internal byte[] Encode()
        {
            using (var stream = new MemoryStream(Size))
            using (var w = new BinaryWriter(stream))
            {
                w.Write(Session); w.Write(Seq); w.Write(Stamp);
                w.Write(Vessel.ToByteArray()); w.Write(Part); w.Write(Power);
                if (Jets != null) { w.Write((byte)Jets.Length); w.Write(Jets); }
                else if (Engine != 0) { w.Write((byte)0); w.Write(Engine); }
                return stream.ToArray();
            }
        }

        internal static FxSample Parse(byte[] data, int n)
        {
            if (data == null || n < Size || n > Size + 1 + MaxJets || data.Length < n) return null;
            using (var r = new BinaryReader(new MemoryStream(data, 0, n, false)))
            {
                var fx = new FxSample {
                    Session = r.ReadInt64(), Seq = r.ReadInt64(), Stamp = r.ReadInt64(),
                    Vessel = new Guid(r.ReadBytes(16)), Part = r.ReadUInt32(), Power = r.ReadSingle()
                };
                if (n != Size)
                {
                    int count = r.ReadByte();
                    if (count == 0)
                    {
                        if (n != Size + 2) return null;
                        fx.Engine = r.ReadByte();
                        if (fx.Engine == 0 || fx.Engine >= MaxEngines) return null;
                    }
                    else
                    {
                        if (n != Size + 1 + count || fx.Power != 0) return null;
                        fx.Jets = r.ReadBytes(count);
                    }
                }
                return fx.Session > 0 && fx.Seq > 0 && fx.Stamp > 0 && fx.Vessel != Guid.Empty &&
                    fx.Part != 0 && fx.Power >= 0 && fx.Power <= 4 ? fx : null;
            }
        }

        // Stamp and frameTicks are both readings of the host clock. Add
        // only monotonic elapsed time since receipt of the latest frame.
        // A newer effect may precede its clock frame by a few packets.
        internal double Lifetime(long session, long last, long frameTicks, double elapsed, bool sustained = false)
        {
            if (Session != session || Seq <= last || frameTicks <= 0 || !(elapsed >= 0 && elapsed < 1) ||
                Stamp - frameTicks > TimeSpan.TicksPerSecond / 2) return 0;
            double age = (frameTicks - Stamp) / (double)TimeSpan.TicksPerSecond + elapsed;
            if (Jets != null) return Math.Max(0, Math.Min(.3, .7 - age));
            // Allow jitter only for a running Waterfall display. Never start
            // a plume with a stale sample or renew an expired signal forever.
            if (sustained && Power > 0 && age < 1)
                return Math.Min(.95, 1.25 - age);
            return Math.Max(0, Math.Min(.55, 1 - age));
        }

        internal bool Current(long session, long last, long ticks) =>
            Session == session && Seq > last && Stamp <= ticks && ticks - Stamp <= 2 * TimeSpan.TicksPerSecond;
    }
}
