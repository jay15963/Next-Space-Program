#requires -Version 7.0
# Compile the upstream client plus a fail-closed check. No game files are installed.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LunaSource,
    [Parameter(Mandatory)][string]$StockManaged,
    [Parameter(Mandatory)][string]$ReleaseData,
    [Parameter(Mandatory)][string]$Output,
    [switch]$DockingPrototype,
    [switch]$ObserverPrototype,
    [switch]$SharedTimePrototype,
    [switch]$LoopbackLab,
    [switch]$Radmin,
    [string]$Compiler='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$revision = '60a2ed5dbfdddc08536a98b999c781e3c12b0649'
$LunaSource = (Resolve-Path -LiteralPath $LunaSource).Path
$StockManaged = (Resolve-Path -LiteralPath $StockManaged).Path
$ReleaseData = (Resolve-Path -LiteralPath $ReleaseData).Path
$Compiler = (Resolve-Path -LiteralPath $Compiler).Path
$head = git -C $LunaSource rev-parse HEAD
if ($LASTEXITCODE -or $head -ne $revision) { throw "Expected LMP 0.29.2 at $revision" }
$changes = git -C $LunaSource status --porcelain --untracked-files=no
if ($LASTEXITCODE -or $changes) { throw 'Expected unmodified Luna sources' }
if (Test-Path -LiteralPath $Output) { throw 'Choose a new output directory' }
$Output = (New-Item -ItemType Directory -Path $Output).FullName

# Respect the upstream list of C# files. Do not execute project build events.
$plugin = Join-Path $ReleaseData 'LunaMultiplayer\Plugins'
$radminCount = 0
$radminSources = @(
    'MainSystem.cs'
    'Time\LunaNetworkTime.cs'
    'Utilities\UpdateHandler.cs'
    'Network\NetworkConnection.cs'
    'Network\NetworkMain.cs'
    'Network\NetworkReceiver.cs'
    'Network\NetworkSender.cs'
    'Network\NetworkServerList.cs'
)
if ($Radmin) {
    # Reuse the local NTP suppression and all established gameplay hooks.
    $LoopbackLab = $SharedTimePrototype = $ObserverPrototype = $DockingPrototype = $true
    . "$PSScriptRoot\lan\RadminSource.ps1"
}
$patched = 0
$localClockCount = 0
$dockSources = @(
    'Systems\VesselProtoSys\VesselProtoEvents.cs'
    'Systems\VesselProtoSys\VesselProtoSystem.cs'
    'Systems\VesselUndockSys\VesselUndock.cs'
)
$observerSources = @(
    'Systems\VesselProtoSys\VesselProtoSystem.cs'
    'Systems\VesselRemoveSys\VesselRemoveMessageHandler.cs'
    'Systems\VesselCoupleSys\VesselCoupleMessageHandler.cs'
    'Systems\VesselUndockSys\VesselUndock.cs'
    'Systems\VesselDecoupleSys\VesselDecouple.cs'
)
$clockSources = @(
    'Systems\VesselUndockSys\VesselUndock.cs'
    'Systems\VesselProtoSys\VesselProto.cs'
    'Systems\VesselProtoSys\VesselProtoQueue.cs'
    'Utilities\UpdateHandler.cs'
    'Systems\VesselDecoupleSys\VesselDecoupleEvents.cs'
    'Systems\VesselDecoupleSys\VesselDecouple.cs'
    'Systems\VesselProtoSys\VesselProtoSystem.cs'
    'Harmony\OrbitDriver_UpdateOrbit.cs'
    'Harmony\OrbitDriver_TrackRigidbody.cs'
    'Harmony\UIPartActionButton_OnClick.cs'
    'Systems\VesselResourceSys\VesselResource.cs'
    'Systems\VesselUpdateSys\VesselUpdateSystem.cs'
    'Systems\VesselUpdateSys\VesselUpdate.cs'
    'Network\NetworkConnection.cs'
    'Systems\VesselLockSys\VesselLockEvents.cs'
    'Systems\VesselLockSys\VesselLockSystem.cs'
    'Systems\VesselRemoveSys\VesselRemoveSystem.cs'
    'VesselUtilities\VesselLoader.cs'
    'Systems\VesselFairingsSys\VesselFairingEvents.cs'
    'Systems\SafetyBubble\SafetyBubbleSystem.cs'
    'Systems\VesselPartSyncFieldSys\VesselPartSyncField.cs'
    'Systems\VesselPositionSys\ExtensionMethods\VesselPositioner.cs'
    'Systems\VesselProtoSys\VesselProtoEvents.cs'
    'Systems\VesselPositionSys\VesselPositionMessageSender.cs'
    'Systems\VesselPositionSys\VesselPositionUpdate.cs'
    'Systems\VesselResourceSys\VesselResourceSystem.cs'
    'Windows\WindowsHandler.cs'
    'Systems\ModApi\ModApiMessageHandler.cs'
    'Systems\Warp\WarpEvents.cs'
    'Systems\Warp\WarpSystem.cs'
    'Systems\TimeSync\TimeSyncSystem.cs'
)
$clockCount = 0
$crewSources = @(
    'Systems\VesselCrewSys\VesselCrewEvents.cs'
    'Systems\VesselCrewSys\VesselCrewSystem.cs'
    'Systems\VesselRemoveSys\VesselRemoveEvents.cs'
    'Systems\VesselRemoveSys\VesselRemoveMessageHandler.cs'
    'Systems\KerbalSys\KerbalSystem.cs'
)
$crewCount = 0
if ($SharedTimePrototype) {
    . "$PSScriptRoot\time\ClockSource.ps1"
    . "$PSScriptRoot\crew\CrewSource.ps1"
}
$observerCount = 0
if ($ObserverPrototype) {
    $DockingPrototype = $true
    . "$PSScriptRoot\ObserverSource.ps1"
}
$dockCount = 0
if ($DockingPrototype) { . "$PSScriptRoot\DockSource.ps1" }
$files = foreach ($file in 'LmpClient\LmpClient.csproj','LmpGlobal\LmpGlobal.projitems','LmpCommon\LmpCommon.projitems') {
    $path = Join-Path $LunaSource $file
    $xml = [xml](Get-Content -LiteralPath $path -Raw)
    foreach ($element in $xml.SelectNodes("//*[local-name()='Compile']")) {
        $name = $element.Include.Replace('$(MSBuildThisFileDirectory)','')
        $full = Join-Path (Split-Path -Parent $path) $name
        if (!(Test-Path -LiteralPath $full -PathType Leaf)) { throw "Missing $name" }
        if ($name -eq 'Utilities\CompatibilityChecker.cs') {
            $text = [IO.File]::ReadAllText($full)
            $old = 'return KspVersion >= KspCompatible.MinKspVersion && KspVersion <= KspCompatible.MaxKspVersion;'
            if ([regex]::Matches($text,[regex]::Escape($old)).Count -ne 1) { throw 'Unexpected gate' }
            $new = 'return (KspVersion >= KspCompatible.MinKspVersion && KspVersion <= KspCompatible.MaxKspVersion) || NspRetooled.Supports(KspVersion);'
            $full = Join-Path $Output 'CompatibilityChecker.cs'
            [IO.File]::WriteAllText($full,$text.Replace($old,$new))
            $patched++
        }
        if ($LoopbackLab -and $name -eq 'Time\LunaNetworkTime.cs') {
            # Same Windows clock for every local instance. Never start the NTP timer.
            $text = [IO.File]::ReadAllText($full)
            $old = 'static LunaNetworkTime() => Timer = new Timer(_ => RefreshTimeDifference(), null, 0, TimeSyncIntervalMs);'
            if ([regex]::Matches($text,[regex]::Escape($old)).Count -ne 1) { throw 'Unexpected Luna NTP clock' }
            $full = Join-Path $Output 'LunaNetworkTime.cs'
            [IO.File]::WriteAllText($full,$text.Replace($old, 'static LunaNetworkTime() { Timer = null; }'))
            $localClockCount++
        }
        if ($DockingPrototype -and $name -in $dockSources) {
            $full = New-NspDockSource $full $Output
            $dockCount++
        }
        if ($ObserverPrototype -and $name -in $observerSources) {
            $full = New-NspObserverSource $full $Output
            $observerCount++
        }
        if ($SharedTimePrototype -and $name -in $clockSources) {
            $full = New-NspClockSource $full $Output
            $clockCount++
        }
        if ($SharedTimePrototype -and $name -in $crewSources) {
            $full = New-NspCrewSource $full $Output
            $crewCount++
        }
        if ($Radmin -and $name -in $radminSources) {
            $full = New-NspRadminSource $full $Output
            $radminCount++
        }
        $full
    }
}
if ($Radmin) {
    if ($radminCount -ne $radminSources.Count) { throw 'Missing Radmin sources' }
    $files+=Join-Path $PSScriptRoot 'lan\LanClock.cs'
    $files+=Join-Path $PSScriptRoot 'lan\LanTarget.cs'
    $files+=Join-Path $PSScriptRoot 'lan\RadminGuard.cs'
    $files+=Join-Path $PSScriptRoot 'lan\QuickWire.cs'
    $files+=Join-Path $PSScriptRoot 'lan\QuickClient.cs'
    foreach($file in 'CareerWire','CareerClient') {
        $files+=Join-Path $PSScriptRoot "career\$file.cs"
    }
    foreach($file in 'FmrsWire','FmrsClient','LandingWire','LandingClient','client\FmrsHooks','client\FmrsJourney','client\SoloWorld') {
        $files+=Join-Path $PSScriptRoot "fmrs\$file.cs"
    }
    foreach($file in 'ManeuverWire','ManeuverClient') {
        $files+=Join-Path $PSScriptRoot "maneuver\$file.cs"
    }
    foreach($file in 'WorkshopWire','WorkshopClient','WorkshopPresence','EditorAdapter','CraftMerge') {
        $files+=Join-Path $PSScriptRoot "editor\$file.cs"
    }
}
if ($LoopbackLab -and $localClockCount -ne 1) { throw 'Missing local clock patch' }
if ($patched -ne 1) { throw 'Expected one compatibility check' }
$refs=@("$ReleaseData\000_Harmony\0Harmony.dll")
foreach($dll in 'CachedQuickLz','Lidgren.Network','JsonFx','System.Buffers','System.Memory','System.Numerics.Vectors','System.Runtime.CompilerServices.Unsafe'){
    $refs+=Join-Path $plugin "$dll.dll"
}
foreach($dll in 'Assembly-CSharp','UnityEngine','UnityEngine.AnimationModule','UnityEngine.CoreModule','UnityEngine.ImageConversionModule','UnityEngine.IMGUIModule','UnityEngine.InputLegacyModule','UnityEngine.PhysicsModule','UnityEngine.TextRenderingModule','UnityEngine.UI','UnityEngine.UnityWebRequestModule'){
    $refs+=Join-Path $StockManaged "$dll.dll"
}
$files+=Join-Path $PSScriptRoot 'NspRetooled.cs'
if ($DockingPrototype) {
    if ($dockCount -ne $dockSources.Count) { throw 'Expected three Luna docking sources' }
    $files+=Join-Path $PSScriptRoot 'NspDocking.cs'
}
if ($ObserverPrototype) {
    if ($observerCount -ne $observerSources.Count) { throw 'Unexpected number of observer sources' }
    $files+=Join-Path $PSScriptRoot 'NspFleet.cs'
    $files+=Join-Path $PSScriptRoot 'NspReceiver.cs'
}
if ($SharedTimePrototype) {
    if ($clockCount -ne $clockSources.Count) { throw 'Unexpected number of shared clock sources' }
    if ($crewCount -ne $crewSources.Count) { throw 'Unexpected number of crew sources' }
    $files+=Join-Path $PSScriptRoot 'crew\CrewClient.cs'
    $files+=Join-Path $PSScriptRoot 'time\FarSurface.cs'
    $files+=Join-Path $PSScriptRoot 'time\SplitOrbit.cs'
    $files+=Join-Path $PSScriptRoot 'time\StageHandoff.cs'
    $files+=Join-Path $PSScriptRoot 'time\EngineWitness.cs'
    foreach ($name in 'Wire','AlarmBridge','ClockClient','Departure','EmergencyPanel','SoiBoundary','SoiPosition','SoiCheck','SurfaceLead','SurfaceReplica','ReplicaVelocity','RemoteExhaust','WaterfallDrive','FxSample','FlightKeys','CockpitMenu','FlightFocus','DockingContact','EngineHandoff','StageGate','StageSync','MapExit','SplitSeat','FlightWire','PartMenu','PartMenuAccess','FuelTanks','FuelTransfer','LandingRecovery','SpentDecoupler','SpentOrigin') {
        $files+=Join-Path $PSScriptRoot "time\$name.cs"
    }
}
$lines=@('/target:library','/unsafe','/langversion:latest','/nologo','/optimize+','/deterministic','/utf8output','/r:System.Numerics.dll','/r:System.Xml.dll',('/out:"'+$Output+'\LmpClient.dll"'))
if ($Radmin) { $lines+='/define:NSP_RADMIN_CLIENT' }
$lines+=@($refs|ForEach-Object {'/r:"'+$_+'"'})
$lines+=@($files|ForEach-Object {'"'+$_+'"'})
$lines|Set-Content -LiteralPath "$Output\build.rsp" -Encoding utf8BOM
& $Compiler "@$Output\build.rsp" *> "$Output\build.log"
if($LASTEXITCODE){Get-Content "$Output\build.log" -TotalCount 12;throw 'Compilation failed'}
Copy-Item -LiteralPath (Join-Path $LunaSource 'LICENSE') -Destination "$Output\LICENSE-Luna.txt"
Get-FileHash "$Output\LmpClient.dll"
