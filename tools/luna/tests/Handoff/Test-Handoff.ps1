#requires -Version 7.0
$ErrorActionPreference='Stop'
$sources = 'Handoff.cs','HandoffTests.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
Add-Type -LiteralPath $sources -CompilerOptions '/warnaserror'
if ([HandoffTests]::Main() -ne 0) { throw 'Handoff tests failed' }
