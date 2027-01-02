using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using LoadType = KSP.UI.Screens.CraftBrowserDialog.LoadType;
using CraftMerge = global::Nsp.Editor.CraftMerge;

namespace LmpClient.Nsp
{
    // Only call on KSP's main thread. Use the editor's own in-memory "Load"
    // and "New" paths so it also resets the FSM, staging, crew and undo stack.
    // Pin the exact overloads shared by stock 1.12.5 and Retooled. Never fall
    // back to loading a file or mutating the list of live Unity parts.
    internal static class EditorAdapter
    {
        private const BindingFlags Instance = BindingFlags.NonPublic | BindingFlags.Instance;
        private static readonly MethodInfo Load = typeof(EditorLogic).GetMethod("ShipToLoadSelected",
            Instance, null, new[] { typeof(ConfigNode), typeof(LoadType) }, null);
        private static readonly MethodInfo Clear = typeof(EditorLogic).GetMethod("OnNewShipConfirm",
            Instance, null, Type.EmptyTypes, null);
        // 1.12.5 requires StreamWriter. Retooled widened this to TextWriter.
        private static readonly MethodInfo Write = typeof(ConfigNode).GetMethod("WriteRootNode",
            Instance, null, new[] { typeof(TextWriter) }, null) ??
            typeof(ConfigNode).GetMethod("WriteRootNode", Instance, null, new[] { typeof(StreamWriter) }, null);

        internal static bool Applying { get; private set; }
        internal static bool Ready => HighLogic.LoadedSceneIsEditor && EditorDriver.fetch != null &&
            !EditorDriver.fetch.restartingEditor && EditorLogic.fetch != null &&
            EditorLogic.fetch.FSMStarted && EditorLogic.fetch.ship != null &&
            Load != null && Clear != null && Write != null;

        internal static bool Busy
        {
            get
            {
                if (Applying || !Ready) return true;
                var editor = EditorLogic.fetch;
                // Do not publish a temporary cut or replace the craft under a drag.
                // Move/rotate gizmos can remain selected even after releasing the mouse.
                return Input.GetMouseButton(0) || Input.GetMouseButton(1) ||
                    editor.NameOrDescriptionFocused() || editor.currentStateName == "st_place" ||
                    editor.currentStateName == "st_root_select" ||
                    (editor.EditorConstructionMode == ConstructionMode.Place && EditorLogic.SelectedPart != null) ||
                    Part.allParts.Count > editor.ship.parts.Count;
            }
        }

        // KSP keeps craftID (including link/sym/attN/srfN references), but
        // assigns the current building and may remap persistent IDs locally.
        // Restore the wire metadata only in our detached snapshot. Never alter
        // FlightGlobals' IDs or rotate the actual craft when crossing buildings.
        private static WeakReference loadedShip;
        private static string facility, vesselId;
        private static readonly Dictionary<string,string> PartIds = new Dictionary<string,string>();

        private static ConfigNode Snapshot(ShipConstruct ship)
        {
            if (ship.parts.Count == 0) return null;
            var node = ship.SaveShip();
            if (node == null) throw new InvalidOperationException("KSP could not snapshot the ship");
            if (ReferenceEquals(loadedShip?.Target, ship))
            {
                node.SetValue("type", facility, true);
                if (!string.IsNullOrEmpty(vesselId)) node.SetValue("persistentId", vesselId, true);
                foreach (var part in node.GetNodes("PART"))
                    if (PartIds.TryGetValue(part.GetValue("part"), out var id))
                        part.SetValue("persistentId", id, true);
            }
            return node;
        }

        internal static string Read()
        {
            if (Busy) return null;
            try
            {
                var editor = EditorLogic.fetch;
                if (!editor.AreAllPartsConnected()) return null;
                var node = Snapshot(editor.ship);
                if (node == null) return string.Empty;
                return Serialize(node);
            }
            catch (Exception e)
            {
                Warn("read", e);
                return null;
            }
        }

        // ConfigNode.ToString wraps its root. Use the same unwrapped
        // serialization as a .craft on disk without touching the save.
        private static string Serialize(ConfigNode node)
        {
            using (var buffer = new MemoryStream())
            using (var writer = new StreamWriter(buffer, new UTF8Encoding(false)))
            {
                Write.Invoke(node, new object[] { writer });
                writer.Flush();
                return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length).Replace("\r\n", "\n");
            }
        }

        private static void Install(EditorLogic editor, ConfigNode node)
        {
            var ids = new Dictionary<string,string>();
            if (node != null)
            {
                foreach (var part in node.GetNodes("PART"))
                    ids.Add(part.GetValue("part"), part.GetValue("persistentId"));
                if (ids.Count == 0) throw new InvalidDataException();
                Load.Invoke(editor, new object[] { node, LoadType.Normal });
            }
            else Clear.Invoke(editor, null);

            var ship = editor.ship;
            if (ship == null || ship.parts.Count != ids.Count)
                throw new InvalidOperationException("KSP rejected the ship");
            foreach (var part in ship.parts)
            {
                var key = part.partInfo.name + "_" + part.craftID.ToString(CultureInfo.InvariantCulture);
                if (!ids.ContainsKey(key)) throw new InvalidOperationException("KSP replaced a part");
            }
            loadedShip = node == null ? null : new WeakReference(ship);
            facility = node?.GetValue("type");
            vesselId = node?.GetValue("persistentId");
            PartIds.Clear();
            foreach (var pair in ids)
                if (!string.IsNullOrEmpty(pair.Value)) PartIds.Add(pair.Key, pair.Value);
        }

        internal static bool Apply(string craft)
        {
            if (Busy || !CraftMerge.Valid(craft)) return false;
            var editor = EditorLogic.fetch;
            Applying = true;
            try
            {
                ConfigNode target = null;
                if (craft.Length != 0)
                {
                    target = ConfigNode.Parse(craft);
                    if (target == null || !target.HasNode("PART")) return false;
                    // Stock loader can silently discard unavailable parts.
                    // Resolve every name before it destroys the old construct.
                    foreach (var part in target.GetNodes("PART"))
                    {
                        string key = part.GetValue("part");
                        int split = key?.LastIndexOf('_') ?? -1;
                        if (split <= 0 || PartLoader.getPartInfoByName(key.Substring(0,split)) == null)
                            return false;
                    }
                }
                if (!editor.AreAllPartsConnected()) return false;
                var before = Snapshot(editor.ship);
                if (target == null && before == null) return true;
                try
                {
                    Install(editor, target);
                    return true;
                }
                catch (Exception e)
                {
                    Warn("load", e);
                    Install(editor, before);
                    return false;
                }
            }
            catch (Exception e)
            {
                Warn("apply", e);
                return false;
            }
            finally { Applying = false; }
        }

        private static void Warn(string operation, Exception error)
        {
            Debug.LogWarning("[NSP] Editor " + operation + " failed (" + error.GetBaseException().GetType().Name + ")");
        }
    }
}
