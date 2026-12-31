param([string]$Output = [IO.Path]::GetTempPath())
$ErrorActionPreference='Stop'
Add-Type -Path "$PSScriptRoot\UniverseClock.cs","$PSScriptRoot\ClockTests.cs"
if ([ClockTests]::Main([string[]]@($Output))) { throw 'Clock test failed' }
Add-Type -Path "$PSScriptRoot\Wire.cs","$PSScriptRoot\WireTests.cs"
if ([WireTests]::Main()) { throw 'Wire test failed' }
Add-Type -Path "$PSScriptRoot\FxSample.cs","$PSScriptRoot\FxSampleTests.cs"
if ([FxSampleTests]::Main()) { throw 'Engine effect sample test failed' }
Add-Type -Path "$PSScriptRoot\WaterfallDrive.cs","$PSScriptRoot\WaterfallDriveTests.cs"
if ([WaterfallDriveTests]::Main()) { throw 'Waterfall display test failed' }
Add-Type -Path "$PSScriptRoot\SurfaceLead.cs","$PSScriptRoot\SurfaceLeadTests.cs"
if ([SurfaceLeadTests]::Main()) { throw 'Surface lead test failed' }
Add-Type -Path "$PSScriptRoot\SoiCheck.cs","$PSScriptRoot\SoiTests.cs"
if ([SoiTests]::Main()) { throw 'SOI boundary test failed' }
Add-Type -Path "$PSScriptRoot\KeySample.cs","$PSScriptRoot\CrewTests.cs"
if ([CrewTests]::Main()) { throw 'Shared input test failed' }
Add-Type -Path "$PSScriptRoot\StageGate.cs","$PSScriptRoot\StageTests.cs"
if ([StageTests]::Main()) { throw 'Stage test failed' }
Add-Type -Path "$PSScriptRoot\FlightWire.cs","$PSScriptRoot\FlightWireTests.cs"
if ([FlightWireTests]::Main()) { throw 'Tank or menu test failed' }
