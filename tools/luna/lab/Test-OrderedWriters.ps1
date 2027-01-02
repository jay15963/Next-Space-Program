#requires -Version 7.0
param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Output,
      [Parameter(Mandatory)][string]$Cecil,
      [string]$Compiler = (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'))
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\Add-OrderedWriters.ps1"
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$null = New-Item -ItemType Directory -Path $Output
$script:checks = 0
function Confirm-Condition($condition, $name) {
    if (!$condition) { throw $name }
    $script:checks++
}
function Read-TestModule($path) {
    [Mono.Cecil.AssemblyDefinition]::ReadAssembly([IO.MemoryStream]::new([IO.File]::ReadAllBytes($path))).MainModule
}
$old = (Get-FileHash -LiteralPath $Source).Hash
$binary = Add-OrderedWriters $Source "$Output\Server.dll" $Cecil
$repeat = Add-OrderedWriters $Source "$Output\repeat.dll" $Cecil
Confirm-Condition ($binary.Hash -eq $repeat.Hash -and (Get-FileHash -LiteralPath $Source).Hash -eq $old) 'Source or reproducibility'
$expected = if ($old -eq '398292B2FBCAC8D4952245FB0486B762B90AAFE38285B00F1AB196C09BAF6152') {
    '79C7236984FA4A74875CA57AF4133C3D9B15C056D3F2B98CC3E817197AFC9189'
} elseif ($old -eq '45C462D52DDC26F3D69A0C066CD23B28F6985B44639989A26790B51AD9896830') {
    '4954A3166D2F114D53F88F512DA45390B143597B89CB8D5295E4379BCFF27614'
} else {
    '3B3DFF8C485A84AD764FE42274C6DB58247A4812ED6EA3A64130F34ED360B8B7'
}
Confirm-Condition ($binary.Hash -eq $expected) 'Assembly drift'
foreach ($bad in @(@($Source, "$Output\repeat.dll"), @("$Output\Server.dll", "$Output\twice.dll"))) {
    $failed = $false
    try { $null = Add-OrderedWriters $bad[0] $bad[1] $Cecil } catch { $failed = $true }
    Confirm-Condition $failed 'Overwrite or duplicate transformation'
}
# Metadata inspection only. Never load or invoke Server.dll as a runtime assembly.
$module = Read-TestModule "$Output\Server.dll"
$store = $module.GetType('Server.System.VesselStoreSystem')
$reader = $module.GetType('Server.Message.VesselMsgReader')
$updater = $module.GetType('Server.System.Vessel.VesselDataUpdater')
foreach ($type in $module.GetTypes() | Where-Object FullName -match '^Server\.(System|Message)\.Vessel') {
    foreach ($method in $type.Methods) {
        if (!$method.HasBody) { continue }
        foreach ($op in $method.Body.Instructions) {
            if ($op.OpCode.Name -eq 'call' -and $op.Operand.FullName -like '*Task::Run(*') { throw "Deferred $method" }
        }
    }
}
$marker = $store.Fields | Where-Object Name -eq NspOrderedWriters
$guard = $store.Fields | Where-Object Name -eq BackupLock
Confirm-Condition ($marker.IsLiteral -and $marker.IsStatic -and $marker.IsPublic -and
    $marker.Constant -is [bool] -and $marker.Constant) 'Runtime marker'
Confirm-Condition ($guard.IsPublic -and $guard.IsStatic -and $guard.IsInitOnly) 'Shared lock field'
$setters = @($updater.Methods | Where-Object { $_.Name -eq 'RawConfigNodeInsertOrUpdate' -or $_.Name -like 'Write*DataToFile' }) +
    @($store.Methods | Where-Object Name -eq RemoveVessel)
Confirm-Condition ($setters.Count -eq 10) 'Number of writers'
$handlers = @($reader.Methods | Where-Object Name -eq HandleMessage)
foreach ($method in ($setters + $handlers)) {
    $ops = $method.Body.Instructions
    $eh = $method.Body.ExceptionHandlers
    Confirm-Condition ($eh.Count -eq 1 -and $eh[0].HandlerType -eq 'Finally' -and $eh[0].TryStart -eq $ops[0] -and
        $eh[0].HandlerEnd -eq $ops[$ops.Count-1] -and $ops[0].Operand -eq $guard -and
        $ops[2].Operand.Name -eq 'Enter' -and $ops[$ops.Count-4].Operand -eq $guard -and
        $ops[$ops.Count-3].Operand.Name -eq 'Exit' -and @($ops | Where-Object { $_.OpCode.Name -eq 'ret' }).Count -eq 1) "Guard $method"
    $calls = @($ops | Where-Object { $_.OpCode.Name -eq 'call' })
    Confirm-Condition ($ops[0].OpCode.Name -eq 'ldsfld' -and $ops[1].OpCode.Name -eq 'ldloca' -and
        $ops[2].OpCode.Name -eq 'call' -and $ops[$ops.Count-2].OpCode.Name -eq 'endfinally') "Monitor $method"
    if ($method.Name -ne 'HandleMessage') {
        $closures = @($calls | Where-Object { $_.Operand.Name -like "<$($method.Name)>b__*" -and $_.Operand.Parameters.Count -eq 0 })
        Confirm-Condition ($closures.Count -eq 1) "Closure $method"
    }
}
$backup = ($store.Methods | Where-Object Name -eq BackupVessels).Body.Instructions
Confirm-Condition ($backup[0].Operand -eq $guard -and $backup[6].Operand.Name -eq 'Enter' -and
    $backup[7].Operand.Name -eq 'Capture' -and $backup[8].Operand.Name -eq 'CurrentVessels') 'Snapshot order'
$sync = ($reader.Methods | Where-Object Name -eq HandleVesselsSync).Body.Instructions
$size = $sync.IndexOf(($sync | Where-Object { $_.OpCode.Name -eq 'stfld' -and $_.Operand.Name -eq 'NumBytes' }))
Confirm-Condition ($size -gt 2 -and $sync[$size-2].OpCode.Name -eq 'ldlen') 'UTF-8 patch'
$raw = ($updater.NestedTypes.Methods | Where-Object Name -eq '<RawConfigNodeInsertOrUpdate>b__0').Body.Instructions
Confirm-Condition (@($raw | Where-Object { $_.OpCode.Name -eq 'call' -and $_.Operand.Name -eq 'Capture' }).Count -eq 1) 'Proto capture'
Confirm-Condition (@($handlers[0].Body.Instructions | Where-Object { $_.OpCode.Name -eq 'call' -and $_.Operand.Name -eq 'Observe' }).Count -eq 1) 'Fleet hook'

# Run the same IL helpers on a synthetic fixture, with a real threaded barrier.
& $Compiler /nologo /target:library /optimize+ /deterministic+ "/out:$Output\fixture.dll" "$PSScriptRoot\WriterFixture.cs"
if ($LASTEXITCODE) { throw 'Compile fixture failed' }
$sample = Read-TestModule "$Output\fixture.dll"
$fixture = $sample.GetType('WriterFixture')
$lock = $fixture.Fields | Where-Object Name -eq BackupLock
$calls = ($fixture.Methods | Where-Object Name -eq Backup).Body.Instructions | Where-Object { $_.OpCode.Name -eq 'call' }
$enter = ($calls | Where-Object { $_.Operand.Name -eq 'Enter' }).Operand
$exit = ($calls | Where-Object { $_.Operand.Name -eq 'Exit' }).Operand
foreach ($method in $fixture.Methods | Where-Object Name -in Writer,Remove,Dispatch) {
    if ($method.Name -ne 'Dispatch') { Set-LabInlineWriter $method }
    Add-LabWriterGuard $method $lock $enter $exit
}
$result = [IO.MemoryStream]::new()
$sample.Write($result)
$test = [Reflection.Assembly]::Load($result.ToArray()).GetType('WriterFixture')
$runtime = $test.GetMethod('Run').Invoke($null, @())
[pscustomobject]@{ ServerSHA256=$binary.Hash; ILChecks=$script:checks; FixtureAssertions=$runtime; ServerStarted=$false }
