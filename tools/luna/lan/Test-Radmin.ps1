#requires -Version 7.2
# Standalone. No Luna, KSP or VPN required.
$ErrorActionPreference='Stop'
$files = foreach($part in 'RadminGuard','LanClock','LanTarget','RadminTests'){
    Join-Path $PSScriptRoot "$part.cs"
}
Add-Type -LiteralPath $files -CompilerOptions '/define:NSP_RADMIN_CLIENT'
"PASS T01 offline, $([RadminTests]::Run()) verificações de relógio e destino."
