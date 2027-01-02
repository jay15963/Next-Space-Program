// In-memory store around the real ClockPlugin, ExitStore and ExitImage.
// With LUNA the vessel graph is the official Server.dll and LunaConfigNode.
// Without it, this file models only the calls made by ExitImage.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Graph = Server.System.Vessel.Classes.Vessel;

namespace LmpCommon.Message.Data.Vessel
{
    public class VesselBaseMsgData { public Guid VesselId; }
    public sealed class VesselPacket : LmpCommon.Message.Interface.IClientMessageBase
    {
        public object Data { get; set; }
        public bool VersionMismatch => false;
        public bool Handled { get; set; }
    }
}

namespace Server.System
{
    public static class VesselContext
    {
        public static readonly ConcurrentDictionary<Guid,byte> RemovedVessels = new ConcurrentDictionary<Guid,byte>();
    }
    public static class VesselStoreSystem
    {
        // The marker and the lock that Add-OrderedWriters exposes on the host.
        public const bool NspOrderedWriters = true;
        public static readonly object BackupLock = new object();
        public static readonly ConcurrentDictionary<Guid,Graph> CurrentVessels = new ConcurrentDictionary<Guid,Graph>();
    }
}

#if !LUNA
namespace LunaConfigNode
{
    public sealed class Entry<T>
    {
        public string Key;
        public T Value;
    }
}
namespace LunaConfigNode.CfgNode
{
    public sealed class ConfigNode
    {
        private readonly List<Entry<string>> values = new List<Entry<string>>();
        private readonly List<Entry<ConfigNode>> nodes = new List<Entry<ConfigNode>>();

        private ConfigNode() { }
        public ConfigNode(string text)
        {
            var open = new Stack<ConfigNode>();
            open.Push(this);
            string name = null;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                int at = line.IndexOf('=');
                if (line == "{") { var n = new ConfigNode(); open.Peek().nodes.Add(new Entry<ConfigNode>{Key=name,Value=n}); open.Push(n); }
                else if (line == "}") open.Pop();
                else if (at > 0) open.Peek().values.Add(new Entry<string>{Key=line.Substring(0,at).Trim(),Value=line.Substring(at+1).Trim()});
                else if (line.Length > 0) name = line;
            }
            if (open.Count != 1) throw new FormatException("Unbalanced node");
        }
        public IEnumerable<Entry<string>> GetValues(string key) => values.Where(v => v.Key == key).ToArray();
        public IEnumerable<Entry<ConfigNode>> GetNodes(string key) => nodes.Where(n => n.Key == key).ToArray();
        public void UpdateValue(string key, string value) => values.Single(v => v.Key == key).Value = value;
        internal void Write(StringBuilder s)
        {
            foreach (var v in values) s.Append(v.Key).Append(" = ").Append(v.Value).Append('\n');
            foreach (var n in nodes) { s.Append(n.Key).Append("\n{\n"); n.Value.Write(s); s.Append("}\n"); }
        }
    }
}
namespace Server.System.Vessel.Classes
{
    using LunaConfigNode;
    using LunaConfigNode.CfgNode;
    public sealed class Vessel
    {
        // Runs once while ExitImage is parsing, outside the clock lock.
        public static Action During;
        private readonly ConfigNode root;
        public Vessel(ConfigNode node) { root = node; }
        public Vessel(string text) : this(new ConfigNode(text)) { var f = During; During = null; f?.Invoke(); }
        public override string ToString() { var s = new StringBuilder(); root.Write(s); return s.ToString(); }
        public PartView GetPart(uint uid) => new PartView {
            Resources = new ResourceView { Part = root.GetNodes("PART")
                .Single(p => p.Value.GetValues("uid").Single().Value == uid.ToString()).Value } };
    }
    public sealed class PartView { public ResourceView Resources; }
    public sealed class ResourceView
    {
        internal ConfigNode Part;
        public Entry<ConfigNode> GetSingle(string name) => Part.GetNodes("RESOURCE")
            .Single(r => r.Value.GetValues("name").Single().Value == name);
    }
}
#endif
