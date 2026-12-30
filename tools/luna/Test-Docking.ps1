#requires -Version 7.0
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSScriptRoot\NspDocking.cs", "$PSScriptRoot\tests\DockTests.cs"
if ([DockTests]::Main() -ne 0) { throw 'Docking tests failed' }
