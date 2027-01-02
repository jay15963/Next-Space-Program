#requires -Version 7.0
# Fresh PowerShell process. No game, server or network is started.
# -Server points to the extracted official Luna 0.29.2 server folder and swaps
# the small vessel model for the real Vessel and LunaConfigNode classes.
# -TimeSource runs the same test against another revision of tools/luna/time.
[CmdletBinding()]
param(
    [string]$TimeSource = (Join-Path $PSScriptRoot '../../time'),
    [string]$Server,
    [string]$Output = [IO.Path]::GetTempPath()
)
$ErrorActionPreference = 'Stop'
$time = (Resolve-Path -LiteralPath $TimeSource).Path
$files = @(foreach ($name in 'ClockPlugin','UniverseClock','Wire','FlightWire','FlightHost','RecoveryHost',
    'RecoveryHostTests','RepeatPluginTests','MultiLossTests','ExitStore','ExitImage') { Join-Path $time "$name.cs" })
if (Test-Path -LiteralPath "$time/KeySample.cs") { $files += Join-Path $time 'KeySample.cs' }
$files += Join-Path $PSScriptRoot 'StoreDoubles.cs'
$files += Join-Path $PSScriptRoot 'PausedExitTests.cs'
$build = @{ Path = $files; CompilerOptions = @('/nowarn:0649,0414,0169,0436,1701') }
if ($Server) {
    $refs = foreach ($name in 'LunaConfigNode.dll','Server.dll') { (Resolve-Path -LiteralPath (Join-Path $Server $name)).Path }
    foreach ($ref in $refs) { $null = [Reflection.Assembly]::LoadFrom($ref) }
    # Explicit references replace the PowerShell defaults.
    $build.ReferencedAssemblies = @((Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll').FullName) + $refs
    $build.CompilerOptions += '/define:LUNA'
}
Add-Type @build
$folder = Join-Path (Resolve-Path -LiteralPath $Output).Path ('qa-exit-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $folder
# Keep console latency out of the two-second presence clock.
$prior = [Console]::Out
$log = [IO.StringWriter]::new()
try {
    [Console]::SetOut($log)
    $result = [Nsp.Time.ClockPlugin]::CheckPausedExit($folder)
} finally {
    [Console]::SetOut($prior)
    Write-Verbose $log.ToString()
    Remove-Item -LiteralPath $folder -Recurse
}
"$result, vessel graph=$(if ($Server) { 'Luna 0.29.2' } else { 'model' })"
