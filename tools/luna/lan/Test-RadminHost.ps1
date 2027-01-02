#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Config,
    [Parameter(Mandatory)][string]$Runtime,
    [Parameter(Mandatory)][string]$Cecil,
    [Parameter(Mandatory)][string]$Output,
    [string]$Compiler = (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\HostProfile.ps1"

# Substituição só neste escopo de teste. O montador e o binário distribuído
# não têm parâmetro para indicar uma interface ou um endereço arbitrário.
$adapterName = 'Famatech Radmin VPN Ethernet Adapter'
function New-TestAdapter([string[]]$Ips, [string]$Description = $adapterName, [bool]$Up = $true) {
    [Nsp.Lan.Adapter]@{ Description=$Description; Up=$Up; Addresses=[Net.IPAddress[]]$Ips }
}
function Get-NspHostInterfaces { $script:devices }

$script:checks = 0
function Confirm-HostTest([bool]$Ok, [string]$Case) {
    if (!$Ok) { throw "Falha no teste Radmin ($Case)." }
    $script:checks++
}
function Confirm-HostRefusal([scriptblock]$Probe, [string]$Case) {
    $refused = $false
    try { $null = & $Probe } catch { $refused = $true }
    Confirm-HostTest $refused $Case
}
$root = Get-NspHostDestination $Output @($Source, $Config, $Runtime)
Confirm-HostRefusal { Get-NspHostDestination "$Source\sem-gravar-neste-destino" @("$Source\") } 'saída dentro da origem'
$testOptions = [hashtable]$PSBoundParameters
$testOptions.Output = Join-Path $root 'Host'
$address = '26.0.0.2'
$valid = New-TestAdapter @($address,'fe80::1')
$other = New-TestAdapter '26.0.0.3'
$script:devices = @()
Confirm-HostRefusal { Get-NspRadminAddress } 'sem adaptador'
foreach ($ip in '::1','127.0.0.1','0.0.0.0','169.254.5.4','192.0.2.1','26.0.0.0','26.255.255.255') {
    $script:devices = @(New-TestAdapter $ip)
    Confirm-HostRefusal { Get-NspRadminAddress } 'endereço inválido para a VPN'
}
$script:devices = @(New-TestAdapter $address 'Ethernet')
Confirm-HostRefusal { Get-NspRadminAddress } 'interface física com endereço da faixa'
$script:devices = @(New-TestAdapter $address $adapterName $false)
Confirm-HostRefusal { Get-NspRadminAddress } 'adaptador inativo'
$script:devices = @(New-TestAdapter @($address,'26.0.0.3'))
Confirm-HostRefusal { Get-NspRadminAddress } 'dois endereços'
$script:devices = @($valid,$other)
Confirm-HostRefusal { Get-NspRadminAddress } 'dois adaptadores'
$script:devices = @($valid,(New-TestAdapter $address 'Ethernet'))
Confirm-HostRefusal { Get-NspRadminAddress } 'endereço duplicado fora da VPN'
$script:devices = @($valid,(New-TestAdapter '192.0.2.8' 'Ethernet'))
Confirm-HostTest ((Get-NspRadminAddress) -ceq $address) 'um único IPv4 do Radmin com IPv6 e Ethernet'
Assert-NspRadminConfig -Config $Config

$null = New-Item -ItemType Directory -Path $root
$copy = Join-Path $root 'Config'
$null = New-Item -ItemType Directory -Path $copy
$inputs = @("$Source\Server.dll")
foreach ($name in 'Connection','MasterServer','Debug','Website','General') {
    $file = Join-Path $Config ($name + 'Settings.xml')
    $inputs += $file
    Copy-Item -LiteralPath $file -Destination $copy
}
$before = (Get-FileHash -LiteralPath $inputs).Hash -join ','
foreach ($case in @(
    @('Connection','ListenAddress','0.0.0.0'), @('Connection','ListenAddress',$address),
    @('Connection','Port','8801'), @('Connection','Upnp','true'),
    @('Connection','HearbeatMsInterval','abc'), @('Connection','ConnectionMsTimeout','1'),
    @('Debug','CustomMasterServer',''), @('MasterServer','RegisterWithMasterServer','true'),
    @('Website','EnableWebsite','true'), @('General','GameMode','Career'),
    @('General','Password','teste'), @('General','AdminPassword','teste'),
    @('Connection','ListenAddress','duplicado'), @('Connection','Upnp','ausente')
)) {
    $name, $key, $value = $case
    $file = Join-Path $copy ($name + 'Settings.xml')
    $doc = Read-NspSettings $Config $name
    $node = $doc.DocumentElement.SelectSingleNode($key)
    if ($value -eq 'duplicado') { $null = $doc.DocumentElement.AppendChild($node.CloneNode($true)) }
    elseif ($value -eq 'ausente') { $null = $doc.DocumentElement.RemoveChild($node) }
    else { $node.InnerText = $value }
    [IO.File]::WriteAllText($file, $doc.OuterXml)
    Confirm-HostRefusal { Assert-NspRadminConfig $copy } "$name.$key"
    Copy-Item -LiteralPath (Join-Path $Config ($name + 'Settings.xml')) -Destination $file -Force
}
$bad = $testOptions.Clone()
$bad.Config = $copy
[IO.File]::WriteAllText("$copy\WebsiteSettings.xml", '<!DOCTYPE settings><WebsiteSettingsDefinition><EnableWebsite>false</EnableWebsite></WebsiteSettingsDefinition>')
Confirm-HostRefusal { New-NspRadminHost $bad $Compiler } 'DTD'
$script:devices = @()
Confirm-HostRefusal { New-NspRadminHost $testOptions $Compiler } 'montagem sem adaptador'
Confirm-HostTest (!(Test-Path -LiteralPath $testOptions.Output)) 'rejeições não criaram a saída'
$script:devices = @($valid)
$result = @(New-NspRadminHost $testOptions $Compiler)
$folder = $testOptions.Output
$final = Join-Path $folder 'Config'
Assert-NspRadminConfig $final $address -Final
Confirm-HostTest ($result.Count -eq 3) 'servidor, checkpoint e plugin'
Confirm-HostTest (@(Get-ChildItem -LiteralPath "$folder\Universe" -Force).Count -eq 0) 'universo novo'
Confirm-HostTest (@(Get-ChildItem -LiteralPath "$folder\Plugins" -Force).Count -eq 1) 'plugin isolado'
Confirm-HostTest (((Get-FileHash -LiteralPath $inputs).Hash -join ',') -ceq $before) 'origens intactas'
Confirm-HostRefusal { New-NspRadminHost $testOptions $Compiler } 'não sobrescrever'
Confirm-HostRefusal { Assert-NspRadminConfig $final } 'perfil Radmin não reutilizável como loopback'
$script:devices = @($other)
Confirm-HostRefusal { Assert-NspRadminConfig $final $address -Final } 'endereço alterado após a montagem'

# Examinar o IL sem executar o servidor, o KSP ou qualquer chamada de rede.
$server = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$folder\Server.dll")
$clock = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$folder\Plugins\Nsp.Clock.dll")
$checkpoint = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$folder\Nsp.Checkpoint.dll")
try {
    $module = $server.MainModule
    Confirm-HostTest ($module.EntryPoint.Body.Instructions[0].Operand.FullName -eq 'System.Void Nsp.Server.GlobalBoot::Prepare()') 'F9 antes de carregar o universo'
    Confirm-HostTest ([bool]($clock.MainModule.GetType('Nsp.Time.ClockPlugin').Methods | Where-Object Name -eq QuickMessage)) 'F5/F9 compilados'
    $disconnect = ($module.GetType('Server.Client.ClientConnectionHandler').Methods | Where-Object Name -eq DisconnectClient).Body.Instructions
    Confirm-HostTest ($disconnect[0].OpCode.Name -eq 'ldarg.0' -and
        $disconnect[1].Operand.FullName -eq 'System.Void Nsp.Server.SplitPublication::Depart(System.Object)') 'descartar separação pendente antes da saída'
    $ops = ($module.GetType('Server.Server.LidgrenServer').Methods | Where-Object Name -eq SetupLidgrenServer).Body.Instructions
    Confirm-HostTest ($ops[0].Operand.Name -eq 'get_Config' -and
        $ops[1].Operand.FullName -eq 'System.Net.IPAddress Nsp.Lan.RadminGuard::Verify()' -and
        $ops[2].Operand.Name -eq 'set_LocalAddress') 'bind exclusivo pela guarda'
    Confirm-HostTest (!($ops | Where-Object { $_.ToString() -match 'IPAddress::(Any|IPv6Any)|set_DualStack|get_ListenAddress' })) 'sem fallback'
    $verify = $checkpoint.MainModule.GetType('Nsp.Lan.RadminGuard').Methods | Where-Object Name -eq Verify
    Confirm-HostTest ($verify.IsPublic -and $verify.IsStatic -and $verify.HasBody) 'guarda compilada no checkpoint'
    $marker = $module.GetType('Server.System.VesselStoreSystem').Fields | Where-Object Name -eq NspOrderedWriters
    Confirm-HostTest ($marker.IsLiteral -and $marker.Constant) 'gravações ordenadas'
    Confirm-HostTest ([bool]($clock.MainModule.GetType('Nsp.Time.ClockPlugin').Methods | Where-Object Name -eq OrderedStore)) 'saída ordenada'
    foreach ($name in 'RegisterWithMasterServer','CheckNATType') {
        $task = $module.GetType('Server.Server.LidgrenMasterServer').Methods |
            Where-Object { $_.Name -eq $name -and !$_.Parameters.Count }
        Confirm-HostTest ($task.Body.Instructions.Count -eq 1 -and $task.Body.Instructions[0].OpCode.Name -eq 'ret') $name
    }
} finally {
    $checkpoint.Dispose()
    $clock.Dispose()
    $server.Dispose()
}
# Call the actual patched handler in a separate process with an in-memory queue.
$refs = foreach ($file in Get-ChildItem -LiteralPath "$Runtime\shared\Microsoft.NETCore.App\6.0.36" -Filter '*.dll' -File) {
    try {
        $null = [Reflection.AssemblyName]::GetAssemblyName($file.FullName)
        '/r:"' + $file.FullName + '"'
    } catch [BadImageFormatException] { continue }
}
$refs += '/r:"' + $folder + '\Server.dll"'
$refs += '/r:"' + $folder + '\LunaConfigNode.dll"'
$refs += '/r:"' + $folder + '\Nsp.Checkpoint.dll"'
$refs | Set-Content -LiteralPath "$root\sync.rsp" -Encoding utf8BOM
& $Compiler "@$root\sync.rsp" /nologo /nostdlib+ /target:exe "/out:$folder\FleetSyncTests.dll" "$PSScriptRoot\FleetSyncTests.cs"
if ($LASTEXITCODE) { throw 'Falha ao compilar o teste da sincronização.' }
& "$Runtime\dotnet.exe" exec --runtimeconfig "$folder\Server.runtimeconfig.json" "$folder\FleetSyncTests.dll"
if ($LASTEXITCODE) { throw 'Falha na sincronização de naves.' }
& $Compiler "@$root\sync.rsp" /nologo /nostdlib+ /target:exe "/out:$folder\HostHookTests.dll" "$PSScriptRoot\..\lab\HostHookTests.cs"
if ($LASTEXITCODE) { throw 'Falha ao compilar o teste de separação.' }
$null = New-Item -ItemType File -Path "$folder\NSP-HookTest.flag"
& "$PSScriptRoot\..\crew\Invoke-CrewTests.ps1" -Folder $folder -References "$root\sync.rsp" -Compiler $Compiler -Runtime $Runtime
& "$Runtime\dotnet.exe" exec --runtimeconfig "$folder\Server.runtimeconfig.json" "$folder\HostHookTests.dll" --check-split-window
if ($LASTEXITCODE) { throw 'Falha na separação com os gravadores ordenados.' }
Write-Output "PASS T01 host Radmin offline. $script:checks verificações com adaptador simulado. Servidor não iniciado."
