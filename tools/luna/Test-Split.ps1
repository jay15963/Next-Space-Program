#requires -Version 7.0
$ErrorActionPreference='Stop'
# Keep the test doubles local to this fixture. Other suites have their own
# Vessel and UnityEngine.Time in the same PowerShell process.
$source = foreach ($file in 'time/SplitSeat.cs','time/SpentDecoupler.cs','time/SpentOrigin.cs','time/StageHandoff.cs','time/EngineWitness.cs','time/EngineHandoff.cs','tests/EngineWitnessStubs.cs','tests/SplitStubs.cs','tests/SplitTests.cs','tests/SpentTests.cs','tests/QueueOrderTests.cs','tests/OriginTests.cs') {
    $code=[IO.File]::ReadAllText((Join-Path $PSScriptRoot $file))
    "namespace SplitFixture {`n$code`n}"
}
Add-Type -TypeDefinition ($source -join "`n")
if ([SplitFixture.SplitTests]::Main()) { throw 'Split test failed' }
if ([SplitFixture.SpentTests]::Main()) { throw 'Spent decoupler test failed' }
[SplitFixture.SpentTests]::QueueOrderCases()
'PASS parent and child FIFO order, timeout, partition and one transfer'
