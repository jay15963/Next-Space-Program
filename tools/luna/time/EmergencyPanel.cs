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
        private const string Reconfirm = "O aviso ou o controle da nave mudou. Confira a lista e clique de novo para confirmar sua escolha.";
        private static EmergencyPanel panel;
        private Wire.Frame state;
        private string action, status;
        // Only CheckOwnership commits a switch. A refused request for V
        // must leave U recoverable while U is still the local flight.
        private long selection, pending, confirmSwitch;
        private Guid confirmFrom, pressedFrom, queuedFrom;
        private float confirmAt, pressedAt, queuedAt;
        private Wire.Frame pressed, queued;
        private bool queuedControl, queuedUpdate, pressedControl, pressedUpdate;
        private long queuedTarget;
        private Wire.Loss Choice => state?.Losses.FirstOrDefault(x => x.Transfer == selection);
        private Wire.Loss Request => state?.Losses.FirstOrDefault(x => x.Transfer == pending);
        internal static bool OwnsRecovery(Guid id, long transfer) =>
            Visible && panel.claimed && panel.selection == transfer && panel.Choice?.Vessel == id &&
            HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel?.id == id && FlightChannel.Own(id);

        private bool switching, claimed, enteredFlight, pendingArrival;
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
            var previous = panel.Choice;
            if (panel.state == null || frame.Session != panel.state.Session ||
                frame.Incident != panel.state.Incident ||
                frame.Warning != panel.state.Warning)
            {
                bool interrupted = panel.switching || panel.pending != 0 || panel.confirmSwitch != 0 ||
                    panel.action == "take" || panel.action == "resume";
                panel.action = null;
                panel.status = interrupted ? Reconfirm : null;
                panel.pressed = panel.queued = null;
                panel.confirmSwitch = panel.pending = 0;
                panel.switching = panel.pendingArrival = false;
                if (previous == null || frame.Session != panel.state.Session || frame.Ut != panel.state.Ut ||
                    !frame.Losses.Any(x => x.Transfer == previous.Transfer &&
                    x.Vessel == previous.Vessel && x.SourceSession == previous.SourceSession &&
                    x.SourceSeq == previous.SourceSeq && x.HasLanding == previous.HasLanding &&
                    x.HasSample == previous.HasSample))
                {
                    panel.enteredFlight = panel.claimed = false;
                    panel.selection = frame.Losses.Length == 0 ? 0 : frame.Losses[0].Transfer;
                }
                if (panel.state == null || frame.Incident != panel.state.Incident)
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

        private static bool LocalPilot(Wire.Loss loss) => loss != null &&
            OwnsRecovery(loss.Vessel,loss.Transfer) && LockSystem.LockQuery.UpdateLockBelongsToPlayer(
                loss.Vessel,SettingsSystem.CurrentSettings.PlayerName);

        // The clock can rewind the UT before the host rotates its body again.
        // A packed ship then has two valid altitude readings but its saved
        // ground position and the orbit's meridian refer to different frames.
        // Rotate BOTH vectors, never translate the CoM or a live rigid body.
        private static Vector3d Turn(Vector3d q, double c, double s) =>
            new Vector3d(c*q.x - s*q.y, s*q.x + c*q.y, q.z);

        private bool Corroborated(Vessel selected, Vector3d local, double ut, double c, double s,
            bool wide, out Guid witness)
        {
            witness = Guid.Empty;
            if (wide && (state.Total != 1 || state.Losses.Length != 1)) return false;
            var body = selected.mainBody;
            foreach (var other in FlightGlobals.Vessels)
            {
                if (other == null || other == selected || other.id == selected.id || other.mainBody != body) continue;
                // A healthy witness need not be in the warning. A second lost
                // pilot must have proved recovery before corroborating either orbit.
                var peer = state.Find(other.id);
                if (peer != null && (!peer.Ready || !peer.HasSample || peer.HasLanding)) continue;
                if (peer == null && state.Total != state.Losses.Length) continue;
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
                // A larger shift needs a healthy independent witness at
                // the frozen epoch, clear of the transferring vehicle.
                if (wide)
                {
                    if (peer != null || !(range > 350 && range < 1400 &&
                        Math.Abs(other.orbit.epoch-ut) < .002 &&
                        Math.Abs(snapshot.orbitSnapShot.epoch-ut) < .002 &&
                        snapshot.altitude < body.atmosphereDepth && delta.magnitude < 4 &&
                        Math.Abs(residual) < .1 && Math.Abs(shift-(Turn(local.xzy,c,s).xzy-local).magnitude) < 2))
                        continue;
                    if (witness != Guid.Empty) return false;
                    witness = other.id;
                    continue;
                }
                if (range > 50 && range < 2000 && Math.Abs(other.orbit.epoch-ut) < .05 &&
                    Math.Abs(snapshot.orbitSnapShot.epoch-ut) < .05 &&
                    delta.magnitude < 15 && Math.Abs(residual) < Math.Min(.5,.1*shift))
                {
                    witness = other.id;
                    return true;
                }
            }
            return wide && witness != Guid.Empty;
        }

        private void MatchMeridian(Vessel v, Vector3d expected, Vector3d original)
        {
            var body = v.mainBody;
            double ut = state.Ut;
            var orbit = v.orbit;
            string player = SettingsSystem.CurrentSettings.PlayerName;
            LunaLog.Log(FormattableString.Invariant($"NSP preflight scale={UnityEngine.Time.timeScale} packed={v.packed} rb={v.rootPart?.rb?.isKinematic} epoch={orbit.epoch-ut:F6} delta={(original-expected).magnitude:F4} agl={v.heightFromTerrain:F1}"));
            var selected = Choice;
            if (selected == null || !selected.Ready || !selected.HasSample || selected.HasLanding ||
                selected.Vessel != v.id || !LocalPilot(selected) ||
                UnityEngine.Time.timeScale != 0 || !v.packed || v.rootPart == null ||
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
            // A frozen host can advance UT before Kerbin rotates. Round 123
            // spanned 2.74 s. Never infer that delay from the returning
            // client's clock, or rotate without an independent orbit.
            double equivalent = Math.Abs(theta)*Math.Abs(body.rotationPeriod)/(2*Math.PI);
            bool wide = dist >= 300 || Math.Abs(theta) > .0005 || equivalent > 1.5;
            LunaLog.Log(FormattableString.Invariant($"NSP arrival phase offset={dist:F4} seconds={equivalent:F6} wide={wide}"));
            if (!(body.rotates && Math.Abs(body.rotationPeriod) > 0 && Math.Abs(body.rotationPeriod) < double.PositiveInfinity &&
                x > 0 && dist > .5 && dist < 560 && Math.Abs(theta) <= .0009 && equivalent <= 3 &&
                (Turn(now.xzy,c,s).xzy - expected).magnitude < .10 &&
                Corroborated(v,expected,ut,c,s,wide,out var witness))) return;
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
            // Release runs after the clock accepted its first running frame.
            // Check the frozen selection and current authority, not CurrentWarning.
            var live = ClockClient.Current;
            var loss = Choice;
            if (!enteredFlight || loss == null || !ClockClient.HasClock || live == null ||
                live.Incident != 0 || live.Session != state.Session || live.Revision <= state.Revision ||
                ClockClient.LastPauseUt != state.Ut || UnityEngine.Time.timeScale != 0 ||
                !LocalPilot(loss)) return;
            var v = FlightGlobals.ActiveVessel;
            if (v == null || v.id != loss.Vessel || !v.loaded || !v.packed || v.LandedOrSplashed ||
                v.rootPart == null || (v.rootPart.rb != null && !v.rootPart.rb.isKinematic) ||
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
            var checkpoint = FuelTransfer.Checkpoint(v.id,selection,state);
            if (loss.HasLanding && (checkpoint == null || !LandingRecovery.Ready(v,checkpoint,state.Ut)))
            {
                LunaLog.LogWarning("NSP landing checkpoint unavailable on release");
                return;
            }
            if (checkpoint != null)
                LandingRecovery.Orient(v,checkpoint);
            bool meridian = checkpoint == null && !loss.HasLanding && loss.HasSample && loss.Ready;
            var expected = Vector3d.zero;
            var original = Vector3d.zero;
            if (meridian)
            {
                try
                {
                    expected = body.GetWorldSurfacePosition(v.latitude,v.longitude,v.altitude) - body.position;
                    original = (Vector3d)v.rootPart.transform.position - body.position;
                }
                catch (Exception ex)
                {
                    meridian = false;
                    LunaLog.LogWarning("NSP arrival meridian unavailable: " + ex.GetType().Name);
                }
            }
            v.orbitDriver.updateFromParameters();
            if (meridian)
            {
                try { MatchMeridian(v,expected,original); }
                catch (Exception ex) { LunaLog.LogWarning("NSP arrival meridian failed: " + ex.GetType().Name); }
            }
            // KSP counts rendered frames even at timeScale=0. Give this newly
            // loaded ship its normal one-time startup window on the first step.
            RestartHold?.Invoke(v, null);
            if (checkpoint != null) LandingRecovery.RestoreInput(v,checkpoint,state.Ut);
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
                    // Clear the prior pause before PrepareArrival can register
                    // a confirmed rotation. RememberPause must keep that new pair.
                    SurfaceReplica.BeginPause();
                    panel.PrepareArrival();
                    foreach (var loss in panel.state.Losses)
                        if (loss.Vessel != Guid.Empty) SurfaceReplica.RememberPause(loss.Vessel,panel.state.Ut);
                    SurfaceReplica.ResumePair(panel.state,panel.enteredFlight);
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
            if (claimed && !switching && !LocalPilot(Choice))
            {
                enteredFlight = claimed = false;
                status = Reconfirm;
            }
            string selected = action;
            action = null;
            if (!SameContext())
            {
                if (!switching) pending = 0;
                status = Reconfirm;
                return;
            }
            if (selected == "resume")
            {
                if (ClockClient.CurrentWarning(state.Incident,state.Warning))
                    ClockClient.Resume(state.Incident,state.Warning);
                else status = Reconfirm;
            }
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

        private static Guid Focus => HighLogic.LoadedSceneIsFlight ?
            FlightGlobals.ActiveVessel?.id ?? Guid.Empty : Guid.Empty;
        private static bool Controls(Guid id) => id != Guid.Empty && FlightChannel.Own(id);
        private static bool Updates(Guid id) => id != Guid.Empty &&
            LockSystem.LockQuery.UpdateLockBelongsToPlayer(id,SettingsSystem.CurrentSettings.PlayerName);

        // A new deliberate risk override remains valid with no pilot.
        // A click made before control or focus changed is a different action.
        private void QueueAction(string value)
        {
            queued = state;
            queuedAt = UnityEngine.Time.realtimeSinceStartup;
            queuedFrom = Focus;
            queuedControl = Controls(queuedFrom);
            queuedUpdate = Updates(queuedFrom);
            queuedTarget = pending;
            action = value;
        }

        private bool SameContext()
        {
            var original = queued;
            queued = null;
            return original == null || (state.Session == original.Session &&
                ClockClient.CurrentWarning(original.Incident,original.Warning) &&
                UnityEngine.Time.realtimeSinceStartup - queuedAt < 2 &&
                pending == queuedTarget && queuedFrom == Focus &&
                queuedControl == Controls(queuedFrom) && queuedUpdate == Updates(queuedFrom));
        }

        private void Failed(string message)
        {
            status = message;
            switching = pendingArrival = false;
            pending = 0;
        }

        private void SelectVessel()
        {
            if (switching) return;
            if (pending == 0) pending = selection;
            var request = Request;
            if (request == null || request.Vessel == Guid.Empty || request.Ready ||
                !ClockClient.CurrentWarning(state.Incident,state.Warning))
            {
                Failed(Reconfirm);
                return;
            }
            Guid id = request.Vessel;
            if (request.HasSample && !FuelTransfer.Received(id,pending))
            {
                Failed("Ainda estamos recebendo os dados desta nave. Aguarde e tente novamente.");
                return;
            }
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
            pendingArrival = false;
            status = "Aguardando a confirmação de controle do servidor…";
            if (HighLogic.LoadedSceneIsFlight)
            {
                pendingArrival = v.loaded && v.packed && v.situation == Vessel.Situations.FLYING;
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
            var burn = FuelTransfer.Checkpoint(id,pending);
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
            pendingArrival = true;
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
            var request = Request;
            // Scene loading can stall the receive timer. Wait for a fresh
            // frame, never acquire a lock from an expired warning.
            if (request == null || !ClockClient.CurrentWarning(state.Incident,state.Warning)) return;
            var id = request.Vessel;
            if (!HighLogic.LoadedSceneIsFlight || FlightGlobals.ActiveVessel == null ||
                FlightGlobals.ActiveVessel.id != id || !FlightGlobals.ActiveVessel.loaded || now < retry) return;
            retry = now + 0.6f;
            if (LockSystem.LockQuery.ControlLockBelongsToPlayer(id, SettingsSystem.CurrentSettings.PlayerName))
            {
                if (VesselCommon.IsSpectating ||
                    !LockSystem.LockQuery.UpdateLockBelongsToPlayer(id,SettingsSystem.CurrentSettings.PlayerName)) return;
                if (request.HasSample && !FuelTransfer.Reconciled(FlightGlobals.ActiveVessel,pending))
                {
                    status = "Conferindo os recursos da nave…";
                    return;
                }
                var burn = FuelTransfer.Checkpoint(id,pending);
                if (request.HasLanding && (burn == null || !LandingRecovery.Ready(FlightGlobals.ActiveVessel,burn,state.Ut)))
                {
                    status = "Aguardando a confirmação da frenagem e do motor…";
                    return;
                }
                selection = pending;
                enteredFlight = pendingArrival || burn != null;
                claimed = true;
                switching = pendingArrival = false;
                pending = 0;
                status = "Controle confirmado. Confira a potência dos motores ao retomar.";
                LunaLog.Log("NSP takeover confirmed");
                return;
            }
            if (string.IsNullOrEmpty(LockSystem.LockQuery.GetControlLockOwner(id)))
                LockSystem.Singleton.AcquireControlLock(id);
        }

        // KSP names are user input. Keep one line, independent of rich text,
        // and always retain a stable suffix when vessels share the same name.
        private static string ShortName(string value, string fallback, int limit)
        {
            if (string.IsNullOrWhiteSpace(value)) return fallback;
            string text = new string(value.Take(128).Where(c => !char.IsControl(c) &&
                char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format &&
                c != '\u2028' && c != '\u2029').ToArray()).Trim();
            if (text.Length == 0) return fallback;
            if (text.Length <= limit && !char.IsHighSurrogate(text[text.Length - 1])) return text;
            int end = Math.Min(limit - 1,text.Length);
            if (char.IsHighSurrogate(text[end - 1])) end--;
            return text.Substring(0,end) + "…";
        }

        private static string VesselLabel(Guid id)
        {
            if (id == Guid.Empty) return "Nave não identificada";
            var v = FlightGlobals.FindVessel(id);
            string name = ShortName(v == null ? null : v.vesselName,"Nave",22);
            return name + "  ·  " + id.ToString("N").Substring(0,8);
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
                float height = 326 + 55 * state.Losses.Length;
                float s = Mathf.Min(Screen.width / 850f, Screen.height / (height + 32), 1.42f);
                GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - s * 810) / 2,
                    (Screen.height - s * height) / 2, 0), Quaternion.identity, new Vector3(s,s,1));
                Fill(new Rect(0,0,810,height), new Color(.055f,.09f,.14f,1));
                var gold = new Color(1,.69f,.25f);
                Fill(new Rect(0,0,810,6), gold);
                var label = new GUIStyle(GUI.skin.label) { richText=false, wordWrap=true, fontSize=14 };
                label.normal.textColor = gold;
                if (state.Warning == long.MaxValue)
                {
                    label.fontSize = 26;
                    GUI.Label(new Rect(36,38,740,62), "F9   •   Sandbox restaurado", label);
                    label.fontSize = 18;
                    label.normal.textColor = Color.white;
                    GUI.Label(new Rect(36,110,740,95),
                        "O tempo está parado enquanto os jogadores voltam. Quando todos estiverem prontos, o relógio voltará a 1×. Se alguém não voltar em 90 segundos, o anfitrião pode continuar.", label);
                    if (SettingsSystem.CurrentSettings.PlayerName == "PilotoA" &&
                        GUI.Button(new Rect(180,230,450,50), "Continuar sem o jogador ausente"))
                        ClockClient.Resume(state.Incident,state.Warning);
                    return;
                }
                GUI.Label(new Rect(32,20,746,23), "NEXT SPACE PROGRAM     /     EMERGÊNCIA EM VOO", label);
                label.fontSize = 36;
                label.fontStyle = FontStyle.Bold;
                label.normal.textColor = Color.white;
                GUI.Label(new Rect(30,47,750,55), "Partida pausada", label);
                label.fontSize = 18;
                label.fontStyle = FontStyle.Normal;
                string reason = state.Total == 1 ? "Um piloto perdeu a conexão. Aguardem ou assumam a nave." :
                    $"Há {state.Total} alertas de desconexão. Aguardem ou assumam as naves.";
                GUI.Label(new Rect(32,108,748,62), reason +
                    " Retomar sem piloto pode interromper a manobra e causar a perda da missão.", label);
                var button = new GUIStyle(GUI.skin.button) { fontSize=16, fontStyle=FontStyle.Bold };
                bool fresh = ClockClient.CurrentWarning(state.Incident,state.Warning);
                // IMGUI reports a mouse click on release. Do not rebind a
                // press on a previous warning to the same button in this one.
                var source = Focus;
                float now = UnityEngine.Time.realtimeSinceStartup;
                if (Event.current.rawType == EventType.MouseDown)
                {
                    pressed = fresh ? state : null;
                    pressedFrom = source;
                    pressedControl = Controls(source);
                    pressedUpdate = Updates(source);
                    pressedAt = now;
                }
                bool validClick = Event.current.rawType != EventType.MouseUp ||
                    (pressed != null && pressed.Session == state.Session && pressed.Incident == state.Incident &&
                    pressed.Warning == state.Warning && pressedFrom == source && now - pressedAt < 2 &&
                    pressedControl == Controls(source) && pressedUpdate == Updates(source));
                if (confirmSwitch != 0 && (confirmFrom != source || now - confirmAt > 8 || !fresh))
                {
                    confirmSwitch = 0;
                    status = Reconfirm;
                }
                bool risk = state.Total != state.Losses.Length;
                float y = 172;
                foreach (var loss in state.Losses)
                {
                    bool here = selection == loss.Transfer;
                    bool requested = switching && pending == loss.Transfer;
                    bool ready = fresh && loss.Ready;
                    // A Luna control lock may predate the pilot's confirmation.
                    // It does not prove the ship is ready, or bar a local claim.
                    bool controlled = loss.Vessel != Guid.Empty &&
                        !string.IsNullOrEmpty(LockSystem.LockQuery.GetControlLockOwner(loss.Vessel));
                    risk |= !ready;
                    bool received = loss.HasSample && FuelTransfer.Received(loss.Vessel,loss.Transfer);
                    string code = VesselLabel(loss.Vessel);
                    string name = ShortName(loss.Missing,"Piloto",16);
                    string data = loss.Vessel == Guid.Empty ? "" : !loss.HasSample ? " • sem dados de recuperação" :
                        !received ? " • recebendo dados" : loss.HasLanding ? " • frenagem" : " • recursos recebidos";
                    Fill(new Rect(30,y,750,51), here ? new Color(.10f,.19f,.26f) : new Color(.08f,.13f,.19f));
                    label.fontSize = 16;
                    label.normal.textColor = Color.white;
                    label.wordWrap = false;
                    GUI.Label(new Rect(42,y+2,524,25), name + (loss.Returned ? " voltou" : " está fora") + "   /   " + code, label);
                    label.wordWrap = true;
                    label.fontSize = 14;
                    label.normal.textColor = ready ? new Color(.39f,.91f,.72f) : gold;
                    string control = ready ? "Piloto pronto" : controlled ? "Controle detectado" :
                        requested ? "Confirmando controle" : "Sem piloto confirmado";
                    GUI.Label(new Rect(42,y+24,520,24), control + data, label);
                    GUI.enabled = fresh && !switching && !(here && claimed) && !ready &&
                        loss.Vessel != Guid.Empty && (!loss.HasSample || received);
                    if (GUI.Button(new Rect(567,y+5,205,41), ready ? "Pronta" : here && claimed ?
                        "Nave assumida" : confirmSwitch == loss.Transfer ? "Confirmar troca" : "Assumir nave", button))
                    {
                        if (!validClick) status = Reconfirm;
                        else if (HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel != null &&
                            FlightGlobals.ActiveVessel.id != loss.Vessel && confirmSwitch != loss.Transfer)
                        {
                            confirmSwitch = loss.Transfer;
                            confirmAt = now;
                            confirmFrom = source;
                            status = "Ao trocar, sua nave atual pode ficar sem piloto. Confirme a troca na linha escolhida.";
                        }
                        else
                        {
                            pending = loss.Transfer;
                            confirmSwitch = 0;
                            QueueAction("take");
                        }
                    }
                    GUI.enabled = true;
                    y += 55;
                }
                label.fontSize = 16;
                label.normal.textColor = gold;
                int omitted = state.Total - state.Losses.Length;
                string warning = omitted > 0 ? $"Mais {omitted} ocorrências fora da lista. Há risco para essas naves." :
                    risk ? "Ainda há ocorrências sem piloto confirmado. Retomar afeta todas as naves." :
                    "Os pilotos confirmaram o controle. Combinem o momento da retomada.";
                GUI.Label(new Rect(32,y+7,746,42), fresh ? warning : "Aguardando atualização do servidor. A partida continua pausada.", label);
                label.normal.textColor = Color.white;
                GUI.Label(new Rect(32,y+49,746,46), status ?? "Assumir uma nave mantém a pausa até alguém escolher retomar.", label);
                if (GUI.Button(new Rect(30,height-60,252,43), "Aguardar", button)) { confirmSwitch = 0; queued = null; action = "wait"; }
                GUI.enabled = fresh && !switching;
                if (GUI.Button(new Rect(296,height-60,484,43), risk ? "Retomar mesmo assim" :
                    "Retomar em 1×", button))
                {
                    if (validClick) QueueAction("resume");
                    else status = Reconfirm;
                }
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
