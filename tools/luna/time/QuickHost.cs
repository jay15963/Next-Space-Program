using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Context;
using Server.Settings.Structures;
using Server.System;
using Nsp.Server;

namespace Nsp.Time
{
    // Only built for the ordered Radmin server. Bind the host to the pinned
    // local VPN interface as well as the authenticated Luna identity.
    public sealed partial class ClockPlugin
    {
        private sealed partial class Seat { internal long LastGlobal; }
        private sealed class Round
        {
            internal long Token;
            internal bool Load;
            internal double Deadline;
            internal readonly HashSet<long> Members = new();
            internal readonly HashSet<long> Confirmed = new();
        }

        private Round quick;
        private volatile bool quickClosing;
        private int returning = GlobalBoot.Returning;
        private double returnDeadline;
        private static bool IsHost(ClientStructure c) => c.Authenticated &&
            c.PlayerName == "PilotoA" && c.Endpoint?.Address.ToString() == ConnectionSettings.SettingsStore.ListenAddress;

        private static void Reply(Seat s,byte op,long token) =>
            Deliver(s.Connection,QuickWire.Channel,QuickWire.Encode(op,s.Session,token));

        private void FinishQuick(byte op)
        {
            var round = quick;
            quick = null;
            if (round == null) return;
            foreach (var s in seats.Values)
                if (round.Members.Contains(s.Session) && s.Connection.Authenticated)
                    Reply(s,op,round.Token);
        }

        private bool SamePlayers() => quick != null && quick.Members.Count == seats.Count &&
            seats.Values.All(s=>s.Linked && !s.Leaving && s.Connection.Authenticated &&
                                quick.Members.Contains(s.Session));

        private void QuickTick(double now)
        {
            if (quick != null && (now > quick.Deadline || !SamePlayers())) FinishQuick(QuickWire.Failed);
            // No orbital propagation between the first and the last reconnect.
            if (returning == 0 || seats.Count < returning || !Ready(now) ||
                !seats.Values.All(s=>s.Linked) || warning != long.MaxValue) return;
            var host = seats.Values.FirstOrDefault(s=>IsHost(s.Connection));
            if (host == null || !clock.Resume(host.Key,host.Ack,clock.EmergencyId,now)) return;
            returning=0;
            ClearEmergency();
            keyFloor=clock.Revision;
            Log($"F9 participants ready, UT={clock.Ut:R}");
        }

        private bool QuickMessage(ClientStructure client,IClientMessageBase message)
        {
            if (quickClosing) { message.Handled=true; return true; }
            if (!(message.Data is ModMsgData data) || data.ModName != QuickWire.Channel) return false;
            message.Handled=true;
            if (!client.Authenticated || message.VersionMismatch || data.Relay || !data.Reliable ||
                !QuickWire.TryRead(data.Data,data.NumBytes,out var op,out var id,out var token)) return true;

            // Same lock order as CommitExit. Do not take a writer lock from OnUpdate.
            lock (publication)
            lock (gate)
            {
                if (clock == null || quickClosing || !seats.TryGetValue(client,out var s) ||
                    !ReferenceEquals(client,s.Connection) || !s.Linked || s.Leaving || s.Session != id) return true;
                if (op == QuickWire.Save || op == QuickWire.Load)
                {
                    if (!IsHost(client)) { Reply(s,QuickWire.Denied,token); return true; }
                    if (token <= s.LastGlobal) return true;
                    s.LastGlobal=token;
                    if (FmrsAdmissionBlocked || quick != null || returning > 0 || !Ready(Now) ||
                        (op == QuickWire.Save && clock.Rate != 1) ||
                        seats.Values.Any(m=>!m.Linked || !m.Connection.Authenticated))
                    { Reply(s,QuickWire.Busy,token); return true; }
                    quick = new Round {Token=token, Load=op==QuickWire.Load, Deadline=Now+12};
                    foreach (var player in seats.Values) quick.Members.Add(player.Session);
                    foreach (var player in seats.Values)
                        Reply(player,quick.Load ? QuickWire.PrepareLoad : QuickWire.PrepareSave,token);
                    return true;
                }

                if (quick == null || quick.Token != token || !quick.Members.Contains(id)) return true;
                if (!SamePlayers() || Now > quick.Deadline || op == QuickWire.Refuse)
                { FinishQuick(QuickWire.Failed); return true; }
                if (op != QuickWire.Ready || !quick.Confirmed.Add(id) || quick.Confirmed.Count != seats.Count) return true;
                try
                {
                    if (!Ready(Now)) throw new InvalidOperationException("pilot not ready");
                    if (quick.Load)
                    {
                        if (typeof(global::Server.MainServer).GetMethod("Exit",BindingFlags.Static|BindingFlags.NonPublic)==null)
                            throw new MissingMethodException("Luna Exit");
                        GlobalBoot.Schedule(seats.Count,VerifyCampaign);
                        quickClosing=true;
                        // The supervisor only restarts for this exit code AND a new, validated pending slot.
                        new Thread(StopForReload) { IsBackground=true, Name="NSP F9" }.Start();
                        FinishQuick(QuickWire.Loading);
                    }
                    else
                    {
                        if (clock.Rate != 1 || !SplitPublication.StableForSave())
                            throw new InvalidOperationException("structural change or warp");
                        clock.Flush(Now);
                        Publish(Now);
                        VerifyCareer();
                        SaveUniverse();
                        Log($"F5 confirmed UT={clock.Ut:R} players={seats.Count}");
                        FinishQuick(QuickWire.Saved);
                    }
                }
                catch(Exception e)
                {
                    Log($"global save refused: {e.GetType().Name}");
                    FinishQuick(QuickWire.Failed);
                }
            }
            return true;
        }

        private static void SaveUniverse()
        {
            var fleet = VesselStoreSystem.CurrentVessels.ToArray();
            var parts = new HashSet<uint>();
            var crew = new HashSet<string>(StringComparer.Ordinal);
            foreach (var pair in fleet)
            {
                int count=parts.Count;
                foreach (var part in pair.Value.Parts.GetAllValues())
                {
                    if (!uint.TryParse(part.Fields.GetSingle("uid")?.Value,out var uid) || uid==0 || !parts.Add(uid))
                        throw new InvalidDataException("duplicate or missing part");
                    foreach (var f in part.Fields.GetAll())
                        if (f.Key == "crew" && (string.IsNullOrWhiteSpace(f.Value) || !crew.Add(f.Value)))
                            throw new InvalidDataException("duplicate crew");
                }
                if (count==parts.Count || pair.Key==Guid.Empty) throw new InvalidDataException("empty vessel");
            }
            // Never call BackupSystem.RunBackup while already holding BackupLock:
            // its timer takes the two locks in the opposite order.
            VesselStoreSystem.BackupVessels();
            WarpSystem.BackupSubspaces();
            TimeSystem.BackupStartTime();
            ScenarioStoreSystem.BackupScenarios();
            var disk=Directory.EnumerateFiles(VesselStoreSystem.VesselsPath,"*.txt").Select(Path.GetFileNameWithoutExtension)
                .Select(Guid.Parse).ToArray();
            if (disk.Length != fleet.Length || !new HashSet<Guid>(disk).SetEquals(fleet.Select(p=>p.Key)))
                throw new InvalidDataException("stale vessel files");
            foreach (var pair in fleet)
                if (File.ReadAllText(Path.Combine(VesselStoreSystem.VesselsPath,pair.Key+".txt"))!=pair.Value.ToString())
                    throw new InvalidDataException("unpublished vessel");
            GlobalSlots.Save(ServerContext.UniverseDirectory,GlobalBoot.Profile());
        }

        private static void StopForReload()
        {
            // Deliver the reliable Loading notice before draining the old transport.
            Thread.Sleep(1600);
            Environment.ExitCode=59;
            typeof(global::Server.MainServer).GetMethod("Exit",BindingFlags.Static|BindingFlags.NonPublic)
                .Invoke(null,null);
        }
    }
}
