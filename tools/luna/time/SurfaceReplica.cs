using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselPositionSys;
using UnityEngine;

namespace LmpClient.Nsp
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    [DefaultExecutionOrder(-10000)]
    internal sealed class ReplicaFrame : MonoBehaviour
    {
        private void Update() => SurfaceReplica.RefreshCenters();
        private void OnDestroy() => SurfaceReplica.ClearCenters();
    }

    internal static class SurfaceReplica
    {
        // Only pair the spectator's just-separated stages, while the child
        // has never applied a position. Both queues belong to Luna.
        private static System.Guid parent, child;
        private static System.Guid splitUpper, splitLower;
        private static double splitAt, waitingAt;
        private static long session;

        private sealed class Anchor
        {
            internal Vessel Ship;
            internal CelestialBody Body;
            internal long Session;
            internal string Owner;
            internal double Ut, Latitude, Longitude, Altitude, Clearance;
            internal Vector3 Velocity;
            internal bool Coasting;
        }
        private static readonly System.Collections.Generic.Dictionary<System.Guid,Anchor> anchors =
            new System.Collections.Generic.Dictionary<System.Guid,Anchor>();

        // The returning pilot and the existing observer use different paths.
        // Arm once per confirmed pause, for a single local/remote pair.
        private static System.Guid returning, companion;
        private static string companionOwner;
        private static long returningSession;
        private static double returningUt, rampAt, lastStep;

        // Reference for the short gap before the returning pilot transmits.
        // Use the frozen root, never a previously extrapolated position.
        internal static void BeginPause()
        {
            anchors.Clear();
            // A pause cannot validate a previously refused stream. Keep the
            // watch only for this same split and require two positions from
            // the resumed trajectory after both locks are confirmed.
            foreach (var entry in outgoing)
            {
                var watch = entry.Value;
                if (watch.Skipped == 0 || !ClockClient.HasClock ||
                    watch.Session != ClockClient.Current.Session ||
                    !(ClockClient.LastPauseUt >= watch.Ut) || watch.Parent != FlightGlobals.ActiveVessel ||
                    watch.Child == null || !ReferenceEquals(watch.Child,FlightGlobals.FindVessel(entry.Key)))
                    expired.Add(entry.Key);
                else
                {
                    watch.Owner = null;
                    watch.ResumeFloor = ClockClient.LastPauseUt;
                }
            }
            foreach (var id in expired) outgoing.Remove(id);
            expired.Clear();
            moved.Clear();
            returning = companion = phasePilot = phasePeer = System.Guid.Empty;
            phaseOwner = companionOwner = null;
            phaseLogged = false;
            release = null;
        }

        private static string RemoteOwner(System.Guid id)
        {
            if (id == System.Guid.Empty) return null;
            var owner = LockSystem.LockQuery.GetControlLockOwner(id);
            return !string.IsNullOrEmpty(owner) && owner != SettingsSystem.CurrentSettings.PlayerName &&
                owner == LockSystem.LockQuery.GetUpdateLockOwner(id) ? owner : null;
        }

        private static bool LocalPilot(Vessel pilot)
        {
            var player = SettingsSystem.CurrentSettings.PlayerName;
            return pilot != null && pilot == FlightGlobals.ActiveVessel && pilot.loaded &&
                !LmpClient.VesselUtilities.VesselCommon.IsSpectating &&
                LockSystem.LockQuery.ControlLockBelongsToPlayer(pilot.id,player) &&
                LockSystem.LockQuery.UpdateLockBelongsToPlayer(pilot.id,player);
        }

        internal static void RememberPause(System.Guid id, double ut)
        {
            if (id == System.Guid.Empty || !ClockClient.HasClock || !HighLogic.LoadedSceneIsFlight ||
                !SurfaceLead.AtPause(ut, ClockClient.LastPauseUt)) return;
            var v = FlightGlobals.FindVessel(id);
            if (v != null && v.id == id && v.packed && LocalPilot(v) &&
                v.situation == Vessel.Situations.FLYING && !v.LandedOrSplashed)
            {
                returning = id;
                returningSession = ClockClient.Current.Session;
                returningUt = ut;
                // If this pilot also disconnected, a remote anchor seen
                // first is no longer enough to identify the counterpart.
                release = null;
                if (phasePilot == id && phaseSession == returningSession && phaseUt == ut &&
                    phasePeer != System.Guid.Empty && phaseOwner != null)
                    BindRelease(v,FlightGlobals.FindVessel(phasePeer),phaseOwner,ut);
                return;
            }
            var owner = RemoteOwner(id);
            if (v == null || v.id != id || !v.loaded || v == FlightGlobals.ActiveVessel || owner == null ||
                v.mainBody == null || v.situation != Vessel.Situations.FLYING ||
                v.LandedOrSplashed || anchors.ContainsKey(id) ||
                !(v.altitude > 0 && v.heightFromTerrain > 1000)) return;
            // An explicit meridian witness has priority. Without one a
            // second remote loss makes the pairing ambiguous for this pause.
            if (phasePilot == System.Guid.Empty && returning == System.Guid.Empty)
            {
                if (anchors.Count == 0) BindRelease(FlightGlobals.ActiveVessel,v,owner,ut);
                else release = null;
            }
            anchors.Add(id,new Anchor {
                Ship = v, Body = v.mainBody, Session = ClockClient.Current.Session, Owner = owner, Ut = ut,
                Latitude = v.latitude, Longitude = v.longitude, Altitude = v.altitude, Clearance = v.heightFromTerrain,
                Velocity = Quaternion.Inverse(v.mainBody.bodyTransform.rotation) * (Vector3)v.srf_velocity
            });
        }

        internal static bool Rebase(Vessel v, VesselPositionUpdate last, VesselPositionUpdate next) =>
            ClockClient.HasClock && !ClockClient.Paused && ClockClient.Current.Rate == 1 &&
            v != null && v.loaded && v.situation == Vessel.Situations.FLYING &&
            v.id == last.VesselId && v.id == next.VesselId && last.BodyIndex == next.BodyIndex &&
            last.SubspaceId == 0 && next.SubspaceId == 0 && v.mainBody == next.Body &&
            !last.Landed && !last.Splashed && !next.Landed && !next.Splashed &&
            SurfaceLead.CrossesPause(last.GameTimeStamp, next.GameTimeStamp, ClockClient.LastPauseUt) &&
            v != FlightGlobals.ActiveVessel && RemoteOwner(v.id) != null;

        // On the separating pilot's client Luna can replay a stale point
        // while the other pilot has Control but not Update. Do not write
        // that point into either the orbit or the live rigid bodies.
        private sealed class Outgoing
        {
            internal Vessel Parent, Child;
            internal Part ParentRoot, ChildRoot;
            internal CelestialBody Body;
            internal long Session;
            internal double Ut, Baseline, ResumeFloor;
            internal string Owner;
            internal int Skipped;
            internal VesselPositionUpdate Held;
            internal PositionUpdateQueue Queue;
            internal long LimitedRevision = -1;
            // Expire an unused watch. Once we have rejected a stale position,
            // a timeout alone cannot make that same position safe to write.
            internal bool Expired(double now) => Skipped == 0 && now - Ut > 15;
        }
        private static readonly System.Collections.Generic.Dictionary<System.Guid,Outgoing> outgoing =
            new System.Collections.Generic.Dictionary<System.Guid,Outgoing>();

        internal static void WatchLocalSplit(Vessel pilot, Vessel lower, double now)
        {
            if (!ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Rate != 1 ||
                !HighLogic.LoadedSceneIsFlight || !LocalPilot(pilot) || pilot.packed ||
                lower == null || lower == pilot || lower.id == System.Guid.Empty ||
                lower.mainBody == null || lower.mainBody != pilot.mainBody ||
                lower.rootPart == null || pilot.rootPart == null ||
                pilot.situation != Vessel.Situations.FLYING || pilot.heightFromTerrain <= 1000 ||
                !(Vector3d.Dot(pilot.srf_velocity,pilot.upAxis) > 20)) return;
            outgoing[lower.id] = new Outgoing { Parent = pilot, Child = lower, Body = pilot.mainBody,
                ParentRoot = pilot.rootPart, ChildRoot = lower.rootPart,
                Ut = now, Session = ClockClient.Current.Session };
        }

        // Ask for the same 1x limit as other physical constraints once per
        // shared warp change. A 2-4x transfer cannot use Align's prediction.
        internal static bool LimitTransfer()
        {
            if (outgoing.Count == 0 || !ClockClient.HasClock || ClockClient.Paused ||
                ClockClient.Current.Rate <= 1 || !HighLogic.LoadedSceneIsFlight) return false;
            foreach (var watch in outgoing.Values)
            {
                var child = watch.Child;
                if (watch.Skipped == 0 || watch.Session != ClockClient.Current.Session ||
                    watch.LimitedRevision == ClockClient.Current.Revision || !LocalPilot(watch.Parent) ||
                    watch.Parent.packed || child == null || !child.loaded || child.packed ||
                    child.LandedOrSplashed || child.mainBody != watch.Body ||
                    !ReferenceEquals(FlightGlobals.FindVessel(child.id),child) ||
                    !ReferenceEquals(child.rootPart,watch.ChildRoot) || !RemoteReplica(child.id)) continue;
                watch.LimitedRevision = ClockClient.Current.Revision;
                return true;
            }
            return false;
        }

        // Update alone can return to the host for an abandoned booster.
        // Luna rejects new messages then, but keeps replaying the old Target.
        // Only retire the position stream that actually failed the handoff.
        private static bool Reclaimed(System.Guid id, Outgoing watch)
        {
            if (watch.Held == null || !ClockClient.HasClock || watch.Session != ClockClient.Current.Session ||
                watch.Child == null || watch.Child.id != id || !ReferenceEquals(watch.Child.rootPart,watch.ChildRoot) ||
                watch.Child.mainBody != watch.Body) return false;
            var player = SettingsSystem.CurrentSettings.PlayerName;
            var control = LockSystem.LockQuery.GetControlLockOwner(id);
            if (string.IsNullOrEmpty(player) || (!string.IsNullOrEmpty(control) && control != player) ||
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(id,player)) return false;
            watch.Owner = null;
            if (!ReferenceEquals(watch.Child,FlightGlobals.FindVessel(id)) ||
                !VesselPositionSystem.CurrentVesselUpdate.TryGetValue(id,out var current) ||
                !ReferenceEquals(current,watch.Held) || !ReferenceEquals(current.Vessel,watch.Child) ||
                watch.Queue == null || !VesselPositionSystem.TargetVesselUpdateQueue.TryGetValue(id,out var queue) ||
                !ReferenceEquals(queue,watch.Queue)) return false;
            VesselPositionSystem.Singleton.RemoveVessel(id);
            return true;
        }

        internal static bool DeferFirstPosition(Vessel ship, VesselPositionUpdate from,
            VesselPositionUpdate to, float fraction, double now)
        {
            if (ship == null || !outgoing.TryGetValue(ship.id,out var watch)) return false;
            if (ReferenceEquals(ship,watch.Child) && Reclaimed(ship.id,watch))
            {
                outgoing.Remove(ship.id);
                return true;
            }
            var pilot = watch.Parent;
            if (watch.Skipped > 0 && ClockClient.Paused && ClockClient.HasClock &&
                watch.Session == ClockClient.Current.Session && ReferenceEquals(ship,watch.Child) &&
                ReferenceEquals(watch.ChildRoot,ship.rootPart) && pilot == FlightGlobals.ActiveVessel)
                return true;
            if (!ClockClient.HasClock || ClockClient.Paused ||
                watch.Session != ClockClient.Current.Session || !HighLogic.LoadedSceneIsFlight ||
                !(now >= watch.Ut) || watch.Expired(now) || !ReferenceEquals(watch.Child,ship) ||
                !LocalPilot(pilot) || pilot.packed || !ship.loaded || ship.packed ||
                !ReferenceEquals(watch.ParentRoot,pilot.rootPart) || !ReferenceEquals(watch.ChildRoot,ship.rootPart) ||
                ship.mainBody != watch.Body || pilot.mainBody != watch.Body ||
                ship.situation != Vessel.Situations.FLYING || ship.LandedOrSplashed ||
                ship.heightFromTerrain <= 1000 || pilot.heightFromTerrain <= 1000 ||
                from == null || to == null || from.VesselId != ship.id || to.VesselId != ship.id ||
                from.Body != watch.Body || to.Body != watch.Body || from.SubspaceId != 0 || to.SubspaceId != 0 ||
                from.Splashed || from.Landed || to.Splashed || to.Landed)
            {
                outgoing.Remove(ship.id);
                return false;
            }
            // Align cannot project a delayed pair when either clock or the
            // target rate is leaving 1x. Require a new baseline on return.
            bool normal = ClockClient.Current.Rate == 1 && TimeWarp.fetch != null &&
                TimeWarp.CurrentRate == 1 && TimeWarp.fetch.tgt_rate == 1;
            var owner = normal ? RemoteOwner(ship.id) : null;
            if (owner == null || owner != watch.Owner)
            {
                watch.Owner = owner;
                watch.Baseline = to.GameTimeStamp >= watch.Ut && to.GameTimeStamp <= now
                    ? to.GameTimeStamp : watch.Ut;
            }
            // The pair must advance after both grants. Returning here still
            // lets Luna drain the queue and KSP advance the existing parts.
            if (owner == null || from.GameTimeStamp < watch.ResumeFloor ||
                !SurfaceLead.FirstPair(now,watch.Ut,watch.Baseline,
                from.GameTimeStamp,to.GameTimeStamp,fraction,
                System.Math.Min(from.HeightFromTerrain,to.HeightFromTerrain),
                from.Velocity.magnitude,to.Velocity.magnitude,(to.Velocity-from.Velocity).magnitude))
            {
                if (RemoteReplica(ship.id) && !ReferenceEquals(watch.Held,from))
                {
                    watch.Held = from;
                    VesselPositionSystem.TargetVesselUpdateQueue.TryGetValue(ship.id,out watch.Queue);
                }
                if (++watch.Skipped == 1) LunaLog.Log("NSP local handoff waiting for paired positions");
                return true;
            }
            outgoing.Remove(ship.id);
            LunaLog.Log($"NSP local handoff confirmed skipped={watch.Skipped} span={to.GameTimeStamp-from.GameTimeStamp:F4}");
            return false;
        }

        internal static void WatchSplit(Vessel upper, Vessel lower)
        {
            if (!ClockClient.HasClock || ClockClient.Paused || upper == null || lower == null ||
                upper != FlightGlobals.ActiveVessel || !LmpClient.VesselUtilities.VesselCommon.IsSpectating ||
                upper == lower || lower.id == System.Guid.Empty || upper.mainBody != lower.mainBody) return;
            splitUpper = upper.id;
            splitLower = lower.id;
            parent = upper.id;
            child = lower.id;
            session = ClockClient.Current.Session;
            splitAt = LmpClient.Systems.TimeSync.TimeSyncSystem.UniversalTime;
            waitingAt = -1;
        }

        // A solitary post-gap target can move one replica several metres
        // while the other still coasts. Keep extrapolating both on the old
        // timeline until the two targets can enter the same physics step.
        // Never dequeue, modify a packet or stall an authoritative vessel.
        internal static bool WaitForPair(VesselPositionUpdate current, double now)
        {
            if (parent == System.Guid.Empty || (current.VesselId != parent && current.VesselId != child))
                return false;
            if (!ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Session != session ||
                ClockClient.Current.Rate != 1 || !HighLogic.LoadedSceneIsFlight ||
                !LmpClient.VesselUtilities.VesselCommon.IsSpectating ||
                TimeWarp.fetch == null || TimeWarp.CurrentRate != 1 || TimeWarp.fetch.tgt_rate != 1 ||
                !(now >= splitAt && now - splitAt < 2) ||
                !VesselPositionSystem.CurrentVesselUpdate.TryGetValue(parent, out var upper) ||
                upper.Target == null || upper.Vessel == null || FlightGlobals.ActiveVessel != upper.Vessel ||
                upper.Vessel.id != parent || upper.Vessel.situation != Vessel.Situations.FLYING ||
                upper.Vessel.packed || upper.Target.SubspaceId != 0 || upper.Target.HeightFromTerrain <= 1000 ||
                upper.Target.Body != upper.Vessel.mainBody)
                return EndPair();
            var lower = FlightGlobals.FindVessel(child);
            if (lower == null || lower.packed || !lower.loaded || lower.mainBody != upper.Vessel.mainBody ||
                !RemoteReplica(parent) || !RemoteReplica(child) ||
                (VesselPositionSystem.CurrentVesselUpdate.TryGetValue(child, out var first) && first.Target != null))
                return EndPair();
            var next = upper.InterpolationFinished ? Pending(parent) : null;
            var booster = Pending(child);
            if (next == null && booster == null) return false;
            double age = now - upper.Target.GameTimeStamp;
            // A new child has no interpolation history. Its first target
            // would be used verbatim, even if its UT is still in the future.
            bool due = booster != null && SurfaceLead.Due(now, booster.GameTimeStamp);
            if (age < .55 && (booster == null || due)) return false;
            if (waitingAt < 0) waitingAt = now;
            if (!SurfaceLead.WaitForPeer(age, now - waitingAt, upper.Target.HeightFromTerrain,
                    upper.Target.Velocity.magnitude, booster != null && !due)) return EndPair();
            if (next != null && Late(upper.Vessel, upper.Target, next))
                return current.VesselId == child; // let Luna drain only the stale parent target
            if (next != null && due) return EndPair();
            return true;
        }

        // Luna sends in LateUpdate but consumes at most one queued target
        // per physics tick. A stopped clock can leave hundreds of updates
        // for the same instant. The main thread is the only consumer here.
        internal static void CollapsePause(PositionUpdateQueue queue, ref VesselPositionUpdate target)
        {
            double pause = ClockClient.LastPauseUt;
            if (!ClockClient.HasClock || target.SubspaceId != 0 ||
                !SurfaceLead.AtPause(target.GameTimeStamp, pause)) return;
            int skipped = 0, limit = queue.Count;
            while (skipped < limit && queue.TryPeek(out var next) &&
                next.VesselId == target.VesselId && next.BodyIndex == target.BodyIndex &&
                next.SubspaceId == 0 && next.Landed == target.Landed && next.Splashed == target.Splashed &&
                SurfaceLead.AtPause(next.GameTimeStamp, pause) && queue.TryDequeue(out var replacement))
            {
                queue.Recycle(target);
                target = replacement;
                skipped++;
            }
            if (skipped > 0) LunaLog.Log($"NSP paused positions merged={skipped} UT={pause:F6}");
        }

        private static VesselPositionUpdate Pending(System.Guid id) =>
            VesselPositionSystem.TargetVesselUpdateQueue.TryGetValue(id, out var q) && q.TryPeek(out var value)
                ? value : null;

        private static bool RemoteReplica(System.Guid id) =>
            !LockSystem.LockQuery.ControlLockBelongsToPlayer(id, SettingsSystem.CurrentSettings.PlayerName) &&
            !LockSystem.LockQuery.UpdateLockBelongsToPlayer(id, SettingsSystem.CurrentSettings.PlayerName);

        // Called only after Align verifies the remote locks, 1x atmospheric
        // flight, valid interpolation and the resume window. Never alter the
        // pilot or either velocity. Each offset starts from this packet.
        private static Vector3d PackedOffset(Vessel remote, Vector3d projected, double now,
            double targetUt, double terrain)
        {
            var pilot = FlightGlobals.ActiveVessel;
            if (returning == System.Guid.Empty || pilot == null || pilot.id != returning ||
                returningSession != ClockClient.Current.Session || returningUt != ClockClient.LastPauseUt ||
                !pilot.loaded || !pilot.packed || !remote.packed || pilot.situation != Vessel.Situations.FLYING ||
                pilot.LandedOrSplashed || pilot.mainBody != remote.mainBody || pilot.rootPart == null ||
                remote == pilot || remote.LandedOrSplashed || remote.rootPart == null ||
                pilot.rootPart.rb == null || !pilot.rootPart.rb.isKinematic ||
                remote.rootPart.rb == null || !remote.rootPart.rb.isKinematic ||
                (companion != System.Guid.Empty && companion != remote.id) ||
                (phasePeer != System.Guid.Empty && phasePeer != remote.id) ||
                !(targetUt > returningUt && targetUt <= now && now - targetUt <= .5) ||
                LmpClient.VesselUtilities.VesselCommon.IsSpectating) return Vector3d.zero;
            var owner = RemoteOwner(remote.id);
            if (!LocalPilot(pilot) || owner == null ||
                (companion != System.Guid.Empty && owner != companionOwner) ||
                (phasePeer == remote.id && owner != phaseOwner)) return Vector3d.zero;

            var delta = projected - (Vector3d)pilot.rootPart.transform.position;
            var velocity = remote.srf_velocity - pilot.srf_velocity;
            double distance = delta.magnitude;
            if (!(distance > 100)) return Vector3d.zero;
            double climb = System.Math.Min(Vector3d.Dot(pilot.srf_velocity, pilot.upAxis),
                Vector3d.Dot(remote.srf_velocity, pilot.upAxis));
            double seconds = SurfaceLead.PackedStep(now - returningUt,
                UnityEngine.Time.fixedDeltaTime, System.Math.Min(terrain, pilot.heightFromTerrain),
                climb, distance, Vector3d.Dot(velocity, delta) / distance, velocity.magnitude);
            if (!(seconds > 0)) return Vector3d.zero;
            if (companion == System.Guid.Empty || now < lastStep || now - lastStep > .05)
            {
                companion = remote.id;
                companionOwner = owner;
                rampAt = System.Math.Max(now, returningUt + .5);
            }
            lastStep = now;
            return velocity * (seconds * SurfaceLead.StepWeight(now - rampAt));
        }

        // Bound to the two actual vessel instances at release. Never
        // infer a pair from proximity after the resumption window.
        private sealed class ReleasePair
        {
            internal Vessel Pilot, Peer;
            internal System.Guid PilotId, PeerId;
            internal Part PilotRoot, PeerRoot;
            internal CelestialBody Body;
            internal string Owner;
            internal long Session;
            internal double Pause, LastStep;
            internal bool Armed, SeenLoaded, Moving;
            internal VesselPositionUpdate Stream;
            internal PositionUpdateQueue Queue;
            internal long Revision;
            internal object PilotBody, PeerBody;
            internal double LastTarget, LastTerrain;
            internal Vector3d LastCoordinates, LastVelocity;
        }
        private static ReleasePair release;

        // Intact transport, two still-dynamic ships. Never borrow a pair
        // from an earlier emergency, the display name or the nearest vessel.
        internal static void ResumePair(global::Nsp.Time.Wire.Frame paused, bool entered)
        {
            var live = ClockClient.Current;
            // FuelTransfer still proves the exact frame applied by Tick.
            var pair = live?.ClaimPair(paused);
            LunaLog.Log($"NSP pair release display={paused?.Serial} run={live?.Serial} matched={pair != null}");
            if (pair == null || entered || !ClockClient.HasClock || ClockClient.Paused ||
                !HighLogic.LoadedSceneIsFlight || UnityEngine.Time.timeScale != 0 ||
                ClockClient.LastPauseUt != pair.Ut || TimeWarp.fetch == null ||
                TimeWarp.CurrentRate != 1 || TimeWarp.fetch.tgt_rate != 1) return;
            bool recovering = pair.Session == pair.SourceSession;
            var pilot = FlightGlobals.ActiveVessel;
            if (!LocalPilot(pilot) || pilot.id != (recovering ? pair.Vessel : pair.Other) ||
                !DynamicRoot(pilot,pilot.rootPart) ||
                (recovering && (!EmergencyPanel.OwnsRecovery(pair.Vessel,pair.Transfer) ||
                    !FuelTransfer.ReconciledAtRelease(pilot,pair.Transfer,paused)))) return;
            var id = recovering ? pair.Other : pair.Vessel;
            var peer = FlightGlobals.FindVessel(id);
            var owner = RemoteOwner(id);
            if (owner == null || peer == null || !peer.loaded || peer.id != id ||
                !DynamicRoot(peer,peer.rootPart) || peer.mainBody == null || peer.mainBody != pilot.mainBody ||
                !HighClearance(pilot.heightFromTerrain) || !HighClearance(peer.heightFromTerrain) ||
                !VesselPositionSystem.CurrentVesselUpdate.TryGetValue(id,out var stream) ||
                stream == null || stream.VesselId != id ||
                !VesselPositionSystem.TargetVesselUpdateQueue.TryGetValue(id,out var queue) || queue == null)
                return;
            BindRelease(pilot,peer,owner,pair.Ut);
            if (release == null || release.Pilot != pilot || release.Peer != peer) return;
            release.Stream = stream;
            release.Queue = queue;
            release.PilotBody = pilot.rootPart.rb;
            release.PeerBody = peer.rootPart.rb;
            release.Revision = live.Revision;
            release.PilotRoot = pilot.rootPart;
            release.PeerRoot = peer.rootPart;
            release.Moving = true;
            LunaLog.Log("NSP live pair witnessed");
        }

        private static bool SameStream(ReleasePair r) =>
            ClockClient.Current.Players == 2 && ClockClient.Current.Revision == r.Revision &&
            ReferenceEquals(FlightGlobals.FindVessel(r.PilotId),r.Pilot) &&
            ReferenceEquals(FlightGlobals.FindVessel(r.PeerId),r.Peer) &&
            r.PilotRoot != null && r.PeerRoot != null &&
            ReferenceEquals(r.PilotRoot.rb,r.PilotBody) && ReferenceEquals(r.PeerRoot.rb,r.PeerBody) &&
            VesselPositionSystem.CurrentVesselUpdate.TryGetValue(r.PeerId,out var stream) &&
            ReferenceEquals(stream,r.Stream) &&
            VesselPositionSystem.TargetVesselUpdateQueue.TryGetValue(r.PeerId,out var queue) &&
            ReferenceEquals(queue,r.Queue);

        // The first targets can both be copies of the frozen pose for
        // several ticks. They must agree, or wait for a new coherent span.
        // The notice never supplies position data or authorizes a teleport.
        private static bool LiveSamples(ReleasePair r, VesselPositionUpdate a,
            VesselPositionUpdate b, float fraction, double now)
        {
            if (!ReferenceEquals(a,r.Stream) || !ReferenceEquals(a.Target,b) ||
                a.VesselId != r.PeerId || b.VesselId != r.PeerId || ReferenceEquals(a,b) ||
                a.BodyIndex != b.BodyIndex || a.SubspaceId != 0 || b.SubspaceId != 0 ||
                a.Landed || a.Splashed || b.Landed || b.Splashed ||
                !(fraction >= 0 && fraction <= 1) || a.HackingGravity || b.HackingGravity ||
                a.Body != r.Body || b.Body != r.Body ||
                !HighClearance(a.HeightFromTerrain) || !HighClearance(b.HeightFromTerrain) ||
                !(a.GameTimeStamp >= r.Pause - .000001 && b.GameTimeStamp <= now + .000001 &&
                    now - a.GameTimeStamp <= .6 && b.GameTimeStamp >= r.LastTarget) ||
                !(a.Velocity.magnitude < 1500 && b.Velocity.magnitude < 1500)) return false;
            double dt = b.GameTimeStamp - a.GameTimeStamp;
            bool held = SurfaceLead.AtPause(a.GameTimeStamp,r.Pause) &&
                SurfaceLead.AtPause(b.GameTimeStamp,r.Pause);
            if (held ? now - r.Pause > .6 : !(dt >= .005 && dt <= .5)) return false;
            if (!((b.Velocity-a.Velocity).magnitude <= .1 + 40 * dt)) return false;
            var x = a.LatLonAlt; var y = b.LatLonAlt;
            if (!Coordinates(x) || !Coordinates(y)) return false;
            var first = r.Body.GetWorldSurfacePosition(x[0],x[1],x[2]);
            var last = r.Body.GetWorldSurfacePosition(y[0],y[1],y[2]);
            var mean = (Vector3d)(r.Body.bodyTransform.rotation * (Vector3)((a.Velocity+b.Velocity)*.5));
            if (!((last-first-mean*dt).magnitude <= (held ? .25 : 1.5))) return false;
            // Copy values. Luna mutates both endpoint objects in place.
            var coordinates = new Vector3d(y[0],y[1],y[2]);
            if (b.GameTimeStamp == r.LastTarget &&
                ((coordinates-r.LastCoordinates).sqrMagnitude != 0 ||
                 (b.Velocity-r.LastVelocity).sqrMagnitude != 0 || b.HeightFromTerrain != r.LastTerrain))
                return false;
            r.LastCoordinates = coordinates;
            r.LastVelocity = b.Velocity;
            r.LastTerrain = b.HeightFromTerrain;
            r.LastTarget = b.GameTimeStamp;
            return true;
        }

        private static bool HighClearance(double height) => height > 5000 && height < double.PositiveInfinity;

        private static bool Coordinates(double[] v) => v != null && v.Length == 3 &&
            System.Math.Abs(v[0]) <= 90 && System.Math.Abs(v[1]) <= 360 && v[2] > 0 && v[2] < double.PositiveInfinity;


        private static void BindRelease(Vessel pilot, Vessel peer, string owner, double ut)
        {
            if (!LocalPilot(pilot) || peer == null || peer == pilot || peer.mainBody == null ||
                owner == null || owner != RemoteOwner(peer.id) || pilot.mainBody != peer.mainBody) return;
            release = new ReleasePair { Pilot = pilot, Peer = peer, PilotId = pilot.id, PeerId = peer.id,
                Body = peer.mainBody, Owner = owner, Session = ClockClient.Current.Session,
                Pause = ut, LastStep = ut, SeenLoaded = peer.loaded };
        }

        // Recheck at placement and at Update. An unloaded peer can stop
        // generating Align calls entirely. Do not revive an old association
        // if a reloaded vessel or reacquired lock happens to use the same id.
        private static void ValidateRelease(double now)
        {
            var r = release;
            if (r == null) return;
            if (!ClockClient.HasClock || r.Session != ClockClient.Current.Session ||
                r.Pause != ClockClient.LastPauseUt || !SurfaceLead.Recent(now,r.LastStep) ||
                (r.Stream != null && !SameStream(r)) ||
                !LocalPilot(r.Pilot) || r.Peer == null || r.Pilot.id != r.PilotId || r.Peer.id != r.PeerId ||
                (r.SeenLoaded && !r.Peer.loaded) || r.Owner != RemoteOwner(r.PeerId) ||
                r.Pilot.mainBody != r.Body || r.Peer.mainBody != r.Body ||
                (r.Moving && (!HighLogic.LoadedSceneIsFlight || ClockClient.Paused || ClockClient.Current.Rate != 1 ||
                    TimeWarp.fetch == null || TimeWarp.CurrentRate != 1 || TimeWarp.fetch.tgt_rate != 1 ||
                    !DynamicRoot(r.Pilot,r.PilotRoot) || !DynamicRoot(r.Peer,r.PeerRoot))))
                release = null;
        }

        private static bool DynamicRoot(Vessel v, Part root) =>
            !v.packed && !v.LandedOrSplashed && v.situation == Vessel.Situations.FLYING &&
            root != null && root.vessel == v && ReferenceEquals(v.rootPart,root) &&
            root.rb != null && !root.rb.isKinematic;

        // After a paused link gap, srf_velocity can still describe the local
        // pre-freeze flight. Luna refreshes it after Align. Only borrow the
        // velocity of a repeated frozen target for this one position offset.
        private static bool InitialVelocity(ReleasePair r, double age, Vector3d sample,
            Vector3d delta, double gap, ref Vector3d relative)
        {
            var a = r.Stream;
            if (a == null || r.Armed || !(age > 0 &&
                System.Math.Abs(age - UnityEngine.Time.fixedDeltaTime) <= .000001)) return false;
            var b = a.Target;
            // LiveSamples has already validated both endpoints and stream.
            if (b == null || a.GameTimeStamp != r.Pause || b.GameTimeStamp != r.Pause ||
                a.HeightFromTerrain != b.HeightFromTerrain || (a.Velocity-b.Velocity).sqrMagnitude != 0)
                return false;
            for (int i=0;i<3;++i) if (a.LatLonAlt[i] != b.LatLonAlt[i]) return false;
            var old = r.Peer.srf_velocity;
            var up = r.Pilot.upAxis;
            var change = sample - old;
            double shift = change.magnitude;
            double climb = Vector3d.Dot(change,up);
            // Ascending pair only. At 20 ms the deviation from the existing
            // offset is bounded by one metre; lateral drift stays below 3 cm.
            if (!(Vector3d.Dot(old,up) > 30 && Vector3d.Dot(r.Pilot.srf_velocity,up) > 30 &&
                climb > 0 && shift > .5 && shift <= 50 && shift <= .15 * old.magnitude &&
                (change - up*climb).magnitude <= 1.5)) return false;
            var candidate = sample - r.Pilot.srf_velocity;
            double speed = candidate.magnitude, opening = Vector3d.Dot(candidate,delta)/gap;
            if (!(speed > 300 && speed < 900 && opening >= .9*speed && opening <= speed+.0001))
                return false;
            relative = candidate;
            return true;
        }

        private static bool DynamicPlacement(Vessel peer, Vector3d target, double terrain,
            double now, Vector3d sample, out Vector3d beforeStep)
        {
            beforeStep = target;
            if (release == null || !ReferenceEquals(release.Peer,peer) ||
                !UnityEngine.Time.inFixedTimeStep ||
                !(UnityEngine.Time.fixedDeltaTime > 0 && UnityEngine.Time.fixedDeltaTime <= .020001)) return false;
            var pilot = FlightGlobals.ActiveVessel;
            double pause = ClockClient.LastPauseUt, age = now - pause;
            if (pilot == null || pilot == peer || peer.mainBody == null ||
                pilot.mainBody != peer.mainBody || !LocalPilot(pilot) || peer.LandedOrSplashed ||
                pilot.LandedOrSplashed || pilot.situation != Vessel.Situations.FLYING ||
                pilot.rootPart == null || peer.rootPart == null ||
                pilot.rootPart.rb == null || peer.rootPart.rb == null) return false;
            var owner = RemoteOwner(peer.id);
            if (owner == null) return false;
            var delta = target - (Vector3d)pilot.rootPart.transform.position;
            var velocity = peer.srf_velocity - pilot.srf_velocity;
            double gap = delta.magnitude, speed = velocity.magnitude;
            if (!(gap > 0 && gap < double.PositiveInfinity)) return false;
            double opening = Vector3d.Dot(velocity,delta) / gap;
            double clearance = System.Math.Min(terrain,pilot.heightFromTerrain);
            if (!release.Armed)
            {
                if (companion != System.Guid.Empty) return false;
                if (release.Stream != null)
                {
                    if (!(age >= 0 && age <= 1.5 && gap >= 5000 && gap <= 15000 &&
                        clearance > 5000 && speed > 300 && speed < 900 &&
                        opening >= .9 * speed && opening <= speed + .0001)) return false;
                    if (InitialVelocity(release,age,sample,delta,gap,ref velocity))
                    {
                        speed = velocity.magnitude;
                        opening = Vector3d.Dot(velocity,delta) / gap;
                        LunaLog.Log("NSP first live step uses frozen velocity");
                    }
                }
                else if (!SurfaceLead.DistantRelease(age,gap,clearance,opening,speed)) return false;
                release.Armed = true;
                release.LastStep = now;
                LunaLog.Log("NSP distant release paired");
            }
            if (!ReferenceEquals(release.Peer,peer) || !ReferenceEquals(release.Pilot,pilot) ||
                release.Owner != owner || release.Body != peer.mainBody ||
                release.Session != ClockClient.Current.Session || release.Pause != pause) return false;
            // A packed peer has no additional dynamic step. Preserve its
            // projected position, including the last frame before unpack.
            if (!peer.packed && !pilot.packed && !peer.rootPart.rb.isKinematic && !pilot.rootPart.rb.isKinematic)
            {
                double seconds = SurfaceLead.DynamicStep(UnityEngine.Time.fixedDeltaTime,age,
                    gap,clearance,opening,speed);
                if (!(seconds > 0))
                {
                    // A changed trajectory is not a new release. Stay out
                    // even if the two vessels later start opening again.
                    release = null;
                    return false;
                }
                release.Moving = true;
                release.LastStep = now;
                release.PeerRoot = peer.rootPart;
                release.PilotRoot = pilot.rootPart;
                beforeStep = target - velocity * seconds;
            }
            return true;
        }

        private static bool EndPair()
        {
            parent = child = System.Guid.Empty;
            return false;
        }

        // Replacing the target with an identical retransmission creates
        // a zero-length pair. During a gap that loses the acceleration term.
        // A corrected sample at the same UT must still be applied.
        private static bool SameSample(VesselPositionUpdate a, VesselPositionUpdate b)
        {
            if (a.GameTimeStamp != b.GameTimeStamp || !(a.GameTimeStamp > 0) ||
                a.HeightFromTerrain != b.HeightFromTerrain || !(a.HeightFromTerrain > 1000) ||
                a.HackingGravity != b.HackingGravity || SurfaceLead.AtPause(a.GameTimeStamp,ClockClient.LastPauseUt) ||
                RemoteOwner(a.VesselId) == null || (a.Velocity-b.Velocity).sqrMagnitude != 0) return false;
            for (int i=0; i<3; i++)
                if (a.LatLonAlt[i] != b.LatLonAlt[i] || a.NormalVector[i] != b.NormalVector[i]) return false;
            for (int i=0; i<4; i++)
                if (a.SrfRelRotation[i] != b.SrfRelRotation[i]) return false;
            for (int i=0; i<8; i++)
                if (a.Orbit[i] != b.Orbit[i]) return false;
            return true;
        }

        internal static bool Late(Vessel ship, VesselPositionUpdate last, VesselPositionUpdate next) =>
            last != null && next != null && last.VesselId == next.VesselId &&
            last.BodyIndex == next.BodyIndex && last.SubspaceId == 0 && next.SubspaceId == 0 &&
            !last.Landed && !last.Splashed && !next.Landed && !next.Splashed &&
            ClockClient.HasClock && !ClockClient.Paused && ClockClient.Current.Rate == 1 &&
            ship != null && ship.loaded && !ship.packed && ship.situation == Vessel.Situations.FLYING &&
            ship.id == last.VesselId && ship.mainBody == last.Body &&
            (SurfaceLead.Late(last.GameTimeStamp, next.GameTimeStamp) || SameSample(last,next));

        // Luna evaluates orbital positions at the local UT but normally renders
        // surface coordinates in the past. Keep its queue and control timing.
        internal static bool Align(Vessel vessel, VesselPositionUpdate from, VesselPositionUpdate to,
            CelestialBody body, float fraction, double now, ref Vector3d position)
        {
            if (vessel == null || from == null || to == null || body == null)
            {
                if (release?.Stream != null && ReferenceEquals(vessel,release.Peer)) release = null;
                return false;
            }
            // Retire the old source before any early return for an unowned
            // vessel or a handoff. Reacquiring a lock cannot revive old data.
            ValidateRelease(now);
            if (release != null && vessel.id == release.PeerId && !ReferenceEquals(vessel,release.Peer))
                release = null;
            // The verified upper stage on rejoin may still be a proto for
            // the first two ticks. Never rebind it after an actual unload.
            if (release != null && release.Peer.loaded) release.SeenLoaded = true;
            bool livePair = release?.Stream != null && ReferenceEquals(release.Peer,vessel);
            bool usable = !livePair || (body == release.Body && LiveSamples(release,from,to,fraction,now));
            // Expire before the normal interpolation can return early.
            if (!usable && release.Armed) release = null;
            bool haveAnchor = anchors.TryGetValue(vessel.id,out var anchor);
            if (haveAnchor && (!ClockClient.HasClock ||
                !ReferenceEquals(anchor.Ship,vessel) || anchor.Body != body ||
                anchor.Session != ClockClient.Current.Session || anchor.Ut != ClockClient.LastPauseUt ||
                anchor.Owner != RemoteOwner(vessel.id) || vessel == FlightGlobals.ActiveVessel))
            {
                anchors.Remove(vessel.id);
                return false;
            }
            bool split = ClockClient.HasClock && session == ClockClient.Current.Session &&
                (vessel.id == splitLower || vessel.id == splitUpper) && now >= splitAt && now-splitAt <= 45 &&
                from.VesselId == vessel.id && to.VesselId == vessel.id && from.BodyIndex == to.BodyIndex &&
                from.SubspaceId == 0 && to.SubspaceId == 0 && !from.Landed && !to.Landed &&
                !from.Splashed && !to.Splashed && !vessel.packed &&
                vessel.situation == Vessel.Situations.FLYING && vessel.mainBody == body &&
                from.HeightFromTerrain > 1000 && to.HeightFromTerrain > 1000;
            bool future = split && now - from.GameTimeStamp < fraction*(to.GameTimeStamp-from.GameTimeStamp);
            if (split) SplitSeat.SetAhead(vessel.id,future);

            // A vessel switch sends a 1x stop request even when both clocks are
            // already at 1x. Its pending acknowledgement must not rewind a replica.
            if (!ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Rate != 1 ||
                TimeWarp.fetch == null || TimeWarp.CurrentRate != 1 || TimeWarp.fetch.tgt_rate != 1 ||
                !HighLogic.LoadedSceneIsFlight || !vessel.loaded ||
                from.VesselId != vessel.id || to.VesselId != vessel.id ||
                (vessel.packed && (vessel == FlightGlobals.ActiveVessel || to.HeightFromTerrain <= 1000 ||
                    RemoteOwner(vessel.id) == null || !Kinematic(vessel) ||
                    !SurfaceLead.Resuming(now, ClockClient.LastPauseUt))) ||
                vessel.situation != Vessel.Situations.FLYING || vessel.mainBody != body ||
                ReferenceEquals(from, to) || from.BodyIndex != to.BodyIndex || from.SubspaceId != 0 || to.SubspaceId != 0 ||
                from.Landed || from.Splashed || to.Landed || to.Splashed ||
                // On a split the camera and spectator flag switch before the control
                // grant. The queue still drives that replica until the grant removes it.
                LockSystem.LockQuery.ControlLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName) ||
                LockSystem.LockQuery.UpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName))
                return false;

            // Inverse of VesselPositionMessageSender.SetVelocityVector. This is
            // surface velocity already, not orbital velocity in xzy axes.
            var velocity = (Vector3d)(body.bodyTransform.rotation *
                (Vector3)Vector3d.Lerp(from.Velocity, to.Velocity, fraction));
            double seconds = SurfaceLead.Seconds(now, from.GameTimeStamp, to.GameTimeStamp, fraction,
                System.Math.Min(from.HeightFromTerrain, to.HeightFromTerrain), velocity.magnitude);
            bool resuming = haveAnchor && SurfaceLead.Resuming(now, anchor.Ut);
            bool bridge = resuming &&
                (SurfaceLead.CrossesPause(to.GameTimeStamp, now, anchor.Ut) ||
                 SurfaceLead.StartupVelocity(from.GameTimeStamp, anchor.Ut, from.Velocity.magnitude, anchor.Velocity.magnitude) ||
                 SurfaceLead.StartupVelocity(to.GameTimeStamp, anchor.Ut, to.Velocity.magnitude, anchor.Velocity.magnitude));
            if (bridge)
            {
                if (anchor.Velocity.magnitude > 20 && anchor.Velocity.magnitude < float.PositiveInfinity)
                    velocity = (Vector3d)(body.bodyTransform.rotation * anchor.Velocity);
                seconds = SurfaceLead.Seconds(now, anchor.Ut, anchor.Ut, 1, anchor.Clearance, velocity.magnitude);
            }
            if (future && !bridge)
            {
                double climb = Vector3d.Dot(velocity,(position - body.position).normalized);
                seconds = SurfaceLead.SplitTime(now,from.GameTimeStamp,to.GameTimeStamp,fraction,
                    System.Math.Min(from.HeightFromTerrain,to.HeightFromTerrain),velocity.magnitude,climb);
            }
            bool exact = seconds == 0 && !bridge;
            if (exact)
            {
                // A valid packet at the exact current UT needs no prediction,
                // but Luna still places it before the dynamic physics tick.
                if (release == null || !ReferenceEquals(release.Peer,vessel) ||
                    !UnityEngine.Time.inFixedTimeStep || vessel.packed || future ||
                    !SurfaceLead.Exact(now,from.GameTimeStamp,to.GameTimeStamp,fraction,
                        System.Math.Min(from.HeightFromTerrain,to.HeightFromTerrain),velocity.magnitude))
                    return false;
            }

            var origin = bridge ? body.GetWorldSurfacePosition(anchor.Latitude, anchor.Longitude, anchor.Altitude) : position;
            var projected = origin + velocity * seconds;
            var delta = to.Velocity - from.Velocity;
            double factor = bridge ? 0 : SurfaceLead.VelocityDeltaFactor(to.GameTimeStamp - from.GameTimeStamp,
                fraction, seconds, System.Math.Min(from.HeightFromTerrain, to.HeightFromTerrain),
                velocity.magnitude, delta.magnitude);
            if (factor != 0)
                projected += (Vector3d)(body.bodyTransform.rotation * (Vector3)delta) * factor;
            else if (seconds < 0 && from.GameTimeStamp == to.GameTimeStamp)
            {
                // A single timestamp has no acceleration history.
                var radial = position - body.position;
                double g = body.gravParameter / radial.sqrMagnitude;
                if (g > 0 && g < 40) projected -= radial.normalized * (.5*g*seconds*seconds);
            }
            else if (resuming && (bridge || from.GameTimeStamp == to.GameTimeStamp))
            {
                // Only the returning replica with a measured velocity loss
                // close to free fall. A powered companion can be accelerating.
                var radial = origin - body.position;
                double g = body.gravParameter / radial.sqrMagnitude;
                double climb = Vector3d.Dot(velocity,radial.normalized);
                if (to.Velocity.magnitude > 20)
                    anchor.Coasting = SurfaceLead.Coasting(to.GameTimeStamp - anchor.Ut,
                        to.Velocity.magnitude - anchor.Velocity.magnitude, g);
                if (anchor.Coasting && (bridge || to.Velocity.magnitude > 20))
                    projected -= radial.normalized * SurfaceLead.CoastDrop(seconds,climb,anchor.Clearance,g);
            }
            double terrain = System.Math.Min(from.HeightFromTerrain, to.HeightFromTerrain);
            var beforeStep = projected;
            if (release != null && ReferenceEquals(release.Peer,vessel) && !bridge && !future &&
                !SurfaceLead.Recent(now,from.GameTimeStamp + fraction * (to.GameTimeStamp-from.GameTimeStamp)))
                release = null;
            if (livePair && (future || bridge))
            {
                usable = false;
                if (release != null && release.Armed) release = null;
            }
            bool distant = usable && !future && DynamicPlacement(vessel,projected,terrain,now,velocity,out beforeStep);
            if (exact && !distant) return false;
            if (!distant && vessel.packed && !bridge)
                projected += PackedOffset(vessel, projected, now, to.GameTimeStamp,terrain);
            body.GetLatLonAlt(projected, out var lat, out var lon, out var alt);
            if (!(lat >= -90 && lat <= 90 && lon >= -360 && lon <= 360 &&
                alt > 0 && alt < body.atmosphereDepth)) return false;

            // Keep the same terrain elevation as the target sample. The proto
            // snapshot copies this field, too, before the next local raycast.
            double height = bridge ? anchor.Clearance + (alt - anchor.Altitude) :
                to.HeightFromTerrain + (alt - to.LatLonAlt[2]);
            if (!(height > 0 && height < float.MaxValue)) return false;
            vessel.heightFromTerrain = (float)height;
            vessel.latitude = lat;
            vessel.longitude = lon;
            vessel.altitude = alt;
            vessel.staticPressurekPa = FlightGlobals.getStaticPressure(alt, body);
            if (future && seconds < 0) SplitSeat.SetAhead(vessel.id,false);
            // Keep telemetry and proto altitude at end-of-step UT.
            position = distant ? beforeStep : projected;
            return true;
        }

        // Luna has just moved the packed parts. KSP still exposes the
        // previous orbit tick's centre until it releases the rigid bodies.
        // Refresh only the two world-space caches. Never move a part here.
        private static readonly System.Collections.Generic.Dictionary<Vessel,string> moved =
            new System.Collections.Generic.Dictionary<Vessel,string>();

        internal static void ClearCenters()
        {
            SplitSeat.ClearAhead();
            outgoing.Clear();
            splitUpper = splitLower = System.Guid.Empty;
            BeginPause();
        }

        internal static void AfterPosition(Vessel v)
        {
            if (v == null || !v.packed || !v.loaded || v == FlightGlobals.ActiveVessel) return;
            var owner = RemoteOwner(v.id);
            if (owner != null) moved[v] = owner;
        }

        private static bool Kinematic(Vessel v)
        {
            if (v == null || !v.loaded || !v.packed || v.rootPart == null || v.rootPart.vessel != v ||
                v.rootPart.rb == null || !v.rootPart.rb.isKinematic) return false;
            foreach (var part in v.parts)
                if (part == null || part.vessel != v || (part.rb != null && !part.rb.isKinematic)) return false;
            return true;
        }

        // Rigidbody.worldCenterOfMass reflects the new transforms only
        // after the fixed step. Drain once, before ordinary Update readers.
        private static readonly System.Collections.Generic.List<System.Guid> expired =
            new System.Collections.Generic.List<System.Guid>();
        internal static void RefreshCenters()
        {
            if (release != null && release.Moving) ValidateRelease(Planetarium.GetUniversalTime());
            if (outgoing.Count != 0)
            {
                double now = Planetarium.GetUniversalTime();
                foreach (var entry in outgoing)
                {
                    var watch = entry.Value;
                    if (!ClockClient.HasClock || watch.Session != ClockClient.Current.Session ||
                        Reclaimed(entry.Key,watch) || watch.Expired(now) ||
                        watch.Parent != FlightGlobals.ActiveVessel || watch.Child == null ||
                        (watch.Skipped > 0 && (!watch.Child.loaded || (watch.Child.packed && !ClockClient.Paused) || watch.Child.LandedOrSplashed)))
                        expired.Add(entry.Key);
                }
                foreach (var id in expired) outgoing.Remove(id);
                expired.Clear();
            }
            if (anchors.Count != 0 && (!ClockClient.HasClock ||
                Planetarium.GetUniversalTime() - ClockClient.LastPauseUt > 1.5)) anchors.Clear();
            if (phasePeer != System.Guid.Empty) RestorePeerCenter();
            if (moved.Count == 0) return;
            if (ClockClient.HasClock && !ClockClient.Paused && ClockClient.Current.Rate == 1 &&
                HighLogic.LoadedSceneIsFlight && SurfaceLead.Resuming(Planetarium.GetUniversalTime(), ClockClient.LastPauseUt))
                foreach (var entry in moved) RefreshPackedCenter(entry.Key,entry.Value);
            moved.Clear();
        }

        private static long phaseSession;
        private static double phaseUt, phaseC, phaseS;
        private static System.Guid phasePilot, phasePeer;
        private static string phaseOwner;
        private static bool phaseLogged;
        private const double PhaseWindow = 1.1;

        internal static void ConfirmedRotation(Vessel active, System.Guid witness, double ut, double c, double s)
        {
            var owner = RemoteOwner(witness);
            if (owner == null || !LocalPilot(active) || !active.packed || !ClockClient.HasClock ||
                !SurfaceLead.AtPause(ut,ClockClient.LastPauseUt)) return;
            phaseOwner = owner;
            phaseSession = ClockClient.Current.Session;
            phasePilot = active.id;
            phasePeer = witness;
            phaseLogged = false;
            phaseUt = ut;
            phaseC = c;
            phaseS = s;
        }

        // The companion orbit may still carry the same stale meridian as
        // the active pilot. Require a physical centroid that confirms it.
        private static bool MatchesRotation(Vessel v, Vector3d center)
        {
            var pilot = FlightGlobals.ActiveVessel;
            if (phasePeer != v.id || phaseSession != ClockClient.Current.Session || phaseUt != ClockClient.LastPauseUt ||
                pilot == null || pilot.id != phasePilot || pilot.mainBody != v.mainBody ||
                !v.packed || !pilot.packed || !v.rootPart.rb.isKinematic ||
                pilot.rootPart == null || (pilot.rootPart.rb != null && !pilot.rootPart.rb.isKinematic) ||
                v.situation != Vessel.Situations.FLYING || pilot.situation != Vessel.Situations.FLYING ||
                !(Planetarium.GetUniversalTime() - phaseUt >= 0 &&
                Planetarium.GetUniversalTime() - phaseUt <= PhaseWindow)) return false;
            if (phaseOwner == null || RemoteOwner(v.id) != phaseOwner || !LocalPilot(pilot) ||
                (v.CoMD-center).magnitude < .3) return false;
            var r = v.CoMD - v.mainBody.position;
            var expected = new Vector3d(phaseC*r.x-phaseS*r.z,r.y,phaseS*r.x+phaseC*r.z);
            var residual = expected - (center-v.mainBody.position);
            var axis = r.normalized;
            double radial = Vector3d.Dot(residual, axis);
            var tangent = residual - axis * radial;
            return SurfaceLead.SamePhase(phaseLogged, Planetarium.GetUniversalTime()-phaseUt,
                    radial, tangent.magnitude) &&
                (center - (Vector3d)v.rootPart.transform.position).magnitude < 15 &&
                (center - pilot.CoMD).magnitude < 2000;
        }

        // Parts can already be visible before KSP has filled physicsMass.
        // Compare the saved offset with the independent orbital correction.
        private static void RestorePeerCenter()
        {
            var pilot = FlightGlobals.ActiveVessel;
            if (!ClockClient.HasClock || ClockClient.Paused || ClockClient.Current.Rate != 1 ||
                ClockClient.Current.Session != phaseSession || ClockClient.LastPauseUt != phaseUt ||
                !HighLogic.LoadedSceneIsFlight || !LocalPilot(pilot) || pilot.id != phasePilot || !pilot.packed ||
                phaseOwner == null || RemoteOwner(phasePeer) != phaseOwner ||
                Planetarium.GetUniversalTime()-phaseUt > PhaseWindow)
            {
                phasePeer = System.Guid.Empty;
                return;
            }
            var v = FlightGlobals.FindVessel(phasePeer);
            if (!Kinematic(v) || v == FlightGlobals.ActiveVessel || v.id != phasePeer ||
                v.protoVessel == null || v.protoVessel.vesselID != phasePeer || !RemoteReplica(phasePeer) ||
                v.mainBody == null || v.situation != Vessel.Situations.FLYING) return;
            if (phaseLogged && v.parts.Count > 0)
            {
                RefreshPackedCenter(v,phaseOwner);
                return;
            }
            var rotation = v.mainBody.bodyTransform.rotation * (Quaternion)v.protoVessel.rotation;
            var center = (Vector3d)v.rootPart.transform.position + (Vector3d)(rotation * (Vector3)v.protoVessel.CoM);
            if (!MatchesRotation(v,center)) return;
            v.CoMD = center;
            v.CoM = (Vector3)center;
            // KSP can derive the stale center again on each packed tick.
            // Keep the witness, never the offset. Require fresh agreement.
            if (!phaseLogged) LunaLog.Log("NSP peer center verified");
            phaseLogged = true;
        }

        private static void RefreshPackedCenter(Vessel v, string owner)
        {
            if (!Kinematic(v) || v == FlightGlobals.ActiveVessel || owner == null || RemoteOwner(v.id) != owner ||
                v.situation != Vessel.Situations.FLYING || v.heightFromTerrain <= 1000 ||
                v.parts.Count == 0) return;
            double total = 0;
            var sum = Vector3d.zero;
            foreach (var part in v.parts)
            {
                if (part == null || part.vessel != v) return;
                if (part.physicsMass <= 0) continue;
                if (part.rb == null) return;
                sum += (Vector3d)part.rb.worldCenterOfMass * part.physicsMass;
                total += part.physicsMass;
            }
            if (!(total > 0 && total < double.PositiveInfinity)) return;
            var center = sum / total;
            if (!SurfaceLead.CoherentCenter((center - v.CoMD).magnitude, v.srf_velocity.magnitude) &&
                !MatchesRotation(v,center)) return;
            v.CoMD = center;
            v.CoM = (Vector3)center;
        }
    }
}
