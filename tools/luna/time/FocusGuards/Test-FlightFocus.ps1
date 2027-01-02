#requires -Version 7.0
# Run in a fresh PowerShell process. No KSP, server or network required.
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSScriptRoot\..\FlightFocus.cs","$PSScriptRoot\..\DockingContact.cs","$PSScriptRoot\FlightFocusTests.cs" -CompilerOptions '/nowarn:0649,0414'
[FlightFocusTests]::Run()
