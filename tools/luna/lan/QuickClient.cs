using System;
using System.Net;
using HarmonyLib;
using LmpClient.Extensions;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using LmpCommon.Message.Data;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using UnityEngine;
using QuickWire = global::Nsp.Time.QuickWire;
using Watch = System.Diagnostics.Stopwatch;

namespace LmpClient.Nsp
{
    // Only the Radmin build includes this patch. Luna already guards local
    // quickLoad, but its shortcut handler can still produce a local save.
    [HarmonyPatch(typeof(QuickSaveLoad), "Update")]
    internal static class NoLocalQuickKeys
    {
        [HarmonyPrefix]
        private static bool Prefix() => MainSystem.NetworkState < ClientState.Connected;
    }

    [HarmonyPatch(typeof(QuickSaveLoad), "quickSave")]
    internal static class NoLocalQuickSave
    {
        [HarmonyPrefix]
        private static bool Prefix() => MainSystem.NetworkState < ClientState.Connected;
    }

    internal static class QuickClient
    {
        private static double Now => Watch.GetTimestamp() / (double)Watch.Frequency;
        private static long serial, session, preparing;
        private static double held = -1, expires, requestedUntil;
        private static bool restoring, leave;
        private static IPEndPoint destination;
        private static double retryAt, stopAt;
        private static int attempts;

        private static void Notice(string message) =>
            LunaScreenMsg.PostScreenMessage("NSP • " + message, 4f, ScreenMessageStyle.UPPER_CENTER);

        private static void Send(byte op, long token) =>
            FlightChannel.Send(QuickWire.Channel, QuickWire.Encode(op, session, token));

        // Only the transport thread calls this. VesselCliMsg.Proto is reliable
        // ordered on 8. On the default mod channel (15), Ready could arrive
        // first, particularly when a large vessel needed fragmentation.
        internal static int SendChannel(IMessageData message, int channel)
        {
            if (message is ModMsgData m && m.Reliable && !m.Relay && m.ModName == QuickWire.Channel &&
                QuickWire.TryRead(m.Data, m.NumBytes, out var op, out _, out _) && op == QuickWire.Ready)
                return 8;
            return channel;
        }

        private static bool StableScene() =>
            Time.timeSinceLevelLoad > 1 && ClockClient.SecondsSinceFrame < 2 &&
            (HighLogic.LoadedScene == GameScenes.SPACECENTER ||
             HighLogic.LoadedScene == GameScenes.TRACKSTATION ||
             (HighLogic.LoadedSceneIsFlight && FlightGlobals.ready));

        private static bool Prepare(bool load)
        {
            if (!StableScene()) return false;
            if (load)
            {
                // The authenticated peer is checked against the private pin
                // again before reconnecting. Never read a new UI destination.
                var peer = NetworkMain.ClientConnection?.ServerConnection?.RemoteEndPoint;
                if (peer == null || !LanTarget.Allowed(NetworkMain.Config.LocalAddress, new[] {peer})) return false;
                destination = new IPEndPoint(peer.Address, peer.Port);
                return true;
            }
            if (ClockClient.Warping || ClockClient.Current.Rate != 1) return false;
            if (!HighLogic.LoadedSceneIsFlight) return true;
            var v = FlightGlobals.ActiveVessel;
            if (v == null || v.id == Guid.Empty || !v.loaded || v.packed || v.vesselSpawning ||
                v.state == Vessel.State.DEAD || v.parts == null || v.parts.Count == 0 ||
                v.rootPart == null || v.orbitDriver == null || !v.orbitDriver.Ready() ||
                NspDocking.Pending(v) || VesselRemoveSystem.Singleton.VesselWillBeKilled(v.id)) return false;
            if (VesselCommon.IsSpectating) return true;
            if (!FlightChannel.Own(v.id) || !ManeuverClient.CanSnapshot(v)) return false;

            // SendVesselMessage schedules serialization on another thread.
            // Serialize the same native proto immediately, before queuing Ready.
            var proto = v.BackupVessel();
            if (proto == null || proto.vesselID != v.id || proto.protoPartSnapshots == null ||
                proto.protoPartSnapshots.Count != v.parts.Count) return false;
            var bytes = VesselSerializer.SerializeVessel(proto);
            if (bytes == null || bytes.Length == 0 || bytes.Length > 10 * 1024 * 1000) return false;
            var packet = NetworkMain.CliMsgFactory.CreateNewMessageData<VesselProtoMsgData>();
            packet.GameTime = TimeSyncSystem.UniversalTime;
            packet.VesselId = v.id;
            packet.ForceReload = false;
            packet.Reason = "NSP F5";
            packet.Data = bytes;
            packet.NumBytes = bytes.Length;
            VesselProtoSystem.Singleton.MessageSender.SendMessage(packet);
            return true;
        }

        private static void ResetRequest()
        {
            preparing = 0;
            requestedUntil = 0;
            restoring = false;
            held = -1;
            if (!leave && stopAt == 0) destination = null;
        }

        private static void ObserveSession()
        {
            var current = ClockClient.HasClock && MainSystem.NetworkState == ClientState.Running
                ? ClockClient.Current.Session : 0;
            if (current == session) return;
            ResetRequest();
            session = current;
        }

        // Called by Luna's ModApi update on the Unity thread. Loading is
        // actionable only after this same client accepted its exact prepare.
        internal static bool Receive(ModMsgData data)
        {
            if (data.ModName != QuickWire.Channel) return false;
            ObserveSession();
            if (session == 0 || data.Relay || !data.Reliable || leave ||
                !QuickWire.TryRead(data.Data, data.NumBytes, out var op, out var id, out var token) ||
                id != session || token <= 0) return true;
            if (op == QuickWire.PrepareSave || op == QuickWire.PrepareLoad)
            {
                bool load = op == QuickWire.PrepareLoad;
                if (preparing != 0)
                {
                    if (preparing != token || load != restoring) Send(QuickWire.Refuse, token);
                    return true;
                }
                bool ready = false;
                try { ready = Prepare(load); }
                catch (Exception ex) { LunaLog.LogWarning("NSP F5/F9 prepare: " + ex.GetType().Name); }
                if (ready)
                {
                    preparing = token;
                    restoring = load;
                    expires = Now + 20;
                    Notice(load ? "Preparando a restauração para todos." : "Salvando o universo para todos.");
                }
                else
                {
                    ResetRequest();
                    Notice("Operação recusada. Saia do editor e aguarde uma cena estável.");
                }
                Send(ready ? QuickWire.Ready : QuickWire.Refuse, token);
                return true;
            }
            if (preparing != 0 && token != preparing) return true;
            if (op == QuickWire.Loading)
            {
                if (restoring && token == preparing && Now < expires && destination != null)
                {
                    leave = true;
                    Notice("Restaurando o universo. Reconexão automática pelo menu.");
                }
                return true;
            }
            if (op == QuickWire.Saved && token == preparing && !restoring)
                Notice("F5 concluído. O universo foi salvo para todos.");
            else if (op == QuickWire.Denied) Notice("Somente o anfitrião pode salvar e restaurar o universo.");
            else if (op == QuickWire.Busy) Notice("Servidor ocupado. Aguarde e tente novamente.");
            else if (op == QuickWire.Failed) Notice("Operação cancelada. Confira o último F5 e o estado da partida.");
            else return true;
            ResetRequest();
            return true;
        }

        private static void Rejoin(double now)
        {
            if (leave)
            {
                leave = false;
                stopAt = now + 60;
                retryAt = now + 8;
                attempts = 0;
                ResetRequest();
                MainSystem.Singleton.ForceQuit = true;
                // Do not publish a voluntary final burn into the old universe.
                NetworkConnection.Disconnect("NSP F9");
                return;
            }
            if (MainSystem.NetworkState >= ClientState.Connected ||
                !SettingsSystem.CurrentSettings.DisclaimerAccepted || Input.GetKeyDown(KeyCode.Escape) ||
                now > stopAt || (attempts >= 3 && MainSystem.NetworkState == ClientState.Disconnected))
            {
                if (MainSystem.NetworkState < ClientState.Connected)
                    Notice("Reconexão automática encerrada. Use o servidor salvo no Luna.");
                stopAt = 0;
                destination = null;
                return;
            }
            if (now < retryAt || MainSystem.NetworkState != ClientState.Disconnected ||
                HighLogic.LoadedScene != GameScenes.MAINMENU || Time.timeSinceLevelLoad < 1f ||
                MainSystem.Singleton.ForceQuit) return;
            attempts++;
            retryAt = now + 8;
            Notice("Reconectando ao Sandbox após o F9…");
            NetworkConnection.ConnectToServer(new[] {destination}, "");
        }

        internal static void Tick()
        {
            double now = Now;
            if (leave || stopAt != 0) { Rejoin(now); return; }
            ObserveSession();
            if (session == 0) return;
            if (preparing != 0 && now >= expires)
            {
                ResetRequest();
                Notice("Sem confirmação do servidor. Verifique a partida antes de tentar de novo.");
            }
            bool save = Input.GetKeyDown(KeyCode.F5);
            bool load = Input.GetKeyDown(KeyCode.F9);
            if (!Input.GetKey(KeyCode.F9)) held = -1;
            if (!save && !load && held < 0) return;
            if (SettingsSystem.CurrentSettings.PlayerName != "PilotoA")
            {
                held = -1;
                Notice("Somente o anfitrião pode usar F5 e F9.");
                return;
            }
            if (preparing != 0 || now < requestedUntil || !StableScene() || (save && ClockClient.Warping))
            {
                held = -1;
                Notice("Aguarde a operação anterior, saia do editor e use 1× para salvar.");
                return;
            }
            if (load)
            {
                held = now;
                Notice("Segure F9 por 2 segundos para restaurar a partida inteira. Solte para cancelar.");
                return;
            }
            if (!save && (held < 0 || now - held < 2)) return;
            held = -1;
            requestedUntil = now + 10;
            serial = Math.Max(serial + 1, Watch.GetTimestamp());
            Send(save ? QuickWire.Save : QuickWire.Load, serial);
        }
    }
}
