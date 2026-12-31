#requires -Version 7.0
param([Parameter(Mandatory)][string]$LunaSource,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
if(!(Test-Path -LiteralPath $Output -PathType Container) -or (Get-ChildItem -LiteralPath $Output -Force|Select-Object -First 1)){
    throw 'Provide an empty scratch directory'
}
$Output=(Resolve-Path -LiteralPath $Output).Path
. (Join-Path $PSScriptRoot 'time\ClockSource.ps1')
$hooks=@{
    'VesselProtoSys\VesselProto.cs'='splitPacket?.Capture(configNode);'
    'VesselProtoSys\VesselProtoSystem.cs'='splitPacket?.Accept(protoVessel);'
    'VesselPartSyncFieldSys\VesselPartSyncField.cs'='EngineHandoff.Observe(vessel, PartFlightId, ModuleName, FieldName, BoolValue);'
    'VesselUpdateSys\VesselUpdateSystem.cs'='EngineWitness.Clear();'
}
foreach($h in $hooks.GetEnumerator()){
    $file=New-NspClockSource (Join-Path $LunaSource ('LmpClient\Systems\'+$h.Key)) $Output
    if(![IO.File]::ReadAllText($file).Contains($h.Value)){throw "Missing generated hook $($h.Key)"}
}
"PASS generated Luna sources ($($hooks.Count))"
$files=@(
    'time/SplitSeat.cs','time/SpentDecoupler.cs','time/SpentOrigin.cs','time/StageHandoff.cs',
    'time/EngineWitness.cs','time/EngineHandoff.cs','tests/SplitStubs.cs','tests/EngineWitnessStubs.cs',
    'tests/SplitTests.cs','tests/SpentTests.cs','tests/OriginTests.cs','tests/EngineWitnessTests.cs','tests/InventoryTests.cs'
)
$parts=foreach($file in $files){
    $code=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $file))
    "namespace EngineFixture {`n$code`n}"
}
Add-Type -TypeDefinition ($parts -join "`n")
foreach($file in 'lab.test','nsp-spent.trace'){
    New-Item -ItemType File -Path (Join-Path $Output $file) | Out-Null
}
[EngineFixture.SpentTests]::Engine($Output)
[EngineFixture.SpentTests]::InventoryEcho($Output)
