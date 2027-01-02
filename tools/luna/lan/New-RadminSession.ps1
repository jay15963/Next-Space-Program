#requires -Version 7.2
# Starting from clean dependencies only, prepare a server and two client overlays.
# No automatic launch, VPN modification, disclaimer acceptance or delivery.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Lab,
    [Parameter(Mandatory)][string]$Output,
    [string]$Compiler = (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\HostProfile.ps1"
$Lab = (Resolve-Path -LiteralPath $Lab).Path
$server = "$Lab\Server\LMPServer"
$runtime = "$Lab\kit\runtime"
$cecil = "$Lab\KSP-113\KSP_x64_Data\Managed\Mono.Cecil.dll"
$client = @{
    LunaSource = "$Lab\Luna"
    StockManaged = "$Lab\KSP-112\KSP_x64_Data\Managed"
    ClientZip = "$Lab\LunaMultiplayer-Client-Release.zip"
    HostAddress = Get-NspRadminAddress
    Compiler = $Compiler
}
$path = Get-NspHostDestination $Output @($server,$runtime,$client.LunaSource,$client.StockManaged)
$stage = Join-Path (Split-Path -Parent $path) ('nsp-pair-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $stage
try {
    $null = & "$PSScriptRoot\New-RadminConfig.ps1" -Output "$stage\Base"
    $null = & "$PSScriptRoot\New-RadminHost.ps1" -Source $server -Runtime $runtime -Cecil $cecil -Compiler $Compiler -Config "$stage\Base" -Output "$stage\Host"
    $hashes = foreach ($name in 'PilotoA','PilotoB') {
        $null = & "$PSScriptRoot\New-RadminClient.ps1" @client -PlayerName $name -Output "$stage\$name"
        $folder = "$stage\$name\GameData\LunaMultiplayer"
        $pin = [IO.File]::ReadAllText("$folder\Data\nsp-host.txt")
        $xml = ([xml][IO.File]::ReadAllText("$folder\Data\settings.xml")).DocumentElement
        if ($pin -cne $client.HostAddress -or $xml.Servers.ServerEntry.Address -cne $pin -or
            $xml.Servers.ServerEntry.Port -ne '8800' -or $xml.PlayerName -cne $name -or
            $xml.DisclaimerAccepted -cne 'false') { throw 'Perfil do piloto inválido.' }
        (Get-FileHash -LiteralPath "$folder\Plugins\LmpClient.dll").Hash
    }
    if ($hashes.Count -ne 2 -or $hashes[0] -cne $hashes[1]) { throw 'Clientes diferentes.' }
    Assert-NspRadminConfig -Config "$stage\Host\Config" -Address $client.HostAddress -Final
    [IO.Directory]::Move($stage, $path)
    'Prontos Host, PilotoA e PilotoB com clientes idênticos. Nada foi iniciado. Mantenha os pacotes privados.'
} catch {
    Write-Warning "Montagem incompleta em $stage. Não use essa cópia."
    throw
}
