#requires -Version 7.2
# T11. Build a private, loopback-only pair from clean local sources. This
# doesn't install into any game, accept a disclaimer, open a port or launch KSP.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ServerSource,
    [Parameter(Mandatory)][string]$Config,
    [Parameter(Mandatory)][string]$Runtime,
    [Parameter(Mandatory)][string]$Cecil,
    [Parameter(Mandatory)][string]$LunaSource,
    [Parameter(Mandatory)][string]$StockManaged,
    [Parameter(Mandatory)][string]$ReleaseData,
    [Parameter(Mandatory)][string]$Output,
    [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
$ErrorActionPreference='Stop'
$luna=(Resolve-Path "$PSScriptRoot\..\..").ProviderPath
. "$luna\lan\HostProfile.ps1"
$Output=Get-NspHostDestination $Output @($ServerSource,$Config,$Runtime,$LunaSource,$StockManaged,$ReleaseData)
Assert-NspRadminConfig -Config $Config
[void][IO.Directory]::CreateDirectory($Output)
$server=Join-Path $Output 'Server'
$client=Join-Path $Output 'Build'
$guard=Get-Content -Raw -LiteralPath "$luna\lan\RadminGuard.cs"
$anchor='string address = SelectAddress(Interfaces());'
if (!$guard.Contains($anchor)) {throw 'Confira o seletor de interface do servidor.'}
$guard=$guard.Replace($anchor,'string address = "127.0.0.1";')
$cp=Join-Path $Output 'Loopback.cs'
@((Get-Content -Raw -LiteralPath "$luna\lab\VesselCheckpoint.cs"),$guard,
  (Get-Content -Raw -LiteralPath "$luna\lan\FleetSync.cs")) | Set-Content -LiteralPath $cp -Encoding utf8BOM
$null=& "$luna\lab\New-LabHost.ps1" -Source $ServerSource -Output $server -Config $Config -Checkpoint $cp -Runtime $Runtime -Cecil $Cecil -Compiler $Compiler -GlobalSave
. "$luna\lab\Add-OrderedWriters.ps1"
$ordered=Join-Path $Output 'Ordered.dll'
$null=Add-OrderedWriters "$server\Server.dll" $ordered $Cecil
Add-NspRadminGuard $ordered "$server\Nsp.Checkpoint.dll" "$server\Server.dll"
$null=& "$luna\time\Build-ClockHost.ps1" -ServerPath $server -Runtime $Runtime -OrderedExit -GlobalSave -Compiler $Compiler
$general=Read-NspSettings "$server\Config" 'General'
$general.DocumentElement.MaxPlayers='5'
$general.DocumentElement.MaxVesselParts='65536'
[IO.File]::WriteAllText("$server\Config\GeneralSettings.xml",$general.OuterXml)
Assert-NspRadminConfig -Config "$server\Config"

$null=& "$luna\Build-Client.ps1" -LunaSource $LunaSource -StockManaged $StockManaged -ReleaseData $ReleaseData -Output $client -Radmin -Compiler $Compiler
$lan=[IO.File]::ReadAllText("$luna\lan\LanTarget.cs")
$anchor='return b[0] == 26 && (b[1] | b[2] | b[3]) != 0 && (b[1] & b[2] & b[3]) != 255;'
if (!$lan.Contains($anchor)) {throw 'Confira a validação do destino do cliente.'}
$lan=$lan.Replace($anchor,'return ip.Equals(IPAddress.Loopback);')
$lan=$lan.Replace('return Parse(global::Nsp.Lan.RadminGuard.SelectAddress(nics));','return IPAddress.Loopback;')
if($lan.Contains('SelectAddress(')){throw 'Confira o seletor local do cliente.'}
[IO.File]::WriteAllText("$Output\LanTarget.cs",$lan)
$rsp=[IO.File]::ReadAllText("$client\build.rsp").Replace("$client\LmpClient.dll","$Output\LmpClient.dll").Replace("$luna\lan\LanTarget.cs","$Output\LanTarget.cs")
if (!$rsp.Contains("$Output\LanTarget.cs") -or !$rsp.Contains("$Output\LmpClient.dll")){ throw 'Confira a lista de fontes.' }
$rsp | Set-Content -LiteralPath "$Output\loop.rsp" -Encoding utf8BOM
& $Compiler "@$Output\loop.rsp"
if ($LASTEXITCODE) {throw 'Falha ao compilar cliente local.'}
$probe=& "$PSScriptRoot\Build-FlightProbe.ps1" -Connected -StockManaged $StockManaged -HarmonyDll "$ReleaseData\000_Harmony\0Harmony.dll" -Output $Output -Compiler $Compiler
[pscustomobject]@{Server=$server;Client="$Output\LmpClient.dll";Probe=$probe}
