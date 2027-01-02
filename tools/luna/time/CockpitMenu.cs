using System;
using System.Collections.Generic;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using UnityEngine;

namespace LmpClient.Nsp
{
    // Watching an occupied ship uses Luna's spectator path. Only a free
    // separated stage can request a new control lock from this menu.
    internal sealed class CockpitMenu : MonoBehaviour
    {
        private const string Hover = "NSP.CockpitMenu";
        private static CockpitMenu menu;
        private static readonly Color Gold = new Color(1f, .70f, .26f);
        private static readonly Color Blue = new Color(.055f, .09f, .14f, .98f);
        private static readonly Color Soft = new Color(.72f, .81f, .90f);
        private readonly List<Guid> ships = new List<Guid>();
        private readonly SplitSeat split = new SplitSeat();
        private bool open, hidden, hover, takeStage;
        private int? warpStep;
        private Guid pending, requested;
        private float nextList, timeout;
        private int page;
        private string error;
        private GUIStyle label;

        private static bool Available => ClockClient.HasClock && !ClockClient.Paused &&
            !(PauseMenu.exists && PauseMenu.isOpen) &&
            (HighLogic.LoadedScene == GameScenes.SPACECENTER ||
             HighLogic.LoadedScene == GameScenes.TRACKSTATION ||
             (HighLogic.LoadedSceneIsFlight && FlightGlobals.ready));

        internal static void StartMenu()
        {
            if (menu != null) return;
            var obj = new GameObject("NSP Cockpit");
            DontDestroyOnLoad(obj);
            menu = obj.AddComponent<CockpitMenu>();
            GameEvents.onHideUI.Add(menu.Hide);
            GameEvents.onShowUI.Add(menu.Show);
        }

        internal static void EndMenu()
        {
            FlightKeys.Joined = Guid.Empty;
            if (menu == null) return;
            GameEvents.onHideUI.Remove(menu.Hide);
            GameEvents.onShowUI.Remove(menu.Show);
            menu.LockPointer(false);
            menu.enabled = false;
            Destroy(menu.gameObject);
            menu = null;
        }

        private void Hide() { hidden = true; LockPointer(false); }
        private void Show() { hidden = false; }

        private void LockPointer(bool over)
        {
            if (hover == over) return;
            hover = over;
            if (over)
                InputLockManager.SetControlLock(ControlTypes.KSC_FACILITIES |
                    ControlTypes.TRACKINGSTATION_UI | ControlTypes.TARGETING, Hover);
            else InputLockManager.RemoveControlLock(Hover);
        }

        private static bool Remote(Guid id)
        {
            string owner = LockSystem.LockQuery.GetControlLockOwner(id);
            return !string.IsNullOrEmpty(owner) && owner != SettingsSystem.CurrentSettings.PlayerName;
        }

        internal static void Join(Guid vesselId)
        {
            if (menu != null) menu.Focus(vesselId);
        }

        private void Failed(string message)
        {
            FlightKeys.Joined = pending = Guid.Empty;
            error = message;
            open = true;
            nextList = 0;
        }

        private void Focus(Guid id)
        {
            if (!Available || pending != Guid.Empty) return;
            LockPointer(false);
            try
            {
                var v = FlightGlobals.FindVessel(id);
                if (id == Guid.Empty || !Remote(id) || v == null || v.isEVA || v.state == Vessel.State.DEAD)
                {
                    Failed("Nave indisponível. Confira a lista e tente de novo.");
                    return;
                }
                FlightFocus.Cancel();
                pending = id;
                timeout = UnityEngine.Time.realtimeSinceStartup + 30f;
                open = false;
                error = null;
                if (HighLogic.LoadedSceneIsFlight)
                {
                    // No call to SetActiveVessel when toggling on the current ship.
                    if (FlightGlobals.ActiveVessel != v && !FlightGlobals.SetActiveVessel(v))
                        Failed("Troca indisponível. Tente pela estação de rastreio.");
                    return;
                }
                var game = HighLogic.CurrentGame.Updated();
                var shipsInSave = game.flightState.protoVessels;
                int index = shipsInSave.FindIndex(p => p != null && p.vesselID == id);
                if (index < 0 || shipsInSave.FindLastIndex(p => p != null && p.vesselID == id) != index)
                {
                    Failed("Aguarde a sincronização da nave e tente de novo.");
                    return;
                }
                FlightDriver.StartAndFocusVessel(game, index);
            }
            catch (Exception ex)
            {
                LunaLog.LogWarning("NSP cockpit focus failed: " + ex.GetType().Name);
                Failed("Não foi possível abrir o voo. Tente de novo.");
            }
        }

        internal static bool Cycle(int direction)
        {
            if (menu == null || !Available || menu.pending != Guid.Empty || menu.split.Waiting ||
                ClockClient.Warping || !VesselCommon.IsSpectating) return false;
            var list = FlightGlobals.VesselsLoaded;
            int index = list.IndexOf(FlightGlobals.ActiveVessel);
            if (index < 0) return false;
            for (int n=1; n<list.Count; ++n)
            {
                var v = list[(index + direction*n + list.Count) % list.Count];
                if (v == null || v.packed || v.vesselSpawning || v.isEVA || v.state == Vessel.State.DEAD) continue;
                if (Remote(v.id)) { menu.Focus(v.id); return true; }
                if (menu.split.Eligible(v)) return TakeStage(v.id);
            }
            // Preserve KSP's ordinary switching for other unoccupied craft.
            return false;
        }

        internal static bool TakeStage(Guid id)
        {
            if (menu == null || !Available || menu.pending != Guid.Empty || !menu.split.Take(id)) return false;
            menu.LockPointer(false);
            menu.open = false;
            FlightFocus.Cancel();
            return true;
        }

        private void Update()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            FlightFocus.Tick();
            var result = split.Tick(now);
            if (result != null && Available) ScreenMessages.PostScreenMessage(result,3f,ScreenMessageStyle.UPPER_CENTER);
            if (pending != Guid.Empty && !ClockClient.Paused)
            {
                if (HighLogic.LoadedSceneIsFlight && FlightGlobals.ready &&
                    FlightGlobals.ActiveVessel != null && FlightGlobals.ActiveVessel.id == pending &&
                    VesselCommon.IsSpectating && Remote(pending)) pending = Guid.Empty;
                else if (now >= timeout || !Remote(pending))
                    Failed("Não foi possível confirmar o piloto da nave.");
            }
            if (!Available || hidden)
            {
                warpStep = null;
                requested = Guid.Empty;
                takeStage = false;
                LockPointer(false);
                return;
            }
            if (warpStep.HasValue)
            {
                ClockClient.MenuWarp(warpStep.Value);
                warpStep = null;
            }
            if (requested != Guid.Empty)
            {
                var id = requested;
                requested = Guid.Empty;
                if (takeStage)
                {
                    takeStage = false;
                    if (!TakeStage(id)) { error = "Estágio indisponível. Confira a lista."; nextList = 0; }
                }
                else Focus(id);
            }
            if (!open || now < nextList) return;
            nextList = now + .5f;
            ships.Clear();
            if (HighLogic.LoadedSceneIsFlight)
                foreach (var candidate in FlightGlobals.VesselsLoaded)
                    if (split.Eligible(candidate)) ships.Add(candidate.id);
            foreach (var control in LockSystem.LockQuery.GetAllControlLocks())
            {
                if (!Remote(control.VesselId)) continue;
                var v = FlightGlobals.FindVessel(control.VesselId);
                if (v != null && !v.isEVA && v.state != Vessel.State.DEAD) ships.Add(v.id);
            }
            ships.Sort();
            page = Mathf.Clamp(page, 0, Mathf.Max(0, (ships.Count - 1) / 3));
        }

        private static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void Text(Rect r, string text, int size, Color tint, bool bold = false, bool center = false)
        {
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            label.normal.textColor = tint;
            label.alignment = center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            GUI.Label(r, text, label);
        }

        private bool Button(Rect r, string title, bool primary = false)
        {
            bool over = r.Contains(Event.current.mousePosition);
            Fill(r, primary ? (over ? new Color(1f,.81f,.50f) : Gold) :
                (over ? new Color(.21f,.32f,.45f) : new Color(.13f,.21f,.31f)));
            Text(r, title, 13, primary ? Blue : Color.white, true, true);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        private void DrawShip(Guid id, float y)
        {
            var vessel = FlightGlobals.FindVessel(id);
            if (split.Eligible(vessel))
            {
                Fill(new Rect(12,y,400,64), new Color(.085f,.135f,.20f));
                Text(new Rect(23,y+6,215,24), vessel.vesselName, 15, Color.white, true);
                Text(new Rect(23,y+31,215,24), "Estágio livre · " + vessel.parts.Count + " peças", 13, Soft);
                if (Button(new Rect(240,y+17,160,30), "Assumir estágio", true))
                {
                    requested = id;
                    takeStage = true;
                }
                return;
            }
            if (vessel == null || !Remote(id)) return;
            bool here = HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel == vessel;
            Fill(new Rect(12,y,400,64), new Color(.085f,.135f,.20f));
            Text(new Rect(23,y+6,250,24), vessel.vesselName, 15, Color.white, true);
            Text(new Rect(23,y+31,250,24), LockSystem.LockQuery.GetControlLockOwner(id), 13, Soft);
            var action = new Rect(286,y+17,114,30);
            if (here) Text(action, "Assistindo", 13, Gold, true, true);
            else if (Button(action, "Assistir", true)) requested = id;
        }

        private void Draw()
        {
            if (label == null) label = new GUIStyle(GUI.skin.label)
            {
                richText = false, wordWrap = false, clipping = TextClipping.Clip,
                padding = new RectOffset()
            };
            string mode = pending != Guid.Empty || split.Waiting ? "Conectando…" :
                VesselCommon.IsSpectating ? "Espectador" : "Tripulação";
            var tab = new Rect(0,0,168,32);
            int end = Mathf.Min(ships.Count, page * 3 + 3);
            int count = Mathf.Max(1, end - page * 3);
            var box = new Rect(0,37,424,134 + count * 72);
            LockPointer(tab.Contains(Event.current.mousePosition) ||
                (open && box.Contains(Event.current.mousePosition)));
            Fill(tab, tab.Contains(Event.current.mousePosition) ? new Color(.10f,.17f,.27f) : Blue);
            Fill(new Rect(0,0,4,32), Gold);
            Text(new Rect(15,0,44,32), "NSP", 15, Gold, true);
            Text(new Rect(57,0,112,32), mode, 13, Color.white);
            if (GUI.Button(tab, GUIContent.none, GUIStyle.none) && pending == Guid.Empty)
            {
                open = !open;
                error = null;
                nextList = 0;
            }
            if (!open) return;
            Fill(box, Blue);
            Text(new Rect(14,45,285,28), "Naves em voo", 18, Color.white, true);
            if (page > 0 && Button(new Rect(305,46,28,26), "<")) { --page; return; }
            if (end < ships.Count && Button(new Rect(340,46,28,26), ">")) { ++page; return; }
            if (Button(new Rect(383,46,28,26), "×")) { open = false; return; }
            if (ships.Count == 0)
                Text(new Rect(16,86,390,52), "Nenhum outro jogador está pilotando agora.", 14, Soft);
            for (int i = page * 3; i < end; ++i)
                DrawShip(ships[i], 84 + (i - page * 3) * 72);
            float y = box.yMax - 76;
            Text(new Rect(15,y,235,28), "Tempo de todos  ·  " + ClockClient.Current.Rate + "×", 15, Soft, true);
            if (Button(new Rect(255,y,42,28), "−")) warpStep = -1;
            if (Button(new Rect(302,y,60,28), "1×", true)) warpStep = 0;
            if (Button(new Rect(367,y,42,28), "+")) warpStep = 1;
            Text(new Rect(15,box.yMax-37,397,27), error ??
                "Só o piloto controla a nave. A câmera é sua.", 13, error == null ? Soft : Gold);
        }

        private void OnGUI()
        {
            if (hidden || !Available) return;
            int depth = GUI.depth;
            var previous = GUI.matrix;
            var tint = GUI.color;
            try
            {
                GUI.depth = -4000;
                float scale = Mathf.Min(1.35f, Screen.width / 960f, Screen.height / 540f);
                scale = Mathf.Clamp(scale, .68f, 1.35f);
                GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * .18f, 72 * scale, 0),
                    Quaternion.identity, new Vector3(scale, scale, 1));
                Draw();
            }
            finally
            {
                GUI.color = tint;
                GUI.matrix = previous;
                GUI.depth = depth;
            }
        }
    }
}
