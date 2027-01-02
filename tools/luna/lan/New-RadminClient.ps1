#requires -Version 7.0
# Produz um pacote local por jogador. Nunca instala no KSP ou aceita o aviso do Luna.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LunaSource,
    [Parameter(Mandatory)][string]$StockManaged,
    [Parameter(Mandatory)][string]$ClientZip,
    [Parameter(Mandatory)][string]$HostAddress,
    [Parameter(Mandatory)][string]$PlayerName,
    [Parameter(Mandatory)][string]$Output,
    [string]$Compiler
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# 26/8 só delimita o formato esperado. A rota pelo adaptador também deve ser
# verificada no PC que vai jogar, pois este pacote pode ser montado offline.
$address = $null
if (-not [Net.IPAddress]::TryParse($HostAddress, [ref]$address) -or
    -not $address.ToString().Equals($HostAddress) -or $HostAddress -cnotmatch '\A26\.[0-9]+\.[0-9]+\.[0-9]+\z' -or
    $HostAddress -in '26.0.0.0','26.255.255.255') {
    throw 'Informe o IPv4 canônico do host no Radmin VPN.'
}
if ($PlayerName -cnotmatch '\A[A-Za-z][A-Za-z0-9_-]{2,14}\z' -or
    $PlayerName -match '\A(Initial|Server|con|prn|aux|nul|com[1-9]|lpt[1-9])\z') {
    throw 'Use um apelido de teste não reservado, começando com uma letra, com 3 a 15 caracteres ASCII entre letras, números, hífen e sublinhado.'
}

# Manter endereços e arquivos de compilação fora do Git e do jogo.
if ($Output -notmatch '\A[A-Za-z]:[\\/]') { throw 'Use um caminho absoluto local para a saída.' }
$Output = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Output))
if (Test-Path -LiteralPath $Output) { throw 'Escolha uma pasta de saída nova.' }
$parent = [IO.Directory]::GetParent($Output)
if (-not $parent.Exists -or [IO.DriveInfo]::new($parent.Root.FullName).DriveType -eq 'Network') {
    throw 'A pasta pai da saída deve existir em um disco local.'
}
for ($dir = $parent; $dir; $dir = $dir.Parent) {
    if ($dir.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -or $dir.Name -in '.git','GameData' -or
        (Test-Path -LiteralPath (Join-Path $dir.FullName '.git')) -or
        (Test-Path -LiteralPath (Join-Path $dir.FullName 'KSP_x64.exe'))) {
        throw 'Use uma pasta externa ao jogo e a repositórios, sem junções ou links.'
    }
}

# O hash fixa a lista de arquivos e os caminhos. Extrair do mesmo fluxo verificado,
# sem consultar instalações existentes, backups, chaves ou perfis do laboratório.
$expectedHash = 'D944EC93DF1891DBC136D0D59B69BA9ADC8C215D1C0CBAA15B7742AD0BABB9C4'
$token = 'nsp-client-' + [guid]::NewGuid().ToString('N')
$scratch = New-Item -ItemType Directory -Path (Join-Path $parent.FullName $token)
try {
    $package = Join-Path $scratch.FullName 'package'
    $build = Join-Path $scratch.FullName 'build'
    $stream = [IO.File]::OpenRead((Resolve-Path -LiteralPath $ClientZip).Path)
    try {
        if ((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $expectedHash) {
            throw 'O ZIP não corresponde à distribuição oficial do cliente Luna 0.29.2.'
        }
        $stream.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read)
        try {
            foreach ($entry in $zip.Entries) {
                if (-not $entry.Name -or $entry.Name -in 'LmpClient.dll','HarmonyInstallChecker.pdb') { continue }
                $file = Join-Path $package $entry.FullName
                [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $file)
            }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }

    $options = @{
        LunaSource = $LunaSource
        StockManaged = $StockManaged
        ReleaseData = Join-Path $package 'GameData'
        Output = $build
        Radmin = $true
    }
    if ($Compiler) { $options.Compiler = $Compiler }
    & "$PSScriptRoot\..\Build-Client.ps1" @options | Out-Null
    $lmp = Join-Path $package 'GameData\LunaMultiplayer'
    Copy-Item -LiteralPath "$build\LmpClient.dll" -Destination "$lmp\Plugins\LmpClient.dll"
    Copy-Item -LiteralPath "$build\LICENSE-Luna.txt" -Destination $package

    # Formato de SettingStructure e ServerEntry do Luna 0.29.2. Os campos variáveis
    # já estão limitados a caracteres ASCII seguros para texto XML.
    $data = New-Item -ItemType Directory -Path (Join-Path $lmp 'Data')
    [IO.File]::WriteAllText((Join-Path $data.FullName 'nsp-host.txt'), $HostAddress)
    @"
<?xml version="1.0" encoding="utf-8"?>
<SettingStructure>
  <PlayerName>$PlayerName</PlayerName>
  <HearbeatMsInterval>500</HearbeatMsInterval>
  <DisclaimerAccepted>false</DisclaimerAccepted>
  <Servers>
    <ServerEntry>
      <Port>8800</Port>
      <Name>Next Space Program</Name>
      <Address>$HostAddress</Address>
      <Password />
    </ServerEntry>
  </Servers>
  <TimeoutSeconds>5</TimeoutSeconds>
</SettingStructure>
"@ | Set-Content -LiteralPath (Join-Path $data.FullName 'settings.xml') -Encoding utf8NoBOM

    # A saída só aparece após a compilação e a criação do perfil, sem sobrepor arquivos.
    [IO.Directory]::Move($package, $Output)
    Write-Output 'Cliente Radmin preparado. Mantenha o pacote privado e copie GameData apenas para uma cópia de teste limpa.'
} finally {
    if ($scratch.Parent.FullName -ceq $parent.FullName -and $scratch.Name -ceq $token) {
        Remove-Item -LiteralPath $scratch.FullName -Recurse -Force
    }
}
