using System;
using System.Collections.Generic;
using System.Linq;

namespace Nsp.Server
{
    // Disposable, single-writer observer. Each disjoint lineage uses its own
    // ledger and revision counter. Neither clocks nor ledger IDs cross a restart.
    // Observe only the two lab fixtures. No stock packet is authorized here.
    internal sealed class FleetShadow
    {
        internal enum Kind { Couple, Undock, Decouple }
        private const int MaxVessels = 128, MaxEvents = 256, MaxSamples = 16;
        private readonly Guid session = Guid.NewGuid();
        private readonly Action<string> report;
        private readonly Dictionary<Guid, List<Sample>> history = new Dictionary<Guid, List<Sample>>();
        private readonly Dictionary<Guid, Group> lineage = new Dictionary<Guid, Group>();
        private readonly HashSet<uint> claimed = new HashSet<uint>();
        private readonly Dictionary<Intent, Pending> events = new Dictionary<Intent, Pending>();
        private int groupCount;
        internal int Transitions { get; private set; }
        internal int Duplicates { get; private set; }

        private sealed class Group
        {
            internal int Number;
            internal double LastTime = -1;
            internal FleetLedger Ledger;
        }
        private readonly record struct Sample(double Time, uint[] Parts);
        private readonly record struct Intent(Kind Kind, Guid Main, Guid Peer, uint Pin, uint Other, double Time);
        private sealed class Pending
        {
            internal Guid Operation = Guid.NewGuid();
            internal Group Group;
            internal Dictionary<Guid, long> Expected;
            internal bool Done;
        }

        internal FleetShadow(Action<string> report) { this.report = report; }

        internal void Proto(Guid id, double time, byte[] bytes, int length)
        {
            if (!double.IsFinite(time) || time < 0 || bytes == null || length <= 0 ||
                length > bytes.Length || length > 8*1024*1024) return;
            // Data may be a pooled buffer with trailing bytes. Keep only the
            // detached UID set, never a reference to the message or its text.
            var exact = bytes.AsSpan(0,length).ToArray();
            if (!VesselCheckpoint.Inspect(id, exact, out var ids, out var transient) || transient ||
                !(ids.Count is 3 or 5 or 6 or 12 or 17) || ids.Distinct().Count()!=ids.Count) return;
            ids.Sort();
            if (!history.TryGetValue(id, out var samples))
            {
                if (history.Count >= MaxVessels) return;
                history.Add(id, samples = new List<Sample>());
            }
            if (samples.Any(s=>s.Time==time && s.Parts.SequenceEqual(ids))) return;
            samples.Add(new Sample(time, ids.ToArray()));
            samples.Sort((x,y)=>y.Time.CompareTo(x.Time));
            if (samples.Count > MaxSamples) samples.RemoveAt(MaxSamples);
            foreach (var entry in events)
                if (!entry.Value.Done && (entry.Key.Main==id || entry.Key.Peer==id))
                    TryConfirm(entry.Key, entry.Value);
        }

        internal void Signal(Kind kind, Guid main, Guid peer, uint pin, uint other, double time)
        {
            if (main==Guid.Empty || peer==Guid.Empty || main==peer || pin==0 ||
                !double.IsFinite(time) || time<0 || (kind==Kind.Couple && (other==0 || pin==other))) return;
            var intent = new Intent(kind,main,peer,pin,other,time);
            // This exact wire tuple is a local observation key, not a protocol
            // operation ID. UT alone cannot identify simultaneous actions.
            if (events.ContainsKey(intent)) { Duplicates++; return; }
            if (events.Count >= MaxEvents) return;
            var pending = new Pending();
            events.Add(intent,pending);
            report("[NSP.Fleet] intent kind="+kind+" observed="+events.Count);
            TryConfirm(intent,pending);
        }

        private IEnumerable<uint[]> Samples(Guid id, double from, double to)
        {
            if (history.TryGetValue(id,out var samples))
                foreach (var s in samples)
                    if (s.Time>=from && s.Time<=to) yield return s.Parts;
        }

        private Group Resolve(Intent e)
        {
            bool merge = e.Kind==Kind.Couple;
            if (lineage.TryGetValue(e.Main,out var existing)) return existing;
            if (lineage.ContainsKey(e.Peer)) return null;
            var a = Samples(e.Main,0,e.Time).FirstOrDefault(p=>
                (merge ? p.Length==3 : p.Length==(e.Kind==Kind.Undock ? 6 : 17)) && p.Contains(e.Pin));
            if (a==null || claimed.Overlaps(a)) return null;
            var baseline = new Dictionary<Guid,uint[]> {{e.Main,a}};
            if (merge)
            {
                var b = Samples(e.Peer,0,e.Time).FirstOrDefault(p=>p.Length==3 && p.Contains(e.Other));
                if (b==null || claimed.Overlaps(b) || b.Intersect(a).Any()) return null;
                baseline.Add(e.Peer,b);
            }
            var group = new Group {Number=++groupCount,Ledger=new FleetLedger(session,0,baseline)};
            foreach (var pair in baseline) { lineage.Add(pair.Key,group); claimed.UnionWith(pair.Value); }
            return group;
        }

        private void TryConfirm(Intent e, Pending p)
        {
            var g = p.Group ?? Resolve(e);
            if (g==null) return;
            bool merge = e.Kind==Kind.Couple;
            var state = g.Ledger.Read();
            if (e.Time<=g.LastTime || !state.Parts.TryGetValue(e.Main,out var a) ||
                !a.Contains(e.Pin) || (lineage.TryGetValue(e.Peer,out var peerGroup) && peerGroup!=g))
            { p.Done=true; return; }
            if (merge)
            {
                if (a.Length!=3 || !state.Parts.TryGetValue(e.Peer,out var b) ||
                    b.Length!=3 || !b.Contains(e.Other)) return;
            }
            else if (state.Parts.ContainsKey(e.Peer) || a.Length!=(e.Kind==Kind.Undock ? 6 : 17)) return;
            if (p.Group==null)
            {
                p.Group=g;
                p.Expected=new Dictionary<Guid,long> {{e.Main,state.Versions[e.Main]}};
                if (merge) p.Expected.Add(e.Peer,state.Versions[e.Peer]);
            }
            // A port can take 5 s to settle. Never mix unrelated later snapshots.
            foreach (var main in Samples(e.Main,e.Time,e.Time+10))
            {
                if (merge)
                {
                    if (main.Length==6 && Apply(e,p,main,null)) return;
                    continue;
                }
                if (main.Length!=(a.Length==6 ? 3 : 5)) continue;
                foreach (var peer in Samples(e.Peer,e.Time,e.Time+10))
                    if (peer.Length==a.Length-main.Length && peer.Contains(e.Pin) && Apply(e,p,main,peer)) return;
            }
        }

        private bool Apply(Intent e, Pending p, uint[] main, uint[] peer)
        {
            var outputs = new Dictionary<Guid,uint[]> {{e.Main,main}};
            if (peer!=null) outputs.Add(e.Peer,peer);
            var result = p.Group.Ledger.Confirm(session,0,p.Operation,p.Expected,outputs);
            if (result.Code!=FleetLedger.Status.Committed) return false;
            p.Done=true;
            p.Group.LastTime=e.Time;
            lineage[e.Peer]=p.Group;
            Transitions++;
            report("[NSP.Fleet] observed kind="+e.Kind+" group="+p.Group.Number+
                " revision="+result.Revision+" parts="+(peer==null ? "3+3->6" :
                (main.Length+peer.Length)+"->"+main.Length+"+"+peer.Length));
            return true;
        }
    }
}
