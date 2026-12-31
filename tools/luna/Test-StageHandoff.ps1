#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LunaSource,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference='Stop'
$source=Join-Path $LunaSource 'LmpClient\Systems\VesselUpdateSys\VesselUpdate.cs'
if(!(Test-Path -LiteralPath $source -PathType Leaf)){ throw 'Expected a Luna source tree' }
if(!(Test-Path -LiteralPath $Output -PathType Container)){throw 'Provide an empty scratch directory'}
if(Get-ChildItem -LiteralPath $Output -Force | Select-Object -First 1){throw 'Use fresh scratch output'}
. (Join-Path $PSScriptRoot 'time\ClockSource.ps1')
$patched=New-NspClockSource $source $Output
$system=New-NspClockSource (Join-Path $LunaSource 'LmpClient\Systems\VesselUpdateSys\VesselUpdateSystem.cs') $Output
$generated=[IO.File]::ReadAllText($system)
if(!$generated.Contains('StageHandoff.Reset();') -or !$generated.Contains('StageSync.Drain(keyVal.Value);')){
    throw 'Missing release or drain hook'
}
$files=@(
    'time/SplitSeat.cs','time/SpentDecoupler.cs','time/SpentOrigin.cs','time/StageHandoff.cs','time/EngineWitness.cs','time/EngineHandoff.cs','tests/EngineWitnessStubs.cs',
    'time/StageSync.cs','time/StageGate.cs','tests/SplitStubs.cs','tests/SpentTests.cs',
    'tests/OriginTests.cs','tests/SplitTests.cs','tests/StageHandoffStubs.cs','tests/StageHandoffTests.cs'
)
foreach($variant in 'original','patched') {
    $space=if($variant -eq 'original'){'StageControl'}else{'StageGuard'}
    $definitions=foreach($name in $files){
        $body=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $name))
        "namespace $space {`n$body`n}"
    }
    $file=if($variant -eq 'original'){$source}else{$patched}
    $body=[IO.File]::ReadAllText($file)
    $definitions+="namespace $space {`n$body`n}"
    Add-Type -TypeDefinition ($definitions -join "`n")
}
[StageControl.SpentTests]::RunHandoff($false)
[StageGuard.SpentTests]::RunHandoff($true)
