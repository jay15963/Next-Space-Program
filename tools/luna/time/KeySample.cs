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
        // Wire slots for throttle cut/full, toggles, stage, abort and action
        // groups. Axes, incremental throttle, held SAS and brakes stay live.
        internal const ulong Actions = (3UL << 8) | (31UL << 21) | (((1UL << 14) - 1) << 27);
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
        private ulong suppressed;

        // A lease expiry is not a physical release. If an input disappears
        // with two other pilots still present, the combined keyboard cannot
        // distinguish a renewed hold from a deliberate second press.
        internal ulong Effective => (Current?.Keys ?? 0) & ~suppressed;

        internal bool Accept(KeySample s, long session, long minimum, long revision, long ticks, double now)
        {
            if (s == null || s.Session != session || s.Seq <= sequence || s.Focus < focus ||
                s.Revision < minimum || s.Revision > revision || s.Stamp > ticks ||
                ticks - s.Stamp > TimeSpan.TicksPerSecond) return false;
            if (s.Focus != focus) suppressed = 0;
            else
            {
                Expire(now);
                suppressed &= s.Keys;
            }
            sequence = s.Seq;
            focus = s.Focus;
            Current = s.Vessel == Guid.Empty ? null : s;
            expires = now + KeySample.Lease;
            return true;
        }

        internal void Clear()
        {
            if (Current != null) suppressed |= Current.Keys & KeySample.Actions;
            Current = null;
        }
        internal bool Expire(double now)
        {
            if (Current == null || now < expires) return false;
            Clear();
            return true;
        }

        internal void Combine(Guid vessel, ref ulong keys, ref int pilots)
        {
            if (Current == null || Current.Vessel != vessel) return;
            keys |= Effective;
            pilots++;
        }
    }

    // On a pilot's machine the stock keyboard takes over while the joint
    // feed is absent. A heartbeat from a previous hold is not a new command.
    internal sealed class KeyReentry
    {
        private ulong blocked;
        internal void Reset() => blocked = 0;
        internal void Timeout() => blocked = KeySample.Actions;
        internal void Remember(ulong keys) => blocked |= keys & KeySample.Actions;
        internal ulong Filter(ulong keys)
        {
            blocked &= keys;
            return keys & ~blocked;
        }
    }

    // Multiple reports can arrive during the same rendered frame. Preserve a
    // quick press/release and emit a single edge for overlapping pilot holds.
    internal sealed class JointKeyboard
    {
        private ulong received, pressed, released;
        internal ulong Held, Down, Up;
        internal ulong Received => received;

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
