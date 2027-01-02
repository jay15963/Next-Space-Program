#requires -Version 7.0
# Run the departure cases over loopback UDP against the local host that
# New-ExitLab built. Each case gets a fresh copy with an empty universe.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Lab,
    [Parameter(Mandatory)][string]$Dotnet,
    [Parameter(Mandatory)][string]$Output,
    [ValidateRange(1024,65535)][int]$Port = 8800
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Lab = (Resolve-Path -LiteralPath $Lab).Path
$null = New-Item -ItemType Directory -Force -Path $Output
$Output = (Resolve-Path -LiteralPath $Output).Path
Add-Type -Path (Join-Path $PSScriptRoot 'LabProcess.cs')
if (@([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners() | ForEach-Object Port) -contains $Port) {
    throw "UDP port $Port is in use. Use -Port with a free port."
}
$cases = @(@('host','paused',''), @('host','running',''))
if (Test-Path -LiteralPath (Join-Path $Lab 'host-old')) { $cases = @(,@('host-old','paused','stale')) + $cases }
$failed = 0
foreach ($case in $cases) {
    $name = "$($case[0])-$($case[1])"
    $copy = Join-Path $Lab "run-$name-$([Guid]::NewGuid().ToString('N').Substring(0,8))"
    if (Test-Path -LiteralPath $copy) { throw 'Use a fresh run folder' }
    Copy-Item -LiteralPath (Join-Path $Lab $case[0]) -Destination $copy -Recurse
    $path = Join-Path $copy 'Config/ConnectionSettings.xml'
    $settings = [xml][IO.File]::ReadAllText($path)
    $master = ([xml][IO.File]::ReadAllText((Join-Path $copy 'Config/MasterServerSettings.xml'))).DocumentElement
    $web = ([xml][IO.File]::ReadAllText((Join-Path $copy 'Config/WebsiteSettings.xml'))).DocumentElement
    if ($settings.DocumentElement.ListenAddress -ne '127.0.0.1' -or $settings.DocumentElement.Upnp -ne 'false' -or
        $master.RegisterWithMasterServer -ne 'false' -or $web.EnableWebsite -ne 'false' -or
        (Get-ChildItem -LiteralPath (Join-Path $copy 'Universe') -Force)) {
        throw 'Expected a fresh loopback lab with no public services'
    }
    $settings.DocumentElement.Port = [string]$Port
    $settings.Save($path)
    $server = [Nsp.Qa.LabProcess]::new($Dotnet, @('Server.dll'), $copy, (Join-Path $Output "$name-server.log"))
    try {
        $ready = $false
        $limit = [DateTime]::UtcNow.AddSeconds(90)
        while (!$ready) {
            if (!$server.Running -or [DateTime]::UtcNow -gt $limit) { throw "The host did not start. See $name-server.log" }
            while ($null -ne ($line = $server.Next())) { if ($line -like '*All systems up and running*') { $ready = $true } }
            Start-Sleep -Milliseconds 50
        }
        $arguments = @('LoopbackExit.dll', $case[1], [string]$Port) + @($case[2] | Where-Object { $_ })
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
        $run = Get-Item -LiteralPath $copy -Force
        if ($run.Parent.FullName -ne [IO.Path]::TrimEndingDirectorySeparator($Lab) -or
            $run.Name -notmatch '^run-host(-old)?-(paused|running)-[0-9a-f]{8}$' -or
            $run.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected cleanup path' }
        Remove-Item -LiteralPath $run.FullName -Recurse -Force
    }
}
if ($failed) { throw "$failed of $($cases.Count) loopback cases failed" }
"PASS loopback departure: $($cases.Count) cases"
