using System;
using System.Reflection;
using LmpClient.Events;
using LmpClient.Network;
using LmpClient.Systems.TimeSync;
using LmpCommon.Enums;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data;
using LmpCommon.Time;
using Wire = global::Nsp.Time.Wire;
using Watch = System.Diagnostics.Stopwatch;

namespace LmpClient.Nsp
{
    // ModApi messages, input and lifecycle callbacks all run on Unity's main thread.
    internal static class ClockClient
    {
        private static readonly MethodInfo SetMode = typeof(TimeWarp).GetMethod("setMode",
            BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo AutoWarpEngaged = typeof(TimeWarp).GetField("autoWarpEngaged",
            BindingFlags.NonPublic | BindingFlags.Instance);
        private static TimeWarp.Modes? lastMode;
        private static Wire.Frame frame;
        private static bool active, applying, dirty, unavailable, lost;
        private static long seq, pending, retiredSession;
        private static double received, offset, reportAt, announced, pendingAt;
        private static int applied;
        private static bool metered, sentAtmosphere, reported;

        private static bool AtmosphericFlight()
        {
            var v = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
            return v != null && v.mainBody != null && v.mainBody.atmosphere &&
                !v.LandedOrSplashed && v.situation != Vessel.Situations.PRELAUNCH &&
                v.altitude < v.mainBody.atmosphereDepth;
        }

        private static void ResetMeter()
        {
            if (metered && UnityEngine.Time.timeScale > 0) UnityEngine.Time.timeScale = 1;
            metered = false;
        }
        private static double Now => Watch.GetTimestamp() / (double)Watch.Frequency;
        internal static bool Active => active;
        internal static bool Warping => active && (Paused || applied > 1 || pending != 0 || (frame != null && frame.Rate > 1));
        private static double loadingUntil;
        internal static double LastPauseUt { get; private set; } = double.NaN;
        private static bool Emergency => frame != null && frame.Incident != 0;
        internal static bool Paused => Emergency || LinkHold.Active;
        internal static Wire.Frame Current => frame;
        internal static double SecondsSinceFrame => Math.Max(0, Now - received);
        internal static bool HasClock => active && frame != null;
        internal static double Target
        {
            get
            {
                if (frame == null) return 0;
                double elapsed = Math.Min(2, Math.Max(0, Now - received + offset));
                double target = frame.Ut + frame.Rate * elapsed;
                if (frame.Rate > 1 && target > frame.Alarm)
                    target = frame.Alarm + (target - frame.Alarm) / frame.Rate;
                return target;
            }
        }

        internal static void Start()
        {
            // Restarting the transport is not permission to simulate a stranded
            // flight. Tick hands it to the server pause or a fresh running frame.
            if (!HighLogic.LoadedSceneIsFlight) LinkHold.Release();
            LastPauseUt = double.NaN;
            frame = null;
            reported = false;
            active = true;
            loadingUntil = 0;
            lastReported = Guid.Empty;
            burning = false;
            lastMode = null;
            applying = dirty = lost = unavailable = false;
            applied = 1;
            pending = seq = 0;
            reportAt = 0;
            announced = double.PositiveInfinity;
            AlarmBridge.Activate(Stop);
            CockpitMenu.StartMenu();
        }

        internal static void End()
        {
            // A second timeout can arrive while the returning pilot is still
            // packed and the server pause owns timeScale=0. Transfer the lock
            // before disposing the persistent panel, even between Receive/Tick.
            if (HighLogic.LoadedSceneIsFlight && (Emergency || EmergencyPanel.Visible))
                LinkHold.InheritEmergency();
            EmergencyPanel.Release(false);
            AlarmBridge.Deactivate();
            FlightKeys.Reset(true);
            EngineHandoff.Clear();
            CockpitMenu.EndMenu();
            FuelTransfer.Reset();
            LandingRecovery.Reset();
            RemoteExhaust.Clear(true);
            ResetMeter();
            if (active && TimeWarp.fetch != null && Rate() > 1) Apply(1);
            if (LinkHold.Active) LinkHold.Freeze();
            reported = false;
            active = false;
            if (frame != null) retiredSession = frame.Session;
            frame = null;
            seq = pending = 0;
            applied = 1;
        }

        // A delayed frame must not turn a stopped flight back on. The
        // monotonic receive timer catches silence, host ticks catch a queue
        // draining old reliable packets after a link interruption.
        private static bool Recent(Wire.Frame f)
        {
            long age = LunaNetworkTime.UtcNow.Ticks - f.Ticks;
            return age >= -TimeSpan.TicksPerSecond && age < 2 * TimeSpan.TicksPerSecond;
        }

        internal static bool CurrentWarning(long incident, long warning) =>
            HasClock && Emergency && frame.Incident == incident && frame.Warning == warning &&
            SecondsSinceFrame < 2 && Recent(frame);

        private static bool Follows(Wire.Frame previous, Wire.Frame value)
        {
            if (value == null) return false;
            // A fresh binding starts before this transport's first command.
            if (previous == null) return value.Session != retiredSession && value.Ack == 0 && Recent(value);
            if (previous.Session != value.Session || value.Serial <= previous.Serial ||
                value.Revision < previous.Revision || value.Ack < previous.Ack) return false;
            if (previous.Incident == 0)
                return value.Incident == 0 || value.Incident > previous.Revision;
            if (value.Incident == 0) return value.Revision > previous.Revision && Recent(value);
            if (value.Incident != previous.Incident)
                return value.Incident > previous.Revision && value.Warning > previous.Warning;
            if (value.Warning < previous.Warning || value.Ut != previous.Ut ||
                value.Total != previous.Total) return false;
            for (int i = 0; i < previous.Losses.Length; i++)
            {
                var a = previous.Losses[i];
                var b = value.Losses[i];
                if (a.Transfer != b.Transfer || a.Vessel != b.Vessel ||
                    a.SourceSession != b.SourceSession || a.SourceSeq != b.SourceSeq ||
                    a.HasSample != b.HasSample || a.HasLanding != b.HasLanding) return false;
            }
            return true;
        }

        private static long ReadyTransfer(Vessel v)
        {
            if (!reported || !Emergency || !CurrentWarning(frame.Incident,frame.Warning) ||
                v == null || !v.loaded || v != FlightGlobals.ActiveVessel || !HighLogic.LoadedSceneIsFlight)
                return 0;
            var loss = frame.Find(v.id);
            if (loss == null || !loss.HasSample || !FuelTransfer.Frozen(v.id) ||
                !FlightChannel.Own(v.id) ||
                !LmpClient.Systems.Lock.LockSystem.LockQuery.UpdateLockBelongsToPlayer(v.id,
                    LmpClient.Systems.SettingsSys.SettingsSystem.CurrentSettings.PlayerName) ||
                !FuelTransfer.Reconciled(v,loss.Transfer)) return 0;
            // Luna may grant the locks automatically. Only an explicit
            // takeover can mark the selected ship ready, even without a burn.
            if (!EmergencyPanel.OwnsRecovery(v.id,loss.Transfer)) return 0;
            if (loss.HasLanding)
            {
                var f = FuelTransfer.Checkpoint(v.id,loss.Transfer);
                if (f?.Landing == null || f.Vessel != v.id || f.Transfer != loss.Transfer ||
                    f.Session != loss.SourceSession || f.Seq != loss.SourceSeq ||
                    !LandingRecovery.Ready(v,f,frame.Ut)) return 0;
            }
            return loss.Transfer;
        }

        internal static bool Receive(ModMsgData data)
        {
#if NSP_RADMIN_CLIENT
            if (WorkshopClient.Receive(data) || ManeuverClient.Receive(data)) return true;
            if (CareerClient.Receive(data) || FmrsClient.Receive(data) || QuickClient.Receive(data)) return true;
#endif
            if (data.ModName == Wire.PairNotice.Channel)
            {
                if (active && !data.Relay && data.Reliable && Emergency)
                {
                    bool accepted = frame.OfferPair(Wire.PairNotice.Parse(data.Data,data.NumBytes));
                    LunaLog.Log($"NSP pair receipt hold={frame.Serial} accepted={accepted}");
                }
                return true;
            }
            if (data.ModName == Wire.Recovery.Channel)
            {
                if (active && !data.Relay && data.Reliable) FuelTransfer.ReceiveRecovery(data);
                return true;
            }
            if (data.ModName == global::Nsp.Time.FxSample.Channel) { RemoteExhaust.Receive(data); return true; }
            if (data.ModName == global::Nsp.Time.FuelState.Channel) { FuelTransfer.Receive(data); return true; }
            if (global::Nsp.Time.RetiredControls.Matches(data.ModName)) return true;
            if (data.ModName != Wire.Channel) return false;
            if (!active || data.Relay || !data.Reliable) return true;
            var value = Wire.Frame.Parse(data.Data, data.NumBytes);
            if (!Follows(frame,value)) return true;
            if (frame == null || frame.Incident != value.Incident || frame.Warning != value.Warning)
                reportAt = 0;
            bool changed = frame == null || frame.Rate != value.Rate || lost;
            received = Now;
            offset = Math.Min(0.20, Math.Max(0, (LunaNetworkTime.UtcNow.Ticks - value.Ticks) / 10000000d));
            value.AfterReceive(frame);
            frame = value;
            lost = false;
            if (pending > 0 && value.Ack >= pending) { dirty = true; pending = 0; }
            if (changed)
            {
                dirty = true;
                LunaLog.Log($"NSP clock r={value.Revision} rate={value.Rate} UT={value.Ut:F4}");
            }
            return true;
        }

        internal static void ChangingScene()
        {
            if (!HasClock || Paused || MainSystem.NetworkState != ClientState.Running) return;
            // The KSP main thread can be blocked for seconds before the
            // next Update. Announce this before the loading screen starts.
            FlightKeys.Reset();
            if (HighLogic.LoadedSceneIsFlight) FlightKeys.Joined = Guid.Empty;
            EngineHandoff.Clear();
            RemoteExhaust.Clear();
            loadingUntil = Now + 20;
            unavailable = true;
            Send(1, 5, announced);
        }

        internal static void SceneReady() => loadingUntil = 0;

        private static bool Playable => Now >= loadingUntil && MainSystem.NetworkState == ClientState.Running &&
            TimeWarp.fetch != null && (HighLogic.LoadedScene == GameScenes.SPACECENTER ||
            HighLogic.LoadedScene == GameScenes.TRACKSTATION ||
            (HighLogic.LoadedSceneIsFlight && FlightGlobals.ready));
        private static int Rate() => TimeWarp.fetch == null ? 1 :
            Math.Max(1, (int)Math.Round(TimeWarp.fetch.tgt_rate));

        private static void Send(int rate, int reason, double alarm, bool localWarp = true)
        {
            if (!HasClock || MainSystem.NetworkState != ClientState.Running) return;
            bool heartbeat = rate == 0 && reason == 0;
            if (!reported && !heartbeat) Send(0,0,announced);
            if (Math.Abs(announced - alarm) < 0.001) alarm = announced;
            var cmd = new Wire.Command { Session = frame.Session, Seq = ++seq,
                Revision = reason == Wire.Resume ? frame.Incident : frame.Revision, Rate = rate, Alarm = alarm, Reason = reason };
            if (HighLogic.LoadedSceneIsFlight && FlightGlobals.ActiveVessel != null)
                cmd.Vessel = FlightGlobals.ActiveVessel.id;
            if (Emergency && (heartbeat || reason == Wire.Resume)) cmd.Warning = frame.Warning;
            if (heartbeat && Emergency && cmd.Vessel != Guid.Empty)
                cmd.ReadyTransfer = ReadyTransfer(FlightGlobals.ActiveVessel);
            cmd.InAtmosphere = sentAtmosphere = AtmosphericFlight();
            if (rate != 0 || reason != 0)
            {
                if (pending == 0) pendingAt = Now;
                pending = seq;
                // KSP starts a requested increase before the server can
                // acknowledge it. Hold the local on-rails clock at no more
                // than the last confirmed speed while that packet travels.
                if (localWarp && rate > frame.Rate && rate >= 5 && UnityEngine.Time.timeScale > 0)
                {
                    metered = true;
                    UnityEngine.Time.timeScale = (float)frame.Rate / rate;
                }
            }
            var data = NetworkMain.CliMsgFactory.CreateNewMessageData<ModMsgData>();
            data.ModName = Wire.Channel;
            data.Data = cmd.Encode(); data.NumBytes = data.Data.Length;
            data.Reliable = true; data.Relay = false;
            NetworkSender.QueueOutgoingMessage(NetworkMain.CliMsgFactory.CreateNew<ModCliMsg>(data));
            if (heartbeat) reported = true;
            announced = alarm;
            reportAt = Now + 0.4;
        }

        private static double Deadline()
        {
            // The editor can lack the stock alarm scenario. Keep the last
            // advertised deadline until the actual alarm list is available.
            if (HighLogic.LoadedScene == GameScenes.EDITOR)
            {
                var clock = AlarmClockScenario.Instance;
                return clock == null || clock.alarms == null ? announced : AlarmBridge.Next(Target);
            }
            double limit = AlarmBridge.Next(Planetarium.GetUniversalTime());
            var warp = TimeWarp.fetch;
            // setAutoWarp is only the initial request. The stock coroutine
            // clears it as soon as it starts pursuing the target.
            if (warp != null && (warp.setAutoWarp || AutoWarpEngaged?.GetValue(warp) is true) &&
                warp.warpToUT > Planetarium.GetUniversalTime())
                limit = Math.Min(limit, warp.warpToUT);
            return limit;
        }

        // The buttons have a single ladder, including the 2-4x steps so a
        // participant at KSC can request physics warp for a pilot in air.
        private static readonly int[] Steps = { 1, 2, 3, 4, 5, 10, 50, 100, 1000, 10000, 100000, 1000000 };

        private static int MenuRate(int current, int step)
        {
            if (step == 0) return 1;
            int i = Array.IndexOf(Steps, current);
            return i < 0 || step < -1 || step > 1 || i + step < 0 || i + step >= Steps.Length
                ? current : Steps[i + step];
        }

        private static bool InEditor => HighLogic.LoadedScene == GameScenes.EDITOR && Now >= loadingUntil &&
            MainSystem.NetworkState == ClientState.Running;

        internal static void MenuWarp(int step)
        {
            if (!HasClock || Paused || lost || (!InEditor && !Playable) ||
                (PauseMenu.exists && PauseMenu.isOpen)) return;
            int rate = MenuRate(frame.Rate, step);
            if (step != 0 && (rate == frame.Rate || pending != 0 || SecondsSinceFrame >= 2 ||
                InputLockManager.IsLocked(ControlTypes.TIMEWARP))) return;
            // A stop supersedes even an unacknowledged increase. For any
            // increase, wait for the server and the usual KSP safety checks.
            if (rate == 1 && !InEditor) Apply(1);
            LunaLog.Log($"NSP menu warp request {rate}");
            Send(rate, 0, Deadline(), false);
        }

        // Entering the VAB or SPH marks the seat unavailable during loading.
        // Once ready, keep the same heartbeat as KSC without driving TimeWarp
        // or the flight systems on the editor scene.
        private static void TickEditor(double now)
        {
            ResetMeter();
            applied = 1;
            lastMode = null;
            double alarm = Deadline();
            if (!reported || now >= reportAt || sentAtmosphere || Math.Abs(alarm - announced) > .001)
                Send(0, 0, alarm);
            double target = Target;
            if (Planetarium.fetch != null && target > Planetarium.GetUniversalTime() + .05)
                TimeSyncSystem.Singleton.SetGameTime(target);
        }

        internal static void OnRate()
        {
            if (!active || applying || !Playable) return;
            if (LinkHold.Active) { LinkHold.Freeze(); return; }
            if (Emergency) { Apply(1); EmergencyPanel.Hold(); return; }
            ResetMeter();
            int rate = Rate();
            if (!HasClock || lost || !Wire.Rate(rate))
            {
                Apply(1);
                if (HasClock) Send(1, 4, Deadline());
                return;
            }
            bool switched = lastMode != null && lastMode != TimeWarp.WarpMode;
            lastMode = TimeWarp.WarpMode;
            // Switching HIGH/LOW at rest fires a synthetic 1x before the
            // real request. Do not let it defeat the following keypress.
            if (switched && rate == 1 && frame.Rate == 1 && pending == 0) return;
            LunaLog.Log($"NSP local warp request {rate}");
            Send(rate, 0, Deadline());
        }

        private static void Stop(string reason)
        {
            if (!HasClock || applying || Paused) return;
            LunaLog.Log("NSP stop " + reason);
            if (TimeWarp.fetch != null) Apply(1);
            Send(1, reason == "alarm" ? 1 : 2, Deadline());
        }

        private static int Apply(int requested)
        {
            var warp = TimeWarp.fetch;
            if (warp == null || applying) return 1;
            ResetMeter();
            applying = true;
            try
            {
                if (requested == 1 || requested < Rate())
                {
                    warp.setAutoWarp = false;
                    warp.CancelAutoWarp(0, false);
                }
                if (requested == 1)
                {
                    TimeWarp.SetRate(0, true, false);
                    return Rate();
                }
                bool physics = requested >= 2 && requested <= 4;
                var mode = physics ? TimeWarp.Modes.LOW : TimeWarp.Modes.HIGH;
                var rates = physics ? warp.physicsWarpRates : warp.warpRates;
                int index = Array.IndexOf(rates, (float)requested);
                if (index < 0) { TimeWarp.SetRate(0, true, false); return 1; }
                if (TimeWarp.WarpMode != mode)
                {
                    TimeWarp.SetRate(0, true, false);
                    if (SetMode == null || !(bool)SetMode.Invoke(warp, new object[] { mode })) return 1;
                }
                TimeWarp.SetRate(index, true, false);
                return Rate();
            }
            finally { lastMode = TimeWarp.WarpMode; applying = false; }
        }

        private static double nextResource;
        private static bool burning;
        private static Guid lastReported;

        // Luna already ships a resource snapshot. Keep the idle cadence but
        // shorten the last unreported stretch of a burn before a disconnect.
        internal static bool ReportResources(Vessel vessel)
        {
            if (!Active) return true;
            if (Paused || vessel == null || vessel != FlightGlobals.ActiveVessel || !FlightChannel.Own(vessel.id)) return false;
            double now = Now;
            bool powered = vessel.ctrlState != null && vessel.ctrlState.mainThrottle > 0.001f;
            if (vessel.id == lastReported && !burning && !powered && now < nextResource) return false;
            lastReported = vessel.id;
            burning = powered;
            nextResource = now + 2.5;
            return true;
        }

        internal static void Leave(string reason)
        {
            if (HasClock && MainSystem.IsUnityThread)
                Departure.Notify(reason, frame.Session, ++seq, frame.Revision);
        }

        internal static void Resume(long incident, long warning)
        {
            if (!reported || !CurrentWarning(incident,warning)) return;
            Send(1, Wire.Resume, announced);
        }

        internal static void Tick()
        {
            RemoteExhaust.Tick();
            if (!HasClock || MainSystem.NetworkState != ClientState.Running) return;
            double now = Now;
            if (Emergency)
            {
                LastPauseUt = frame.Ut;
                if (!EmergencyPanel.Visible || Rate() != 1)
                {
                    if (TimeWarp.fetch != null) Apply(1);
                    applied = 1;
                    pending = 0;
                }
                FlightKeys.Reset();
                FuelTransfer.Tick(frame);
                EmergencyPanel.Show(frame);
                LinkHold.Release();
                foreach (var loss in frame.Losses)
                    if (loss.HasLanding)
                        LandingRecovery.Hold(FuelTransfer.Checkpoint(loss.Vessel,loss.Transfer),frame.Ut);
                if (now >= reportAt) Send(0, 0, announced);
                return;
            }
            if (EmergencyPanel.Visible)
            {
                // Release consults the last paused manifest before the
                // running fuel tick expires the independent checkpoints.
                EmergencyPanel.Release();
                LandingRecovery.ClearHolds();
                pending = 0;
                dirty = true;
            }
            if (LinkHold.Active)
            {
                // Ignore old reliable frames draining from the network queue.
                if (now - received >= .5 || LunaNetworkTime.UtcNow.Ticks - frame.Ticks > TimeSpan.TicksPerSecond)
                {
                    LinkHold.Freeze();
                    return;
                }
                LinkHold.Release();
                dirty = true;
                reportAt = 0;
            }
            if (!Playable && !InEditor)
            {
                FlightKeys.Reset();
                ResetMeter();
                if (!unavailable) { unavailable = true; Send(1, 5, announced); }
                return;
            }
            if (SurfaceLead.HoldFlight(now - received, frame.Players, frame.Rate) &&
                Rate() == 1 && AtmosphericFlight() && !FlightGlobals.ActiveVessel.packed &&
                !LmpClient.VesselUtilities.VesselCommon.IsSpectating)
            {
                FlightKeys.Reset();
                LinkHold.Freeze();
                if (LinkHold.Active) return;
            }
            if (unavailable) { unavailable = false; reportAt = 0; dirty = true; }
            if (now - received > 2 || (pending != 0 && now - pendingAt > 2))
            {
                FlightKeys.Reset();
                if (!lost)
                {
                    lost = true;
                    pending = 0;
                    if (!InEditor) Apply(1);
                    Send(1, 3, Deadline());
                    LunaLog.LogWarning("NSP clock unavailable, returning to 1x");
                }
                return;
            }

            if (InEditor) { TickEditor(now); return; }
            if (!lastMode.HasValue) lastMode = TimeWarp.WarpMode;
            if (!reported) Send(0,0,Deadline());
            FlightKeys.Tick(frame);
            FuelTransfer.Tick(frame);
            double deadline = Deadline();
            if (now >= reportAt || Math.Abs(deadline - announced) > 0.001 || sentAtmosphere != AtmosphericFlight())
                Send(0, 0, deadline);
            if (pending != 0) return;
            if (SurfaceReplica.LimitTransfer())
            {
                LunaLog.Log("NSP limiting warp to 1x during stage handoff");
                Apply(1);
                Send(1, 4, deadline);
                return;
            }
            if (frame.Rate > 1 && Math.Max(Target, Planetarium.GetUniversalTime()) +
                frame.Rate * 0.20 >= Math.Min(frame.Alarm, deadline))
            {
                // Bound the final step before a shared deadline even if the
                // owner of the alarm is between two network updates.
                int next = frame.Rate >= 1000 ? frame.Rate / 10 :
                    frame.Rate >= 50 ? 10 : 1;
                int actual = Apply(next);
                Send(actual > next ? 1 : actual, actual > next ? 4 : 0, deadline);
                return;
            }

            if (dirty)
            {
                dirty = false;
                int old = applied;
                if (old >= 5 && frame.Rate < old)
                {
                    // Finish only the on-rails segment the server has confirmed.
                    // Don't move a loaded physics vessel or cross a local limit.
                    var v = FlightGlobals.ActiveVessel;
                    double end = Math.Min(Target, Math.Min(frame.Alarm, deadline));
                    if (end > Planetarium.GetUniversalTime() + 0.04 &&
                        (!HighLogic.LoadedSceneIsFlight || (v != null && v.packed)))
                        TimeSyncSystem.Singleton.SetGameTime(end);
                }
                int actual = Apply(frame.Rate);
                applied = actual;
                if (actual != frame.Rate)
                {
                    LunaLog.LogWarning($"NSP rate limited: {frame.Rate} to {actual}");
                    Send(Math.Min(actual, frame.Rate), actual > frame.Rate ? 4 : 0, deadline);
                }
                if (old > 1 && actual == 1) WarpEvent.onTimeWarpStopped.Fire();
            }
            else if (Rate() != frame.Rate)
            {
                // Some KSP safety limits change the target without an input event.
                if (Rate() < frame.Rate) Send(Rate(), 0, deadline);
                else dirty = true;
            }
            // Correct drift on rails only. Loaded physics at 1x uses Luna's
            // normal bounded time-scale correction. Never synthesize flight input.
            if (pending == 0 && Rate() == frame.Rate && frame.Rate >= 5 && TimeWarp.WarpMode == TimeWarp.Modes.HIGH)
            {
                double target = Target;
                double ut = Planetarium.GetUniversalTime();
                // Leave a short network margin on rails. Avoid turning the
                // delay of a stop packet into a backwards jump in game time.
                const double margin = 0.04;
                double gap = (target - ut) / frame.Rate;
                if (gap > margin + 0.04)
                {
                    double catchUp = Math.Min(target - frame.Rate * margin, Math.Min(frame.Alarm, deadline));
                    if (catchUp > ut) TimeSyncSystem.Singleton.SetGameTime(catchUp);
                }
                if (UnityEngine.Time.timeScale > 0)
                {
                    metered = true;
                    UnityEngine.Time.timeScale = (float)Math.Max(0.25, Math.Min(1.05, 1 + 8 * (gap - margin)));
                }
            }
        }
    }
}
