#requires -Version 5.1
# Copia apenas componentes do jogo base. Nunca modifica o jogo de origem.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$Overlay,
    [string]$Cache,
    [switch]$Download
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$sourceRoot=(Get-Item -LiteralPath $Source -Force).FullName.TrimEnd('\')
$target=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output).TrimEnd('\')
$overlayRoot=(Get-Item -LiteralPath $Overlay).FullName
if ((Test-Path -LiteralPath $target) -or ($target+'\').StartsWith($sourceRoot+'\',[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Escolha uma pasta nova fora do jogo de origem.'
}
if (!(Test-Path -LiteralPath "$overlayRoot\GameData\LunaMultiplayer\Plugins\LmpClient.dll") -or
    !(Test-Path -LiteralPath "$overlayRoot\GameData\000_Harmony\0Harmony.dll")) { throw 'Cliente NSP incompleto.' }
$build=[IO.File]::ReadAllText("$sourceRoot\buildID64.txt")
$stock=$build -match '(?m)^build id = 0?3190\s*$'
if (!$stock -and ($build -notmatch '(?m)^build id = 11134\s*$' -or $build -notmatch 'retooled-version = 1\.13\.0')) {
    throw 'Use o KSP 1.12.5 (3190) original ou Retooled 1.13.0 (11134).'
}
if (!(Test-Path -LiteralPath "$sourceRoot\KSP_x64.exe" -PathType Leaf)) { throw 'Falta KSP_x64.exe.' }
$allowed=@('Squad','SquadExpansion','Retooled')
if (Get-ChildItem -LiteralPath "$sourceRoot\GameData" -Force | Where-Object { $_.Name -notin $allowed }) {
    throw 'A origem tem mods ou arquivos extras em GameData. Indique uma instalação limpa, sem modificar a existente.'
}
$stage=Join-Path (Split-Path -Parent $target) ('preparo-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
function Copy-NspTree([string]$From,[string]$To) {
    $inputItem=Get-Item -LiteralPath $From -Force
    if ($inputItem.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Origem contém link.' }
    if ($inputItem.PSIsContainer) {
        if (Get-ChildItem -LiteralPath $From -Recurse -Force -Attributes ReparsePoint | Select-Object -First 1) {
            throw 'Diretório contém links. Use uma instalação física limpa.'
        }
    }
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $To))
    Copy-Item -LiteralPath $From -Destination $To -Recurse -Force
}
function Get-NspDependency([string]$Name,[string]$Uri,[string]$Digest) {
    $file=Join-Path $Cache $Name
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) {
        if (!$Download) { throw "Falta $Name no cache local." }
        [void][IO.Directory]::CreateDirectory($Cache)
        $partial=$file+'.'+[guid]::NewGuid().ToString('N')+'.part'
        Write-Host "Baixando $Name para montar a cópia de teste."
        $ProgressPreference='SilentlyContinue'
        [Net.ServicePointManager]::SecurityProtocol=[Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        Invoke-WebRequest -UseBasicParsing -Uri $Uri -OutFile $partial
        if ((Get-FileHash -LiteralPath $partial -Algorithm SHA256).Hash -ne $Digest) { throw "Download divergente de $Name." }
        [IO.File]::Move($partial,$file)
    }
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $Digest) { throw "Versão divergente de $Name." }
    return $file
}
if ($stock) {
    if (!$Cache) { $Cache=Join-Path (Split-Path -Parent $target) 'Instaladores' }
    $patch=Get-NspDependency 'retooled-windows.rtpatch' 'https://github.com/KSP1Retooled/retooled/releases/download/1.13.0/retooled-windows.rtpatch' 'BE9DCCE3AD0333E3F1AA51F10324005B716A4F68CF8C2E415CEBE3183B6EB4B6'
    $cli=Get-NspDependency 'KSP1Retooled.Patch.Cli.1.0.1.nupkg' 'https://api.nuget.org/v3-flatcontainer/ksp1retooled.patch.cli/1.0.1/ksp1retooled.patch.cli.1.0.1.nupkg' '0CC2B2D304EC1254DA2F1CB1AFA843C505C9AEF5689B4A5BC73489896C2027F7'
    $runtime=Get-NspDependency 'runtime.zip' 'https://builds.dotnet.microsoft.com/dotnet/Runtime/11.0.1/dotnet-runtime-11.0.1-win-x64.zip' 'BFE4E37C36EC692183FA8E7A3D5FA623B644F46182A823FC6744C1F8BBE6F91B'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($cli,"$stage\cli")
    [IO.Compression.ZipFile]::ExtractToDirectory($runtime,"$stage\runtime")
}
Write-Host 'Criando uma cópia física independente do KSP base.'
$work=Join-Path $stage 'KSP'
$components=@('KSP_x64.exe','KSP_x64_Data','MonoBleedingEdge','UnityCrashHandler64.exe','UnityPlayer.dll',
    'Physics.cfg','buildID.txt','buildID64.txt','LegalNotice.txt','GameData\Squad','Resources','Internals','Parts',
    'sounds','Ships\VAB','Ships\SPH','saves\scenarios','saves\training','SteamDep.txt','readme.txt')
if (!$stock) { $components+=@('D3D12','Licenses','dstorage.dll','dstoragecore.dll','GameData\Retooled') }
foreach ($file in $components) {
    if (Test-Path -LiteralPath "$sourceRoot\$file") { Copy-NspTree "$sourceRoot\$file" "$work\$file" }
}
foreach ($dir in 'saves','Ships','Missions','Plugins','Screenshots','UserLoadingScreens','thumbs') {
    [void][IO.Directory]::CreateDirectory("$work\$dir")
}
if ($stock) {
    Write-Host 'Aplicando o Retooled somente na cópia temporária.'
    & "$stage\runtime\dotnet.exe" "$stage\cli\tools\net11.0\any\retooled-patch.dll" apply --install $work --patch $patch --in-place
    if ($LASTEXITCODE) {throw 'O Retooled não conseguiu preparar a nova cópia. A origem permanece intacta.'}
}
if ([IO.File]::ReadAllText("$work\buildID64.txt") -notmatch '(?m)^build id = 11134\s*$') {throw 'Build diferente de 11134.'}
# Match the language of the source without importing personal settings.
if (!(Test-Path -LiteralPath "$work\settings.cfg") -and
    (Test-Path -LiteralPath "$work\GameData\Squad\Localization\dictionary.cfg")) {
    $lines=Get-Content -LiteralPath "$work\GameData\Squad\Localization\dictionary.cfg" -TotalCount 8
    foreach ($line in $lines) {
        if ($line -match '^\s*([a-z]{2}-[a-z]{2})\s*$') {
            [IO.File]::WriteAllText("$work\settings.cfg","LANGUAGE = $($Matches[1])"+[Environment]::NewLine)
            break
        }
    }
}
foreach ($mod in '000_Harmony','LunaMultiplayer') { Copy-NspTree "$overlayRoot\GameData\$mod" "$work\GameData\$mod" }
if (Test-Path -LiteralPath "$work\GameData\SquadExpansion") {throw 'Foram encontradas expansões extras.'}
[IO.Directory]::Move($work,$target)
Write-Output $target
