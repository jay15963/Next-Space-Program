#requires -Version 7.0
# Run the departure cases over UDP on 127.0.0.1:8800 against the host that
# New-ExitLab built. Each case gets a fresh copy with an empty universe.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Lab,
    [Parameter(Mandatory)][string]$Dotnet,
    [Parameter(Mandatory)][string]$Output
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Lab = (Resolve-Path -LiteralPath $Lab).Path
$null = New-Item -ItemType Directory -Force -Path $Output
$Output = (Resolve-Path -LiteralPath $Output).Path
Add-Type -Path (Join-Path $PSScriptRoot 'LabProcess.cs')
if (@([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners() | ForEach-Object Port) -contains 8800) {
    throw 'UDP port 8800 is in use. Close the other Luna server first.'
}
$cases = @(@('host','paused',''), @('host','running',''))
if (Test-Path -LiteralPath (Join-Path $Lab 'host-old')) { $cases = @(,@('host-old','paused','stale')) + $cases }
$failed = 0
foreach ($case in $cases) {
    $name = "$($case[0])-$($case[1])"
    $copy = Join-Path $Lab "run-$name-$([Guid]::NewGuid().ToString('N').Substring(0,8))"
    Copy-Item -LiteralPath (Join-Path $Lab $case[0]) -Destination $copy -Recurse
    $server = [Nsp.Qa.LabProcess]::new($Dotnet, @('Server.dll'), $copy, (Join-Path $Output "$name-server.log"))
    try {
        $ready = $false
        $limit = [DateTime]::UtcNow.AddSeconds(90)
        while (!$ready) {
            if (!$server.Running -or [DateTime]::UtcNow -gt $limit) { throw "The host did not start. See $name-server.log" }
            while ($null -ne ($line = $server.Next())) { if ($line -like '*All systems up and running*') { $ready = $true } }
            Start-Sleep -Milliseconds 50
        }
        $arguments = @('LoopbackExit.dll', $case[1], '8800') + @($case[2] | Where-Object { $_ })
        $client = [Nsp.Qa.LabProcess]::new($Dotnet, $arguments, (Join-Path $Lab 'clients'), (Join-Path $Output "$name-clients.log"))
        try {
            $limit = [DateTime]::UtcNow.AddSeconds(90)
            while ($client.Running -and [DateTime]::UtcNow -lt $limit) { Start-Sleep -Milliseconds 50 }
            $client.Stop()
            while ($null -ne ($line = $client.Next())) { "$($case[0]) $line" }
            if ($client.ExitCode) { ++$failed }
        } finally { $client.Dispose() }
    } finally {
        $server.Stop()
        $server.Dispose()
        Remove-Item -LiteralPath $copy -Recurse -Force -ErrorAction SilentlyContinue
    }
}
if ($failed) { throw "$failed of $($cases.Count) loopback cases failed" }
"PASS loopback departure: $($cases.Count) cases"
