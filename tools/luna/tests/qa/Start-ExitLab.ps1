#requires -Version 7.0
# Guided check of "leave during the pause and come back" with one real game.
# The partner that drops is the synthetic client, so one PC and one KSP are
# enough. -Command replaces the game when rehearsing this script without KSP.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Lab,
    [Parameter(Mandatory)][string]$Dotnet,
    [Parameter(Mandatory)][string]$GameFolder,
    [Parameter(Mandatory)][string]$Output,
    [string]$Command
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false) } catch { }
$Lab = (Resolve-Path -LiteralPath $Lab).Path
$GameFolder = (Resolve-Path -LiteralPath $GameFolder).Path
$null = New-Item -ItemType Directory -Force -Path $Output
$Output = (Resolve-Path -LiteralPath $Output).Path
Add-Type -Path (Join-Path $PSScriptRoot 'LabProcess.cs')
if (@([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners() | ForEach-Object Port) -contains 8800) {
    throw 'A porta 8800 está em uso. Feche o outro servidor do Luna e tente de novo.'
}
$inv = [Globalization.CultureInfo]::InvariantCulture
$clients = Join-Path $Lab 'clients'
$universe = Join-Path $Lab "run-jogo-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
$report = [Collections.Generic.List[string]]::new()
$script:game = $null
$script:partner = $null
$s = @{ ready = $false; joined = 0; pause = 0; resumed = 0; exit = $null; committed = $false; declined = $null
    ship = $null; fuel = [double]::NaN; burning = $false; vanished = $false; enough = $false; told = 0.0 }

function Say([string]$Text, [string]$Color = 'Gray') { Write-Host $Text -ForegroundColor $Color }
function Step([string]$Title, [string[]]$Lines) {
    Say ''; Say $Title 'Cyan'
    foreach ($line in $Lines) { Say "  $line" 'White' }
    Say ''
}
function Alert { try { foreach ($i in 1..3) { [Console]::Beep(880, 250) } } catch { Write-Host "`a" -NoNewline } }
function Number([string]$Text) { [double]::Parse($Text, $inv) }
function Show([double]$Value) { $Value.ToString('F3', $inv) }
function Result([string]$State, [string]$Name, [string]$Detail) {
    $line = '{0,-8} {1,-20} {2}' -f $State, $Name, $Detail
    $report.Add($line)
    Say "  $line" $(switch ($State) { 'PASSOU' { 'Green' } 'FALHOU' { 'Red' } default { 'Yellow' } })
    [IO.File]::WriteAllLines((Join-Path $Output 'resumo-jogo.txt'), $report)
}

function Read-Lab {
    while ($null -ne ($line = $server.Next())) {
        switch -Regex ($line) {
            'All systems up and running' { $s.ready = $true }
            'Client QA-B .*handshake successful' { $s.joined++; Say '  Você entrou no servidor local.' }
            '\[NSP\.Clock\] emergency \d+' { $s.pause++ }
            '\[NSP\.Clock\] resumed incident' { $s.resumed++ }
            '\[NSP\.Clock\] exit inventory .* LF=(\S+) Ox=' { $s.exit = @{ paused = $line -match ' paused=True '; fuel = Number ([regex]::Match($line, ' LF=(\S+)').Groups[1].Value) } }
            '\[NSP\.Clock\] exit committed vessel=' { $s.committed = $null -ne $s.exit }
            '\[NSP\.Clock\] (exit declined .*)' { $s.declined = $Matches[1] }
        }
    }
    if (!$script:partner) { return }
    while ($null -ne ($line = $script:partner.Next())) {
        switch -Regex ($line) {
            '^PARTNER ship (\w+) LF=(\S+)' { $s.ship = $Matches[1]; $s.fuel = Number $Matches[2]; Say "  Nave recebida, combustível líquido $(Show $s.fuel)." }
            '^PARTNER burning (\S+) LF=(\S+)' { $s.fuel = Number $Matches[2]; $s.burning = $true; Say "  Queimando há $($Matches[1]) s, restam $(Show $s.fuel)." }
            '^PARTNER vanished LF=(\S+)' { $s.fuel = Number $Matches[1]; $s.vanished = $true }
            '^PARTNER enough LF=(\S+)' { $s.fuel = Number $Matches[1]; $s.enough = $true }
        }
    }
}
function Open-Partner([string[]]$Mode) {
    if ($script:partner) { $script:partner.Dispose() }
    $script:partner = [Nsp.Qa.LabProcess]::new($Dotnet, @('LoopbackExit.dll') + $Mode, $clients, (Join-Path $Output "parceiro-$($Mode[0]).log"))
}
function Open-Game([string]$Stage) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.UseShellExecute = $false
    if ($Command) {
        $start.FileName = $Dotnet; $start.WorkingDirectory = $clients
        $arguments = @('LoopbackExit.dll','game','8800',$Stage)
    } else {
        $start.FileName = Join-Path $GameFolder 'KSP_x64.exe'; $start.WorkingDirectory = $GameFolder
        # Luna 0.29.2 cannot parse an address with a port here. 8800 is its default.
        $arguments = @('-lmp','lmp://127.0.0.1','-screen-fullscreen','0','-screen-width','1280','-screen-height','720','-logFile',(Join-Path $GameFolder 'Player.log'))
    }
    foreach ($item in $arguments) { $start.ArgumentList.Add($item) }
    $script:game = [Diagnostics.Process]::Start($start)
}
function Save-Game([string]$Stage) {
    foreach ($name in 'KSP.log') {
        $file = Join-Path $GameFolder $name
        if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination (Join-Path $Output "$Stage-$name") }
    }
}
# Waits for a condition while keeping both consoles drained. False on timeout
# or, with -WhileOpen, as soon as the game closes.
function Wait-Lab([scriptblock]$Done, [double]$Minutes, [switch]$WhileOpen) {
    $limit = [DateTime]::UtcNow.AddMinutes($Minutes)
    while ($true) {
        Read-Lab
        if (& $Done) { return $true }
        if (!$server.Running) { throw 'O servidor local fechou sozinho. Veja servidor.log.' }
        if ([DateTime]::UtcNow -gt $limit -or ($WhileOpen -and $script:game.HasExited)) { Read-Lab; return [bool](& $Done) }
        Start-Sleep -Milliseconds 50
    }
}

# Unity keeps the window size of every KSP copy in one registry key. Put the
# person's values back at the end.
$display = Join-Path $Lab 'unity-display.reg'
$unity = 'HKCU\Software\Squad\Kerbal Space Program'
$keep = $IsWindows -and !$Command
if ($keep) { & reg.exe export $unity $display /y *> $null; $keep = $LASTEXITCODE -eq 0 }

Copy-Item -LiteralPath (Join-Path $Lab 'host') -Destination $universe -Recurse
$server = [Nsp.Qa.LabProcess]::new($Dotnet, @('Server.dll'), $universe, (Join-Path $Output 'servidor.log'))
try {
    if (!(Wait-Lab { $s.ready } 2)) { throw 'O servidor local não iniciou. Veja servidor.log.' }
    try { $Host.UI.RawUI.WindowTitle = 'NSP QA - siga os passos aqui' } catch { }
    Open-Partner @('drop','8800','12')
    Step 'ETAPA 1 de 3: queimar na plataforma' @(
        'O jogo vai abrir em uma janela e entrar sozinho no servidor deste PC. O carregamento leva alguns minutos.'
        'Na primeira vez o Luna mostra um aviso no menu. Leia e aceite. Se o Windows perguntar sobre rede, pode cancelar.'
        ''
        '1. No VAB, monte só três peças, de cima para baixo:'
        '     Mk1-3 Command Pod  +  tanque Rockomax X200-32  +  motor RE-L10 "Poodle"'
        '   Sem escudo térmico, RCS, motor sólido ou entrada de ar. Ele é pesado demais para subir, e é essa a ideia.'
        '2. Lance, aperte Z para acelerar tudo e depois Espaço.'
        '3. Deixe queimando. O parceiro automático cai sozinho após uns 12 s e a partida pausa.'
        ''
        'Se uma pausa aparecer antes de você acender o motor, clique em Retomar e siga.')
    for ($try = 1; $try -le 4 -and !$s.vanished; ++$try) {
        if ($try -gt 1) { Say '  O jogo fechou antes da queda do parceiro. Abrindo de novo.' 'Yellow' }
        Open-Game 'launch'
        $null = Wait-Lab { $s.vanished } 60 -WhileOpen
        if (!$s.vanished -and !$script:game.HasExited) { throw 'Uma hora sem detectar a queima. Ensaio encerrado.' }
    }
    if (!$s.vanished) { throw 'O jogo fechou quatro vezes antes da queda do parceiro.' }
    $pauses = $s.pause
    if (!(Wait-Lab { $s.pause -gt $pauses } 0.5)) { Result 'FALHOU' 'pausa' 'o servidor não pausou após a queda do parceiro'; throw 'Sem pausa, o restante não vale.' }
    $resumed = $s.resumed
    Result 'PASSOU' 'pausa' "parceiro caiu com a nave em $(Show $s.fuel)"
    Alert
    Step 'ETAPA 2 de 3: sair durante a pausa' @(
        'A partida pausou. Não clique em Retomar.'
        'Espere uns 3 segundos e feche a janela do jogo no X.')
    $s.exit = $s.declined = $null; $s.committed = $false
    if (!(Wait-Lab { $script:game.HasExited } 30)) { throw 'O jogo continuou aberto por 30 minutos. Ensaio encerrado.' }
    $null = Wait-Lab { $s.committed -or $s.declined } 0.5
    Save-Game 'saida-na-pausa'
    if ($s.resumed -gt $resumed -or ($s.exit -and !$s.exit.paused)) { Result 'FALHOU' 'saída na pausa' 'a partida foi retomada antes de fechar, repita o ensaio' }
    elseif ($s.committed) { Result 'PASSOU' 'saída na pausa' "servidor gravou $(Show $s.exit.fuel), último valor visto pelo parceiro $(Show $s.fuel)" }
    else { Result 'FALHOU' 'saída na pausa' $(if ($s.declined) { $s.declined } else { 'o servidor não registrou a gravação' }) }
    $saved = if ($s.committed) { $s.exit.fuel } else { [double]::NaN }

    Open-Partner @('watch','8800')
    $s.ship = $null; $s.burning = $s.enough = $false
    Step 'ETAPA 3 de 3: voltar para a nave' @(
        'O jogo vai abrir de novo e entrar sozinho.'
        '1. Vá à Estação de Rastreamento (Tracking Station), escolha a sua nave e clique em Voar (Fly). Ainda não acelere.'
        '2. Espere aparecer aqui "Nave recebida".'
        'Se o carregamento demorar e uma pausa aparecer, clique em Retomar e siga.')
    for ($try = 1; $try -le 4 -and !$s.ship; ++$try) {
        if ($try -gt 1) { Say '  O jogo fechou antes de a nave carregar. Abrindo de novo.' 'Yellow' }
        Open-Game 'return'
        $null = Wait-Lab { $s.ship } 60 -WhileOpen
        if (!$s.ship -and !$script:game.HasExited) { break }
    }
    if (!$s.ship) { Result 'FALHOU' 'volta' 'a nave não carregou no jogo' }
    else {
        $back = $s.fuel
        if (![double]::IsFinite($saved)) { Result 'FALHOU' 'volta' "no jogo $(Show $back), sem valor gravado para comparar" }
        else {
            $detail = "gravado $(Show $saved), no jogo $(Show $back), diferença $(Show ($back - $saved))"
            Result $(if ([Math]::Abs($back - $saved) -lt 0.001) { 'PASSOU' } else { 'FALHOU' }) 'volta' $detail
        }
        Alert
        Step 'Última parte: saída normal, sem pausa' @(
            '1. No jogo, aperte Z para acelerar.'
            '2. Quando ouvir o aviso, feche a janela no X com o motor ligado.')
        $s.exit = $s.declined = $null; $s.committed = $false
        if (Wait-Lab { $s.enough } 20 -WhileOpen) { Alert; Say '  Agora: feche a janela do jogo no X, com o motor ligado.' 'Cyan' }
        if (!(Wait-Lab { $script:game.HasExited } 20)) { throw 'O jogo continuou aberto. Ensaio encerrado.' }
        $null = Wait-Lab { $s.committed -or $s.declined } 0.5
        Save-Game 'saida-normal'
        if (!$s.burning) { Result 'PULADO' 'saída normal' 'o motor não foi ligado antes de fechar' }
        elseif ($s.committed -and !$s.exit.paused -and $s.exit.fuel -le $s.fuel + 0.001) { Result 'PASSOU' 'saída normal' "servidor gravou $(Show $s.exit.fuel), último valor visto pelo parceiro $(Show $s.fuel)" }
        else { Result 'FALHOU' 'saída normal' $(if ($s.declined) { $s.declined } elseif ($s.exit) { "gravou $(Show $s.exit.fuel), pausada=$($s.exit.paused)" } else { 'o servidor não registrou a gravação' }) }
    }
} catch {
    Result 'FALHOU' 'ensaio' "$($_.Exception.Message) (linha $($_.InvocationInfo.ScriptLineNumber))"
} finally {
    if ($server.Running) { try { $server.Send('/backup now'); Start-Sleep -Seconds 2 } catch { } }
    if ($script:partner) { $script:partner.Dispose() }
    $server.Dispose()
    $ships = Join-Path $universe 'Universe/Vessels'
    if (Test-Path -LiteralPath $ships) { Copy-Item -LiteralPath $ships -Destination (Join-Path $Output 'naves') -Recurse }
    $shots = Join-Path $GameFolder 'Screenshots'
    if (Test-Path -LiteralPath $shots) { Copy-Item -LiteralPath $shots -Destination (Join-Path $Output 'capturas') -Recurse }
    if ($keep) { & reg.exe import $display *> $null; Remove-Item -LiteralPath $display }
    if ($script:game -and !$script:game.HasExited) { Say '  O servidor do ensaio foi desligado. Pode fechar a janela do jogo.' 'Yellow' }
}
if ($report -match '^FALHOU') { exit 1 }
