#requires -Version 7.0
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSScriptRoot\FxSample.cs","$PSScriptRoot\WaterfallDrive.cs","$PSScriptRoot\RemoteExhaust.cs","$PSScriptRoot\RemoteExhaustTests.cs"
[RemoteExhaustTests]::Run()
