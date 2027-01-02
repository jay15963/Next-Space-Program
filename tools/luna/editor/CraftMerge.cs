using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Nsp.Editor
{
    // The editor and the server use the same conservative three-way merge.
    // KSP's part field (name_craftID) is the key. Do not key by list index,
    // vessel flightID or the persistentId remapped by the local editor.
    internal static class CraftMerge
    {
        private const int MaxBytes = 2 * 1024 * 1024;
        private static readonly Encoding Utf8 = new UTF8Encoding(false,true);

        private sealed class Document
        {
            public readonly Dictionary<string,string> Header = new Dictionary<string,string>();
            public readonly Dictionary<string,Piece> Parts = new Dictionary<string,Piece>();
            public string Root;
            public readonly List<string> Order = new List<string>();
        }

        // Treat an entire part, including its resource/module/action nodes,
        // as one edit. The only exception is the list of physical connections.
        private sealed class Piece
        {
            public string Key, Body;
            public readonly Dictionary<string,string> Connections = new Dictionary<string,string>();
        }

        internal static bool Valid(string craft) => Parse(craft) != null;

        private static string Get(Dictionary<string,string> map,string key) =>
            map.TryGetValue(key,out var value) ? value : null;

        private static bool Number(string s,out uint value) =>
            uint.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out value) && value != 0;

        private static bool Vector(string value,int n)
        {
            string[] values = value.Split(',');
            if (values.Length != n) return false;
            bool nonzero = false;
            foreach (var item in values)
            {
                if (!float.TryParse(item,NumberStyles.Float,CultureInfo.InvariantCulture,out var f)
                    || float.IsNaN(f) || float.IsInfinity(f)) return false;
                nonzero |= f != 0;
            }
            return n != 4 || nonzero;
        }

        // KSP writes an optional "_x|y|z_..." suffix on stack nodes and
        // optional ",collider,..." data on surface attachments.
        private static string AnchorTarget(string key,string value)
        {
            int comma = value.IndexOf(',');
            if (comma < 0) return null;
            string target = value.Substring(comma+1).Split(',')[0].Trim();
            if (key == "attN" && target.Contains("|"))
            {
                int end = target.LastIndexOf('_',target.IndexOf('|'));
                if (end < 0) return null;
                target = target.Substring(0,end);
            }
            return target;
        }

        private static Document Parse(string craft)
        {
            if (craft == null || craft.Length > MaxBytes || craft.IndexOf('\0') >= 0) return null;
            var doc = new Document();
            if (craft.Length == 0) return doc;
            try { if (Utf8.GetByteCount(craft) > MaxBytes) return null; }
            catch (EncoderFallbackException) { return null; }

            var incoming = new Dictionary<string,string>();
            var ids = new HashSet<uint>();
            var persistent = new HashSet<uint>();
            var body = new StringBuilder();
            Piece piece = null;
            int depth=0, lines=0;
            bool open=false, pos=false, rot=false;
            using (var reader = new StringReader(craft))
            {
                string line;
                while ((line=reader.ReadLine()) != null)
                {
                    if (++lines > 180000 || line.Length > 131072) return null;
                    line = line.Trim();
                    if (line.Length == 0 || line.StartsWith("//",StringComparison.Ordinal)) continue;
                    if (open)
                    {
                        if (line != "{" || ++depth > 48) return null;
                        if (depth > 1) body.Append("{\n");
                        open=false;
                        continue;
                    }
                    if (line == "}") {
                        if (--depth < 0) return null;
                        if (depth > 0) { body.Append("}\n"); continue; }
                        if (piece.Key == null || !pos || !rot || doc.Parts.ContainsKey(piece.Key)) return null;
                        piece.Body=body.ToString();
                        doc.Order.Add(piece.Key);
                        doc.Parts.Add(piece.Key,piece);
                        piece=null;
                        continue;
                    }

                    int eq=line.IndexOf('=');
                    if (eq < 0)
                    {
                        if (line.IndexOfAny(new[]{'{','}'}) >= 0 || line.Length > 256) return null;
                        if (depth == 0)
                        {
                            if (line != "PART" || doc.Parts.Count >= 8192) return null;
                            piece=new Piece();
                            body.Clear();
                            pos=rot=false;
                        }
                        else body.Append(line).Append('\n');
                        open=true;
                        continue;
                    }
                    if (eq == 0 || eq > 256) return null;
                    string key=line.Substring(0,eq).TrimEnd(), value=line.Substring(eq+1).TrimStart();
                    if (key.IndexOfAny(new[]{'{','}'}) >= 0) return null;
                    if (depth == 0)
                    {
                        if (doc.Header.ContainsKey(key) || doc.Header.Count>=256) return null;
                        doc.Header.Add(key,value);
                        continue;
                    }
                    if (depth == 1)
                    {
                        if (key == "part")
                        {
                            int sep=value.LastIndexOf('_');
                            if (piece.Key != null || sep <= 0 || value.Length>256 ||
                                !Number(value.Substring(sep+1),out var id) || !ids.Add(id)) return null;
                            piece.Key=value;
                        }
                        if (piece.Key == null) return null;
                        if (key == "persistentId" && (!Number(value,out var pid) || !persistent.Add(pid))) return null;
                        if (key == "pos") { if (pos || !Vector(value,3)) return null; pos=true; }
                        if (key == "rot") { if (rot || !Vector(value,4)) return null; rot=true; }
                        if (key == "link" || key == "sym" || key == "attN" || key == "srfN")
                        {
                            string slot = value, other = value;
                            if (key == "attN" || key == "srfN")
                            {
                                other=AnchorTarget(key,value);
                                if (string.IsNullOrEmpty(other)) return null;
                                slot=value.Substring(0,value.IndexOf(',')).Trim();
                            }
                            if ((slot.Length == 0 && key != "srfN") || slot.Length>256 || other.Length>256 || other == piece.Key) return null;
                            if (key == "link")
                            {
                                if (incoming.ContainsKey(other)) return null;
                                incoming.Add(other,piece.Key);
                            }
                            string connector=key+"="+slot;
                            if (piece.Connections.ContainsKey(connector)) return null;
                            piece.Connections.Add(connector,key+" = "+value);
                            continue;
                        }
                    }
                    body.Append(key).Append(" = ").Append(value).Append('\n');
                }
            }
            if (open || depth != 0 || doc.Order.Count == 0 || !doc.Header.ContainsKey("ship") ||
                (Get(doc.Header,"type")!="VAB" && Get(doc.Header,"type")!="SPH")) return null;
            if (incoming.Count != doc.Order.Count-1) return null;
            doc.Root=doc.Order.FirstOrDefault(key=>!incoming.ContainsKey(key));
            if (doc.Root==null) return null;

            // One connected, acyclic tree. Stock craft can list a child before
            // its parent. Surface attachments and symmetry are not tree edges.
            var todo=new Stack<string>();
            todo.Push(doc.Root);
            int count=0;
            while (todo.Count > 0)
            {
                if (!doc.Parts.TryGetValue(todo.Pop(),out var part) || ++count > doc.Order.Count) return null;
                foreach (var edge in part.Connections)
                {
                    int eq=edge.Key.IndexOf('=');
                    string tag=edge.Key.Substring(0,eq);
                    string target=edge.Key.Substring(eq+1);
                    if (tag=="link") todo.Push(target);
                    else
                    {
                        if (tag!="sym")
                        {
                            target=AnchorTarget(tag,edge.Value);
                            if (target=="Null_0") continue; // explicitly unoccupied port
                        }
                        if (!doc.Parts.ContainsKey(target)) return null;
                    }
                }
            }
            return count==doc.Order.Count ? doc : null;
        }

        private static bool Same(Piece x,Piece y) =>
            x == y || (x != null && y != null && x.Body == y.Body &&
            x.Connections.Count == y.Connections.Count &&
            x.Connections.All(kv=>Get(y.Connections,kv.Key)==kv.Value));

        private static bool MergeFields(Dictionary<string,string> first,Dictionary<string,string> live,
                                        Dictionary<string,string> edit,bool header,StringBuilder dest)
        {
            foreach (string key in live.Keys.Union(edit.Keys))
            {
                string baseline=Get(first,key), a=Get(live,key), b=Get(edit,key);
                if (a!=b && a!=baseline && b!=baseline && !(header && key=="size")) return false;
                string value = a==baseline ? b : a;
                if (value == null) continue;
                if (header) dest.Append(key).Append(" = ");
                dest.Append(value).Append('\n');
            }
            return true;
        }

        internal static bool TryMerge(string original,string current,string incoming,out string merged)
        {
            merged=null;
            var first=Parse(original);
            if (first==null) return false;
            var live=current==original ? first : Parse(current);
            if (live==null) return false;
            var edit=incoming==original ? first : incoming==current ? live : Parse(incoming);
            if (edit==null) return false;
            if (original==current) { merged=incoming; return true; }
            if (original==incoming || current==incoming) { merged=current; return true; }

            // New, clear and re-root are whole-project operations. A stale copy
            // must never replace another user's new ship.
            if (first.Order.Count==0 || live.Order.Count==0 || edit.Order.Count==0 ||
                first.Root!=live.Root || first.Root!=edit.Root) return false;
            var result=new StringBuilder();
            if (!MergeFields(first.Header,live.Header,edit.Header,true,result)) return false;
            foreach (string key in live.Order.Union(edit.Order))
            {
                first.Parts.TryGetValue(key,out var baseline);
                live.Parts.TryGetValue(key,out var a);
                edit.Parts.TryGetValue(key,out var b);
                // Two independent creations can reuse a local craftID.
                // Identical payloads on different mounts are still ambiguous.
                if (baseline==null && a!=null && b!=null) return false;
                Piece keep;
                if (Same(a,b) || Same(b,baseline)) keep=a;
                else if (Same(a,baseline)) keep=b;
                else
                {
                    // Concurrent additions to different ports on an otherwise
                    // unchanged parent. Reject a changed mount, delete vs edit,
                    // and both players trying to occupy the same named port.
                    if (baseline==null || a==null || b==null ||
                        baseline.Body!=a.Body || baseline.Body!=b.Body) return false;
                    result.Append("PART\n{\n").Append(baseline.Body);
                    if (!MergeFields(baseline.Connections,a.Connections,b.Connections,false,result)) return false;
                    result.Append("}\n");
                    continue;
                }
                if (keep==null) continue;
                result.Append("PART\n{\n").Append(keep.Body);
                foreach (string link in keep.Connections.Values) result.Append(link).Append('\n');
                result.Append("}\n");
            }
            // Even disjoint-looking edits can form a cycle after reparenting.
            string text=result.ToString();
            if (!Valid(text)) return false;
            merged=text;
            return true;
        }
    }
}
