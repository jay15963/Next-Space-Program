#requires -Version 7.0
# Lab only. Generate a new sibling installation. Never patch the supplied release.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$Config,
    [Parameter(Mandatory)][string]$Checkpoint,
    [Parameter(Mandatory)][string]$Runtime,
    [Parameter(Mandatory)][string]$Cecil,
    [switch]$GlobalSave,
    [string]$Compiler = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$Source = (Resolve-Path -LiteralPath $Source).Path
$Config = (Resolve-Path -LiteralPath $Config).Path
$Checkpoint = (Resolve-Path -LiteralPath $Checkpoint).Path
$fx = (Resolve-Path -LiteralPath "$Runtime\shared\Microsoft.NETCore.App\6.0.36").Path
$Cecil = (Resolve-Path -LiteralPath $Cecil).Path
$Compiler = (Resolve-Path -LiteralPath $Compiler).Path
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)

if ((Get-FileHash -LiteralPath "$Source\Server.dll").Hash -ne '5C350A6228E9F6C4A795A575E58A13542F4CA2961452C50084A68661EA17B514') {
    throw 'Expected unmodified Luna 0.29.2 Server.dll'
}
if ((Test-Path -LiteralPath $Output) -or $Output.StartsWith("$Source\", [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose a new directory outside the source'
}
function Assert-LocalConfig([string]$Directory) {
    $link = ([xml](Get-Content -LiteralPath "$Directory\ConnectionSettings.xml" -Raw)).DocumentElement
    $master = ([xml](Get-Content -LiteralPath "$Directory\MasterServerSettings.xml" -Raw)).DocumentElement
    $debugConfig = ([xml](Get-Content -LiteralPath "$Directory\DebugSettings.xml" -Raw)).DocumentElement
    $web = ([xml](Get-Content -LiteralPath "$Directory\WebsiteSettings.xml" -Raw)).DocumentElement
    if ($link.ListenAddress -ne '127.0.0.1' -or $link.Port -ne '8800' -or $link.Upnp -ne 'false' -or
        $master.RegisterWithMasterServer -ne 'false' -or $debugConfig.CustomMasterServer -ne '127.0.0.1:18880' -or
        $web.EnableWebsite -ne 'false') { throw 'Only the isolated loopback configuration is supported' }
}
Assert-LocalConfig $Config

# Build a companion assembly against the same runtime used by the lab host.
$null = New-Item -ItemType Directory -Path $Output
$null = New-Item -ItemType Directory -Path "$Output\Config", "$Output\Universe", "$Output\Plugins"
foreach ($setting in 'Connection','MasterServer','Website','General','Debug') {
    Copy-Item -LiteralPath "$Config\$($setting)Settings.xml" -Destination "$Output\Config"
}
Assert-LocalConfig "$Output\Config"
Get-ChildItem -LiteralPath $Source -File -Filter '*.dll' | Where-Object Name -ne 'Server.dll' |
    Copy-Item -Destination $Output
Copy-Item -LiteralPath "$Source\Server.runtimeconfig.json" -Destination $Output
Copy-Item -LiteralPath "$Source\runtimes" -Recurse -Destination $Output

$refs = foreach ($file in Get-ChildItem -LiteralPath $fx -Filter '*.dll' -File) {
    try {
        $null = [Reflection.AssemblyName]::GetAssemblyName($file.FullName)
        '/r:"' + $file.FullName + '"'
    } catch [BadImageFormatException] { continue }
}
$lines = @('/target:library', '/langversion:latest', '/nostdlib+', '/nologo', '/optimize+', '/deterministic+')
$lines += $refs
$lines += '/r:"' + $Source + '\Server.dll"'
$lines += '/r:"' + $Source + '\LunaConfigNode.dll"'
$lines += '/out:"' + $Output + '\Nsp.Checkpoint.dll"'
$lines += '"' + $PSScriptRoot + '\CheckpointBridge.cs"'
foreach ($name in 'FleetLedger.cs', 'FleetStore.cs', 'FleetShadow.cs', 'FleetShadowBridge.cs', 'PilotAuthority.cs', 'SplitPublication.cs') {
    $lines += '"' + $PSScriptRoot + '\' + $name + '"'
}
$lines += '"' + $PSScriptRoot + '\..\crew\CrewPublication.cs"'
$lines += '"' + $PSScriptRoot + '\..\crew\CrewJournal.cs"'
$lines += '"' + $PSScriptRoot + '\..\crew\InventoryPublication.cs"'
if ($GlobalSave) {
    $lines += '"' + $PSScriptRoot + '\GlobalSlots.cs"'
    $lines += '"' + $PSScriptRoot + '\GlobalBoot.cs"'
}
$lines += '"' + $Checkpoint + '"'
$lines | Set-Content -LiteralPath "$Output\checkpoint.rsp" -Encoding utf8BOM
& $Compiler "@$Output\checkpoint.rsp"
if ($LASTEXITCODE) { throw 'Checkpoint assembly compilation failed' }

$deps = Get-Content -LiteralPath "$Source\Server.deps.json" -Raw | ConvertFrom-Json -AsHashtable
$target = $deps.targets[$deps.runtimeTarget.name]
$target['Server/1.0.0'].dependencies['Nsp.Checkpoint'] = '1.0.0'
$target['Nsp.Checkpoint/1.0.0'] = @{ runtime = @{ 'Nsp.Checkpoint.dll' = @{} } }
$deps.libraries['Nsp.Checkpoint/1.0.0'] = @{ type = 'project'; serviceable = $false; sha512 = '' }
$deps | ConvertTo-Json -Depth 50 | Set-Content -LiteralPath "$Output\Server.deps.json" -Encoding utf8

[void][Reflection.Assembly]::LoadFrom($Cecil)
function Read-LabModule([string]$File) {
    [Mono.Cecil.AssemblyDefinition]::ReadAssembly([IO.MemoryStream]::new([IO.File]::ReadAllBytes($File))).MainModule
}
$hostModule = Read-LabModule "$Source\Server.dll"
$bridge = (Read-LabModule "$Output\Nsp.Checkpoint.dll").GetType('Nsp.Server.CheckpointBridge')
function Add-LabCall($Method, [int]$Index, [string]$Hook) {
    $callee = $bridge.Methods | Where-Object Name -eq $Hook
    if (!$callee.IsStatic -or $callee.Parameters.Count -ne 0 -or $callee.ReturnType.FullName -ne 'System.Void') {
        throw "Unexpected callback signature for $Hook"
    }
    $reference = $hostModule.Import($callee)
    $call = [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call, $reference)
    $Method.Body.Instructions.Insert($Index, $call)
}

# Leave the two clock defaults initialized; omit only the external NTP timer.
$clock = ($hostModule.GetType('LmpCommon.Time.LunaNetworkTime').Methods | Where-Object Name -eq '.cctor').Body.Instructions
if ($clock.Count -ne 13 -or $clock[11].Operand.Name -ne 'Timer' -or $clock[4].Operand.Name -ne '<>9') {
    throw 'Unexpected Luna clock constructor'
}
while ($clock.Count -gt 5) { $clock.RemoveAt(4) }

# The main loop schedules these async void methods even on a private host.
# Keep the task signatures intact but do not start their work in the lab.
function Disable-LabTask([string]$TypeName, [string]$Name) {
    $methods = @($hostModule.GetType($TypeName).Methods | Where-Object {
        $_.Name -eq $Name -and $_.IsStatic -and $_.Parameters.Count -eq 0 -and
        $_.ReturnType.FullName -eq 'System.Void' -and $_.HasBody
    })
    if ($methods.Count -ne 1) { throw "Unexpected Luna background task $TypeName.$Name" }
    $method = $methods[0]
    $method.Body = [Mono.Cecil.Cil.MethodBody]::new($method)
    $method.Body.Instructions.Add([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ret))
}
Disable-LabTask 'Server.Utilities.VersionChecker' 'RefreshLatestVersion'
Disable-LabTask 'Server.Utilities.VersionChecker' 'DisplayNewVersionMsg'
Disable-LabTask 'Server.Server.LidgrenMasterServer' 'RegisterWithMasterServer'
Disable-LabTask 'Server.Server.LidgrenMasterServer' 'CheckNATType'

$store = $hostModule.GetType('Server.System.VesselStoreSystem')
Add-LabCall ($store.Methods | Where-Object Name -eq 'LoadExistingVessels') 0 'Restore'
Add-LabCall ($store.Methods | Where-Object Name -eq 'BackupVessels') 0 'Capture'
$remove = $store.Methods | Where-Object Name -eq 'RemoveVessel'
Add-LabCall $remove 0 'Capture'
# Inverted arrival: the merged proto can precede the smaller craft's
# removal. Only after TryRemove can that image be complete and unique.
$ops = $remove.Body.Instructions
$removeOp = @($ops | Where-Object { $_.OpCode.Name -eq 'callvirt' -and $_.Operand.Name -eq 'TryRemove' })
if ($removeOp.Count -ne 1) { throw 'Unexpected vessel removal' }
$after = $ops.IndexOf($removeOp[0]) + 1
if ($ops[$after].OpCode.Name -ne 'pop') { throw 'Unexpected removal result' }
Add-LabCall $remove ($after+1) 'Capture'

# The proto handler schedules an asynchronous insertion. Hook the actual
# dictionary mutation rather than the method that merely queues it.
$updater = $hostModule.GetType('Server.System.Vessel.VesselDataUpdater')
$body = $updater.NestedTypes.Methods | Where-Object Name -eq '<RawConfigNodeInsertOrUpdate>b__0'
$instructions = $body.Body.Instructions
$insert = @($instructions | Where-Object { $_.OpCode.Name -eq 'callvirt' -and $_.Operand.Name -eq 'AddOrUpdate' })
if ($insert.Count -ne 1) { throw 'Expected one vessel store update' }
$next = $instructions.IndexOf($insert[0]) + 1
if ($instructions[$next].OpCode.Name -ne 'pop' -or $instructions[$next+1].OpCode.Name -ne 'leave.s') {
    throw 'Unexpected proto insertion method'
}
Add-LabCall $body ($next+1) 'Capture'

# The shadow ignores all events unless Universe/NSP-Fleet.shadow exists.
# It has no return value, no transport and no access to the sender.
$shadow = $bridge.Module.GetType('Nsp.Server.FleetShadowBridge')
$start = $shadow.Methods | Where-Object Name -eq Start
$observe = $shadow.Methods | Where-Object Name -eq Observe
$load = $store.Methods | Where-Object Name -eq 'LoadExistingVessels'
$returns = @($load.Body.Instructions | Where-Object { $_.OpCode.Name -eq 'ret' })
if ($returns.Count -ne 1 -or $load.Body.Instructions[-1] -ne $returns[0] -or
    $start.FullName -ne 'System.Void Nsp.Server.FleetShadowBridge::Start()' -or
    $observe.FullName -ne 'System.Void Nsp.Server.FleetShadowBridge::Observe(System.Object)') {
    throw 'Unexpected shadow callback or load sequence'
}
# Leave all branches targeting the old return instruction intact.
$returns[0].OpCode = [Mono.Cecil.Cil.OpCodes]::Call
$returns[0].Operand = $hostModule.Import($start)
$load.Body.Instructions.Add([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ret))
$reader = $hostModule.GetType('Server.Message.VesselMsgReader')
$handle = $reader.Methods | Where-Object Name -eq 'HandleMessage'
$ops = $handle.Body.Instructions
if ($ops[2].OpCode.Name -ne 'isinst' -or $ops[2].Operand.FullName -ne 'LmpCommon.Message.Data.Vessel.VesselBaseMsgData' -or
    $ops[3].OpCode.Name -ne 'stloc.0' -or $ops[4].OpCode.Name -ne 'ldloc.0') {
    throw 'Unexpected Luna vessel message reader'
}
$ops.Insert(4, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldloc_0))
$ops.Insert(5, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call, $hostModule.Import($observe)))

# Stage the split before stock insertion AND before any message relay.
$split = $bridge.Module.GetType('Nsp.Server.SplitPublication')
$filter = $split.Methods | Where-Object Name -eq Handle
$depart = $split.Methods | Where-Object Name -eq Depart
$reset = $split.Methods | Where-Object Name -eq Reset
$disconnect = $hostModule.GetType('Server.Client.ClientConnectionHandler').Methods | Where-Object Name -eq DisconnectClient
if ($filter.FullName -ne 'System.Boolean Nsp.Server.SplitPublication::Handle(System.Object,System.Object)' -or
    $reset.FullName -ne 'System.Void Nsp.Server.SplitPublication::Reset()' -or
    $depart.FullName -ne 'System.Void Nsp.Server.SplitPublication::Depart(System.Object)' -or
    !$disconnect.IsStatic -or $disconnect.Parameters[0].ParameterType.FullName -ne 'Server.Client.ClientStructure') {
    throw 'Unexpected split callback signature'
}
$continue = $ops[6]
$ops.Insert(6, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldarg_1))
$ops.Insert(7, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldloc_0))
$ops.Insert(8, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call, $hostModule.Import($filter)))
$ops.Insert(9, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Brfalse, $continue))
$ops.Insert(10, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ret))
$disconnect.Body.Instructions.Insert(0,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
$disconnect.Body.Instructions.Insert(1,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call,$hostModule.Import($depart)))
$load.Body.Instructions.Insert(0,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call,$hostModule.Import($reset)))

# An early docking proto can only be retried after stock removal of its partner.
$afterCouple = $split.Methods | Where-Object Name -eq AfterCouple
$couple = @($ops | Where-Object { $_.OpCode.Name -eq 'call' -and $_.Operand.Name -eq 'HandleVesselCouple' })
if ($couple.Count -ne 1 -or $afterCouple.FullName -ne 'System.Void Nsp.Server.SplitPublication::AfterCouple(System.Object,System.Object)') {
    throw 'Unexpected coupling hook'
}
$index = $ops.IndexOf($couple[0])+1
$ops.Insert($index,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldarg_1))
$ops.Insert(($index+1),[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldloc_0))
$ops.Insert(($index+2),[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call,$hostModule.Import($afterCouple)))

# Kerbals and vessel cargo share the same publication monitor, including
# roster sync. Consume inventory messages before stock write and relay.
$roster = $hostModule.GetType('Server.Message.KerbalMsgReader').Methods | Where-Object Name -eq HandleMessage
$ops = $roster.Body.Instructions
$hook = $bridge.Module.GetType('Nsp.Server.InventoryPublication').Methods | Where-Object Name -eq Handle
if ($ops[2].OpCode.Name -ne 'isinst' -or $ops[2].Operand.FullName -ne 'LmpCommon.Message.Data.Kerbal.KerbalBaseMsgData' -or
    $ops[3].OpCode.Name -ne 'stloc.0' -or $ops[4].OpCode.Name -ne 'ldloc.0' -or
    $hook.FullName -ne 'System.Boolean Nsp.Server.InventoryPublication::Handle(System.Object,System.Object)') {
    throw 'Unexpected Kerbal reader or inventory callback'
}
$continue = $ops[4]
$ops.Insert(4,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldarg_1))
$ops.Insert(5,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldloc_0))
$ops.Insert(6,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call,$hostModule.Import($hook)))
$ops.Insert(7,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Brfalse,$continue))
$ops.Insert(8,[Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ret))

# The dictionary swap requires all structural writers to use BackupLock,
# including the basic host. The ordered profile adds the other eight writers.
. "$PSScriptRoot\Add-OrderedWriters.ps1"
$gate = $store.Fields | Where-Object Name -eq BackupLock
$backup = ($store.Methods | Where-Object Name -eq BackupVessels).Body.Instructions
if (!$gate.IsPrivate -or !$gate.IsStatic -or !$gate.IsInitOnly -or $backup[1].Operand -ne $gate -or
    $backup[7].Operand.Name -ne 'Enter' -or $backup[$backup.Count-3].Operand.Name -ne 'Exit') {
    throw 'Unexpected structural writer monitor'
}
$gate.IsAssembly = $true
$raw = $updater.Methods | Where-Object Name -eq RawConfigNodeInsertOrUpdate
Add-LabWriterGuard $roster $gate $backup[7].Operand $backup[$backup.Count-3].Operand
foreach ($method in $raw,$remove,$handle) {
    if ($method -ne $handle) { Set-LabInlineWriter $method }
    Add-LabWriterGuard $method $gate $backup[7].Operand $backup[$backup.Count-3].Operand
}

# The 0.29.2 sync reply writes UTF-8 Data but uses the UTF-16 character
# count as NumBytes. Read the exact byte count from that same outbound array.
# Leave the earlier string emptiness guard and every other message untouched.
$sync = $hostModule.GetType('Server.Message.VesselMsgReader').Methods | Where-Object Name -eq 'HandleVesselsSync'
$ops = $sync.Body.Instructions
$proto = 'LmpCommon.Message.Data.Vessel.VesselProtoMsgData'
$length = @($ops | Where-Object { $_.OpCode.Name -eq 'stfld' -and $_.Operand.FullName -eq "System.Int32 $($proto)::NumBytes" })
if ($length.Count -ne 1) { throw 'Expected one sync proto byte count' }
$i = $ops.IndexOf($length[0])
if ($i -lt 5 -or $ops[$i-5].OpCode.Name -ne 'callvirt' -or
    $ops[$i-5].Operand.FullName -ne 'System.Byte[] System.Text.Encoding::GetBytes(System.String)' -or
    $ops[$i-4].OpCode.Name -ne 'stfld' -or $ops[$i-4].Operand.FullName -ne "System.Byte[] $($proto)::Data" -or
    $ops[$i-3].OpCode.Name -ne 'ldloc.s' -or $ops[$i-3].Operand.VariableType.FullName -ne $proto -or
    $ops[$i-2].OpCode.Name -ne 'ldloc.s' -or $ops[$i-2].Operand.VariableType.FullName -ne 'System.String' -or
    $ops[$i-1].OpCode.Name -ne 'callvirt' -or $ops[$i-1].Operand.FullName -ne 'System.Int32 System.String::get_Length()') {
    throw 'Unexpected vessel sync UTF-8 encoding sequence'
}
# [proto] -> [proto, proto] -> [proto, Data] -> [proto, int32 length]
$ops[$i-2] = [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Dup)
$ops[$i-1] = [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldfld, $ops[$i-4].Operand)
$ops.Insert($i, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldlen))
$ops.Insert(($i+1), [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Conv_I4))
$hostModule.Write("$Output\Server.dll")
Get-FileHash -LiteralPath "$Output\Server.dll","$Output\Nsp.Checkpoint.dll"
