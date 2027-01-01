#requires -Version 7.0
# Make a disposable KSP copy for the lab. The Steam folder is only read. Saves,
# screenshots, logs and the expansions stay out. Nothing is started.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Game,
    [Parameter(Mandatory)][string]$ReleaseData,
    [Parameter(Mandatory)][string]$Client,
    [Parameter(Mandatory)][string]$Output
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Game = (Resolve-Path -LiteralPath $Game).Path.TrimEnd('\','/')
$ReleaseData = (Resolve-Path -LiteralPath $ReleaseData).Path
$Client = (Resolve-Path -LiteralPath $Client).Path
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ("$Output/".Replace('\','/').StartsWith("$Game/".Replace('\','/'), [StringComparison]::OrdinalIgnoreCase)) { throw 'The copy must stay outside the game folder' }
if ((Get-Content -LiteralPath (Join-Path $Game 'buildID64.txt') -Raw) -notmatch '\b0*3190\b') { throw 'Expected KSP 1.12.5 build 3190' }

$done = Join-Path $Output 'NSP-LAB.txt'
if (!(Test-Path -LiteralPath $done)) {
    if (Test-Path -LiteralPath $Output) { Remove-Item -LiteralPath $Output -Recurse -Force }
    $null = New-Item -ItemType Directory -Path $Output, (Join-Path $Output 'GameData'), (Join-Path $Output 'saves'), (Join-Path $Output 'thumbs')
    $skip = 'saves','thumbs','Screenshots','Logs','GameData'
    $jobs = @(Get-ChildItem -LiteralPath $Game -Directory | Where-Object Name -notin $skip | ForEach-Object { ,@($_.FullName, (Join-Path $Output $_.Name)) })
    $jobs += ,@((Join-Path $Game 'GameData/Squad'), (Join-Path $Output 'GameData/Squad'))
    foreach ($job in $jobs) {
        if ($IsWindows) {
            & robocopy.exe (Convert-Path -LiteralPath $job[0]) $job[1].Replace('/','\') /E /MT:8 /R:1 /W:1 /NFL /NDL /NJH /NJS /NP | Out-Null
            if ($LASTEXITCODE -ge 8) { throw "Copy failed: $($job[0]) ($LASTEXITCODE)" }
            $global:LASTEXITCODE = 0
        } else { Copy-Item -LiteralPath $job[0] -Destination $job[1] -Recurse }
    }
    Get-ChildItem -LiteralPath $Game -File | Where-Object Extension -ne '.log' | Copy-Item -Destination $Output
    Get-ChildItem -LiteralPath $ReleaseData -Directory | Copy-Item -Destination (Join-Path $Output 'GameData') -Recurse
    Set-Content -LiteralPath $done -Value 'Copia descartavel do laboratorio de QA do NSP. Pode apagar esta pasta inteira.'
}
Copy-Item -LiteralPath $Client -Destination (Join-Path $Output 'GameData/LunaMultiplayer/Plugins/LmpClient.dll') -Force
# The lab client skips the update check when this file exists.
Set-Content -LiteralPath (Join-Path $Output 'lab.test') -Value ''
# Keeps this copy from handing the launch over to the installed Steam game.
Set-Content -LiteralPath (Join-Path $Output 'steam_appid.txt') -Value '220200' -NoNewline

# The Luna notice is left for the person at the game to read and accept.
$data = (New-Item -ItemType Directory -Force -Path (Join-Path $Output 'GameData/LunaMultiplayer/Data')).FullName
$settings = Join-Path $data 'settings.xml'
if (!(Test-Path -LiteralPath $settings)) {
    Set-Content -LiteralPath $settings -Encoding utf8 -Value @'
<?xml version="1.0" encoding="utf-8"?>
<SettingStructure>
  <PlayerName>QA-B</PlayerName>
  <Servers>
    <ServerEntry>
      <Port>8800</Port>
      <Name>NSP QA local</Name>
      <Address>127.0.0.1</Address>
      <Password />
    </ServerEntry>
  </Servers>
  <CustomMasterServer>127.0.0.1:18880</CustomMasterServer>
</SettingStructure>
'@
}

# A small window on lighter settings. Only this copy's file changes.
$wanted = [ordered]@{ FULLSCREEN = 'False'; SCREEN_RESOLUTION_WIDTH = '1280'; SCREEN_RESOLUTION_HEIGHT = '720'
    SIMULATE_IN_BACKGROUND = 'True'; FRAMERATE_LIMIT = '60' }
$config = Join-Path $Output 'settings.cfg'
$text = if (Test-Path -LiteralPath $config) { [IO.File]::ReadAllText($config) } else { '' }
foreach ($key in $wanted.Keys) {
    $line = "$key = $($wanted[$key])"
    $pattern = "(?m)^$key = [^\r\n]*"
    if ($text -match $pattern) { $text = $text -replace $pattern, $line } else { $text = $text.TrimEnd() + "`r`n$line`r`n" }
}
[IO.File]::WriteAllText($config, $text.TrimStart())
"Lab game ready: $Output"
