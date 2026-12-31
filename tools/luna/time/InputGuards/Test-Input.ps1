#requires -Version 7.0
# Separate process for game and networking stubs. Replace only the clock
# alias so the live receiver and its frame-latching logic run unmodified.
$ErrorActionPreference='Stop'
$source = Split-Path -Parent $PSScriptRoot
$inputCode = [IO.File]::ReadAllText("$source\FlightKeys.cs")
$aliasText = 'using Watch = System.Diagnostics.Stopwatch;'
if ([regex]::Matches($inputCode,[regex]::Escape($aliasText)).Count -ne 1) {
    throw 'Expected one Stopwatch alias'
}
$inputCode=$inputCode.Replace($aliasText,'using Watch = InputFixture.Monotonic;')
$files = "$source\KeySample.cs","$PSScriptRoot\EdgeStubs.cs","$PSScriptRoot\EdgeTests.cs"
# Use a fresh file under the OS temp folder so all four compile units keep
# their original namespace resolution. Do not change live source files.
$temp = Join-Path ([IO.Path]::GetTempPath()) ('nsp-key-' + [Guid]::NewGuid().ToString('N') + '.cs')
$stream = [IO.File]::Open($temp,'CreateNew','Write','None')
try {
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($inputCode)
        $stream.Write($bytes,0,$bytes.Length)
    } finally { $stream.Dispose() }
    Add-Type -Path (@($temp)+$files) -CompilerOptions '/nowarn:0649,0414,0169'
    $results = [InputFixture.Tests]::Run()
    $results
    $failed = @($results | Where-Object {$_ -match '^FAIL '})
    if ($failed.Count -or !$results.Count) {throw "$($failed.Count) failures of $($results.Count)"}
    "All $($results.Count) cases passed."
} finally {
    Remove-Item -LiteralPath $temp
}
