using System;
using System.Collections;
using System.Collections.Generic;
using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;

namespace LmpClient.Nsp
{
    // All callbacks run on Unity's main thread. Only the pilot that initiated
    // a stock transfer can finish it, even if KSP has since changed focus.
    internal sealed class CrewClient
    {
        // Retooled's EventData reads delegate.Target.GetType(). An instance
        // target is required, and removal must reuse that same instance.
        private static readonly CrewClient Listener = new CrewClient();
        private CrewClient() { }
        private sealed class Move
        {
            internal Vessel Source, Destination;
            internal Guid From, To;
            internal Part Seat;
            internal ProtoCrewMember Crew;
            internal long Session;
            internal int Frame;
            internal bool Local;

            internal bool Seated => Alive(Destination) && Destination.id == To &&
                Seat != null && Seat.vessel == Destination && Crew != null &&
                Seat.protoModuleCrew.Contains(Crew) && Connected && ClockClient.Current.Session == Session;
        }

        private sealed class Change
        {
            internal string Reason;
            internal long Session;
            internal readonly HashSet<ProtoCrewMember> Moved = new HashSet<ProtoCrewMember>();
            internal readonly HashSet<ModuleInventoryPart> Inventory = new HashSet<ModuleInventoryPart>();
        }

        private static readonly Dictionary<Guid, Change> Changes = new Dictionary<Guid, Change>();
        private static Move boarding;
        private static int transitionFrame;
        private static Guid transitionFrom, transitionTo;
        private static bool enabled;

        // Starting an action requires a ready flight. Completing a transfer
        // that was already authorized must survive KSP's change of focus.
        private static bool Connected => enabled && MainSystem.NetworkState == ClientState.Running &&
            ClockClient.HasClock && !ClockClient.Paused && HighLogic.LoadedSceneIsFlight;
        private static bool Running => Connected && FlightGlobals.ready;
        private static bool Current(long session) => Running && ClockClient.Current.Session == session;
        private static bool Alive(Vessel v) => v != null && v.id != Guid.Empty &&
            v.loaded && v.state != Vessel.State.DEAD;
        private static bool Pilot(Vessel v) => Running && Alive(v) &&
            FlightGlobals.ActiveVessel == v && !VesselCommon.IsSpectating &&
            LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id, SettingsSystem.CurrentSettings.PlayerName);

        internal static void Enable()
        {
            if (enabled) return;
            enabled = true;
            GameEvents.onCrewTransferred.Add(Listener.Transferred);
            GameEvents.onModuleInventorySlotChanged.Add(Listener.Inventory);
            GameEvents.onPartRepair.Add(Listener.Repaired);
            GameEvents.onPartRepaired.Add(Listener.Repaired);
            GameEvents.onWheelRepaired.Add(Listener.Repaired);
        }

        internal static void Disable()
        {
            enabled = false;
            boarding = null;
            transitionFrom = transitionTo = Guid.Empty;
            Changes.Clear();
            GameEvents.onCrewTransferred.Remove(Listener.Transferred);
            GameEvents.onModuleInventorySlotChanged.Remove(Listener.Inventory);
            GameEvents.onPartRepair.Remove(Listener.Repaired);
            GameEvents.onPartRepaired.Remove(Listener.Repaired);
            GameEvents.onWheelRepaired.Remove(Listener.Repaired);
        }

        private static void Send(Vessel v, string reason) =>
            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(v, true, reason);

        // KSP 1.12.5 raises this after changing both seat lists, before
        // CrewWasModified, ForceSetActiveVessel and (on boarding) EVA.Die.
        private void Transferred(GameEvents.HostedFromToAction<ProtoCrewMember, Part> data)
        {
            if (data.from == null || data.to == null || data.host == null) return;
            Vessel from = data.from.vessel, to = data.to.vessel;
            if (!Alive(from) || !Alive(to) || data.from.protoModuleCrew.Contains(data.host) ||
                !data.to.protoModuleCrew.Contains(data.host)) return;

            if (from == to)
            {
                // Docked ships form one KSP vessel. Never split this into two writes.
                if (!from.isEVA) Queue(from, "Crew modified", moved: data.host);
                return;
            }
            if (from.isEVA == to.isEVA) return;

            var move = new Move {
                Source = from, Destination = to, From = from.id, To = to.id,
                Seat = data.to, Crew = data.host, Frame = UnityEngine.Time.frameCount,
                Local = Pilot(from), Session = ClockClient.HasClock ? ClockClient.Current.Session : 0
            };
            transitionFrom = from.id;
            transitionTo = to.id;
            transitionFrame = move.Frame;
            Changes.Remove(from.id);
            Changes.Remove(to.id);
            if (from.isEVA)
            {
                // Mark even a remote transfer, so Die cannot echo a destruction.
                boarding = move;
                return;
            }
            if (!move.Local) return;
            var eva = data.to.FindModuleImplementing<KerbalEVA>();
            if (eva != null) MainSystem.Singleton.StartCoroutine(Depart(move, eva));
        }

        private static IEnumerator Depart(Move move, KerbalEVA eva)
        {
            // Let KSP finish CrewWasModified and initialize the EVA orbit.
            do
            {
                yield return null;
                if (!move.Seated || eva == null || !Alive(move.Source) || move.Source.id != move.From ||
                    eva.vessel != move.Destination || !move.Destination.isEVA) yield break;
            }
            while (!eva.Ready || !FlightGlobals.ready);

            foreach (var part in move.Source.parts)
                if (part != null && part.protoModuleCrew.Contains(move.Crew)) yield break;

            Send(move.Source, "Crew modified");
            Send(move.Destination, "Kerbal EVA");
            KerbalSystem.Singleton.MessageSender.SendKerbal(move.Crew);
        }

        // The spectator flag can already be down by the time the server
        // confirms a handover. Only its paired, confirmed boarding event may
        // retire a still-focused EVA. Ordinary pilots keep Luna's protection.
        internal static bool ProtectActive(Guid id, bool confirmed, string reason)
        {
            if (!HighLogic.LoadedSceneIsFlight || VesselCommon.IsSpectating) return false;
            var active = FlightGlobals.ActiveVessel;
            return active != null && active.id == id &&
                !(active.isEVA && confirmed && reason == "Kerbal boarded vessel");
        }

        internal static bool IsBoarding(Vessel dying) => boarding != null && dying != null &&
            boarding.Frame == UnityEngine.Time.frameCount && boarding.From == dying.id &&
            ReferenceEquals(boarding.Source, dying);

        // Harmony's postfix runs even on failed attempts. Never infer success
        // from the display name of the EVA vessel or an attempted board.
        internal static void Board(Guid id, Vessel vessel)
        {
            var move = boarding;
            if (move == null || move.From != id || move.Frame != UnityEngine.Time.frameCount) return;
            boarding = null;
            // proceedAndBoard calls ForceSetActiveVessel, which sets
            // FlightGlobals.ready=false *before* this postfix. The seat,
            // original pilot, frame, session and new focus prove the move.
            if (!move.Local || !move.Seated || move.Destination != vessel || vessel.isEVA ||
                FlightGlobals.ActiveVessel != vessel) return;
            Send(vessel, "Crew boarded");
            KerbalSystem.Singleton.MessageSender.SendKerbal(move.Crew);
            VesselRemoveSystem.Singleton.MessageSender.SendVesselRemove(id, false, "Kerbal boarded vessel");
            // The Kerbal now belongs to the active cabin. Releasing the
            // name here drops its live lock along with the retired suit.
            LockSystem.Singleton.ReleaseAllVesselLocks(null, id);
            VesselRemoveSystem.Singleton.KillVessel(id, true, "Kerbal boarded vessel");
        }

        // Slot events reflect actual edits. onModuleInventoryChanged also
        // fires on load and would send the host's own update back to it.
        private void Inventory(ModuleInventoryPart module, int slot)
        {
            if (module == null || !Running) return;
            Vessel v = module.part != null ? module.part.vessel : null;
            var active = FlightGlobals.ActiveVessel;
            if (module.kerbalReference != null && Alive(active) &&
                active.GetVesselCrew().Contains(module.kerbalReference)) v = active;
            Queue(v, "EVA inventory", module);
        }

        private void Repaired(Part part)
        {
            if (part != null) Queue(part.vessel, "EVA repair");
        }

        internal static void Modified(Vessel v)
        {
            if (v != null && !v.isEVA) Queue(v, "Crew modified");
        }

        private static bool CanWrite(Vessel v, string reason)
        {
            if (Pilot(v)) return true;
            var active = FlightGlobals.ActiveVessel;
            if (reason == "Crew modified" || !Pilot(active) || !active.isEVA ||
                !Alive(v) || v.isEVA || v.packed || active.packed) return false;
            var me = SettingsSystem.CurrentSettings.PlayerName;
            return LockSystem.LockQuery.UpdateLockBelongsToPlayer(v.id, me) &&
                (!LockSystem.LockQuery.ControlLockExists(v.id) ||
                 LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id, me));
        }

        private static void Queue(Vessel v, string reason, ModuleInventoryPart module = null, ProtoCrewMember moved = null)
        {
            if (!CanWrite(v, reason) || (transitionFrame == UnityEngine.Time.frameCount &&
                (transitionFrom == v.id || transitionTo == v.id))) return;
            if (Changes.TryGetValue(v.id, out var pending) && Current(pending.Session))
            {
                if (module != null) pending.Inventory.Add(module);
                if (moved != null) pending.Moved.Add(moved);
                if (reason == "Crew modified" || pending.Reason == "EVA inventory") pending.Reason = reason;
                return;
            }
            var change = new Change {
                Reason = reason, Session = ClockClient.Current.Session
            };
            if (module != null) change.Inventory.Add(module);
            if (moved != null) change.Moved.Add(moved);
            Changes[v.id] = change;
            MainSystem.Singleton.StartCoroutine(Flush(v.id, v, change));
        }

        private static IEnumerator Flush(Guid id, Vessel v, Change change)
        {
            yield return null;
            if (!Changes.TryGetValue(id, out var pending) || change != pending) yield break;
            Changes.Remove(id);
            if (!Current(change.Session) || !CanWrite(v, change.Reason) || v.id != id) yield break;
            var roster = v.GetVesselCrew();
            foreach (var module in change.Inventory)
            {
                if (module == null) continue;
                var crew = module.kerbalReference;
                if (crew == null && v.isEVA && roster.Count == 1) crew = roster[0];
                if (crew == null || !roster.Contains(crew)) continue;
                crew.SaveInventory(module);
                change.Moved.Add(crew);
            }
            foreach (var crew in change.Moved)
                if (roster.Contains(crew)) KerbalSystem.Singleton.MessageSender.SendKerbal(crew);
            Send(v, change.Reason);
        }
    }
}
