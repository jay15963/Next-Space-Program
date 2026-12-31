#requires -Version 7.0
# Compile the actual Harmony source for this client build with the test model.
# The control uses pristine upstream routines in a separate C# namespace.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LunaSource,
    [Parameter(Mandatory)][string]$ClientBuild
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$client=(Resolve-Path -LiteralPath $ClientBuild).ProviderPath
$harmony=(Resolve-Path -LiteralPath (Join-Path $LunaSource 'LmpClient\Harmony')).ProviderPath
$files=@("$PSScriptRoot\time\SplitOrbit.cs","$PSScriptRoot\tests\OrbitModel.cs",
    "$PSScriptRoot\tests\OrbitChecks.cs","$client\VesselPositioner.cs")
$steps=[IO.File]::ReadAllText("$client\VesselDecouple.cs")
if($steps.IndexOf('SplitOrbit.Begin(') -lt 0 -or $steps.IndexOf('SplitOrbit.Begin(') -ge $steps.IndexOf('ForceUpdateVesselPosition(')){
    throw 'Orbit guard must precede the first position update'
}
$control=Join-Path $client ('orbit-control-'+[Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $control
foreach($name in 'OrbitDriver_UpdateOrbit.cs','OrbitDriver_TrackRigidbody.cs'){
    $before=[IO.File]::ReadAllText("$harmony\$name")
    if(!$before.Contains('namespace LmpClient.Harmony')){throw 'Unknown Luna source'}
    [IO.File]::WriteAllText("$control\$name",$before.Replace('namespace LmpClient.Harmony','namespace LmpClient.Control'))
    $files+="$control\$name"
    $files+="$client\$name"
}
Add-Type -Path $files -CompilerOptions '/warn:0'
[OrbitChecks]::Run()
