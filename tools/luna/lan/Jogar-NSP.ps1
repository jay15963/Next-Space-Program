#requires -Version 5.1
[CmdletBinding(DefaultParameterSetName='Play')]
param(
    [Parameter(ParameterSetName='Check')][switch]$Check,
    [Parameter(ParameterSetName='Stage')][switch]$PrepareOnly,
    [string]$Source,
    [string]$Cache,
    [Parameter(ParameterSetName='Play')][switch]$Menu
)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$info=Get-Content -LiteralPath "$root\Partida.json" -Raw -Encoding UTF8 | ConvertFrom-Json
if ($info.Player -notin 'PilotoA','PilotoB' -or $info.Revision -cnotmatch '\A[0-9a-f]{7,12}\z') { throw 'Perfil desconhecido.' }
$isHost=$info.Player -eq 'PilotoA'
$game=Join-Path $root 'Jogo'
function Find-NspSteamGame {
    $roots=@()
    foreach ($key in 'HKCU:\Software\Valve\Steam','HKLM:\SOFTWARE\WOW6432Node\Valve\Steam') {
        if (Test-Path $key -ErrorAction SilentlyContinue) {
            try { $steam=Get-ItemProperty -LiteralPath $key -ErrorAction Stop } catch { continue }
            foreach ($prop in 'SteamPath','InstallPath') {
                if ($steam.PSObject.Properties[$prop] -and $steam.$prop) { $roots+=$steam.$prop }
            }
        }
    }
    $roots+=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Steam'
    foreach ($base in @($roots)) {
        $libraries=Join-Path $base 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $libraries) {
            foreach ($line in [IO.File]::ReadAllLines($libraries)) {
                if ($line -match '^\s*"path"\s+"([^"]+)"') { $roots+=$Matches[1].Replace('\\','\') }
            }
        }
    }
    $paths=@(foreach ($base in $roots) {
        $path=Join-Path $base 'steamapps\common\Kerbal Space Program'
        if (Test-Path -LiteralPath "$path\KSP_x64.exe") { (Get-Item -LiteralPath $path).FullName }
    })
    $paths=@($paths | Sort-Object -Unique)
    if ($paths.Count -ne 1) { throw 'Indique o KSP original com -Source. Não use o Homestead.' }
    return $paths[0]
}
function Get-NspRadminIp {
    $up=@([Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() | Where-Object OperationalStatus -eq 'Up')
    $vpn=@($up | Where-Object Description -match '^Famatech Radmin VPN Ethernet Adapter( #\d+)?$')
    if ($vpn.Count -ne 1) { throw 'Ative o Radmin VPN e entre na rede privada da dupla antes de jogar.' }
    $ips=@($vpn[0].GetIPProperties().UnicastAddresses | Where-Object { $_.Address.AddressFamily -eq 'InterNetwork' })
    if ($ips.Count -ne 1 -or $ips[0].Address.GetAddressBytes()[0] -ne 26) { throw 'Confira o IPv4 do Radmin.' }
    $addr=$ips[0].Address.ToString()
    $matchesIp=@(foreach ($nic in $up) { foreach ($entry in $nic.GetIPProperties().UnicastAddresses) {
        if ($entry.Address.ToString() -eq $addr) { $nic.Id }
    }})
    if ($matchesIp.Count -ne 1) { throw 'O endereço do Radmin aparece em mais de uma interface.' }
    return $addr
}
function Get-NspListener {
    $listeners=@([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveUdpListeners() |
        Where-Object { $_.Port -eq 8800 -and $_.Address.ToString() -in @($address,'0.0.0.0','::') })
    if (!$listeners.Count) { return 0 }
    $bound=@(Get-NetUDPEndpoint -LocalPort 8800 -ErrorAction Stop |
        Where-Object { $_.LocalAddress -in @($address,'0.0.0.0','::') })
    if ($bound.Count -ne 1 -or $bound[0].LocalAddress -ne $address) { throw 'Outra aplicação está usando UDP 8800.' }
    return [int]$bound[0].OwningProcess
}
function Confirm-NspServer {
    $ln=([xml][IO.File]::ReadAllText("$server\Config\ConnectionSettings.xml")).DocumentElement
    $general=([xml][IO.File]::ReadAllText("$server\Config\GeneralSettings.xml")).DocumentElement
    $master=([xml][IO.File]::ReadAllText("$server\Config\MasterServerSettings.xml")).DocumentElement
    $web=([xml][IO.File]::ReadAllText("$server\Config\WebsiteSettings.xml")).DocumentElement
    if ($general.GameMode -ne 'Sandbox' -or $ln.ListenAddress -ne $address -or $ln.Port -ne '8800' -or
        $ln.Upnp -ne 'false' -or $web.EnableWebsite -ne 'false' -or $master.RegisterWithMasterServer -ne 'false') {
        throw 'Servidor divergente do perfil Sandbox privado.'
    }
    foreach ($name in 'Server.dll','Nsp.Checkpoint.dll','Plugins\Nsp.Clock.dll') {
        if ((Get-FileHash -LiteralPath "$server\$name").Hash -ne $info.HostFiles.$name) { throw "Servidor divergente em $name." }
    }
    if (!(Test-Path -LiteralPath $dotnet -PathType Leaf)) {throw 'Falta o runtime do servidor.'}
}
if (!(Test-Path -LiteralPath $game)) {
    if ($Check -or $isHost) {throw 'A cópia do jogo ainda não foi preparada.'}
    if (!$Source) { $Source=Find-NspSteamGame }
    $setup=@{Source=$Source; Output=$game; Overlay=$root}
    if ($Cache) { $setup.Cache=$Cache } else { $setup.Download=$true }
    & "$root\New-SandboxGame.ps1" @setup | Out-Host
}
$dirs=@(Get-ChildItem -LiteralPath "$game\GameData" -Directory -Force)
if (@($dirs|Where-Object Name -notin @('Squad','Retooled','000_Harmony','LunaMultiplayer')).Count -or
    $dirs.Count -ne 4 -or !(Test-Path -LiteralPath "$game\KSP_x64.exe" -PathType Leaf)) {
    throw 'Use a cópia isolada com o jogo base, Retooled, Harmony e Luna NSP.'
}
$build=[IO.File]::ReadAllText("$game\buildID64.txt")
if ($build -notmatch '(?m)^build id = 11134\s*$') { throw 'Retooled divergente do anfitrião.' }
$data="$game\GameData\LunaMultiplayer\Data"
$address=[IO.File]::ReadAllText("$data\nsp-host.txt").Trim()
$xml=([xml][IO.File]::ReadAllText("$data\settings.xml")).DocumentElement
$ip=$null
if (![Net.IPAddress]::TryParse($address,[ref]$ip) -or $ip.AddressFamily -ne 'InterNetwork' -or
    $ip.ToString() -ne $address -or $ip.GetAddressBytes()[0] -ne 26 -or $address -in '26.0.0.0','26.255.255.255' -or
    $xml.PlayerName -cne $info.Player -or @($xml.Servers.ServerEntry).Count -ne 1 -or
    $xml.Servers.ServerEntry.Address -ne $address -or $xml.Servers.ServerEntry.Port -ne '8800' -or
    (Test-Path -LiteralPath "$data\lab.test") -or (Test-Path -LiteralPath "$game\lab.test")) {
    throw 'Confira o jogador, a cópia e o destino salvo do Luna.'
}
$profile=& "$root\Get-RadminProfile.ps1" -Game $game -Expected $info.Profile
Write-Host "OK $($info.Player) | Sandbox | Retooled 1.13.0.11134 | Luna NSP $($info.Revision) | perfil $($profile.Substring(0,12))"
if ($PrepareOnly) { return }
$local=Get-NspRadminIp
if ($isHost -ne ($local -eq $address)) {throw 'O IP do Radmin mudou ou o pacote pertence ao outro piloto.'}
$owner=0
if ($isHost) {
    $server="$root\Host"
    $dotnet=[IO.Path]::GetFullPath("$root\..\..\kit\runtime\dotnet.exe")
    Confirm-NspServer
    $owner=Get-NspListener
    $identity="$root\processo-servidor.json"
    if ($owner) {
        if (!(Test-Path -LiteralPath $identity)) {throw 'UDP 8800 já está em uso por outro processo.'}
        $state=Get-Content -LiteralPath $identity -Raw | ConvertFrom-Json
        $running=Get-Process -Id $owner -ErrorAction Stop
        if ($state.Id -ne $owner -or $running.Path -ine $dotnet -or
            $state.Started -ne $running.StartTime.ToUniversalTime().Ticks.ToString()) { throw 'Outro servidor ocupa UDP 8800.' }
    }
    Write-Host 'OK servidor Sandbox, adaptador do anfitrião, UDP 8800, sem anúncio público.'
} else { Write-Host 'OK adaptador do convidado. A conexão com A será testada no jogo.' }
if ($Check) { return }
if (Get-Process -Name KSP_x64 -ErrorAction SilentlyContinue) { throw 'Já existe um KSP aberto. Não vou iniciar outro.' }
if ($isHost -and !$owner) {
    # O console é interativo. O anfitrião usa Ctrl+C para encerrar o servidor.
    $proc=Start-Process -FilePath $dotnet -ArgumentList '.\Server.dll' -WorkingDirectory $server -WindowStyle Normal -PassThru
    [pscustomobject]@{Id=$proc.Id;Started=$proc.StartTime.ToUniversalTime().Ticks.ToString()} |
        ConvertTo-Json | Set-Content -LiteralPath $identity -Encoding UTF8
    $limit=[datetime]::UtcNow.AddSeconds(45)
    do {
        Start-Sleep -Milliseconds 500
        if ($proc.HasExited) {throw 'O servidor encerrou ao iniciar. Confira o log do servidor antes de jogar.'}
        $owner=Get-NspListener
    } until ($owner -or [datetime]::UtcNow -gt $limit)
    if ($owner -ne $proc.Id) {throw 'O servidor não confirmou a escuta pelo Radmin. Confira o console aberto.'}
    Write-Host 'Servidor pronto. Depois de ambos saírem, encerre no console com Ctrl+C e aguarde.'
}
$launch=@{FilePath="$game\KSP_x64.exe";WorkingDirectory=$game;WindowStyle='Normal';PassThru=$true}
if (!$Menu) { $launch.ArgumentList=@('-lmp',('lmp://'+$address)) }
$player=Start-Process @launch
Write-Host "KSP de teste aberto (processo $($player.Id)). Se aparecer o aviso do Luna, a decisão é de cada jogador."
