function New-NspClockSource([string]$Source,[string]$OutDir) {
    $name=Split-Path -Leaf $Source
    $text=[IO.File]::ReadAllText($Source).Replace("`r`n","`n")
    $c='LmpClient.Nsp.ClockClient'
    $hooks=switch ($name) {
        'VesselUndock.cs' {
            $mark='VesselUndockSystem.Singleton.ManuallyUndockingVesselId = protoPart.partRef.vessel.id;'
            @{ $mark = "LmpClient.Nsp.FlightFocus.BeforeSplit(vessel);`n                    $mark" }
        }
        'VesselLoader.cs' {
            $mark='LunaLog.Log($"[LMP]: Reloading vessel {vesselProto.vesselID}");'
            @{ $mark = "$mark`n                LmpClient.Nsp.FlightFocus.BeforeReload(existingVessel);" }
        }
        'VesselRemoveSystem.cs' {
            @{
                'if (FlightGlobals.fetch.VesselTarget?.GetVessel().id == killVessel.id)' =
                    'if (FlightGlobals.fetch != null && FlightGlobals.fetch.VesselTarget?.GetVessel()?.id == killVessel.id)'
                'HighLogic.CurrentGame.flightState.protoVessels.RemoveAll(v => v == null || v.vesselID == killVessel.id);' =
                    'HighLogic.CurrentGame?.flightState?.protoVessels?.RemoveAll(v => v == null || v.vesselID == killVessel.id);'
            }
        }
        'VesselLockSystem.cs' {
            # A spectator has no flight inputs, but is still a participant in
            # the shared clock. Never remove or replace other mods' locks.
            $mark='InputLockManager.SetControlLock(BlockAllControls, SpectateLock);'
            @{ $mark = "InputLockManager.SetControlLock($c.Active ? BlockAllControls & ~(ControlTypes.TIMEWARP | ControlTypes.TARGETING | ControlTypes.VESSEL_SWITCHING) : BlockAllControls, SpectateLock);" }
        }
        'UpdateHandler.cs' {
            $start='public static IEnumerator CheckForUpdates()'+"`n        {"
            $tag='var latestVersion = new Version(data["tag_name"].ToString());'
            @{
                $start = "$start`n            if (System.IO.File.Exists(System.IO.Path.Combine(KSPUtil.ApplicationRootPath, `"lab.test`"))) yield break;"
                'if (!www.isNetworkError || !www.isHttpError)' = 'if (!www.isNetworkError && !www.isHttpError)'
                $tag = 'if (!data.TryGetValue("tag_name", out var tag) || !Version.TryParse(tag?.ToString(), out var latestVersion) || !data.ContainsKey("url") || !data.ContainsKey("body")) yield break;'
            }
        }
        'ModApiMessageHandler.cs' {
            $mark='if (!(msg.Data is ModMsgData msgData)) return;'
            @{ $mark = "$mark`n            if ($c.Receive(msgData)) return;" }
        }
        'WarpSystem.cs' {
            $mark='public bool WarpValidation()'+"`n        {"
            $start='base.OnEnabled();'
            $end='base.OnDisabled();'
            $set='if (_currentSubspace != value)'
            # During a join CurrentSubspace may still be int.MinValue. The
            # server uptime offset of subspace 0 is not an orbital time gap.
            $past='public bool SubspaceIsInThePast(int subspaceId)'+"`n        {"
            $gap='public double GetTimeDifferenceWithGivenSubspace(int subspaceId)'+"`n        {"
            $get='return Subspaces.ContainsKey(subspace) ? TimeSyncSystem.ServerClockSec + Subspaces[subspace] : 0d;'
            @{
                $mark = "$mark`n            if ($c.Active) return true;"
                $start = "$start`n            $c.Start();`n            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, $c.Tick));"
                $end = "$c.End();`n            $end"
                $past = "$past`n            if ($c.Active && subspaceId == 0) return false;"
                $gap = "$gap`n            if ($c.Active && subspaceId == 0) return 0;"
                $set = "if ($c.Active) value = 0;`n                $set"
                $get = "if ($c.HasClock) return $c.Target;`n            $get"
            }
        }
        'WarpEvents.cs' {
            $mark='public void OnTimeWarpChanged()'+"`n        {"
            @{ $mark = "$mark`n            if ($c.Active) { $c.OnRate(); return; }" }
        }
        'TimeSyncSystem.cs' {
            $mark='private static bool CurrentlyWarping => WarpSystem.Singleton.CurrentSubspace == -1;'
            $step='else if (Math.Abs(currentError) > MaxPhysicsClockMsError)'
            $guard=@'
private static bool CurrentlyWarping => LmpClient.Nsp.ClockClient.Warping || WarpSystem.Singleton.CurrentSubspace == -1;

        // A UT step propagates unloaded orbits, but skips the physics of the
        // active vehicle. Only ordinary drift correction belongs here. Scene
        // entry, explicit sync and changes of shared warp keep their own paths.
        private static bool SharedLocalPhysics()
        {
            if (!LmpClient.Nsp.ClockClient.HasClock || LmpClient.Nsp.ClockClient.Current.Rate != 1 ||
                MainSystem.NetworkState != LmpCommon.Enums.ClientState.Running ||
                !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready ||
                TimeWarp.fetch == null || TimeWarp.CurrentRate != 1 || TimeWarp.fetch.tgt_rate != 1 ||
                LmpClient.VesselUtilities.VesselCommon.IsSpectating) return false;
            var vessel = FlightGlobals.ActiveVessel;
            return vessel != null && vessel.loaded && !vessel.packed &&
                LockSystem.LockQuery.ControlLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName);
        }
'@
            $bounded=@'
else if (Math.Abs(currentError) >= MaxPhysicsClockMsError && SharedLocalPhysics())
                {
                    if (Time.timeScale > 0 && !FlightDriver.Pause && !PauseMenu.isOpen) SkewClock();
                }
                else if (Math.Abs(currentError) > MaxPhysicsClockMsError)
'@
            @{ $mark = $guard.Replace("`r`n","`n"); $step = $bounded.Replace("`r`n","`n") }
        }
        'NetworkConnection.cs' {
            $mark='MainSystem.NetworkState = ClientState.DisconnectRequested;'
            @{ $mark = "$c.Leave(reason);`n                    $mark" }
        }
        'OrbitDriver_UpdateOrbit.cs' {
            $mark='if (!driver.CheckDominantBody(driver.vessel.CoMD))'
            $arrival = 'if (__instance.vessel == null) return true;'
            $queued='if ((VesselPositionSystem.Singleton.VesselHavePositionUpdatesQueued(driver.vessel.id) && driver.updateMode == OrbitDriver.UpdateMode.TRACK_Phys)'
            $tracked='if (driver.vessel && driver.vessel.rootPart && driver.vessel.rootPart.rb)'
            @{
                $queued = "var queued = VesselPositionSystem.Singleton.VesselHavePositionUpdatesQueued(driver.vessel.id);`n            var physical = LmpClient.Nsp.SplitOrbit.Physical(driver,queued);`n            if ((queued && !physical && driver.updateMode == OrbitDriver.UpdateMode.TRACK_Phys)"
                $tracked = 'if (driver.vessel && driver.vessel.rootPart && driver.vessel.rootPart.rb && (!physical || LmpClient.Nsp.SplitOrbit.Center(driver.vessel)))'
                $mark = 'if (!LmpClient.Nsp.SoiBoundary.Check(driver, driver.vessel.CoMD))'
                $arrival = "$arrival`n            LmpClient.Nsp.LandingRecovery.HoldPhase(__instance);"
            }
        }
        'OrbitDriver_TrackRigidbody.cs' {
            $queued='VesselPositionSystem.Singleton.VesselHavePositionUpdatesQueued(driver.vessel.id)'
            @{ $queued = "LmpClient.Nsp.SplitOrbit.Defer(driver,refBody,updateUT,$queued)" }
        }
        'VesselProtoEvents.cs' {
            # During takeover the universe already has this craft. The packed
            # placeholder must not trigger a forced reload on other players.
            $mark='System.MessageSender.SendVesselMessage(FlightGlobals.ActiveVessel, true, BuildFlightReadyReason());'
            @{ $mark = "if ($c.Paused && $c.Current?.Find(FlightGlobals.ActiveVessel.id) != null) return;`n            $mark" }
        }
        'VesselPositionMessageSender.cs' {
            $mark='if (!OrbitParametersAreOk(vessel)) return null;'
            @{ $mark = 'if (!OrbitParametersAreOk(vessel) || LmpClient.Nsp.LinkHold.Active || (LmpClient.Nsp.ClockClient.Paused && !FlightGlobals.ready && vessel == FlightGlobals.ActiveVessel) || LmpClient.Nsp.SoiBoundary.DeferPosition(vessel)) return null;' }
        }
        'VesselPositionUpdate.cs' {
            $first = "if (Target == null)`n                {"
            $reject = "LmpClient.Nsp.SurfaceReplica.CollapsePause(queue, ref targetUpdate);`n                if (LmpClient.Nsp.SurfaceReplica.Late(Vessel, Target, targetUpdate))`n                {`n                    queue.Recycle(targetUpdate);`n                    Vessel.SetVesselPosition(this, Target, LerpPercentage);`n                    return;`n                }"
            $ready='if (InterpolationFinished && VesselPositionSystem.TargetVesselUpdateQueue.TryGetValue'
            @{
                $first = $reject + "`n                " + $first.Replace('Target == null','Target == null || LmpClient.Nsp.SurfaceReplica.Rebase(Vessel, Target, targetUpdate)')
                $ready = 'if (InterpolationFinished && !LmpClient.Nsp.SurfaceReplica.WaitForPair(this, TimeSyncSystem.UniversalTime) && VesselPositionSystem.TargetVesselUpdateQueue.TryGetValue'
            }
        }
        'VesselPositioner.cs' {
            $mark='var lerpedBody = percentage < 0.5 ? update.Body : target.Body;'
            $handoff='if (LmpClient.Nsp.SurfaceReplica.DeferFirstPosition(vessel, update, target, percentage, TimeSyncSystem.UniversalTime)) return;'
            $guard='if (LmpClient.Nsp.SoiBoundary.StaleFrame(vessel, target.KspOrbit, target.GameTimeStamp)) return;'
            $swap='if (update.Body != target.Body) { update = target; percentage = 1; }'
            $apply='SetVesselPositionAndRotation(vessel, position, rotation);'
            $surface='vessel.Splashed = percentage < 0.5 ? update.Splashed : target.Splashed;'
            $align='LmpClient.Nsp.SurfaceReplica.Align(vessel, update, target, lerpedBody, percentage, TimeSyncSystem.UniversalTime, ref position);'
            $write='vessel.orbit.UpdateFromStateVectors(lerpedPos, lerpedVel, lerpedBody, TimeSyncSystem.UniversalTime);'
            $done='vessel.protoVessel.UpdatePositionValues(vessel);'
            @{
                'ApplyOrbitInterpolation(vessel, update, target, lerpedBody, percentage);' = 'if (!ApplyOrbitInterpolation(vessel, update, target, lerpedBody, percentage)) return;'
                'private static void ApplyOrbitInterpolation(' = 'private static bool ApplyOrbitInterpolation('
                $write = "if (!LmpClient.Nsp.SplitOrbit.Allow(vessel,target,lerpedBody,lerpedPos,lerpedVel,TimeSyncSystem.UniversalTime)) return false;`n            $write`n            return true;"
                $done = "$done`n            LmpClient.Nsp.SplitOrbit.Applied(vessel,target);"
                $mark = "$guard`n            $handoff`n            $swap`n            $mark"
                'vessel.parts[i].ResumeVelocity();' = 'LmpClient.Nsp.ReplicaVelocity.Refresh(vessel.parts[i]);'
                $surface = "$surface`n            LmpClient.Nsp.FarSurface.Position(vessel, percentage < 0.5 ? update : target);"
                'position + vessel.vesselTransform.rotation * vessel.parts[i].orgPos' = 'position + (vessel.situation > Vessel.Situations.FLYING ? rotation : vessel.vesselTransform.rotation) * vessel.parts[i].orgPos'
                $apply = "if (LmpClient.Nsp.DockingContact.Hold(vessel,position)) return;`n            var aligned = $align`n            position = LmpClient.Nsp.SplitOrbit.Origin(vessel, rotation, position);`n            $apply`n            if (aligned) LmpClient.Nsp.SurfaceReplica.AfterPosition(vessel);"
            }
        }
        'WindowsHandler.cs' {
            $mark='Windows[i].OnGui();'
            @{ $mark = "if (!LmpClient.Nsp.EmergencyPanel.Visible || !(Windows[i] is LmpClient.Windows.Status.StatusWindow)) $mark" }
        }
        'VesselPartSyncField.cs' {
            $mark='module.moduleValues.SetValue(FieldName, BoolValue);'
            @{ $mark = "$mark`n                        LmpClient.Nsp.EngineHandoff.Observe(vessel, PartFlightId, ModuleName, FieldName, BoolValue);" }
        }
        'UIPartActionButton_OnClick.cs' {
            $type='private static void PrefixOnClick('
            $mark='if (__instance.IsModule && ___partModule != null && ___evt != null)'
            $end="            }`n        }`n    }`n}"
            @{
                $type = 'private static bool PrefixOnClick('
                $mark = "if (LmpClient.Nsp.PartMenu.LocalTarget(__instance,___partModule,___evt)) return true;`n            if (!LmpClient.Nsp.PartMenu.AllowButton(__instance)) return false;`n            $mark"
                $end = "            }`n            return true;`n        }`n    }`n}"
            }
        }
        'VesselResource.cs' {
            $mark='UpdateVesselFields(vessel);'
            @{ $mark = "if (!LmpClient.Nsp.FuelTransfer.Frozen(VesselId)) $mark" }
        }
        'VesselLockEvents.cs' {
            $mark='spectatedVessel.ctrlState.wheelThrottle = 0f;'
            $take='case LockType.Control:' + "`n                    if (lockDefinition.PlayerName == SettingsSystem.CurrentSettings.PlayerName)"
            @{
                $mark = "$mark`n                                LmpClient.Nsp.EngineHandoff.OnControl(spectatedVessel);"
                'if (LockSystem.LockQuery.GetControlLockOwner(vessel.id) == SettingsSystem.CurrentSettings.PlayerName)' =
                    "if (LmpClient.Nsp.FlightFocus.Transient(vessel)) return;`n            if (LockSystem.LockQuery.GetControlLockOwner(vessel.id) == SettingsSystem.CurrentSettings.PlayerName)"
                $take = $take.Replace("case LockType.Control:", "case LockType.Control:`n                    LmpClient.Nsp.FuelTransfer.Control(lockDefinition.VesselId, lockDefinition.PlayerName == SettingsSystem.CurrentSettings.PlayerName);")
            }
        }
        'VesselFairingEvents.cs' {
            $mark='System.MessageSender.SendVesselFairingDeployed(FlightGlobals.ActiveVessel, part.flightID);'
            @{ $mark = "if (part.vessel == FlightGlobals.ActiveVessel && part.vessel != null && LmpClient.Nsp.FlightChannel.Own(part.vessel.id)) $mark" }
        }
        'SafetyBubbleSystem.cs' {
            # Retooled without the DLCs can expose a missing stock site.
            $facilities='foreach (var launchsite in PSystemSetup.Instance.SpaceCenterFacilityLaunchSites)'
            $stock='foreach (var launchsite in PSystemSetup.Instance.StockLaunchSites)'
            $points='foreach (var point in SpawnPoints[vessel.mainBody.name])'
            @{
                $facilities = "var setup = PSystemSetup.Instance;`n            if (setup == null) return;`n            if (setup.SpaceCenterFacilityLaunchSites != null) foreach (var launchsite in setup.SpaceCenterFacilityLaunchSites)"
                $stock = 'if (setup.StockLaunchSites != null) foreach (var launchsite in setup.StockLaunchSites)'
                'if (!SpawnPoints.ContainsKey(launchsite.hostBody.name))' = "if (launchsite == null || launchsite.hostBody == null || launchsite.spawnPoints == null) continue;`n                if (!SpawnPoints.ContainsKey(launchsite.hostBody.name))"
                'if (!SpawnPoints.ContainsKey(launchsite.Body.name))' = "if (launchsite == null || launchsite.Body == null || launchsite.spawnPoints == null) continue;`n                if (!SpawnPoints.ContainsKey(launchsite.Body.name))"
                'SpawnPoints[launchsite.hostBody.name].Add(' = 'if (spawnPoint != null) SpawnPoints[launchsite.hostBody.name].Add('
                'SpawnPoints[launchsite.Body.name].Add(' = 'if (spawnPoint != null) SpawnPoints[launchsite.Body.name].Add('
                $points = "if (vessel == null || vessel.mainBody == null || !SpawnPoints.TryGetValue(vessel.mainBody.name, out var sites)) return null;`n            foreach (var point in sites)"
            }
        }
        'VesselResourceSystem.cs' {
            $send='new RoutineDefinition(2500, RoutineExecution.Update, SendVesselResources)'
            $read='new RoutineDefinition(2500, RoutineExecution.Update, ProcessVesselResources)'
            $mark='MessageSender.SendVesselResources(FlightGlobals.ActiveVessel);'
            @{
                $send = $send.Replace('(2500,','(100,')
                $read = $read.Replace('(2500,','(100,')
                $mark = "if ($c.ReportResources(FlightGlobals.ActiveVessel)) $mark"
            }
        }
        'VesselProto.cs' {
            $factory='public ProtoVessel CreateProtoVessel()'
            $decode='var newProto = VesselSerializer.CreateSafeProtoVesselFromConfigNode(configNode, VesselId);'
            @{
                'public bool ForceReload;' = "public bool ForceReload;`n        internal string SplitReason;"
                $factory = "$factory => CreateProtoVessel(null,null);`n`n        internal ProtoVessel CreateProtoVessel(LmpClient.Nsp.SpentDecoupler.Packet splitPacket, LmpClient.Nsp.SpentOrigin origin)"
                $decode = "splitPacket?.Capture(configNode);`n            origin?.Capture(configNode);`n            $decode"
            }
        }
        'VesselProtoQueue.cs' {
            @{ 'value.ForceReload = msgData.ForceReload;' = "value.ForceReload = msgData.ForceReload;`n            value.SplitReason = msgData.Reason;" }
        }
        'VesselProtoSystem.cs' {
            $consume='keyVal.Value.TryDequeue(out _);'
            $stamp='var protoVessel = vesselProto.CreateProtoVessel();'
            $validated='VesselsUnableToLoad.Remove(vesselId);'
            @{
                $consume = "if (existingVessel == null ? LmpClient.Nsp.SplitSeat.WaitForSplit(vesselProto) : LmpClient.Nsp.SplitSeat.WaitForParentSplit(existingVessel,vesselProto)) continue;`n                    $consume"
                $stamp = "using var splitPacket = LmpClient.Nsp.SpentDecoupler.Packet.Open(vesselProto.VesselId, vesselProto.GameTime, vesselProto.ForceReload, vesselProto.SplitReason);`n                    var origin = willUseProtoSwap ? LmpClient.Nsp.SpentOrigin.Open(existingVessel,vesselProto.GameTime,vesselProto.SplitReason) : null;`n                    var protoVessel = vesselProto.CreateProtoVessel(splitPacket,origin);"
                $validated = "$validated`n                    splitPacket?.Accept(protoVessel);"
                'VesselSyncDiagnostics.LogProtoSwapped(vesselId, SafeName(protoVessel),' = "origin?.Swapped(existingVessel,protoVessel);`n                            VesselSyncDiagnostics.LogProtoSwapped(vesselId, SafeName(protoVessel),"
                # KSP EventData inspects the target of each callback. Use the same
                # VesselProtoSystem instance for registration and removal.
                'protected override void OnEnabled()' = "private void NspTrackLoaded(Vessel vessel) => LmpClient.Nsp.SpentOrigin.Loaded(vessel);`n`n        protected override void OnEnabled()"
                'base.OnEnabled();' = "base.OnEnabled();`n            GameEvents.onVesselLoaded.Add(NspTrackLoaded);"
                'base.OnDisabled();' = "GameEvents.onVesselLoaded.Remove(NspTrackLoaded);`n            LmpClient.Nsp.SpentOrigin.Reset();`n            LmpClient.Nsp.SpentDecoupler.Clear();`n            base.OnDisabled();"
            }
        }
        'VesselDecoupleEvents.cs' {
            $acquire = 'LockSystem.Singleton.AcquireUnloadedUpdateLock(part.vessel.id, true, true);'
            @{ $acquire = "LmpClient.Nsp.SplitSeat.RefreshLocalParent(originalVessel, part.vessel);`n            LmpClient.Nsp.SurfaceReplica.WatchLocalSplit(originalVessel, part.vessel, LmpClient.Systems.TimeSync.TimeSyncSystem.UniversalTime);`n            $acquire" }
        }
        'VesselDecouple.cs' {
            $begin = 'VesselDecoupleSystem.Singleton.ManuallyDecouplingVesselId = protoPart.partRef.vessel.id;'
            $work = 'protoPart.partRef.decouple(BreakForce);'
            $end = 'VesselDecoupleSystem.Singleton.IgnoreEvents = false;'
            $last = 'VesselDecoupleSystem.Singleton.ManuallyDecouplingVesselId = Guid.Empty;'
            @{
                $begin = "if (NewVesselId == Guid.Empty || NewVesselId == VesselId || protoPart.partRef.vessel != vessel || FlightGlobals.FindVessel(NewVesselId) != null) return;`n                    LmpClient.Nsp.FlightFocus.BeforeSplit(vessel);`n                    var splitProof = LmpClient.Nsp.SpentDecoupler.Begin(vessel, protoPart.partRef, PartFlightId, NewVesselId, GameTime);`n                    $begin"
                $work = "try {`n                    $work`n                    if (!protoPart.partRef || !protoPart.partRef.vessel || protoPart.partRef.vessel == vessel) return;"
                'protoPart.partRef.vessel.id = NewVesselId;' = "protoPart.partRef.vessel.id = NewVesselId;`n                    splitProof?.Separated(protoPart.partRef.vessel);`n                    LmpClient.Nsp.SplitSeat.RefreshRemoteParent(vessel);`n                    LmpClient.Nsp.SurfaceReplica.WatchSplit(vessel, protoPart.partRef.vessel);`n                    LmpClient.Nsp.SplitOrbit.Begin(vessel,protoPart.partRef.vessel,GameTime);"
                $end = "} finally {`n                    $end"
                $last = "$last`n                    }"
            }
        }
        'VesselUpdate.cs' {
            $fields='UpdateVesselFields(vessel);'
            $write="vessel.currentStage = Stage;`n`n            vessel.localCoM.x = Com[0];"
            @{
                $fields = "var keepLive = LmpClient.Nsp.StageHandoff.KeepLive(vessel, Stage, GameTime, Situation);`n            UpdateVesselFields(vessel, keepLive);"
                'if (previousStage != Stage)' = 'if (!keepLive && previousStage != Stage)'
                'private void UpdateVesselFields(Vessel vessel)' = 'private void UpdateVesselFields(Vessel vessel, bool keepLive)'
                $write = "if (!keepLive) $write"
            }
        }
        'VesselUpdateSystem.cs' {
            $routine='SetupRoutine(new RoutineDefinition(1500, RoutineExecution.Update, ProcessVesselUpdates));'
            $reset='VesselUpdates.Clear();'
            $drain=@'
                while (keyVal.Value.TryPeek(out var update) && update.GameTime <= TimeSyncSystem.UniversalTime)
                {
                    keyVal.Value.TryDequeue(out update);
                    update.ProcessVesselUpdate();
                    keyVal.Value.Recycle(update);
                }
'@
            @{
                $routine = "$routine`n            SetupRoutine(new RoutineDefinition(20, RoutineExecution.Update, LmpClient.Nsp.StageSync.PollActiveStage));"
                $reset = "$reset`n            LmpClient.Nsp.StageSync.Reset();`n            LmpClient.Nsp.StageHandoff.Reset(); LmpClient.Nsp.EngineWitness.Clear();"
                ($drain.Replace("`r`n","`n")) = '                LmpClient.Nsp.StageSync.Drain(keyVal.Value);'
            }
        }
        default { throw 'Unexpected time source' }
    }
    foreach($entry in $hooks.GetEnumerator()) {
        if([regex]::Matches($text,[regex]::Escape($entry.Key)).Count -ne 1){throw "Unexpected clock hook in $name $($entry.Key)"}
        $text=$text.Replace($entry.Key,$entry.Value)
    }
    $result=Join-Path $OutDir $name
    [IO.File]::WriteAllText($result,$text)
    $result
}
