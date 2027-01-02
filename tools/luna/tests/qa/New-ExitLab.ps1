#requires -Version 7.0
# Build the disposable loopback host and the synthetic clients in a new folder.
# Nothing is started and no game file is touched. -OldTime also builds a host
# with another revision of tools/luna/time as the negative control.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ServerRelease,
    [Parameter(Mandatory)][string]$Runtime,
    [Parameter(Mandatory,ParameterSetName='Source')][string]$CecilSource,
    [Parameter(Mandatory,ParameterSetName='Binary')][string]$CecilPath,
    [Parameter(Mandatory)][string]$Compiler,
    [Parameter(Mandatory)][string]$Output,
    [string]$OldTime
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$luna = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$ServerRelease = (Resolve-Path -LiteralPath $ServerRelease).Path
$Runtime = (Resolve-Path -LiteralPath $Runtime).Path
if ($CecilSource) { $CecilSource = (Resolve-Path -LiteralPath $CecilSource).Path }
$Compiler = (Resolve-Path -LiteralPath $Compiler).Path
if (Test-Path -LiteralPath $Output) { throw 'Choose a new output folder' }
$Output = (New-Item -ItemType Directory -Path $Output).FullName

# Cecil and the edited assemblies stay loaded, so each step gets its own process.
function Invoke-Step([string]$Name, [string]$Text, [hashtable]$Values) {
    $file = Join-Path $Output "$Name.ps1"
    Set-Content -LiteralPath $file -Value ("param([hashtable]`$v)`n`$ErrorActionPreference='Stop'`n" + $Text) -Encoding utf8
    $given = ($Values.Keys | ForEach-Object { "$_='" + ("$($Values[$_])" -replace "'","''") + "'" }) -join ';'
    & (Get-Process -Id $PID).Path -NoProfile -ExecutionPolicy RemoteSigned -Command "& '$($file -replace "'","''")' @{$given}"
    if ($LASTEXITCODE) { throw "Step $Name failed" }
}
function Assert-Hash([string]$File, [string]$Expected) {
    $got = (Get-FileHash -LiteralPath $File -Algorithm SHA256).Hash
    if ($got -ne $Expected) { throw "Unexpected $(Split-Path -Leaf $File): $got" }
    "$(Split-Path -Leaf $File) $($got.Substring(0,8)) matches the pinned build"
}

# Retooled ships the required Cecil. The stock game may need a separate build.
if ($CecilPath) {
    $cecil = (Resolve-Path -LiteralPath $CecilPath).Path
    if ([Reflection.AssemblyName]::GetAssemblyName($cecil).Version -ne [version]'0.11.5.0') { throw 'Expected Mono.Cecil 0.11.5' }
} else {
$cecil = Join-Path $Output 'Mono.Cecil.dll'
Invoke-Step 'cecil' @'
$files = @(Join-Path $v.Source 'ProjectInfo.cs')
foreach ($d in 'Mono','Mono.Cecil','Mono.Cecil.Cil','Mono.Cecil.Metadata','Mono.Cecil.PE','Mono.Collections.Generic','Mono.Security.Cryptography') {
    $files += (Get-ChildItem -LiteralPath (Join-Path $v.Source $d) -Filter *.cs -File).FullName
}
Add-Type -Path $files -OutputAssembly $v.Out -OutputType Library -IgnoreWarnings -WarningAction SilentlyContinue -CompilerOptions '/define:NET_CORE','/nowarn:SYSLIB0017,SYSLIB0011,SYSLIB0021,SYSLIB0023,SYSLIB0037,SYSLIB0050,SYSLIB0051,0618'
# Add-Type gives the library a random name. Only its version matters to the scripts.
if ([Reflection.AssemblyName]::GetAssemblyName($v.Out).Version -ne [version]'0.11.5.0') { throw 'Unexpected Cecil version' }
'@ @{ Source = $CecilSource; Out = $cecil }
}

$config = (New-Item -ItemType Directory -Path (Join-Path $Output 'config')).FullName
$settings = [ordered]@{
    Connection = [ordered]@{ ListenAddress = '127.0.0.1'; Port = 8800; HearbeatMsInterval = 500; ConnectionMsTimeout = 5000
        Upnp = 'false'; UpnpMsTimeout = 5000; MaximumTransmissionUnit = 1408; AutoExpandMtu = 'false' }
    MasterServer = [ordered]@{ RegisterWithMasterServer = 'false'; MasterServerRegistrationMsInterval = 5000 }
    Debug = [ordered]@{ CustomMasterServer = '127.0.0.1:18880' }
    Website = [ordered]@{ EnableWebsite = 'false'; ListenAddress = '127.0.0.1' }
    # No bubble: the ship burns on the pad and has to stay visible to the partner.
    General = [ordered]@{ ServerName = 'NSP QA'; Description = 'Laboratorio local'; AutoDekessler = 0; ModControl = 'false'; MaxPlayers = 4
        GameMode = 'Sandbox'; NumberOfAsteroids = 0; NumberOfComets = 0; TerrainQuality = 'Ignore'; SafetyBubbleDistance = 0 }
}
foreach ($name in $settings.Keys) {
    $xml = "<?xml version=`"1.0`" encoding=`"utf-8`"?>`n<${name}SettingsDefinition>`n"
    foreach ($key in $settings[$name].Keys) { $xml += "  <$key>$($settings[$name][$key])</$key>`n" }
    [IO.File]::WriteAllText((Join-Path $config "${name}Settings.xml"), $xml + "</${name}SettingsDefinition>`n")
}

$hostPath = Join-Path $Output 'host'
Invoke-Step 'host' '& $v.Script -Source $v.Source -Output $v.Out -Config $v.Config -Checkpoint $v.Checkpoint -Runtime $v.Runtime -Cecil $v.Cecil -Compiler $v.Compiler' @{
    Script = Join-Path $luna 'lab/New-LabHost.ps1'; Source = $ServerRelease; Out = $hostPath; Config = $config
    Checkpoint = Join-Path $luna 'lab/VesselCheckpoint.cs'; Runtime = $Runtime; Cecil = $cecil; Compiler = $Compiler }
$server = Join-Path $hostPath 'Server.dll'
Assert-Hash $server '398292B2FBCAC8D4952245FB0486B762B90AAFE38285B00F1AB196C09BAF6152'
$ordered = Join-Path $Output 'Server-ordered.dll'
Invoke-Step 'ordered' '. $v.Script; $null = Add-OrderedWriters $v.Source $v.Out $v.Cecil' @{
    Script = Join-Path $luna 'lab/Add-OrderedWriters.ps1'; Source = $server; Out = $ordered; Cecil = $cecil }
Assert-Hash $ordered '79C7236984FA4A74875CA57AF4133C3D9B15C056D3F2B98CC3E817197AFC9189'
Move-Item -LiteralPath $ordered -Destination $server -Force

$old = Join-Path $Output 'host-old'
$builds = [ordered]@{ $hostPath = Join-Path $luna 'time' }
if ($OldTime) {
    Copy-Item -LiteralPath $hostPath -Destination $old -Recurse
    $builds[$old] = (Resolve-Path -LiteralPath $OldTime).Path
}
foreach ($target in @($builds.Keys)) {
    Invoke-Step 'plugin' '$null = & $v.Script -ServerPath $v.Server -Runtime $v.Runtime -OrderedExit -Compiler $v.Compiler' @{
        Script = Join-Path $builds[$target] 'Build-ClockHost.ps1'; Server = $target; Runtime = $Runtime; Compiler = $Compiler }
}

# The synthetic clients run on the host's own message and transport classes.
$clients = (New-Item -ItemType Directory -Path (Join-Path $Output 'clients')).FullName
Get-ChildItem -LiteralPath $hostPath -File -Filter '*.dll' | Copy-Item -Destination $clients
Copy-Item -LiteralPath (Join-Path $hostPath 'Server.runtimeconfig.json') -Destination (Join-Path $clients 'LoopbackExit.runtimeconfig.json')
$framework = Join-Path $Runtime 'shared/Microsoft.NETCore.App/6.0.36'
$lines = @('/target:exe','/nologo','/nostdlib+','/langversion:latest','/nowarn:0436,1701')
$lines += foreach ($file in Get-ChildItem -LiteralPath $framework -Filter '*.dll' -File) {
    try { $null = [Reflection.AssemblyName]::GetAssemblyName($file.FullName); "/r:`"$($file.FullName)`"" } catch [BadImageFormatException] { continue }
}
$lines += foreach ($name in 'Server.dll','Lidgren.Core.dll','LunaConfigNode.dll') { "/r:`"$(Join-Path $clients $name)`"" }
$lines += "/out:`"$(Join-Path $clients 'LoopbackExit.dll')`""
$lines += foreach ($name in 'time/Wire.cs','time/FlightWire.cs','tests/qa/LoopbackExit.cs') { "`"$(Join-Path $luna $name)`"" }
$response = Join-Path $Output 'clients.rsp'
Set-Content -LiteralPath $response -Value $lines -Encoding utf8BOM
& $Compiler "@$response"
if ($LASTEXITCODE) { throw 'Synthetic client build failed' }
"Lab host ready: $hostPath"
