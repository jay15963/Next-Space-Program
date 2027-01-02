using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Nsp.Time
{
    // Stored only in memory. A login is a new connection even when the
    // returning pilot is still recovering the same vessel in a stopped world.
    internal sealed class EmergencyPilot
    {
        internal readonly string Name;
        internal readonly Guid Vessel;
        private readonly string identifier;
        private readonly long incident;

        internal EmergencyPilot(long incident, string name, string identifier, Guid vessel)
        {
            this.incident = incident;
            Name = name;
            this.identifier = identifier;
            Vessel = vessel;
        }

        internal bool Matches(string name, string id) =>
            !string.IsNullOrEmpty(identifier) && !string.IsNullOrEmpty(Name) &&
            identifier == id && Name == name;

        internal bool SameLoss(long current, long joinedDuring, string name, string id,
            bool controlledOther, IEnumerable<Guid> locks)
        {
            if (current <= 0 || current != incident || joinedDuring != incident ||
                !Matches(name, id) || controlledOther) return false;
            // The lock might be released before the disconnect callback, or
            // the player may still be choosing a ship at the space center.
            foreach (Guid held in locks) if (held != Vessel) return false;
            return true;
        }
    }

    // Single writer. The host serializes calls under its own lock and supplies
    // monotonic seconds and an id scoped to one authenticated connection.
    public sealed class UniverseClock
    {
        private sealed class Player
        {
            internal long ControlSeq = -1, ReportSeq = -1;
            internal bool InAtmosphere;
            internal double Alarm = double.PositiveInfinity, Fired = double.NegativeInfinity;
        }

        private readonly Dictionary<string, Player> players =
            new Dictionary<string, Player>(StringComparer.Ordinal);
        private readonly string path;
        private double last, savedAt;
        private long controlRevision, rampRevision;
        private double rampUntil;
        private Player rampOwner;
        private bool dirty;

        public double Ut { get; private set; }
        public int Rate { get; private set; }
        public long Revision { get; private set; }
        public int Count => players.Count;
        // 0x with players is an emergency, 0x without players is ordinary idle.
        public long EmergencyId { get; private set; }
        public bool Paused => EmergencyId != 0;

        public void Emergency(double now)
        {
            Advance(now);
            if (Count == 0) return;
            ChangeRate(0);
            EmergencyId = Revision;
            SaveIfDue();
        }

        public bool Resume(string id, long seq, long incident, double now)
        {
            if (!Paused || incident != EmergencyId || id == null ||
                !players.TryGetValue(id, out var player) || seq <= player.ControlSeq) return false;
            Advance(now);
            player.ControlSeq = seq;
            EmergencyId = 0;
            ChangeRate(1);
            SaveIfDue();
            return true;
        }
        public double LastStopUt { get; private set; } = double.NaN;
        public double NextAlarmUt
        {
            get
            {
                double next = double.PositiveInfinity;
                foreach (var player in players.Values) next = Math.Min(next, player.Alarm);
                return next;
            }
        }

        public UniverseClock(string directory, double initialUt, double now)
        {
            if (!ValidTime(now)) throw new ArgumentOutOfRangeException(nameof(now));
            if (!ValidTime(initialUt)) throw new ArgumentOutOfRangeException(nameof(initialUt));
            Directory.CreateDirectory(directory);
            path = Path.Combine(directory, "NSP-Clock.txt");
            last = savedAt = now;
            Ut = initialUt;
            if (File.Exists(path)) Restore();
            // No wall-clock timestamp or previous rate enters the new session.
            ChangeRate(0);
            SaveIfDue();
        }

        public void Join(string id, double now)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("Missing connection", nameof(id));
            Advance(now);
            if (!players.ContainsKey(id))
            {
                players.Add(id, new Player());
                ChangeRate(Paused ? 0 : 1);
            }
            SaveIfDue();
        }

        public void Leave(string id, double now)
        {
            Advance(now);
            if (id != null && players.Remove(id))
            {
                if (Count == 0) EmergencyId = 0;
                ChangeRate(Count == 0 || Paused ? 0 : 1);
            }
            SaveIfDue();
        }

        // Every packet reports the nearest pending alarm (+Infinity clears it).
        // Rate 0 is a report, never an instruction to pause a populated world.
        public void Command(string id, long seq, long revision, int rate,
                            double alarmUt, bool stop, double now, bool inAtmosphere = false)
        {
            if (id == null || !players.TryGetValue(id, out var player) || seq < 0)
            {
                Tick(now);
                return;
            }
            if (!ValidTime(now)) throw new ArgumentOutOfRangeException(nameof(now));
            bool report = seq > player.ReportSeq && alarmUt >= 0;
            double oldAlarm = player.Alarm;
            // A newly reported earlier limit must also protect this pending tick.
            // Conversely, do not cancel a known limit before advancing to 'now'.
            if (report && alarmUt > player.Fired && alarmUt < oldAlarm) player.Alarm = alarmUt;
            long before = Revision;
            Advance(now);
            if (report)
            {
                player.ReportSeq = seq;
                player.InAtmosphere = inAtmosphere;
                if (inAtmosphere && Rate > 4) ChangeRate(1);
                player.Alarm = alarmUt > player.Fired ? alarmUt : double.PositiveInfinity;
                if (player.Alarm != oldAlarm && Revision == before) Revise(false);
            }

            // Heartbeats do not consume out-of-order control commands. A shared
            // revision orders increases; a smaller simultaneous request wins.
            if ((stop || (rate >= 1 && rate <= 1000000)) && seq > player.ControlSeq)
            {
                player.ControlSeq = seq;
                if (Paused) { SaveIfDue(); return; }
                int requested = stop ? 1 : rate;
                // Reject on-rails warp before it can advance the shared UT.
                // Preserve the current physical rate, including a slower 1x.
                if (requested > 4)
                {
                    foreach (var p in players.Values)
                        if (p.InAtmosphere) { rampOwner = null; SaveIfDue(); return; }
                }
                // Stock WarpTo requests successive steps a frame apart, before
                // the first acknowledgement can return. Only the SAME client's
                // uninterrupted increase may reuse its original revision.
                bool ramp = player == rampOwner && revision == rampRevision &&
                            now <= rampUntil && requested > Rate;
                rampOwner = null;
                if (requested < Rate || (revision >= controlRevision && revision <= before) || ramp)
                {
                    bool increase = requested > Rate;
                    ChangeRate(requested);
                    if (increase)
                    {
                        rampOwner = player;
                        rampRevision = revision;
                        if (!ramp) rampUntil = now + 0.25;
                    }
                }
            }
            SaveIfDue();
        }

        public void Tick(double now)
        {
            Advance(now);
            SaveIfDue();
        }

        // Host-side safety events are independent of the client's sequence.
        public void SafetyStop(double now)
        {
            Advance(now);
            if (Rate > 1) ChangeRate(1);
            SaveIfDue();
        }

        public void Flush(double now)
        {
            Advance(now);
            dirty = true;
            SaveIfDue();
        }

        private bool replay;
        internal void Replay(bool hold, double now)
        {
            Advance(now);
            replay=hold;
        }

        private void Advance(double now)
        {
            if (!ValidTime(now)) throw new ArgumentOutOfRangeException(nameof(now));
            double elapsed = Math.Max(0, now - last);
            last = Math.Max(last, now);
            if (Rate == 0 || replay) return;
            for (;;)
            {
                double limit = NextAlarmUt;
                double end = Ut + elapsed * Rate;
                if (!ValidTime(end)) throw new OverflowException("Time exceeded supported range");
                if (limit > end)
                {
                    Ut = end;
                    return;
                }
                // Only the segment leading up to the event runs at warp.
                double at = Math.Max(Ut, limit);
                elapsed = Math.Max(0, elapsed - (at - Ut) / Rate);
                Ut = at;
                foreach (var p in players.Values)
                {
                    if (p.Alarm > Ut) continue;
                    p.Fired = p.Alarm;
                    p.Alarm = double.PositiveInfinity;
                }
                ChangeRate(1);
            }
        }

        private void ChangeRate(int rate)
        {
            if (Rate > 1 && rate <= 1) LastStopUt = Ut;
            rampOwner = null;
            Rate = rate;
            Revise(true);
        }

        private void Revise(bool control)
        {
            Revision = checked(Revision + 1);
            if (control) controlRevision = Revision;
            dirty = true;
        }

        private static bool ValidTime(double n) => n >= 0 && !double.IsInfinity(n);

        private static string Digest(string value)
        {
            using (var hash = SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(Encoding.ASCII.GetBytes(value)));
        }

        private void Restore()
        {
            var f = File.ReadAllText(path).Split('|');
            if (f.Length != 4 || f[0] != "NSP1" || Digest(f[0] + "|" + f[1] + "|" + f[2]) != f[3] ||
                !double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var ut) ||
                !ValidTime(ut) || !long.TryParse(f[2], NumberStyles.None, CultureInfo.InvariantCulture, out var rev) ||
                rev < 1 || rev == long.MaxValue)
                throw new InvalidDataException("Invalid NSP clock checkpoint");
            Ut = ut;
            Revision = rev;
        }

        private void SaveIfDue()
        {
            if (!dirty && (Rate == 0 || last - savedAt < (Rate > 1 ? 0.25 : 1.0))) return;
            string body = "NSP1|" + Ut.ToString("R", CultureInfo.InvariantCulture) +
                          "|" + Revision.ToString(CultureInfo.InvariantCulture);
            byte[] bytes = Encoding.ASCII.GetBytes(body + "|" + Digest(body));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
            savedAt = last;
            dirty = false;
        }
    }
}
