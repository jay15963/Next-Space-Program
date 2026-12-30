#requires -Version 7.0
$ErrorActionPreference='Stop'
# Keep the test doubles local to this fixture. Other suites have their own
# Vessel and UnityEngine.Time in the same PowerShell process.
$source = foreach ($file in 'time/SplitSeat.cs','tests/SplitStubs.cs','tests/SplitTests.cs') {
    $code=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $file))
    "namespace SplitFixture {`n$code`n}"
}
Add-Type -TypeDefinition ($source -join "`n")
if ([SplitFixture.SplitTests]::Main()) { throw 'Split test failed' }
