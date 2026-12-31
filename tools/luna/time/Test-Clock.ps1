param([string]$Output = [IO.Path]::GetTempPath())
$ErrorActionPreference='Stop'
Add-Type -Path "$PSScriptRoot\UniverseClock.cs","$PSScriptRoot\ClockTests.cs"
if ([ClockTests]::Main([string[]]@($Output))) { throw 'Clock test failed' }
# Share the real wire types, isolate the Vessel and UnityEngine test
# doubles from the docking and separation suites in this process.
$fuelSources = foreach ($name in 'Wire','WireTests','FlightWire','FlightWireTests','FuelTanks','FuelTransfer','FuelStubs','FuelTests') {
    $code = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "$name.cs"))
    $code = $code.Replace('global::Nsp.Time.', 'global::FuelFixture.Nsp.Time.')
    "namespace FuelFixture {`n$code`n}"
}
Add-Type -TypeDefinition ($fuelSources -join "`n")
if ([FuelFixture.WireTests]::Main()) { throw 'Wire test failed' }
Add-Type -Path "$PSScriptRoot\FxSample.cs","$PSScriptRoot\FxSampleTests.cs"
if ([FxSampleTests]::Main()) { throw 'Engine effect sample test failed' }
Add-Type -Path "$PSScriptRoot\WaterfallDrive.cs","$PSScriptRoot\WaterfallDriveTests.cs"
if ([WaterfallDriveTests]::Main()) { throw 'Waterfall display test failed' }
Add-Type -Path "$PSScriptRoot\SurfaceLead.cs","$PSScriptRoot\SurfaceLeadTests.cs"
if ([SurfaceLeadTests]::Main()) { throw 'Surface lead test failed' }
$velocitySources = foreach ($name in 'ReplicaVelocity','ReplicaVelocityTests') {
    $code = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "$name.cs"))
    "namespace VelocityFixture {`n$code`n}"
}
Add-Type -TypeDefinition ($velocitySources -join "`n")
[VelocityFixture.ReplicaVelocityTests]::Run()
$farSources = foreach ($name in 'FarSurface','FarSurfaceTests') {
    $code = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "$name.cs"))
    "namespace FarFixture {`n$code`n}"
}
Add-Type -TypeDefinition ($farSources -join "`n")
[FarFixture.FarSurfaceTests]::Run()
Add-Type -Path "$PSScriptRoot\SoiCheck.cs","$PSScriptRoot\SoiTests.cs"
if ([SoiTests]::Main()) { throw 'SOI boundary test failed' }
Add-Type -Path "$PSScriptRoot\KeySample.cs","$PSScriptRoot\CrewTests.cs"
if ([CrewTests]::Main()) { throw 'Shared input test failed' }
Add-Type -Path "$PSScriptRoot\StageGate.cs","$PSScriptRoot\StageTests.cs"
if ([StageTests]::Main()) { throw 'Stage test failed' }
if ([FuelFixture.FuelTests]::Main()) { throw 'Resource handoff test failed' }
if ([FuelFixture.FlightWireTests]::Main()) { throw 'Tank or menu test failed' }
