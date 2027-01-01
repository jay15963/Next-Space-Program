#requires -Version 7.0
# T04 from a clean checkout. No KSP, external DLLs, archived saves or network.
[CmdletBinding()]
param([string]$Output = [IO.Path]::GetTempPath())
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$engine = (Get-Process -Id $PID).Path
$folder = Join-Path (Resolve-Path -LiteralPath $Output).Path ('nsp-t04-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $folder
Write-Output "T04 scratch directory: $folder"
# Test doubles intentionally reuse names. Compile each suite in its own process.
foreach ($script in 'Test-Docking.ps1','Test-Observer.ps1','lab/Test-DockingScope.ps1','lab/Test-FleetLedger.ps1') {
    $options = @()
    if ($script -ne 'Test-Docking.ps1') { $options = @('-Output',$folder) }
    & $engine -NoProfile -File (Join-Path $PSScriptRoot $script) @options
    if ($LASTEXITCODE) { throw "T04 failure in $script" }
}
Write-Output 'PASS T04 offline suites. Live docking and a second PC still require separate tests.'
