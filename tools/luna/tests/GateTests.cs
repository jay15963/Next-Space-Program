// Isolated unit tests. Compile together with NspRetooled.cs, never as part of the game.
using System;
using System.Collections.Generic;
using LmpClient.Utilities;

internal static class Versioning
{
    public static int BuildID = 11134;
}

namespace UnityEngine
{
    internal static class Debug
    {
        public static void Log(object value) { }
        public static void LogError(object value) { }
    }
}

internal sealed class ConfigNode
{
    private readonly Dictionary<string, string> values = new Dictionary<string, string>();
    private readonly Dictionary<string, ConfigNode> nodes = new Dictionary<string, ConfigNode>();
    internal ConfigNode AddNode(string name) => nodes[name] = new ConfigNode();
    internal void AddValue(string name, string value) => values.Add(name, value);
    internal ConfigNode GetNode(string name) => nodes.TryGetValue(name, out var n) ? n : null;
    internal string GetValue(string name) => values.TryGetValue(name, out var v) ? v : null;
}

namespace LmpClient.Extensions
{
    internal static class FakeSerializer
    {
        internal static string Mode;
        internal static int Writes;
        private static ConfigNode original;

        internal static byte[] Serialize(this ConfigNode node)
        {
            Writes++;
            if (Mode == "missing") throw new MissingMethodException();
            original = node;
            return Mode == "empty" ? Array.Empty<byte>() : new byte[] { 1 };
        }
        internal static void SerializeToArray(this ConfigNode node, byte[] data, out int length)
        {
            data[0] = 2;
            length = Mode == "oversize" ? data.Length + 1 : 1;
        }
        internal static ConfigNode DeserializeToConfigNode(this byte[] data, int length)
        {
            if (Mode == "corrupt" && data[0] == 2) return new ConfigNode();
            return original;
        }
    }
}

internal static class GateTests
{
    // Run each case in a fresh process, just like a KSP restart.
    public static int Main(string[] args)
    {
        var mode = args[0];
        LmpClient.Extensions.FakeSerializer.Mode = mode;
        var version = new Version(1, 13, mode == "unknown" ? 1 : 0);
        if (mode == "wrongbuild") Versioning.BuildID++;
        bool expected = mode == "success";
        int writes = mode == "unknown" || mode == "wrongbuild" ? 0 : 1;
        if (NspRetooled.Supports(version) != expected ||
            NspRetooled.Supports(version) != expected ||
            LmpClient.Extensions.FakeSerializer.Writes != writes) return 1;
        Console.WriteLine("PASS " + mode);
        return 0;
    }
}
