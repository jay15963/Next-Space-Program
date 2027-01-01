#requires -Version 7.0
# T01. Somente arquivos sintéticos, sem iniciar o KSP ou acessar a rede.
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$profileScript = Join-Path $PSScriptRoot 'Get-RadminProfile.ps1'

function Assert-NspProfileRejected([string]$Folder, [string]$Digest, [string]$Reason) {
    try { & $profileScript -Game $Folder -Expected $Digest | Out-Null }
    catch {
        if ($_.Exception.Message -notlike $Reason) { throw }
        return
    }
    throw "O perfil foi aceito indevidamente em '$Reason'."
}

$tempRoot = Get-Item -LiteralPath ([IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()))
$token = 'nsp-profile-' + [guid]::NewGuid().ToString('N')
$temp = New-Item -ItemType Directory -Path (Join-Path $tempRoot.FullName $token)
try {
    $a = Join-Path $temp.FullName 'PC A'
    $b = Join-Path $temp.FullName 'PC B'
    $sources = [ordered]@{
        'KSP_x64_Data\Managed\Assembly-CSharp.dll' = 'jogo'
        'Physics.cfg' = 'gravidade'
        'GameData\000_Harmony\0Harmony.dll' = 'dependência'
        'GameData\LunaMultiplayer\Plugins\LmpClient.dll' = 'cliente'
        'GameData\Mod de teste\Data\Pecas.CFG' = 'peças'
    }
    foreach ($game in $a,$b) {
        $names = @($sources.Keys)
        if ($game -eq $b) { [array]::Reverse($names) }
        foreach ($name in $names) {
            $file = Join-Path $game $name
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
            [IO.File]::WriteAllText($file, $sources[$name])
        }
        $data = [IO.Directory]::CreateDirectory((Join-Path $game 'GameData\LunaMultiplayer\Data'))
        [IO.File]::WriteAllText((Join-Path $data.FullName 'privado.cfg'), [guid]::NewGuid().ToString())
    }
    $digest = & $profileScript -Game $a
    if ($digest -isnot [string] -or $digest -cnotmatch '\A[A-F0-9]{64}\z' -or
        (& $profileScript -Game $b -Expected $digest.ToLowerInvariant()) -cne $digest) {
        throw 'Cópias equivalentes produziram resultados diferentes.'
    }
    Assert-NspProfileRejected $b 'valor-inválido' 'O perfil esperado*'
    foreach ($name in $sources.Keys) {
        $file = Join-Path $b $name
        [IO.File]::AppendAllText($file, 'alterado')
        Assert-NspProfileRejected $b $digest 'Perfis diferentes*'
        [IO.File]::WriteAllText($file, $sources[$name])
    }
    if ((& $profileScript -Game $b) -cne $digest) { throw 'A restauração não recompôs o perfil.' }
    $extra = Join-Path $b 'GameData\Extra.cfg'
    [IO.File]::WriteAllText($extra, 'peças')
    Assert-NspProfileRejected $b $digest 'Perfis diferentes*'
    Assert-NspProfileRejected $temp.FullName $digest 'Perfil incompleto*'
    Write-Output 'OK T01 perfil. Ordem de criação e dados privados ignorados. Física, versão, DLLs e configurações divergentes detectadas.'
} finally {
    if ($temp.Parent.FullName -ceq $tempRoot.FullName -and $temp.Name -ceq $token) {
        Remove-Item -LiteralPath $temp.FullName -Recurse -Force
    }
}
