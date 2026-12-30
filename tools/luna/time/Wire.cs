using System;
using System.IO;

namespace Nsp.Time
{
    internal static class Wire
    {
        internal const string Channel = "NSP.Clock.2";
        internal const int CommandBytes = 57, FrameBytes = 72 + 8 + 16 + 1 + 64;
        internal const int Leaving = 6, Resume = 7;

        internal static bool Rate(int rate) =>
            rate == 1 || rate == 2 || rate == 3 || rate == 4 || rate == 5 ||
            rate == 10 || rate == 50 || rate == 100 || rate == 1000 ||
            rate == 10000 || rate == 100000 || rate == 1000000;

        internal sealed class Command
        {
            internal long Session, Seq, Revision;
            internal int Rate, Reason;
            internal double Alarm;
            internal Guid Vessel;
            internal bool InAtmosphere;
            internal byte[] Encode()
            {
                using (var stream = new MemoryStream(CommandBytes))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(Session); writer.Write(Seq); writer.Write(Revision);
                    writer.Write(Rate); writer.Write(Reason); writer.Write(Alarm); writer.Write(Vessel.ToByteArray()); writer.Write(InAtmosphere);
                    return stream.ToArray();
                }
            }

            internal static Command Parse(byte[] bytes, int n)
            {
                if (n != CommandBytes || bytes == null || bytes.Length < n) return null;
                using (var reader = new BinaryReader(new MemoryStream(bytes, 0, n, false)))
                {
                    var c = new Command {
                        Session = reader.ReadInt64(), Seq = reader.ReadInt64(), Revision = reader.ReadInt64(),
                        Rate = reader.ReadInt32(), Reason = reader.ReadInt32(), Alarm = reader.ReadDouble(),
                        Vessel = new Guid(reader.ReadBytes(16)), InAtmosphere = reader.ReadBoolean()
                    };
                    if (c.Session <= 0 || c.Seq <= 0 || c.Revision < 0 || !(c.Alarm >= 0) ||
                        c.Reason < 0 || c.Reason > Resume || (c.Reason >= Leaving && c.Rate != 1) ||
                        (c.Reason == Resume && c.Revision == 0) || (c.Rate != 0 && !Wire.Rate(c.Rate))) return null;
                    return c;
                }
            }
        }

        internal sealed class Frame
        {
            internal long Session, Serial, Revision, Ack, Ticks;
            internal double Ut, Alarm, LastStop;
            internal int Rate, Players;
            internal long Incident;
            internal Guid Vessel;
            internal string Missing;
            internal bool Returned;

            internal byte[] Encode()
            {
                using (var stream = new MemoryStream(FrameBytes))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(Session); writer.Write(Serial); writer.Write(Revision);
                    writer.Write(Ack); writer.Write(Ticks); writer.Write(Ut);
                    writer.Write(Alarm); writer.Write(LastStop);
                    writer.Write(Rate); writer.Write(Players);
                    writer.Write(Incident); writer.Write(Vessel.ToByteArray()); writer.Write(Returned);
                    string name = Missing ?? "";
                    for (int i = 0; i < 32; ++i)
                        writer.Write((ushort)(i < name.Length && !char.IsControl(name[i]) ? name[i] : 0));
                    return stream.ToArray();
                }
            }
            internal static Frame Parse(byte[] bytes, int n)
            {
                if (n != FrameBytes || bytes == null || bytes.Length < n) return null;
                using (var r = new BinaryReader(new MemoryStream(bytes, 0, n, false)))
                {
                    var f = new Frame {
                        Session = r.ReadInt64(), Serial = r.ReadInt64(), Revision = r.ReadInt64(),
                        Ack = r.ReadInt64(), Ticks = r.ReadInt64(), Ut = r.ReadDouble(),
                        Alarm = r.ReadDouble(), LastStop = r.ReadDouble(), Rate = r.ReadInt32(), Players = r.ReadInt32(),
                        Incident = r.ReadInt64(), Vessel = new Guid(r.ReadBytes(16)), Returned = r.ReadBoolean(),
                        Missing = System.Text.Encoding.Unicode.GetString(r.ReadBytes(64)).TrimEnd('\0')
                    };
                    if (f.Session <= 0 || f.Serial <= 0 || f.Revision < 0 || f.Ack < 0 || f.Ticks <= 0 ||
                        !(f.Ut >= 0 && f.Ut < double.PositiveInfinity) || !(f.Alarm >= 0) ||
                        (!double.IsNaN(f.LastStop) && (f.LastStop < 0 || f.LastStop > f.Ut)) ||
                        f.Incident < 0 || f.Incident > f.Revision ||
                        (f.Incident > 0 ? f.Rate != 0 : !Wire.Rate(f.Rate)) || f.Players < 1) return null;
                    return f;
                }
            }
        }
    }
}
