#requires -Version 7.0
# Use a fresh PowerShell process. The local test doubles replace Unity and KSP.
param([string]$SourceRoot=(Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference='Stop'
$files=foreach ($file in 'SurfaceLead.cs','SurfaceReplica.cs','Wire.cs','FlightWire.cs') { Join-Path $SourceRoot $file }
$files+=Join-Path $PSScriptRoot 'SurfaceDoubles.cs'
$files+=Join-Path $PSScriptRoot 'SurfaceTests.cs'
Add-Type -Path $files -CompilerOptions '/nowarn:0649,0414,0169'
[SurfaceTests]::Main()
