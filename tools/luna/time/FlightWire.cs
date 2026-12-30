using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Nsp.Time
{
    // Lengths and numeric values are checked before any data reaches Unity.
    internal sealed class FuelState
    {
        internal const string Channel = "NSP.Tanks.2";
        internal sealed class Tank
        {
            internal uint Part;
            internal string Name;
            internal double Amount, Capacity;
        }
        internal long Session, Seq, Revision, Transfer, Released;
        internal bool Final;
        internal bool CanTake(long latestLock, long now) =>
            Final && Transfer == -1 && Released > latestLock && Released <= now &&
            now - Released < 2 * TimeSpan.TicksPerSecond;
        internal Guid Vessel;
        internal double Ut;
        internal Tank[] Tanks;
        internal const int MaxTanks = 512;

        internal double Total(string name)
        {
            double total = 0;
            foreach (var tank in Tanks) if (tank.Name == name) total += tank.Amount;
            return total;
        }

        internal byte[] Encode()
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                w.Write(Session); w.Write(Seq); w.Write(Revision); w.Write(Transfer); w.Write(Released); w.Write(Final);
                w.Write(Vessel.ToByteArray()); w.Write(Ut); w.Write(Tanks.Length);
                foreach (var t in Tanks)
                {
                    w.Write(t.Part); w.Write(t.Name); w.Write(t.Amount); w.Write(t.Capacity);
                }
                return stream.ToArray();
            }
        }

        internal static FuelState Parse(byte[] data, int n, bool delivery)
        {
            if (data == null || n < 69 || n > data.Length || n > 65536) return null;
            try
            {
                using (var r = new BinaryReader(new MemoryStream(data,0,n,false)))
                {
                    var f = new FuelState { Session = r.ReadInt64(), Seq = r.ReadInt64(),
                        Revision = r.ReadInt64(), Transfer = r.ReadInt64(), Released = r.ReadInt64(), Final = r.ReadBoolean(), Vessel = new Guid(r.ReadBytes(16)),
                        Ut = r.ReadDouble() };
                    int count = r.ReadInt32();
                    if (f.Session <= 0 || f.Seq <= 0 || f.Revision < 0 || f.Vessel == Guid.Empty ||
                        !(f.Ut >= 0 && f.Ut < double.PositiveInfinity) || count < 1 || count > MaxTanks ||
                        (delivery ? f.Transfer == 0 || f.Transfer < -1 || f.Released <= 0 ||
                            (f.Transfer == -1 && !f.Final) : f.Transfer != 0 || f.Released != 0)) return null;
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    f.Tanks = new Tank[count];
                    for (int i = 0; i < count; i++)
                    {
                        var t = new Tank { Part = r.ReadUInt32(), Name = r.ReadString(),
                            Amount = r.ReadDouble(), Capacity = r.ReadDouble() };
                        if (t.Part == 0 || t.Name.Length == 0 || t.Name.Length > 96 ||
                            !seen.Add(t.Part + "/" + t.Name) || !(t.Amount >= 0 && t.Amount <= t.Capacity &&
                            t.Capacity > 0 && t.Capacity < double.PositiveInfinity)) return null;
                        f.Tanks[i] = t;
                    }
                    return r.BaseStream.Position == n ? f : null;
                }
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException) { return null; }
        }
    }

    internal sealed class PartOrder
    {
        internal const string Channel = "NSP.Part.1";
        internal const byte Button = 1, Number = 2, Toggle = 3, Option = 4;
        internal long Session, Seq, Focus, Revision, Stamp, Ticket;
        internal Guid Vessel;
        internal uint Part;
        internal int Slot;
        internal string Module, Name, Text = "";
        internal byte Kind;
        internal double Value;
        internal bool Result;

        internal byte[] Encode()
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream))
            {
                w.Write(Session); w.Write(Seq); w.Write(Focus); w.Write(Revision); w.Write(Stamp);
                w.Write(Ticket); w.Write(Vessel.ToByteArray()); w.Write(Part); w.Write(Slot);
                w.Write(Module); w.Write(Name); w.Write(Kind); w.Write(Value); w.Write(Text); w.Write(Result);
                return stream.ToArray();
            }
        }

        internal static PartOrder Parse(byte[] bytes, int n)
        {
            if (bytes == null || n < 85 || n > bytes.Length || n > 2048) return null;
            try
            {
                using (var r = new BinaryReader(new MemoryStream(bytes,0,n,false)))
                {
                    var c = new PartOrder { Session=r.ReadInt64(), Seq=r.ReadInt64(), Focus=r.ReadInt64(),
                        Revision=r.ReadInt64(), Stamp=r.ReadInt64(), Ticket=r.ReadInt64(),
                        Vessel=new Guid(r.ReadBytes(16)), Part=r.ReadUInt32(), Slot=r.ReadInt32(),
                        Module=r.ReadString(), Name=r.ReadString(), Kind=r.ReadByte(), Value=r.ReadDouble(),
                        Text=r.ReadString(), Result=r.ReadBoolean() };
                    if (r.BaseStream.Position != n || c.Session <= 0 || c.Seq <= 0 || c.Focus <= 0 ||
                        c.Revision < 0 || c.Stamp <= 0 || c.Vessel == Guid.Empty || c.Ticket < 0 ||
                        c.Part == 0 || c.Slot < -1 || c.Slot > 1024 || c.Module.Length > 128 ||
                        (c.Slot == -1) != (c.Module.Length == 0) || c.Name.Length == 0 ||
                        c.Name.Length > 128 || c.Text.Length > 256 || c.Kind < Button || c.Kind > Option ||
                        double.IsNaN(c.Value) || double.IsInfinity(c.Value) ||
                        (c.Kind == Toggle && c.Value != 0 && c.Value != 1)) return null;
                    return c;
                }
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException) { return null; }
        }
    }

    // Only the host mints tickets. Treat simultaneous clicks on a toggle as
    // one activation, even when the requests originated in different seats.
    internal sealed class PartGate
    {
        private readonly Dictionary<string,double> presses = new Dictionary<string,double>();
        private long serial;
        internal long Admit(PartOrder order, double now)
        {
            if (order.Kind == PartOrder.Button)
            {
                string id = order.Vessel + "/" + order.Part + "/" + order.Slot + "/" + order.Name;
                if (presses.TryGetValue(id,out var last) && now-last < 0.25) return 0;
                if (presses.Count >= 512) presses.Clear();
                presses[id] = now;
            }
            return ++serial;
        }
    }
}
