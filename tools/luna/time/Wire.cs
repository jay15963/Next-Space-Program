using System;
using System.IO;
using System.Text;

namespace Nsp.Time
{
    internal static class Wire
    {
        internal const string Channel = "NSP.Clock.3";
        internal const int CommandBytes = 73, FrameBytes = 93, LossBytes = 105, MaxLosses = 8;
        internal const int MaxFrameBytes = FrameBytes + MaxLosses * LossBytes;
        internal const int Leaving = 6, Resume = 7;

        internal static bool Rate(int rate) =>
            rate == 1 || rate == 2 || rate == 3 || rate == 4 || rate == 5 ||
            rate == 10 || rate == 50 || rate == 100 || rate == 1000 ||
            rate == 10000 || rate == 100000 || rate == 1000000;

        // Optional server-only hint sent immediately before the running frame.
        // This identifies an existing two-pilot pair for interpolation only.
        // It cannot resume the clock, transfer control or restore resources.
        internal sealed class PairNotice
        {
            internal const string Channel = "NSP.ResumePair.1";
            internal const int Size = 112;
            internal long Session, SourceSession, OtherSession, Incident, Warning, Transfer, SourceSeq, Serial, Revision;
            internal Guid Vessel, Other;
            internal double Ut;

            private bool Valid() =>
                SourceSession > 0 && OtherSession > 0 && SourceSession != OtherSession &&
                (Session == SourceSession || Session == OtherSession) &&
                Incident > 0 && Transfer == Incident && Warning > 0 && SourceSeq > 0 &&
                Revision > Incident && Serial > 1 && Ut > 0 && Ut < double.PositiveInfinity &&
                Vessel != Guid.Empty && Other != Guid.Empty && Vessel != Other;

            internal bool Matches(Frame paused) =>
                paused != null && paused.Serial == Serial - 1 && SameRecovery(paused);

            internal bool SameRecovery(Frame paused)
            {
                if (!Valid() || paused == null || paused.Session != Session ||
                    paused.Incident != Incident || paused.Warning != Warning ||
                    paused.Revision >= Revision ||
                    paused.Ut != Ut || paused.Rate != 0 || paused.Players != 2 ||
                    paused.Total != 1 || paused.Losses?.Length != 1) return false;
                var loss = paused.Losses[0];
                return loss != null && loss.Transfer == Transfer && loss.Vessel == Vessel &&
                    loss.SourceSession == SourceSession && loss.SourceSeq == SourceSeq &&
                    loss.Ready && loss.Returned && loss.HasSample && !loss.HasLanding;
            }

            internal bool Permits(Frame paused, Frame running) =>
                Matches(paused) && running != null && running.Session == Session &&
                running.Serial == Serial && running.Revision == Revision && running.Ut == Ut &&
                running.Rate == 1 && running.Players == 2 && running.Incident == 0 &&
                running.Warning == 0 && running.Total == 0 && running.Losses?.Length == 0;

            internal byte[] Encode()
            {
                if (!Valid()) throw new InvalidDataException("Invalid resume pair");
                using (var stream = new MemoryStream(Size))
                using (var w = new BinaryWriter(stream))
                {
                    w.Write(Session); w.Write(SourceSession); w.Write(OtherSession);
                    w.Write(Incident); w.Write(Warning); w.Write(Transfer); w.Write(SourceSeq);
                    w.Write(Serial); w.Write(Revision); w.Write(Ut);
                    w.Write(Vessel.ToByteArray()); w.Write(Other.ToByteArray());
                    return stream.ToArray();
                }
            }

            internal static PairNotice Parse(byte[] bytes, int n)
            {
                if (n != Size || bytes == null || bytes.Length < Size) return null;
                using (var r = new BinaryReader(new MemoryStream(bytes,0,n,false)))
                {
                    var x = new PairNotice {
                        Session = r.ReadInt64(), SourceSession = r.ReadInt64(), OtherSession = r.ReadInt64(),
                        Incident = r.ReadInt64(), Warning = r.ReadInt64(), Transfer = r.ReadInt64(),
                        SourceSeq = r.ReadInt64(), Serial = r.ReadInt64(), Revision = r.ReadInt64(),
                        Ut = r.ReadDouble(), Vessel = new Guid(r.ReadBytes(16)), Other = new Guid(r.ReadBytes(16))
                    };
                    return x.Valid() ? x : null;
                }
            }
        }

        internal sealed class Command
        {
            internal long Session, Seq, Revision, Warning, ReadyTransfer;
            internal int Rate, Reason;
            internal double Alarm;
            internal Guid Vessel;
            internal bool InAtmosphere;

            private bool Valid()
            {
                if (Session <= 0 || Seq <= 0 || Revision < 0 || !(Alarm >= 0) ||
                    Reason < 0 || Reason > Resume || (Reason >= Leaving && Rate != 1) ||
                    (Rate != 0 && !Wire.Rate(Rate)) || Warning < 0 || ReadyTransfer < 0) return false;
                if (Reason == Resume) return Revision > 0 && Warning > 0 && ReadyTransfer == 0;
                if (Warning == 0) return ReadyTransfer == 0;
                return Revision > 0 && Reason == 0 && Rate == 0 && ReadyTransfer <= Revision &&
                    (ReadyTransfer == 0 || Vessel != Guid.Empty);
            }

            internal byte[] Encode()
            {
                if (!Valid()) throw new InvalidDataException("Invalid clock command");
                using (var stream = new MemoryStream(CommandBytes))
                using (var w = new BinaryWriter(stream))
                {
                    w.Write(Session); w.Write(Seq); w.Write(Revision);
                    w.Write(Rate); w.Write(Reason); w.Write(Alarm); w.Write(Vessel.ToByteArray());
                    w.Write(InAtmosphere); w.Write(Warning); w.Write(ReadyTransfer);
                    return stream.ToArray();
                }
            }

            internal static Command Parse(byte[] bytes, int n)
            {
                if (n != CommandBytes || bytes == null || bytes.Length < n || bytes[56] > 1) return null;
                using (var r = new BinaryReader(new MemoryStream(bytes, 0, n, false)))
                {
                    var c = new Command {
                        Session = r.ReadInt64(), Seq = r.ReadInt64(), Revision = r.ReadInt64(),
                        Rate = r.ReadInt32(), Reason = r.ReadInt32(), Alarm = r.ReadDouble(),
                        Vessel = new Guid(r.ReadBytes(16)), InAtmosphere = r.ReadBoolean(),
                        Warning = r.ReadInt64(), ReadyTransfer = r.ReadInt64()
                    };
                    return c.Valid() ? c : null;
                }
            }
        }

        internal sealed class Loss
        {
            internal long Transfer, SourceSession, SourceSeq;
            internal Guid Vessel;
            internal string Missing;
            internal bool Returned, HasSample, HasLanding, Ready;

            internal bool Valid() => Transfer > 0 && (HasSample
                ? Vessel != Guid.Empty && SourceSession > 0 && SourceSeq > 0
                : SourceSession == 0 && SourceSeq == 0 && !HasLanding && !Ready);

            internal void Write(BinaryWriter w)
            {
                w.Write(Transfer); w.Write(Vessel.ToByteArray()); w.Write(SourceSession); w.Write(SourceSeq);
                w.Write((byte)((Returned ? 1 : 0) | (HasSample ? 2 : 0) | (HasLanding ? 4 : 0) | (Ready ? 8 : 0)));
                // A display name is not an identity. Never split a surrogate pair.
                string name = Missing ?? "";
                int length = Math.Min(32, name.Length);
                if (length > 0 && char.IsHighSurrogate(name[length-1])) length--;
                for (int i = 0; i < 32; i++)
                {
                    char c = i < length ? name[i] : '\0';
                    if (i < length && (char.IsControl(c) ||
                        (char.IsHighSurrogate(c) && !char.IsSurrogatePair(name,i)) ||
                        (char.IsLowSurrogate(c) && (i == 0 || !char.IsHighSurrogate(name[i-1]))))) c = ' ';
                    w.Write((ushort)c);
                }
            }

            private static readonly Encoding Utf16 = new UnicodeEncoding(false,false,true);
            internal static Loss Read(BinaryReader r)
            {
                var loss = new Loss { Transfer = r.ReadInt64(), Vessel = new Guid(r.ReadBytes(16)),
                    SourceSession = r.ReadInt64(), SourceSeq = r.ReadInt64() };
                byte flags = r.ReadByte();
                if (flags > 15) return null;
                loss.Returned = (flags & 1) != 0; loss.HasSample = (flags & 2) != 0;
                loss.HasLanding = (flags & 4) != 0; loss.Ready = (flags & 8) != 0;
                try { loss.Missing = Utf16.GetString(r.ReadBytes(64)).TrimEnd('\0'); }
                catch (DecoderFallbackException) { return null; }
                foreach (char c in loss.Missing) if (char.IsControl(c)) return null;
                return loss;
            }
        }

        internal sealed class Frame
        {
            internal long Session, Serial, Revision, Ack, Ticks, Incident, Warning;
            internal double Ut, Alarm, LastStop;
            internal int Rate, Players, Total;
            internal Loss[] Losses = Array.Empty<Loss>();

            // Local receipt only. This field never enters the ordinary clock frame.
            private PairNotice pair;
            private bool pairSeen;
            internal bool OfferPair(PairNotice offer)
            {
                pair = !pairSeen && offer != null && offer.Matches(this) ? offer : null;
                pairSeen = true;
                return pair != null;
            }

            // Receive can drain the last pause, the notice and the release in
            // one Update. Preserve at most one prior display during the pause,
            // and bind the final receipt only to the first running object.
            private Frame priorHold;
            internal void AfterReceive(Frame previous)
            {
                if (previous == null || previous.Incident == 0) return;
                if (Incident != 0)
                {
                    previous.priorHold = null;
                    if (!previous.pairSeen && previous.Serial == Serial - 1 &&
                        previous.Revision == Revision && previous.Incident == Incident &&
                        previous.Warning == Warning && previous.Session == Session && previous.Ut == Ut)
                        priorHold = previous;
                }
                else if (previous.pair != null && previous.pair.Permits(previous,this))
                    priorHold = previous;
            }

            internal PairNotice ClaimPair(Frame displayed)
            {
                var last = priorHold;
                priorHold = null;
                var token = last?.TakePair(this);
                if (token == null || displayed == null) return null;
                if (ReferenceEquals(displayed,last)) return token;
                return ReferenceEquals(displayed,last.priorHold) &&
                    displayed.Serial == last.Serial - 1 && displayed.Revision == last.Revision &&
                    displayed.Alarm.Equals(last.Alarm) && displayed.LastStop.Equals(last.LastStop) &&
                    token.SameRecovery(displayed) && displayed.Losses[0].Missing == last.Losses[0].Missing
                    ? token : null;
            }

            internal PairNotice TakePair(Frame running)
            {
                var value = pair;
                pair = null;
                pairSeen = true;
                return value != null && value.Permits(this,running) ? value : null;
            }

            internal Loss Find(Guid id)
            {
                if (id != Guid.Empty)
                    foreach (var loss in Losses) if (loss.Vessel == id) return loss;
                return null;
            }

            private bool Valid()
            {
                if (Session <= 0 || Serial <= 0 || Revision < 0 || Ack < 0 || Ticks <= 0 ||
                    !(Ut >= 0 && Ut < double.PositiveInfinity) || !(Alarm >= 0) ||
                    (!double.IsNaN(LastStop) && (LastStop < 0 || LastStop > Ut)) ||
                    Players < 1 || Incident < 0 || Incident > Revision || Total < 0 ||
                    Losses == null || Losses.Length != Math.Min(Total,MaxLosses)) return false;
                if (Incident == 0) return Wire.Rate(Rate) && Warning == 0 && Total == 0;
                // F9 has no missing vessel or resource transfer. Only the server
                // can publish this reserved wait-for-rejoin frame.
                if (Warning == long.MaxValue) return Rate == 0 && Total == 0;
                if (Rate != 0 || Warning <= 0 || Total == 0 || Total > Incident) return false;
                long last = 0;
                for (int i = 0; i < Losses.Length; ++i)
                {
                    var x = Losses[i];
                    if (x == null || !x.Valid() || x.Transfer <= last || x.Transfer > Incident) return false;
                    last = x.Transfer;
                    for (int j = 0; j < i; ++j)
                        if ((x.Vessel != Guid.Empty && x.Vessel == Losses[j].Vessel) ||
                            (x.HasSample && x.SourceSession == Losses[j].SourceSession &&
                             x.SourceSeq == Losses[j].SourceSeq)) return false;
                }
                return true;
            }

            internal byte[] Encode()
            {
                if (!Valid()) throw new InvalidDataException("Invalid clock frame");
                using (var stream = new MemoryStream(FrameBytes + LossBytes * Losses.Length))
                using (var w = new BinaryWriter(stream))
                {
                    w.Write(Session); w.Write(Serial); w.Write(Revision); w.Write(Ack); w.Write(Ticks);
                    w.Write(Ut); w.Write(Alarm); w.Write(LastStop); w.Write(Rate); w.Write(Players);
                    w.Write(Incident); w.Write(Warning); w.Write(Total); w.Write((byte)Losses.Length);
                    foreach (var loss in Losses) loss.Write(w);
                    return stream.ToArray();
                }
            }

            internal static Frame Parse(byte[] bytes, int n)
            {
                if (bytes == null || n < FrameBytes || n > MaxFrameBytes || bytes.Length < n ||
                    n != FrameBytes + bytes[FrameBytes-1] * LossBytes) return null;
                using (var r = new BinaryReader(new MemoryStream(bytes, 0, n, false)))
                {
                    var f = new Frame {
                        Session = r.ReadInt64(), Serial = r.ReadInt64(), Revision = r.ReadInt64(),
                        Ack = r.ReadInt64(), Ticks = r.ReadInt64(), Ut = r.ReadDouble(),
                        Alarm = r.ReadDouble(), LastStop = r.ReadDouble(), Rate = r.ReadInt32(),
                        Players = r.ReadInt32(), Incident = r.ReadInt64(), Warning = r.ReadInt64(),
                        Total = r.ReadInt32(), Losses = new Loss[r.ReadByte()]
                    };
                    for (int i = 0; i < f.Losses.Length; ++i)
                        if ((f.Losses[i] = Loss.Read(r)) == null) return null;
                    return f.Valid() ? f : null;
                }
            }
        }

        // The inner state still identifies its source. Only this envelope
        // identifies the recipient. No state may apply before Matches().
        internal sealed class Recovery
        {
            internal const string Channel = "NSP.Recovery.1";
            internal const int MaxStateBytes = 65536, MaxBytes = MaxStateBytes + sizeof(long);
            internal long Session;
            internal FuelState State;

            internal bool Matches(Frame frame)
            {
                if (frame == null || frame.Session != Session || frame.Incident == 0 || State == null) return false;
                var loss = frame.Find(State.Vessel);
                return loss != null && loss.HasSample && loss.Transfer == State.Transfer &&
                    loss.SourceSession == State.Session && loss.SourceSeq == State.Seq &&
                    loss.HasLanding == (State.Landing != null) &&
                    (!loss.HasLanding || (State.Ut <= frame.Ut + .25 && frame.Ut - State.Ut <= 6));
            }

            internal byte[] Encode()
            {
                if (Session <= 0 || State == null || State.Transfer <= 0 || State.Tanks == null ||
                    State.Tanks.Length > FuelState.MaxTanks ||
                    (State.Landing != null && (State.Final || !State.Landing.Valid())))
                    throw new InvalidDataException("Invalid recovery");
                foreach (var tank in State.Tanks)
                    if (tank == null || tank.Name == null || tank.Name.Length > 96)
                        throw new InvalidDataException("Invalid recovery tank");
                var body = State.Encode();
                if (body.Length > MaxStateBytes || FuelState.Parse(body,body.Length,true) == null)
                    throw new InvalidDataException("Invalid recovery sample");
                using (var stream = new MemoryStream(sizeof(long) + body.Length))
                using (var w = new BinaryWriter(stream))
                {
                    w.Write(Session); w.Write(body);
                    return stream.ToArray();
                }
            }

            internal static Recovery Parse(byte[] bytes, int n)
            {
                if (bytes == null || n <= sizeof(long) || n > MaxBytes || bytes.Length < n) return null;
                using (var r = new BinaryReader(new MemoryStream(bytes, 0, n, false)))
                {
                    long session = r.ReadInt64();
                    if (session <= 0) return null;
                    var body = r.ReadBytes(n - sizeof(long));
                    var f = FuelState.Parse(body,body.Length,true);
                    if (f == null || f.Transfer <= 0) return null;
                    // Reject non-canonical booleans, text or length prefixes
                    // without duplicating the variable-length tank parser.
                    var canonical = f.Encode();
                    if (canonical.Length != body.Length) return null;
                    for (int i = 0; i < body.Length; ++i) if (canonical[i] != body[i]) return null;
                    return new Recovery { Session = session, State = f };
                }
            }
        }
    }
}
