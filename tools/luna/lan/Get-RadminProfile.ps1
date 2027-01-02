#requires -Version 7.0
# T01. Execute nos dois PCs, com o jogo fechado. Não escreve ou carrega DLLs.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Game,
    [string]$Expected
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($PSBoundParameters.ContainsKey('Expected') -and $Expected -cnotmatch '\A[0-9A-Fa-f]{64}\z') {
    throw 'O perfil esperado deve conter exatamente 64 caracteres hexadecimais.'
}

try {
    $root = Get-Item -LiteralPath $Game -Force
    if ($root -isnot [IO.DirectoryInfo] -or $root.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw 'Raiz inválida.'
    }
    $files = [Collections.Generic.SortedDictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($name in 'KSP_x64_Data','KSP_x64_Data\Managed','GameData') {
        $dir = Get-Item -LiteralPath (Join-Path $root.FullName $name) -Force
        if ($dir -isnot [IO.DirectoryInfo] -or $dir.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
            throw 'Diretório inválido.'
        }
    }
    foreach ($name in 'KSP_x64_Data/Managed/Assembly-CSharp.dll','Physics.cfg') {
        $file = Get-Item -LiteralPath (Join-Path $root.FullName $name) -Force
        if ($file -isnot [IO.FileInfo] -or $file.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
            throw 'Arquivo obrigatório inválido.'
        }
        $files.Add($name.ToUpperInvariant(), $file.FullName)
    }

    # Não percorrer o perfil privado. Outros diretórios chamados Data continuam
    # na comparação. Recusar atalhos de diretório evita ler instalações externas.
    $pending = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $pending.Push([IO.DirectoryInfo]::new((Join-Path $root.FullName 'GameData')))
    while ($pending.Count) {
        foreach ($entry in $pending.Pop().EnumerateFileSystemInfos()) {
            $key = [IO.Path]::GetRelativePath($root.FullName, $entry.FullName).Replace('\','/').ToUpperInvariant()
            if ($key -ceq 'GAMEDATA/LUNAMULTIPLAYER/DATA') { continue }
            if ($entry.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Link inesperado.' }
            # Local, generated toolbar preferences. The plugin DLLs and all
            # gameplay patches still participate in the experimental profile.
            if ($key -cin 'GAMEDATA/000_CLICKTHROUGHBLOCKER/PLUGINDATA/POPUPSHOWN.CFG',
                           'GAMEDATA/001_TOOLBARCONTROL/PLUGINDATA/TOOLBARCONTROL.CFG' -and
                $entry -is [IO.FileInfo] -and (Test-Path -LiteralPath "$Game\GameData\FMRS\Plugins\FMRSContinued.dll")) { continue }
            if ($entry -is [IO.DirectoryInfo]) {
                $pending.Push($entry)
            } elseif ($entry.Extension -in '.dll','.cfg') {
                $files.Add($key, $entry.FullName)
            }
        }
    }

    foreach ($required in 'GAMEDATA/LUNAMULTIPLAYER/PLUGINS/LMPCLIENT.DLL','GAMEDATA/000_HARMONY/0HARMONY.DLL') {
        if (!$files.ContainsKey($required)) { throw 'Cliente incompleto.' }
    }
    # Formato v1. Caminho relativo em maiúsculas, NUL, SHA256 do conteúdo
    # em hexadecimal maiúsculo e LF. Ordenar ordinalmente, fora da cultura do PC.
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $manifest = [Text.StringBuilder]::new()
        [void]$manifest.Append('NSP-T01-v1').Append([char]10)
        foreach ($item in $files.GetEnumerator()) {
            $stream = [IO.File]::OpenRead($item.Value)
            try { $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
            finally { $stream.Dispose() }
            [void]$manifest.Append($item.Key).Append([char]0).Append($hash).Append([char]10)
        }
        $bytes = [Text.Encoding]::UTF8.GetBytes($manifest.ToString())
        $digest = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','')
    } finally { $sha.Dispose() }
} catch {
    throw 'Perfil incompleto. Verifique Assembly-CSharp.dll, Physics.cfg e GameData da cópia local, permissões de leitura e links.'
}
if ($Expected -and $digest -ine $Expected) {
    throw 'Perfis diferentes. Não conecte antes de alinhar a versão do jogo, a física e os mods.'
}
Write-Output $digest
