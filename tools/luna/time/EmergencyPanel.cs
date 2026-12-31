using System;
using System.Linq;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using UnityEngine;
using Wire = global::Nsp.Time.Wire;

namespace LmpClient.Nsp
{
    // Scene-local. A client with a dead link cannot receive the server's
    // emergency frame. Keep Update (including the transport) running, and do
    // not let a timed-out Luna session keep simulating in its offline flight.
    internal sealed class LinkHold : MonoBehaviour
    {
        private const string Block = "NSP.LinkHold";
        private static LinkHold owner;
        internal static bool Active => owner != null;
        private float previous, started;

        internal static void Freeze() => Lock(false);

        // Only the server pause may hand over an already stopped flight.
        // A normal short outage must never steal the game's own pause.
        internal static void InheritEmergency() => Lock(true);

        private static void Lock(bool emergency)
        {
            if (!Active)
            {
                if (!emergency && UnityEngine.Time.timeScale <= 0) return;
                owner = new GameObject("NSP Link Hold").AddComponent<LinkHold>();
                owner.previous = emergency ? 1f : UnityEngine.Time.timeScale;
                owner.started = UnityEngine.Time.realtimeSinceStartup;
                InputLockManager.SetControlLock(ControlTypes.All, Block);
                LunaLog.LogWarning(emergency ? "NSP link hold: disconnected during emergency" :
                    "NSP link hold: waiting for server clock");
            }
            UnityEngine.Time.timeScale = 0;
        }

        private void LateUpdate()
        {
            if (owner == this) UnityEngine.Time.timeScale = 0;
        }

        private void Unlock()
        {
            if (owner != this) return;
            owner = null;
            InputLockManager.RemoveControlLock(Block);
            if (!EmergencyPanel.Visible && UnityEngine.Time.timeScale == 0)
                UnityEngine.Time.timeScale = previous;
        }

        private void OnDestroy() => Unlock();

        internal static void Release()
        {
            if (!Active) return;
            var old = owner;
            old.Unlock();
            Destroy(old.gameObject);
            LunaLog.Log("NSP link hold released");
        }

        private void OnGUI()
        {
            if (owner != this) return;
            bool offline = MainSystem.NetworkState == LmpCommon.Enums.ClientState.Disconnected;
            bool mayLeave = offline || UnityEngine.Time.realtimeSinceStartup - started >= 8;
            float width = Mathf.Min(620, Screen.width - 20), x = (Screen.width - width) / 2;
            float y = Mathf.Max(92, Screen.height * .20f);
            var area = new Rect(x, y, width, mayLeave ? 132 : 87);
            var color = GUI.color;
            bool enabled = GUI.enabled;
            GUI.enabled = true;
            GUI.color = new Color(.04f, .07f, .11f, .98f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = new Color(1, .69f, .25f);
            GUI.DrawTexture(new Rect(x, y, width, 4), Texture2D.whiteTexture);
            GUI.color = Color.white;
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter,
                wordWrap = true, fontSize = width < 490 ? 14 : 18 };
            style.normal.textColor = Color.white;
            GUI.Label(new Rect(x + 8, y + 5, width - 16, 75), offline ?
                "Conexão perdida. Voo local congelado.\nEntre novamente no servidor para retomar." :
                "Aguardando o servidor. Física local congelada.\nA pausa da partida ainda não foi confirmada.", style);
            if (mayLeave && GUI.Button(new Rect(x + (width - 240) / 2, y + 80, 240, 38),
                offline ? "Voltar ao menu" : "Desconectar e voltar ao menu"))
            {
                if (!offline) LmpClient.Network.NetworkConnection.Disconnect("Leaving stalled flight");
                MainSystem.Singleton.ForceQuit = true;
            }
            GUI.enabled = enabled;
            GUI.color = color;
        }
    }

    // Lives across scene changes. Input, networking and the warning must
    // still run when the physics clock (and therefore FixedUpdate) stops.
    internal sealed class EmergencyPanel : MonoBehaviour
    {
        private const string Block = "NSP.Emergency";
        private static EmergencyPanel panel;
        private Wire.Frame state;
        private string action, status;
        private bool switching, claimed, enteredFlight;
        private float retry, started;
        internal static bool Visible => panel != null && panel.state != null;

        internal static void Show(Wire.Frame frame)
        {
            if (panel == null)
            {
                var host = new GameObject("NSP Emergency");
                DontDestroyOnLoad(host);
                panel = host.AddComponent<EmergencyPanel>();
            }
            if (panel.state == null || frame.Incident != panel.state.Incident)
            {
                panel.action = panel.status = null;
                panel.enteredFlight = panel.claimed = panel.switching = false;
                LunaLog.Log($"NSP pause #{frame.Incident} UT={frame.Ut:F6}");
            }
            panel.state = frame;
            Hold();
        }

        internal static void Hold()
        {
            if (!Visible || !HighLogic.LoadedSceneIsGame) return;
            if (InputLockManager.GetControlLock(Block) == ControlTypes.None)
                InputLockManager.SetControlLock(ControlTypes.All, Block);
            UnityEngine.Time.timeScale = 0;
            if (Planetarium.fetch != null && Math.Abs(Planetarium.GetUniversalTime() - panel.state.Ut) > 0.000001)
                Planetarium.SetUniversalTime(panel.state.Ut);
        }

        // A packed vessel loaded during the pause has not run a physics
        // step yet. Its displayed altitude can be valid while the transform
        // still belongs to the previous floating origin. Use the stock orbit
        // at the frozen UT. Never adjust a flying pilot's live rigid body.
        private static readonly System.Reflection.MethodInfo RestartHold =
            typeof(Vessel).GetMethod("RestartPhysicsHold", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
                null, Type.EmptyTypes, null);

        // The clock can rewind the UT before the host rotates its body again.
        // A packed ship then has two valid altitude readings but its saved
        // ground position and the orbit's meridian refer to different frames.
        // Rotate BOTH vectors, never translate the CoM or a live rigid body.
        private static Vector3d Turn(Vector3d q, double c, double s) =>
            new Vector3d(c*q.x - s*q.y, s*q.x + c*q.y, q.z);

        private static bool Corroborated(Vessel selected, Vector3d local, double ut, double c, double s, out Guid witness)
        {
            witness = Guid.Empty;
            var body = selected.mainBody;
            foreach (var other in FlightGlobals.Vessels)
            {
                if (other == null || other == selected || other.mainBody != body) continue;
                LunaLog.Log(FormattableString.Invariant($"NSP corroboration loaded={other.loaded} packed={other.packed} controlled={LockSystem.LockQuery.ControlLockExists(other.id)} sit={other.situation} alt={other.altitude:F2} orbit={other.orbit?.epoch:F6}"));
                var owner = LockSystem.LockQuery.GetControlLockOwner(other.id);
                if (string.IsNullOrEmpty(owner) || owner != LockSystem.LockQuery.GetUpdateLockOwner(other.id) ||
                    !other.packed || other.orbit == null || other.protoVessel == null ||
                    other.protoVessel.vesselID != other.id || other.protoVessel.orbitSnapShot == null ||
                    other.orbit.referenceBody != body || other.situation != Vessel.Situations.FLYING ||
                    other.LandedOrSplashed || other.protoVessel.altitude <= 5000 ||
                    !LockSystem.LockQuery.ControlLockExists(other.id) ||
                    LockSystem.LockQuery.ControlLockBelongsToPlayer(other.id,SettingsSystem.CurrentSettings.PlayerName))
                    continue;
                // The remote stage is normally still on rails without a root
                // part when KSP hands the clock back to this client.
                var snapshot = other.protoVessel;
                var anchor = body.GetWorldSurfacePosition(snapshot.latitude,snapshot.longitude,snapshot.altitude) - body.position;
                var otherPos = other.orbit.getRelativePositionAtUT(ut);
                var delta = Turn(otherPos,c,s).xzy - anchor;
                // Different stages have different root-to-CoM heights.
                // Check their local eastward discrepancy independently.
                double residual = Vector3d.Dot(delta,Vector3d.Cross(Vector3d.up,anchor).normalized);
                double shift = (Turn(otherPos,c,s)-otherPos).magnitude;
                double range = (anchor-local).magnitude;
                LunaLog.Log(FormattableString.Invariant($"NSP second meridian range={range:F3} residual={residual:F3} diff={delta.magnitude:F3} phase={shift:F3} epoch={other.orbit.epoch-ut:F4}"));
                if (range > 50 && range < 2000 && Math.Abs(other.orbit.epoch-ut) < .05 &&
                    Math.Abs(snapshot.orbitSnapShot.epoch-ut) < .05 &&
                    delta.magnitude < 15 && Math.Abs(residual) < Math.Min(.5,.1*shift))
                {
                    witness = other.id;
                    return true;
                }
            }
            return false;
        }

        private void MatchMeridian(Vessel v, Vector3d expected, Vector3d original)
        {
            var body = v.mainBody;
            double ut = state.Ut;
            var orbit = v.orbit;
            string player = SettingsSystem.CurrentSettings.PlayerName;
            LunaLog.Log(FormattableString.Invariant($"NSP preflight scale={UnityEngine.Time.timeScale} packed={v.packed} rb={v.rootPart?.rb?.isKinematic} epoch={orbit.epoch-ut:F6} delta={(original-expected).magnitude:F4} agl={v.heightFromTerrain:F1}"));
            if (UnityEngine.Time.timeScale != 0 || !v.packed || v.rootPart == null ||
                (v.rootPart.rb != null && !v.rootPart.rb.isKinematic) || VesselCommon.IsSpectating ||
                !LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id,player) ||
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(v.id,player) ||
                !(v.heightFromTerrain > 5000 && v.altitude < body.atmosphereDepth &&
                Math.Abs(orbit.epoch - ut) < .002 && Math.Abs(Planetarium.GetUniversalTime() - ut) < .002 &&
                (original - expected).magnitude < .2)) return;
            var now = (Vector3d)v.rootPart.transform.position - body.position;
            var pos = orbit.getRelativePositionAtUT(ut);
            var vel = orbit.getOrbitalVelocityAtUT(ut);
            if (!(Vector3d.Dot(pos,vel) > 0 && vel.magnitude < 4000 &&
                (pos.xzy - now).magnitude < 100 && (v.CoMD - body.position - pos.xzy).magnitude < .2))
                return;
            double x = now.x*expected.x + now.z*expected.z;
            double y = now.x*expected.z - now.z*expected.x;
            double theta = Math.Atan2(y,x);
            double dist = (now-expected).magnitude;
            double c = Math.Cos(theta), s = Math.Sin(theta);
            var target = Turn(pos,c,s);
            var speed = Turn(vel,c,s);
            if (!(body.rotates && Math.Abs(body.rotationPeriod) > 0 && Math.Abs(body.rotationPeriod) < double.PositiveInfinity &&
                x > 0 && dist > .5 && dist < 300 && Math.Abs(theta) <= .0005 &&
                Math.Abs(theta) <= 3*Math.PI/Math.Abs(body.rotationPeriod) &&
                (Turn(now.xzy,c,s).xzy - expected).magnitude < .10 &&
                Corroborated(v,expected,ut,c,s,out var witness))) return;
            var check = new Orbit();
            check.UpdateFromStateVectors(target,speed,body,ut);
            if (!((check.getRelativePositionAtUT(ut) - target).magnitude < .01 &&
                (check.getOrbitalVelocityAtUT(ut) - speed).magnitude < .001)) return;
            bool accepted = false;
            try
            {
                orbit.UpdateFromStateVectors(target,speed,body,ut);
                v.orbitDriver.updateFromParameters();
                var actual = (Vector3d)v.rootPart.transform.position - body.position;
                double residual = (actual - expected).magnitude;
                accepted = residual < .15 && (orbit.getRelativePositionAtUT(ut)-target).magnitude < .01 &&
                    (orbit.getOrbitalVelocityAtUT(ut)-speed).magnitude < .001;
                if (accepted)
                {
                    v.CoMD = body.position + target.xzy;
                    v.CoM = (Vector3)v.CoMD;
                    SurfaceReplica.ConfirmedRotation(v,witness,ut,c,s);
                }
                LunaLog.Log(FormattableString.Invariant($"NSP arrival meridian offset={dist:F5} rad={theta:F9} residual={residual:F5} applied={accepted}"));
            }
            finally
            {
                if (!accepted)
                {
                    orbit.UpdateFromStateVectors(pos,vel,body,ut);
                    v.orbitDriver.updateFromParameters();
                }
            }
        }

        private void PrepareArrival()
        {
            if (!enteredFlight || !HighLogic.LoadedSceneIsFlight) return;
            var v = FlightGlobals.ActiveVessel;
            if (v == null || v.id != state.Vessel || !v.loaded || !v.packed || v.LandedOrSplashed ||
                v.situation != Vessel.Situations.FLYING || v.mainBody == null || v.orbitDriver == null ||
                v.orbit == null || v.orbit.referenceBody != v.mainBody || v.vesselTransform == null) return;
            var body = v.mainBody;
            var relative = v.orbit.getRelativePositionAtUT(state.Ut);
            double predicted = relative.magnitude - body.Radius;
            double before = ((Vector3d)v.vesselTransform.position - body.position).magnitude - body.Radius;
            // Reject a bad orbit rather than moving the vessel into the terrain.
            if (!(predicted > 0 && Math.Abs(predicted - v.altitude) < 1000))
            {
                LunaLog.LogWarning($"NSP arrival mismatch: saved={v.altitude:F2} orbit={predicted:F2} root={before:F2}");
                return;
            }
            var checkpoint = FuelTransfer.Checkpoint(v.id,state.Incident);
            if (checkpoint != null && claimed && LandingRecovery.Ready(v,checkpoint,state.Ut))
                LandingRecovery.Orient(v,checkpoint);
            var expected = body.GetWorldSurfacePosition(v.latitude,v.longitude,v.altitude) - body.position;
            var original = v.rootPart == null ? Vector3d.zero :
                (Vector3d)v.rootPart.transform.position - body.position;
            v.orbitDriver.updateFromParameters();
            if (claimed && checkpoint == null)
            {
                try { MatchMeridian(v,expected,original); }
                catch (Exception ex) { LunaLog.LogWarning("NSP arrival meridian failed: " + ex.GetType().Name); }
            }
            // KSP counts rendered frames even at timeScale=0. Give this newly
            // loaded ship its normal one-time startup window on the first step.
            RestartHold?.Invoke(v, null);
            if (claimed) LandingRecovery.RestoreInput(v,checkpoint,state.Ut);
            double after = ((Vector3d)v.vesselTransform.position - body.position).magnitude - body.Radius;
            LunaLog.Log($"NSP arrival UT={state.Ut:F6} orbit={predicted:F2} root={before:F2}->{after:F2} startup={RestartHold != null}");
        }

        internal static void Release(bool resume = true)
        {
            if (!Visible) return;
            try
            {
                if (resume)
                {
                    panel.PrepareArrival();
                    SurfaceReplica.RememberPause(panel.state.Vessel, panel.state.Ut);
                }
            }
            catch (Exception ex) { LunaLog.LogWarning("NSP arrival failed: " + ex.GetType().Name); }
            if (resume) LunaLog.Log($"NSP resume #{panel.state.Incident}");
            panel.state = null;
            InputLockManager.RemoveControlLock(Block);
            if (!LinkHold.Active) UnityEngine.Time.timeScale = 1;
            Destroy(panel.gameObject);
            panel = null;
        }

        private void LateUpdate() => Hold();

        private void Update()
        {
            if (state == null) return;
            Hold();
            string selected = action;
            action = null;
            if (selected == "resume") ClockClient.Resume(state.Incident);
            if (selected == "wait") status = "Aguardando. A partida continua pausada.";
            try
            {
                if (selected == "take") SelectVessel();
                if (switching) CheckOwnership();
            }
            catch (Exception ex)
            {
                LunaLog.LogWarning("NSP takeover unavailable: " + ex.GetType().Name);
                Failed("Não foi possível assumir agora. A partida continua pausada.");
            }
        }

        private void Failed(string message)
        {
            status = message;
            switching = claimed = false;
        }

        private void SelectVessel()
        {
            Guid id = state.Vessel;
            if (id == Guid.Empty || switching) return;
            var v = FlightGlobals.FindVessel(id);
            if (v == null)
            {
                Failed("Nave ainda não sincronizada. Tente novamente.");
                return;
            }
            var owner = LockSystem.LockQuery.GetControlLockOwner(id);
            if (!string.IsNullOrEmpty(owner) && owner != SettingsSystem.CurrentSettings.PlayerName)
            {
                Failed("O controle continua ocupado. Aguarde a liberação ou a volta do piloto.");
                return;
            }
            retry = started = UnityEngine.Time.realtimeSinceStartup;
            switching = true;
            status = "Aguardando a confirmação de controle do servidor…";
            if (HighLogic.LoadedSceneIsFlight)
            {
                if (FlightGlobals.ActiveVessel != v && !FlightGlobals.SetActiveVessel(v))
                    Failed("Troca de nave indisponível neste voo. A pausa foi mantida.");
                return;
            }
            if (HighLogic.LoadedScene != GameScenes.SPACECENTER &&
                HighLogic.LoadedScene != GameScenes.TRACKSTATION)
            {
                Failed("Volte ao centro espacial ou à estação de rastreio para assumir.");
                return;
            }
            var burn = FuelTransfer.Checkpoint(id,state.Incident);
            if (burn != null && !LandingRecovery.Apply(v,burn,state.Ut))
            {
                Failed("Ainda não foi possível validar a frenagem. A partida continua pausada.");
                return;
            }
            // A bad phase can place a packed craft underground on its first
            // physics step, even while its stored altitude looks plausible.
            if (v.situation == Vessel.Situations.FLYING && v.altitude > 0 && v.mainBody != null &&
                (v.orbit == null || v.orbit.referenceBody != v.mainBody ||
                !(v.orbit.getRelativePositionAtUT(state.Ut).magnitude > v.mainBody.Radius)))
            {
                Failed("Trajetória ainda incompatível com a altitude. A partida continua pausada.");
                return;
            }
            var game = HighLogic.CurrentGame.Updated();
            var ships = game.flightState.protoVessels;
            int index = ships.FindIndex(p => p != null && p.vesselID == id);
            if (index < 0 || ships.Count(p => p != null && p.vesselID == id) != 1)
            {
                Failed("Não foi possível identificar a nave com segurança.");
                return;
            }
            if (burn != null && !LandingRecovery.Apply(v,burn,state.Ut,ships[index]))
            {
                Failed("A configuração da nave mudou. Confira a frenagem antes de retomar.");
                return;
            }
            game.flightState.universalTime = state.Ut;
            enteredFlight = true;
            FlightDriver.StartAndFocusVessel(game, index);
        }

        private void CheckOwnership()
        {
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now - started > 20)
            {
                Failed("Controle não confirmado. Aguarde a sincronização e tente novamente.");
                return;
            }
            var id = state.Vessel;
            if (!HighLogic.LoadedSceneIsFlight || FlightGlobals.ActiveVessel == null ||
                FlightGlobals.ActiveVessel.id != id || now < retry) return;
            retry = now + 0.6f;
            if (LockSystem.LockQuery.ControlLockBelongsToPlayer(id, SettingsSystem.CurrentSettings.PlayerName))
            {
                if (VesselCommon.IsSpectating) return;
                var burn = FuelTransfer.Checkpoint(id,state.Incident);
                if (burn != null && (!LockSystem.LockQuery.UpdateLockBelongsToPlayer(id,SettingsSystem.CurrentSettings.PlayerName) ||
                    !LandingRecovery.Ready(FlightGlobals.ActiveVessel,burn,state.Ut)))
                {
                    status = "Aguardando a confirmação da frenagem e do motor…";
                    return;
                }
                if (burn != null) enteredFlight = true;
                claimed = true;
                switching = false;
                status = "Controle confirmado. Confira a potência dos motores ao retomar.";
                LunaLog.Log("NSP takeover confirmed");
                return;
            }
            if (string.IsNullOrEmpty(LockSystem.LockQuery.GetControlLockOwner(id)))
                LockSystem.Singleton.AcquireControlLock(id);
        }

        private static void Fill(Rect area, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void OnGUI()
        {
            if (state == null || !HighLogic.LoadedSceneIsGame) return;
            int depth = GUI.depth;
            Color original = GUI.color;
            bool enabled = GUI.enabled;
            Matrix4x4 previous = GUI.matrix;
            try
            {
                GUI.depth = -10000;
                GUI.enabled = true;
                GUI.matrix = Matrix4x4.identity;
                Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.01f,0.02f,0.05f,0.76f));
                float s = Mathf.Min(Screen.width / 790f, Screen.height / 430f, 1.42f);
                GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - s * 740) / 2,
                    (Screen.height - s * 374) / 2, 0), Quaternion.identity, new Vector3(s,s,1));
                Fill(new Rect(0,0,740,374), new Color(.055f,.09f,.14f,1));
                var gold = new Color(1,.69f,.25f);
                Fill(new Rect(0,0,740,6), gold);
                var label = new GUIStyle(GUI.skin.label) { richText=false, wordWrap=true, fontSize=14 };
                label.normal.textColor = gold;
                GUI.Label(new Rect(32,21,675,23), "NEXT SPACE PROGRAM     /     EMERGÊNCIA EM VOO", label);
                label.fontSize = 36;
                label.fontStyle = FontStyle.Bold;
                label.normal.textColor = Color.white;
                GUI.Label(new Rect(30,49,680,56), "Partida pausada", label);
                label.fontSize = 18;
                label.fontStyle = FontStyle.Normal;
                string name = string.IsNullOrEmpty(state.Missing) ? "um jogador" : state.Missing;
                GUI.Label(new Rect(32,109,675,62), state.Returned ?
                    name + " voltou. Combinem quem vai pilotar antes de retomar." :
                    "Perdemos a conexão com " + name + ". Aguardando o retorno do jogador.", label);
                GUI.Label(new Rect(32,169,676,73),
                    "Se a queima continuar sem piloto, a missão pode ser perdida. Antes de retomar, espere o piloto voltar ou assuma a nave.", label);
                label.fontSize = 16;
                label.normal.textColor = gold;
                GUI.Label(new Rect(32,237,675,54), status ?? (state.Vessel == Guid.Empty ?
                    "O servidor não identificou uma nave sob controle desse jogador." :
                    "Assumir a nave mantém a pausa até alguém escolher retomar."), label);
                var button = new GUIStyle(GUI.skin.button) { fontSize=16, fontStyle=FontStyle.Bold };
                if (GUI.Button(new Rect(32,301,164,46), "Aguardar", button)) action = "wait";
                GUI.enabled = !switching && !claimed && state.Vessel != Guid.Empty;
                if (GUI.Button(new Rect(209,301,200,46), claimed ? "Nave assumida" : "Assumir nave", button)) action = "take";
                GUI.enabled = !switching;
                if (GUI.Button(new Rect(422,301,286,46), claimed || state.Returned ?
                    "Retomar em 1×" : "Retomar mesmo assim", button)) action = "resume";
            }
            finally
            {
                GUI.matrix = previous;
                GUI.enabled = enabled;
                GUI.color = original;
                GUI.depth = depth;
            }
        }
    }
}
