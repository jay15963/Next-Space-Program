using System;
using System.IO;

namespace Nsp.Time
{
    // Separate from the shared clock. One full keyboard state per authenticated
    // session, never a stream of "increase by X" or "activate stage" operations.
    internal sealed class KeySample
    {
        internal const string Channel = "NSP.Keys.1";
        internal const int Bytes = 68;
        internal const double Lease = 0.45;
        internal long Session, Seq, Focus, Revision, Stamp;
        internal Guid Vessel;
        internal ulong Keys;
        internal int Crew;

        internal byte[] Encode()
        {
            using (var stream = new MemoryStream(Bytes))
            using (var w = new BinaryWriter(stream))
            {
                w.Write(Session); w.Write(Seq); w.Write(Focus); w.Write(Revision); w.Write(Stamp);
                w.Write(Vessel.ToByteArray()); w.Write(Keys); w.Write(Crew);
                return stream.ToArray();
            }
        }

        internal static KeySample Parse(byte[] bytes, int n, bool response)
        {
            if (n != Bytes || bytes == null || bytes.Length < n) return null;
            using (var r = new BinaryReader(new MemoryStream(bytes, 0, n, false)))
            {
                var s = new KeySample {
                    Session = r.ReadInt64(), Seq = r.ReadInt64(), Focus = r.ReadInt64(),
                    Revision = r.ReadInt64(), Stamp = r.ReadInt64(), Vessel = new Guid(r.ReadBytes(16)),
                    Keys = r.ReadUInt64(), Crew = r.ReadInt32()
                };
                if (s.Session <= 0 || s.Seq <= 0 || s.Focus <= 0 || s.Revision < 0 ||
                    s.Stamp <= 0 || s.Keys >> 41 != 0 || (response ? s.Crew < 1 : s.Crew != 0) ||
                    (s.Vessel == Guid.Empty && (response || s.Keys != 0))) return null;
                return s;
            }
        }
    }

    // An empty state also has a sequence. Reordered packets must never
    // restore a key from a previous focus or from before a pause.
    internal sealed class Contribution
    {
        internal KeySample Current { get; private set; }
        private long sequence, focus;
        private double expires;

        internal bool Accept(KeySample s, long session, long minimum, long revision, long ticks, double now)
        {
            if (s == null || s.Session != session || s.Seq <= sequence || s.Focus < focus ||
                s.Revision < minimum || s.Revision > revision || s.Stamp > ticks ||
                ticks - s.Stamp > TimeSpan.TicksPerSecond) return false;
            sequence = s.Seq;
            focus = s.Focus;
            Current = s.Vessel == Guid.Empty ? null : s;
            expires = now + KeySample.Lease;
            return true;
        }

        internal void Clear() => Current = null;
        internal bool Expire(double now)
        {
            if (Current == null || now < expires) return false;
            Clear();
            return true;
        }

        internal void Combine(Guid vessel, ref ulong keys, ref int pilots)
        {
            if (Current == null || Current.Vessel != vessel) return;
            keys |= Current.Keys;
            pilots++;
        }
    }

    // Multiple reports can arrive during the same rendered frame. Preserve a
    // quick press/release and emit a single edge for overlapping pilot holds.
    internal sealed class JointKeyboard
    {
        private ulong received, pressed, released;
        internal ulong Held, Down, Up;

        internal void Set(ulong next)
        {
            pressed |= next & ~received;
            released |= received & ~next;
            received = next;
        }

        internal void Advance()
        {
            Held = received;
            Down = pressed;
            Up = released;
            pressed = released = 0;
        }

        internal void Reset(ulong baseline = 0)
        {
            Held = received = baseline;
            Down = Up = pressed = released = 0;
        }
    }
}
