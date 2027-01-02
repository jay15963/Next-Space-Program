#requires -Version 7.0
# Run in a fresh pwsh. Only synthetic universes are created here.
[CmdletBinding()]
param([string]$Output = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
$Output = (Resolve-Path -LiteralPath $Output).Path
Add-Type -Path "$PSScriptRoot\NspFleet.cs", "$PSScriptRoot\NspReceiver.cs", "$PSScriptRoot\tests\FleetTests.cs", "$PSScriptRoot\tests\ReceiverTests.cs"
if ([FleetTests]::Main() -ne 0) { throw 'Observer tests failed' }
[ReceiverTests]::Run($Output)
Add-Type -Path "$PSScriptRoot\lab\VesselCheckpoint.cs", "$PSScriptRoot\lab\CheckpointTests.cs"
if ([CheckpointTests]::Main([string[]]@($Output)) -ne 0) { throw 'Checkpoint tests failed' }
