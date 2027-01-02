# O mesmo seletor de interface roda durante a montagem e no próprio servidor.
if (!('Nsp.Lan.RadminGuard' -as [type])) {
    Add-Type -LiteralPath "$PSScriptRoot\RadminGuard.cs" -CompilerOptions '/define:NSP_OFFLINE'
}
function Get-NspHostInterfaces { [Nsp.Lan.RadminGuard]::Interfaces() }
function Get-NspRadminAddress {
    [Nsp.Lan.RadminGuard]::SelectAddress([Nsp.Lan.Adapter[]]@(Get-NspHostInterfaces))
}

function Read-NspSettings([string]$Config, [string]$Name) {
    $path = Join-Path $Config ($Name + 'Settings.xml')
    $file = Get-Item -LiteralPath $path -ErrorAction Stop
    if ($file.Length -gt 1MB -or $file.LinkType) { throw "Arquivo de configuração inválido em $Name." }
    # O gravador do Luna pode declarar UTF-16 em UTF-8. Como o próprio Luna,
    # respeite o BOM e leia o texto antes de interpretar o XML.
    $text = [IO.File]::ReadAllText($file.FullName, [Text.UTF8Encoding]::new($false, $true))
    $settings = [Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = 'Prohibit'
    $reader = [Xml.XmlReader]::Create([IO.StringReader]::new($text), $settings)
    try {
        $xml = [Xml.XmlDocument]::new()
        $xml.XmlResolver = $null
        $xml.Load($reader)
    } finally { $reader.Dispose() }
    if (!$xml.SelectSingleNode('/' + $Name + 'SettingsDefinition')) { throw "Raiz inválida em $Name." }
    $xml
}

function Assert-NspRadminConfig {
    param([string]$Config, [string]$Address = '127.0.0.1', [switch]$Final)
    if ($Final) {
        if ($Address -cne (Get-NspRadminAddress)) { throw 'O IPv4 do Radmin VPN mudou durante a montagem.' }
    } elseif ($Address -cne '127.0.0.1') { throw 'O perfil de origem deve ser de loopback.' }
    $rules = @{
        Connection = @{ ListenAddress=$Address; Port='8800'; Upnp='false'; HearbeatMsInterval='^[1-9]\d{0,6}$'; ConnectionMsTimeout='^[1-9]\d{0,6}$' }
        Website = @{ EnableWebsite='false' }
        MasterServer = @{ RegisterWithMasterServer='false' }
        Debug = @{ CustomMasterServer='127.0.0.1:18880' }
        General = @{ GameMode='Sandbox'; Password=''; AdminPassword=''; MaxPlayers='^[1-9]\d{0,4}$'; MaxVesselParts='^[1-9]\d{0,5}$' }
    }
    if ($Final) {
        $rules.Connection.HearbeatMsInterval='500'
        $rules.Connection.ConnectionMsTimeout='5000'
        $rules.General.MaxPlayers='5'
        $rules.General.MaxVesselParts='65536'
    }
    foreach ($name in $rules.Keys) {
        $root = (Read-NspSettings $Config $name).DocumentElement
        foreach ($field in $rules[$name].Keys) {
            $nodes = $root.SelectNodes($field)
            if ($nodes.Count -ne 1 -or $nodes[0].HasAttributes -or $nodes[0].SelectSingleNode('*')) {
                throw "Campo inválido, ausente ou duplicado em $name.$field."
            }
            $actual = $nodes[0].InnerText
            $expected = $rules[$name][$field]
            if ($expected.StartsWith('^')) {
                if ($actual -cnotmatch $expected) { throw "Número inválido em $name.$field." }
            } elseif ($actual -cne $expected) { throw "Valor incompatível em $name.$field." }
        }
        if ($name -eq 'Connection' -and [int]$root.HearbeatMsInterval -ge [int]$root.ConnectionMsTimeout) {
            throw 'O timeout precisa superar o intervalo de heartbeat.'
        }
    }
}

function Add-NspRadminGuard([string]$Ordered, [string]$Checkpoint, [string]$Destination) {
    $server = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($Ordered)
    $bridge = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($Checkpoint)
    try {
        $start = $server.MainModule.GetType('Server.Server.LidgrenServer').Methods | Where-Object Name -eq SetupLidgrenServer
        $verify = $bridge.MainModule.GetType('Nsp.Lan.RadminGuard').Methods | Where-Object Name -eq Verify
        if (!$start.IsStatic -or !$start.HasBody -or !$verify.IsStatic -or !$verify.IsPublic -or
            $verify.Parameters.Count -or $verify.ReturnType.FullName -ne 'System.Net.IPAddress') {
            throw 'Assinatura imprevista no vínculo da guarda Radmin.'
        }
        $hook = $server.MainModule.ImportReference($verify)
        # F9 must run before any Luna directory creation, cached state or networking.
        $entry = $server.MainModule.EntryPoint
        $boot = $bridge.MainModule.GetType('Nsp.Server.GlobalBoot').Methods | Where-Object Name -eq Prepare
        if ($entry.DeclaringType.FullName -ne 'Server.MainServer' -or !$boot.IsStatic -or !$boot.IsPublic) {
            throw 'Ponto de restauração do Luna incompatível.'
        }
        $entry.Body.Instructions.Insert(0,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call,$server.MainModule.ImportReference($boot)))
        # Com este binário fixado, substitua o bloco TryParse + Any + IPv6Any
        # e o ajuste DualStack. A única origem de LocalAddress é Verify().
        $ops = $start.Body.Instructions
        if ($start.Body.ExceptionHandlers.Count -or $ops[3].Operand.Name -ne 'TryParse' -or
            $ops[29].Operand.Name -ne 'get_Config' -or $ops[30].OpCode.Name -ne 'ldloc.0' -or
            $ops[31].Operand.Name -ne 'set_LocalAddress' -or $ops[39].Operand.Name -ne 'set_DualStack' -or
            $ops[40].Operand.Name -ne 'get_Config' -or $ops[43].Operand.Name -ne 'set_Port') {
            throw 'Sequência de bind do Luna desconhecida.'
        }
        for ($i=39; $i -ge 32; $i--) { $ops.RemoveAt($i) }
        $ops[30] = [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call, $hook)
        for ($i=28; $i -ge 0; $i--) { $ops.RemoveAt($i) }
        $sync = $server.MainModule.GetType('Server.Message.VesselMsgReader').Methods | Where-Object Name -eq HandleVesselsSync
        $send = $bridge.MainModule.GetType('Nsp.Lan.FleetSync').Methods | Where-Object Name -eq Send
        $signature = 'Server.Client.ClientStructure,LmpCommon.Message.Data.Vessel.VesselBaseMsgData'
        foreach ($method in $sync,$send) {
            if (!$method.IsStatic -or !$method.HasBody -or $method.ReturnType.FullName -ne 'System.Void' -or
                ($method.Parameters.ParameterType.FullName -join ',') -ne $signature) {
                throw 'Assinatura inesperada na sincronização de naves.'
            }
        }
        $sync.Body = [Mono.Cecil.Cil.MethodBody]::new($sync)
        $il = $sync.Body.GetILProcessor()
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_0)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ldarg_1)
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Call,$server.MainModule.ImportReference($send))
        $il.Emit([Mono.Cecil.Cil.OpCodes]::Ret)
        $server.Write($Destination)
    } finally {
        $bridge.Dispose()
        $server.Dispose()
    }
}

function Get-NspHostDestination([string]$Path, [string[]]$Inputs) {
    if ($Path -notmatch '\A[A-Za-z]:[\\/]') { throw 'Use um caminho absoluto local para a saída.' }
    $target = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Path))
    if (Test-Path -LiteralPath $target) { throw 'Escolha uma pasta nova.' }
    foreach ($sourcePath in $Inputs) {
        $directory = (Resolve-Path -LiteralPath $sourcePath).Path.TrimEnd('\','/')
        if ($target.StartsWith($directory + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw 'A saída precisa ficar fora das pastas de entrada.'
        }
    }
    $parent = [IO.Directory]::GetParent($target)
    if (!$parent.Exists -or [IO.DriveInfo]::new($parent.Root.FullName).DriveType -eq 'Network') {
        throw 'A pasta pai da saída deve existir em um disco local.'
    }
    for ($dir = $parent; $dir; $dir = $dir.Parent) {
        if ($dir.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -or $dir.Name -in '.git','GameData' -or
            (Test-Path -LiteralPath (Join-Path $dir.FullName '.git')) -or
            (Test-Path -LiteralPath (Join-Path $dir.FullName 'KSP_x64.exe'))) {
            throw 'Use uma pasta externa ao jogo e a repositórios, sem junções ou links.'
        }
    }
    $target
}

function New-NspRadminHost([hashtable]$Options, [string]$Compiler) {
    $target = Get-NspHostDestination $Options.Output @($Options.Source, $Options.Config, $Options.Runtime)
    $parent = (Resolve-Path -LiteralPath (Split-Path -Parent $target)).Path
    foreach ($name in 'Source','Config','Runtime','Cecil') {
        $Options[$name] = (Resolve-Path -LiteralPath $Options[$name]).Path
    }
    $Compiler = (Resolve-Path -LiteralPath $Compiler).Path
    if ([Reflection.AssemblyName]::GetAssemblyName($Options.Cecil).Version -ne [version]'0.11.5.0') {
        throw 'Use Mono.Cecil 0.11.5 nas duas etapas para reproduzir o binário de referência.'
    }
    Assert-NspRadminConfig -Config $Options.Config
    $address = Get-NspRadminAddress
    $stage = Join-Path $parent ('.nsp-radmin-' + [guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $stage
    $build = Join-Path $stage 'Host'
    $base = Join-Path (Split-Path -Parent $PSScriptRoot) 'lab'
    $checkpoint = Join-Path $stage 'Checkpoint.cs'
    $sources = Get-Content -LiteralPath "$base\VesselCheckpoint.cs", "$PSScriptRoot\RadminGuard.cs", "$PSScriptRoot\FleetSync.cs" -Raw
    Set-Content -LiteralPath $checkpoint -Value $sources -Encoding utf8BOM

    $labOptions = @{
        Source=$Options.Source; Config=$Options.Config; Runtime=$Options.Runtime
        Output=$build; Checkpoint=$checkpoint; Cecil=$Options.Cecil; Compiler=$Compiler
    }
    $null = & "$base\New-LabHost.ps1" @labOptions -GlobalSave
    . "$base\Add-OrderedWriters.ps1"
    $ordered = Join-Path $stage 'Ordered.dll'
    $null = Add-OrderedWriters "$build\Server.dll" $ordered $Options.Cecil
    Add-NspRadminGuard $ordered "$build\Nsp.Checkpoint.dll" "$build\Server.dll"
    $clock = Join-Path (Split-Path -Parent $PSScriptRoot) 'time\Build-ClockHost.ps1'
    $null = & $clock -ServerPath $build -Runtime $Options.Runtime -OrderedExit -GlobalSave -Compiler $Compiler

    $config = Join-Path $build 'Config'
    Assert-NspRadminConfig -Config $config
    $general = Read-NspSettings $config 'General'
    $general.DocumentElement.MaxPlayers = '5'
    $general.DocumentElement.MaxVesselParts = '65536'
    [IO.File]::WriteAllText("$config\GeneralSettings.xml", $general.OuterXml)
    $link = Read-NspSettings $config 'Connection'
    $link.DocumentElement.ListenAddress = $address
    [IO.File]::WriteAllText("$config\ConnectionSettings.xml", $link.OuterXml)
    Assert-NspRadminConfig -Config $config -Address $address -Final

    # Não publicar montagens incompletas. Não tocar em arquivos fora da
    # preparação recém-criada, nem substituir diretórios que surgiram durante o build.
    foreach ($temp in $ordered, $checkpoint, "$build\clock.rsp", "$build\checkpoint.rsp") {
        [IO.File]::Delete($temp)
    }
    [IO.Directory]::Move($build, $target)
    [IO.Directory]::Delete($stage)
    Get-FileHash -LiteralPath "$target\Server.dll","$target\Nsp.Checkpoint.dll","$target\Plugins\Nsp.Clock.dll"
}
