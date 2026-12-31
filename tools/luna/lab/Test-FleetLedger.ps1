#requires -Version 7.0
# Executar em uma nova sessão de PowerShell 7. Cria uma pasta sintética exclusiva.
[CmdletBinding()]
param([string]$Output = [IO.Path]::GetTempPath())
$ErrorActionPreference = 'Stop'
$Output = (Resolve-Path -LiteralPath $Output).Path
Add-Type -Path "$PSScriptRoot/FleetLedger.cs", "$PSScriptRoot/FleetLedgerTests.cs", "$PSScriptRoot/FleetStore.cs", "$PSScriptRoot/FleetStoreTests.cs"
$count = [FleetLedgerTests]::Run()
$count += [FleetLedgerTests]::RunStore($Output)
Write-Output "T04.1 e T04.2 — $count cenários aprovados, sem iniciar o jogo ou o servidor."
