#requires -Version 7.0
# Compile the real spectator, PAW and resource guards without KSP or a network.
$ErrorActionPreference='Stop'
$source = Split-Path -Parent $PSScriptRoot
$client = [IO.File]::ReadAllText("$source\ClockClient.cs")
$start = $client.IndexOf('private static double nextResource;', [StringComparison]::Ordinal)
$end = $client.IndexOf('internal static void Leave(', [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'Missing resource guard' }
$stubs = [IO.File]::ReadAllText("$PSScriptRoot\EdgeStubs.cs").Replace('//RESOURCE-GUARD',$client.Substring($start,$end-$start))
$units = foreach ($file in "$source\FlightKeys.cs","$source\PartMenu.cs","$PSScriptRoot\EdgeTests.cs") {
    $code = [IO.File]::ReadAllText($file).Replace('global::Nsp.Time.', 'global::InputFixtureCode.Nsp.Time.')
    "namespace InputFixtureCode {`n$code`n}"
}
Add-Type -TypeDefinition ("namespace InputFixtureCode {`n$stubs`n}`n" + ($units -join "`n")) -CompilerOptions '/nowarn:0649'
[InputFixtureCode.InputFixture.Tests]::Run()
