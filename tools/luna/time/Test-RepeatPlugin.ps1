#requires -Version 7.0
# Run in a separate PowerShell process to isolate the server test doubles.
param([string]$Output = [IO.Path]::GetTempPath())
$ErrorActionPreference='Stop'
$folder = Join-Path (Resolve-Path -LiteralPath $Output).Path ("repeat-" + [Guid]::NewGuid().ToString("N"))
$null = New-Item -ItemType Directory -Path $folder
$files = foreach ($name in 'ClockPlugin','UniverseClock','Wire','FlightWire','KeySample','FlightHost','RecoveryHost','RecoveryHostTests','RepeatPluginTests','MultiLossTests') {
    Join-Path $PSScriptRoot "$name.cs"
}
Add-Type -Path $files -CompilerOptions '/nowarn:0649,0414,0169'
# Keep disk and console latency out of the two-second presence clock.
$prior=[Console]::Out
$buffer=[IO.StringWriter]::new()
try {
    [Console]::SetOut($buffer)
    if ([Nsp.Time.ClockPlugin]::Main([string[]]@($folder))) { throw 'Repeat disconnect test failed' }
    [Nsp.Time.ClockPlugin]::CheckHostRecovery($folder)
    [Nsp.Time.ClockPlugin]::CheckPauseGroup($folder)
} finally {
    [Console]::SetOut($prior)
    [Console]::Write($buffer.ToString())
    $buffer.Dispose()
}
