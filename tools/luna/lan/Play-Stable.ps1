#requires -Version 7.0
# Use the pair already prepared by the host. Never select by timestamp.
[CmdletBinding(DefaultParameterSetName='Play')]
param([Parameter(Mandatory)][string]$Lab,
      [Parameter(ParameterSetName='Stage')][switch]$PrepareOnly,
      [Parameter(ParameterSetName='Check')][switch]$Check)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$version='0.1.2'
$revision='f69431d'
$base=Join-Path (Resolve-Path -LiteralPath $Lab).ProviderPath "NSP-Sandbox-$version"
$homeA=Join-Path $base 'Anfitriao'
$meta=Get-Content -LiteralPath "$homeA\Partida.json" -Raw -Encoding UTF8 | ConvertFrom-Json
if ($meta.Player -cne 'PilotoA' -or $meta.Revision -cne $revision) {
    throw 'O anfitrião diverge da versão padrão 0.1.2. Preserve a pasta e confira a revisão.'
}
$zip=Join-Path $base "NSP-Convidado-$version.zip"
if (Test-Path -LiteralPath $zip -PathType Leaf) {
    $archive=[IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $entry=$archive.GetEntry('Partida.json')
        if (!$entry -or $entry.Length -gt 8192) { throw 'Pacote de convidado inválido.' }
        $reader=[IO.StreamReader]::new($entry.Open())
        try { $other=$reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ($other.Player -cne 'PilotoB' -or $other.Revision -cne $revision -or $other.Profile -cne $meta.Profile) {
            throw 'A revisão ou o perfil do convidado não corresponde ao anfitrião.'
        }
    } finally { $archive.Dispose() }
    Write-Host "Pacote privado de PilotoB em $zip"
    $prompt=Join-Path $base "Prompt-PilotoB-$version.txt"
    if (Test-Path -LiteralPath $prompt) { Write-Host "Prompt em $prompt" }
} else {
    Write-Warning 'O ZIP de PilotoB está ausente. Confira a versão no segundo PC.'
}
$opts=@{}
if ($PrepareOnly) { $opts.PrepareOnly=$true }
if ($Check) { $opts.Check=$true }
& "$homeA\Jogar-NSP.ps1" @opts
