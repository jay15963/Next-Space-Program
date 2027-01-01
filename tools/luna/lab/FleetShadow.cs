using System;
using System.Collections.Generic;
using System.Linq;

namespace Nsp.Server
{
    // Disposable, single-writer observer. Each disjoint lineage uses its own
    // ledger and revision counter. Neither clocks nor ledger IDs cross a restart.
    // Correlate UIDs only. No stock packet is authorized here.
    internal sealed class FleetShadow
    {
        internal enum Kind { Couple, Undock, Decouple }
        private const int MaxVessels = 128, MaxEvents = 256, MaxSamples = 16;
        private const int MaxParts = 65536, MaxBufferedParts = MaxParts * MaxSamples;
        internal int BufferedParts { get; private set; }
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
                ids.Count < 1 || ids.Count > MaxParts) return;
            ids.Sort();
            for (int i=1;i<ids.Count;i++) if (ids[i]==ids[i-1]) return;
            if (!history.TryGetValue(id, out var samples))
            {
                if (history.Count >= MaxVessels) return;
                history.Add(id, samples = new List<Sample>());
            }
            if (samples.Any(s=>s.Time==time && s.Parts.SequenceEqual(ids))) return;
            samples.Add(new Sample(time, ids.ToArray()));
            samples.Sort((x,y)=>y.Time.CompareTo(x.Time));
            BufferedParts += ids.Count;
            if (samples.Count > MaxSamples) DropOldest(samples);
            // Bound the combined history as well as each vessel. A saturated
            // observer can miss evidence. It must never truncate a composition.
            while (BufferedParts > MaxBufferedParts)
            {
                var oldest = history.Values.Where(list=>list.Count>0).MinBy(list=>list[^1].Time);
                DropOldest(oldest);
            }
            foreach (var entry in events)
                if (!entry.Value.Done && (entry.Key.Main==id || entry.Key.Peer==id))
                    TryConfirm(entry.Key, entry.Value);
        }

        private void DropOldest(List<Sample> samples)
        {
            BufferedParts -= samples[^1].Parts.Length;
            samples.RemoveAt(samples.Count-1);
        }

        internal void Signal(Kind kind, Guid main, Guid peer, uint pin, uint other, double time)
        {
            if ((kind!=Kind.Couple && kind!=Kind.Undock && kind!=Kind.Decouple) ||
                main==Guid.Empty || peer==Guid.Empty || main==peer || pin==0 ||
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

        private static bool Has(uint[] parts, uint uid) => Array.BinarySearch(parts,uid)>=0;

        // A proto received before its intent can describe the output at the
        // same UT. Only an undivided parent still contains the new child's
        // pin, and the docking inputs cannot already include both ports.
        private uint[] Input(Guid id, double time, uint pin, uint excluded)
        {
            if (!history.TryGetValue(id,out var samples)) return null;
            foreach (var s in samples)
            {
                if (s.Time>time) continue;
                if (Has(s.Parts,pin) && !Has(s.Parts,excluded)) return s.Parts;
                if (s.Time<time) break; // do not fall back to superseded parts
            }
            return null;
        }

        private Group Resolve(Intent e)
        {
            bool merge = e.Kind==Kind.Couple;
            if (lineage.TryGetValue(e.Main,out var existing)) return existing;
            if (lineage.ContainsKey(e.Peer)) return null;
            var a = Input(e.Main,e.Time,e.Pin,merge ? e.Other : 0);
            if (a==null || (!merge && a.Length<2) || claimed.Overlaps(a)) return null;
            var baseline = new Dictionary<Guid,uint[]> {{e.Main,a}};
            if (merge)
            {
                var b = Input(e.Peer,e.Time,e.Other,e.Pin);
                if (b==null || a.Length+b.Length>MaxParts || claimed.Overlaps(b) || b.Intersect(a).Any()) return null;
                baseline.Add(e.Peer,b);
            }
            // Do not reserve either vehicle on a mere intent. A cancelled
            // approach must not prevent a later match with a different peer.
            return new Group {Ledger=new FleetLedger(session,0,baseline)};
        }

        private void TryConfirm(Intent e, Pending p)
        {
            if (!Samples(e.Main,e.Time,e.Time+10).Any() ||
                (e.Kind!=Kind.Couple && !Samples(e.Peer,e.Time,e.Time+10).Any())) return;
            var g = p.Group ?? Resolve(e);
            if (g==null) return;
            bool merge = e.Kind==Kind.Couple;
            var state = g.Ledger.Read();
            if (e.Time<=g.LastTime || !state.Parts.TryGetValue(e.Main,out var a) ||
                !Has(a,e.Pin) || (lineage.TryGetValue(e.Peer,out var peerGroup) && peerGroup!=g))
            { p.Done=true; return; }
            uint[] b = null;
            if (merge)
            {
                if (!state.Parts.TryGetValue(e.Peer,out b) || a.Length+b.Length>MaxParts ||
                    !Has(b,e.Other)) return;
            }
            else if (state.Parts.ContainsKey(e.Peer) || a.Length<2) return;
            if (p.Group==null)
            {
                if (g.Number!=0) p.Group=g;
                p.Expected=new Dictionary<Guid,long> {{e.Main,state.Versions[e.Main]}};
                if (merge) p.Expected.Add(e.Peer,state.Versions[e.Peer]);
            }
            // A port can take 5 s to settle. Never mix unrelated later snapshots.
            foreach (var main in Samples(e.Main,e.Time,e.Time+10))
            {
                if (merge)
                {
                    if (main.Length==a.Length+b.Length && Apply(e,p,g,main,null,a.Length,b.Length)) return;
                    continue;
                }
                if (main.Length>=a.Length || Has(main,e.Pin)) continue;
                foreach (var peer in Samples(e.Peer,e.Time,e.Time+10))
                    if (peer.Length==a.Length-main.Length && Has(peer,e.Pin) &&
                        Apply(e,p,g,main,peer,a.Length,0)) return;
            }
        }

        private bool Apply(Intent e, Pending p, Group g, uint[] main, uint[] peer, int parentCount, int peerCount)
        {
            // Lengths and pin membership are only filters. Confirm compares
            // all UIDs against the inputs and rejects stale vessel revisions.
            var outputs = new Dictionary<Guid,uint[]> {{e.Main,main}};
            if (peer!=null) outputs.Add(e.Peer,peer);
            var result = g.Ledger.Confirm(session,0,p.Operation,p.Expected,outputs);
            if (result.Code!=FleetLedger.Status.Committed) return false;
            if (g.Number==0)
            {
                g.Number=++groupCount;
                lineage.Add(e.Main,g);
                claimed.UnionWith(main);
                if (peer!=null) claimed.UnionWith(peer);
            }
            p.Done=true;
            g.LastTime=e.Time;
            lineage[e.Peer]=g;
            Transitions++;
            report("[NSP.Fleet] observed kind="+e.Kind+" group="+g.Number+
                " revision="+result.Revision+" parts="+(peer==null ?
                parentCount+"+"+peerCount+"->"+main.Length : parentCount+"->"+main.Length+"+"+peer.Length));
            return true;
        }
    }
}
