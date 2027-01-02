using System;
using HarmonyLib;
using LmpCommon.Enums;
using LmpCommon.Message.Data;
using UnityEngine;
using W = global::Nsp.Editor.WorkshopWire;
using Merge = global::Nsp.Editor.CraftMerge;
using Pointer = global::Nsp.Editor.WorkshopPointer;
using Watch = System.Diagnostics.Stopwatch;

namespace LmpClient.Nsp
{
    [HarmonyPatch(typeof(EditorLogic), "launchVessel", new Type[] { typeof(string) })]
    internal static class WorkshopLaunch
    {
        [HarmonyPrefix]
        private static bool Prefix() => WorkshopClient.CanLeave(true);
    }

    [HarmonyPatch(typeof(EditorLogic), "exitEditor")]
    internal static class WorkshopExit
    {
        [HarmonyPrefix]
        private static bool Prefix() => WorkshopClient.CanLeave(false);
    }

    // One shared room across both buildings. Individual editing never joins it.
    // Only complete, connected assemblies enter the persistent revision history.
    internal static class WorkshopClient
    {
        private const string Loading = "NSPWorkshopLoading", Hover = "NSPWorkshopPanel";
        private static double Now => Watch.GetTimestamp() / (double)Watch.Frequency;
        private static long session, visit, sequence, revision;
        private static double retry, poll, heartbeat, conflictUntil, started, submitted;
        private static bool locked, hover, failed, settling;
        private enum Room { Choose, Shared, Individual }
        private static Room room;
        internal static bool KeepView => room==Room.Shared && revision>0 && EditorAdapter.Applying;
        private static W pending, reply, latest;
        private static string baseline;
        private static bool Inside => HighLogic.LoadedSceneIsEditor && MainSystem.NetworkState == ClientState.Running;
        private static bool Offline => !ClockClient.HasClock || ClockClient.SecondsSinceFrame > 4;
        private static bool Stalled => pending != null && reply == null && Now - submitted > 8;
        private static bool Waiting => Offline || ClockClient.Paused || failed || baseline == null || settling || Stalled;

        private static void Block(bool value)
        {
            if (locked == value) return;
            locked = value;
            if (value) InputLockManager.SetControlLock(ControlTypes.EDITOR_LOCK &
                ~ControlTypes.EDITOR_EXIT & ~ControlTypes.TIMEWARP, Loading);
            else InputLockManager.RemoveControlLock(Loading);
        }

        private static void Mouse(bool over)
        {
            if (over == hover) return;
            hover = over;
            if (over) InputLockManager.SetControlLock(ControlTypes.EDITOR_PAD_PICK_PLACE |
                ControlTypes.EDITOR_PAD_PICK_COPY, Hover);
            else InputLockManager.RemoveControlLock(Hover);
        }

        private static void Send(W message) => FlightChannel.Send(W.Channel, message.Encode());

        private static void Reset(long id)
        {
            WorkshopPresence.Clear();
            if (room == Room.Shared && session != 0 && ClockClient.HasClock && session == ClockClient.Current.Session &&
                MainSystem.NetworkState == ClientState.Running)
                Send(new W(W.Leave,session,visit,0,0));
            if (id == 0 || session != id) room = Room.Choose;
            session = id;
            ++visit;
            revision = sequence = 0;
            pending = reply = latest = null;
            failed = settling = false;
            retry = poll = conflictUntil = 0;
            baseline = null;
            started = Now;
            Mouse(false);
            Block(id != 0);
        }

        internal static void Choose(bool shared)
        {
            if (!Inside || session==0 || room!=Room.Choose || Offline || ClockClient.Paused) return;
            room = shared ? Room.Shared : Room.Individual;
            started = Now;
            Block(shared);
        }

        internal static bool Receive(ModMsgData data)
        {
            if (data.ModName != W.Channel) return false;
            if (!data.Reliable || data.Relay || !Inside || room!=Room.Shared || session == 0 || failed) return true;
            if (Pointer.Matches(data.Data,data.NumBytes))
            {
                var pointer=Pointer.Read(data.Data,data.NumBytes);
                if (pointer!=null && pointer.Session==session && pointer.Visit==visit &&
                    pointer.Revision==revision && !Waiting && !string.IsNullOrEmpty(pointer.Author))
                    WorkshopPresence.Receive(pointer,Now);
                return true;
            }
            var m = W.Read(data.Data,data.NumBytes);
            if (m == null || m.Session != session || m.Visit != visit) return true;
            if (m.Seq != 0 && (pending == null || pending.Seq != m.Seq)) return true;
            if (m.Op == W.Error) { failed = true; Block(true); return true; }
            if ((m.Op != W.State && m.Op != W.Conflict) || m.Revision < revision) return true;
            // An unsolicited broadcast must never acknowledge our own edit.
            if (m.Seq != 0) reply = m;
            if ((m.Revision > revision || m.Op == W.Conflict) &&
                (latest == null || m.Revision >= latest.Revision)) latest = m;
            poll = 0;
            return true;
        }

        private static void Submit(string text)
        {
            if (!Merge.Valid(text)) { failed = true; Block(true); return; }
            pending = new W(W.Edit,session,visit,++sequence,revision,text);
            submitted = Now;
            retry = submitted + 1.5;
            Send(pending);
        }

        private static void Install(W m)
        {
            Block(true);
            WorkshopPresence.Release();
            if (!EditorAdapter.Apply(m.Craft)) { failed = true; return; }
            revision = m.Revision;
            latest = null;
            settling = true;
            poll = Now + .12;
        }

        private static void Conflict()
        {
            conflictUntil = Now + 7;
            LunaScreenMsg.PostScreenMessage("NSP • Alterações incompatíveis. Mantida a versão do servidor. Refaça a sua edição.",
                6f, ScreenMessageStyle.UPPER_CENTER);
        }

        private static void UpdateEditor()
        {
            if (!Inside)
            {
                if (session != 0 || locked || hover) Reset(0);
                return;
            }
            if (!ClockClient.HasClock) { Block(true); return; }
            if (session != ClockClient.Current.Session) Reset(ClockClient.Current.Session);
            if (room!=Room.Shared)
            {
                Block(room==Room.Choose || Offline || ClockClient.Paused);
                return;
            }
            Block(Waiting);
            if (failed || Offline || ClockClient.Paused || session == 0) return;
            double now = Now;
            if (revision == 0 && latest == null)
            {
                if (now >= retry) { Send(new W(W.Join,session,visit,0,0)); retry = now + 1.5; }
                return;
            }
            if (pending != null && reply == null)
            {
                if (now >= retry) { Send(pending); retry = now + 1.5; }
                return;
            }
            if (revision > 0 && now >= heartbeat)
            {
                heartbeat = now + 4;
                Send(new W(W.Seen,session,visit,0,revision));
            }
            if (WorkshopPresence.DragEnded) poll=0;
            if (now < poll || EditorAdapter.Busy) return;
            poll = now + .38;
            if (revision == 0) { Install(latest); return; }
            string live = EditorAdapter.Read();
            if (live == null) return;
            if (settling)
            {
                // Native loading can rewrite IDs, defaults and the facility.
                // Observe that local result once, without sending it back.
                baseline = live;
                settling = false;
                Block(false);
            }

            if (pending != null)
            {
                W sent = pending, ack = reply;
                pending = reply = null;
                if (ack.Op == W.Conflict)
                {
                    Conflict();
                    Install(latest ?? ack);
                    return;
                }
                if (ack.Craft != sent.Craft)
                {
                    // The other player edited while our packet was in flight.
                    // Rebase any further local input before replacing the view.
                    var remote = latest ?? ack;
                    if (live != sent.Craft)
                    {
                        if (Merge.TryMerge(sent.Craft,remote.Craft,live,out var rebased))
                        {
                            revision = remote.Revision;
                            latest = null;
                            if (rebased != remote.Craft)
                            {
                                Install(new W(W.State,session,visit,0,revision,rebased));
                                if (!failed) Submit(rebased);
                                return;
                            }
                        }
                        else Conflict();
                    }
                    Install(remote);
                    return;
                }
                baseline = sent.Craft;
                revision = ack.Revision;
                if (latest != null && latest.Revision <= revision) latest = null;
            }
            // Do not overwrite a completed local edit with an incoming change.
            // The server merges using the revision we actually saw on screen.
            if (live != baseline) Submit(live);
            else if (latest != null) Install(latest);
        }

        internal static void Tick()
        {
            try { UpdateEditor(); }
            catch (Exception e)
            {
                failed = true;
                Block(Inside);
                Debug.LogWarning("[NSP] Workshop unavailable (" + e.GetType().Name + ")");
            }
            if (room==Room.Shared && Inside && !Waiting && revision>0)
                WorkshopPresence.Tick(session,visit,revision,Now);
            else WorkshopPresence.Release();
        }

        internal static bool CanLeave(bool launch)
        {
            if (!Inside || EditorAdapter.Applying) return true;
            if (room!=Room.Shared)
                return !launch || (room==Room.Individual && !Offline && !ClockClient.Paused);
            if (!launch && (failed || Offline || ClockClient.Paused || revision == 0 || Stalled)) return true;
            if (!Waiting && pending == null && latest == null && EditorAdapter.Read() == baseline) return true;
            poll = 0;
            LunaScreenMsg.PostScreenMessage("NSP • Termine o encaixe e aguarde a sincronização do hangar.",
                3f, ScreenMessageStyle.UPPER_CENTER);
            return false;
        }

        internal static void Draw()
        {
            if (!Inside) return;
            if (room == Room.Choose)
            {
                float left=(Screen.width-484)/2f, top=(Screen.height-116)/2f;
                var chooser=new Rect(left,top,484,116);
                Mouse(chooser.Contains(Event.current.mousePosition));
                GUI.Box(chooser, "NSP  •  Como você quer construir?");
                if (Offline || ClockClient.Paused || session==0)
                    GUI.Label(new Rect(left+16,top+49,454,28),"Aguardando o relógio do servidor...");
                else
                {
                    if (GUI.Button(new Rect(left+12,top+32,226,38),"Hangar compartilhado")) Choose(true);
                    if (GUI.Button(new Rect(left+246,top+32,226,38),"Hangar individual")) Choose(false);
                    GUI.Label(new Rect(left+32,top+76,430,30),"Projeto da equipe                                Projeto local deste PC");
                }
                return;
            }
            if (room==Room.Shared && !Waiting) WorkshopPresence.Draw();
            var box = new Rect((Screen.width - 504) / 2f, Screen.height - 105, 504, 42);
            Mouse(box.Contains(Event.current.mousePosition));
            GUI.Box(box, "");
            float x = box.x + 8, y = box.y + 6;
            string status = failed ? "Falha ao sincronizar" : Offline ? "Sem conexão" :
                ClockClient.Paused ? "Universo pausado" : Stalled ? "Sem resposta do servidor" :
                room==Room.Individual ? "Local" : revision == 0 ? "Entrando..." :
                conflictUntil > Now ? "Conflito • refaça a edição" :
                settling || pending != null || latest != null ? "Sincronizando..." :
                EditorAdapter.Busy ? "Editando..." : "r" + revision;
            string label=room==Room.Shared ? "Compartilhado" : "Individual";
            GUI.Label(new Rect(x,y+3,300,26),label+"  |  " + status);
            if (room==Room.Shared && (failed || Stalled || (revision == 0 && Now - started > 8)))
            {
                if (GUI.Button(new Rect(x+300,y,184,30),"Recarregar do servidor")) Reset(session);
                return;
            }
            if (!ClockClient.HasClock) return;
            GUI.Label(new Rect(x+284,y+3,76,26),ClockClient.Current.Rate + "×");
            if (GUI.Button(new Rect(x+358,y,38,30),"−")) ClockClient.MenuWarp(-1);
            if (GUI.Button(new Rect(x+400,y,44,30),"1×")) ClockClient.MenuWarp(0);
            if (GUI.Button(new Rect(x+448,y,38,30),"+")) ClockClient.MenuWarp(1);
        }
    }
}
