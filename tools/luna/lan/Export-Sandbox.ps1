#requires -Version 7.2
# Export a fresh, private pair. Do not use a played profile as an overlay.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Lab,
      [Parameter(Mandatory)][string]$Pair,
      [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{7,12}$')][string]$Revision,
      [string]$Source,[string]$Cache,[switch]$PreparedBase,[string]$FmrsSource)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$Lab=(Resolve-Path -LiteralPath $Lab).ProviderPath
$Pair=(Resolve-Path -LiteralPath $Pair).ProviderPath
$version='0.2.0-dev'
$root=Join-Path $Lab "NSP-Sandbox-$version"
$hostDir="$root\Anfitriao"
$guestDir="$root\Convidado"
$game="$hostDir\Jogo"
$zip="$root\NSP-Convidado-$version.zip"
if (!(Test-Path "$Lab\kit\runtime\dotnet.exe") -or (Test-Path "$Pair\Host\NspSaves") -or
    @(Get-ChildItem -LiteralPath "$Pair\Host\Universe" -Force).Count) {throw 'Use um servidor novo no laboratório.'}
foreach($path in $root,$hostDir,$game,"$game\GameData",$guestDir,"$hostDir\Host",$zip) {
    if ((Test-Path -LiteralPath $path) -and (Get-Item -Force -LiteralPath $path).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw 'O diretório do Sandbox precisa ser uma cópia física.'
    }
}
if (Test-Path $root) {
    if (!$PreparedBase -or @(Get-ChildItem -LiteralPath $root -Force|Where-Object Name -ne 'Anfitriao').Count -or
        @(Get-ChildItem -LiteralPath $hostDir -Force|Where-Object Name -ne 'Jogo').Count) {
        throw 'Destino ocupado. Conserve a sessão existente.'
    }
}
foreach($name in 'PilotoA','PilotoB') {
    $data="$Pair\$name\GameData\LunaMultiplayer\Data"
    $info=([xml][IO.File]::ReadAllText("$data\settings.xml")).DocumentElement
    if ($info.PlayerName -cne $name -or $info.DisclaimerAccepted -cne 'false' -or
        @(Get-ChildItem -LiteralPath $data -Force|Where-Object Name -notin 'settings.xml','nsp-host.txt').Count) {
        throw 'O cliente precisa ser um perfil novo.'
    }
}
if ($PreparedBase) {
    if (!(Test-Path "$game\KSP_x64.exe") -or !(Test-Path "$game\GameData\Retooled") -or
        !(Test-Path "$game\GameData\Squad") -or (Test-Path "$game\KSP.log") -or
        @(Get-ChildItem -LiteralPath "$game\GameData" -Force|Where-Object Name -notin 'Squad','Retooled').Count -or
        @(Get-ChildItem -LiteralPath "$game\saves" -Force|Where-Object Name -notin 'scenarios','training').Count) {
        throw 'Use só uma base isolada e sem partidas.'
    }
    foreach ($mod in '000_Harmony','LunaMultiplayer') {
        Copy-Item -LiteralPath "$Pair\PilotoA\GameData\$mod" -Destination "$game\GameData" -Recurse
    }
} else {
    if (!$Source) {throw 'Indique a instalação original com -Source.'}
    [void][IO.Directory]::CreateDirectory($hostDir)
    $setup=@{Source=$Source; Output=$game; Overlay="$Pair\PilotoA"}
    if ($Cache) { $setup.Cache=$Cache } else { $setup.Download=$true }
    & "$PSScriptRoot\New-SandboxGame.ps1" @setup | Out-Host
}
Copy-Item -LiteralPath "$Pair\Host" -Destination "$hostDir\Host" -Recurse
[void][IO.Directory]::CreateDirectory("$guestDir\GameData")
foreach ($mod in '000_Harmony','LunaMultiplayer') {
    Copy-Item -LiteralPath "$Pair\PilotoB\GameData\$mod" -Destination "$guestDir\GameData" -Recurse
}
if ($FmrsSource) { & "$PSScriptRoot\Copy-FmrsLab.ps1" -FmrsSource $FmrsSource -Game $game }
$digest=& "$PSScriptRoot\Get-RadminProfile.ps1" -Game $game
[IO.File]::WriteAllText("$hostDir\Host\Sandbox.profile",$digest,[Text.Encoding]::ASCII)
foreach ($folder in $hostDir,$guestDir) {
    $pilot=if ($folder -eq $hostDir) {'PilotoA'} else {'PilotoB'}
    $info=[ordered]@{Player=$pilot;Revision=$Revision;Profile=$digest}
    if ($folder -eq $hostDir) {
        $info.HostFiles=[ordered]@{}
        foreach ($file in 'Server.dll','Nsp.Checkpoint.dll','Plugins\Nsp.Clock.dll') {
            $info.HostFiles[$file]=(Get-FileHash -LiteralPath "$hostDir\Host\$file").Hash
        }
    }
    if ($FmrsSource) {
        $info.Fmrs=$true
        Copy-Item -LiteralPath "$PSScriptRoot\Copy-FmrsLab.ps1" -Destination $folder
    }
    $info|ConvertTo-Json|Set-Content -LiteralPath "$folder\Partida.json" -Encoding utf8BOM
    foreach ($file in 'LICENSE-Luna.txt','LMP Readme.txt') {
        Copy-Item -LiteralPath "$Pair\$pilot\$file" -Destination $folder
    }
    foreach ($file in 'Jogar-NSP.ps1','Get-RadminProfile.ps1','New-SandboxGame.ps1') {
        $code=[IO.File]::ReadAllText("$PSScriptRoot\$file")
        [IO.File]::WriteAllText("$folder\$file",$code,[Text.UTF8Encoding]::new($true))
    }
    $notes=@"
Next Space Program $version • $pilot • revisão $Revision

Este pacote contém o endereço do anfitrião. Guarde em privado.
Use uma pasta nova e o PowerShell 7. Cada jogador precisa do próprio KSP.
O anfitrião inicia o Sandbox com .\Jogar-NSP.ps1 e deixa o console aberto.
O convidado extrai o ZIP em outra pasta e executa .\Jogar-NSP.ps1 -PrepareOnly.
O programa cria uma cópia independente do KSP limpo da Steam e prepara o Retooled.
Se preciso, use -Source com a pasta do KSP limpo em português. O aviso do Luna é individual.
Com os dois no Radmin, o convidado executa .\Jogar-NSP.ps1 depois que o anfitrião entrar.
Não use o servidor ou a instalação da rodada anterior.

Ao entrar no VAB ou SPH, escolha Hangar compartilhado ou Hangar individual.
No compartilhado, Novo e Abrir trocam o projeto de todos. No individual, as edições são locais.
Para trocar de modo, saia e volte ao hangar. Salve sua nave individual antes de sair.
Os cursores e peças que os colegas estão movendo aparecem só no compartilhado.
Solte a peça e espere a mesma revisão r nos dois PCs. Refaça edições recusadas por conflito.
Uma atualização pode limpar Desfazer e redefinir a tripulação. Confira os assentos antes do lançamento.
No painel NSP, ambos podem usar −, 1× e + para controlar o tempo, inclusive como espectadores.
No editor, os mesmos botões ficam na barra inferior.
No mapa, o piloto edita os nós. O espectador vê as projeções e mantém seu próprio alvo.
Após a separação, use os atalhos de próxima nave e nave anterior do KSP.

Só PilotoA usa F5 e F9. Deixem os editores, mantenham 1× e esperem a confirmação de F5.
Segurar F9 por dois segundos faz todos perderem o progresso posterior ao F5.
O console reinicia o servidor. Os clientes voltam ao menu e tentam entrar automaticamente.
Se necessário, use o destino Next Space Program salvo no Luna. Retomem as naves pelo rastreamento.
F9 recupera o projeto compartilhado e as manobras junto com o universo. Cópias salvas manualmente ficam em cada PC.
Para encerrar, ambos saem do jogo. Depois o anfitrião usa Ctrl+C no console e espera a gravação.
"@
    if ($FmrsSource) {
        $notes+="`nT11 experimental • O convidado precisa indicar -FmrsSource com o próprio GameData de origem ao executar -PrepareOnly. Os mods do FMRS ficam fora do ZIP. Só o host sozinho usa o FMRS. Aguarde o aviso antes de entrar."
    }
    Set-Content -LiteralPath "$folder\LEIA-ME.txt" -Value $notes -Encoding utf8BOM
}
& "$hostDir\Jogar-NSP.ps1" -PrepareOnly
[IO.Compression.ZipFile]::CreateFromDirectory($guestDir,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
Get-FileHash -LiteralPath $zip
