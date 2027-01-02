#requires -Version 7.0
# Run only on the output of New-LabHost. Produce a distinct file, never patch in place.
function Set-LabInlineWriter($Method) {
    $ops = $Method.Body.Instructions
    $run = @($ops | Where-Object { $_.OpCode.Name -eq 'call' -and
        $_.Operand.FullName -eq 'System.Threading.Tasks.Task System.Threading.Tasks.Task::Run(System.Action)' })
    if ($run.Count -ne 1) { throw "Unexpected task count in $Method" }
    $i = $ops.IndexOf($run[0])
    $fn = $ops[$i-2].Operand
    if ($ops[$i-2].OpCode.Name -ne 'ldftn' -or !$fn.HasThis -or $fn.Parameters.Count -ne 0 -or
        $fn.ReturnType.FullName -ne 'System.Void' -or $fn.Name -notlike "<$($Method.Name)>b__*" -or
        $ops[$i-1].OpCode.Name -ne 'newobj' -or
        $ops[$i-1].Operand.FullName -ne 'System.Void System.Action::.ctor(System.Object,System.IntPtr)' -or
        $ops[$i+1].OpCode.Name -ne 'pop') { throw "Unexpected closure in $Method" }
    # The captured display-class instance is already on the stack. Execute its
    # original zero-argument method, including any CheckpointBridge hooks.
    $ops[$i-2].OpCode = [Mono.Cecil.Cil.OpCodes]::Call
    foreach ($j in ($i-1)..($i+1)) {
        $ops[$j].OpCode = [Mono.Cecil.Cil.OpCodes]::Nop
        $ops[$j].Operand = $null
    }
}

function Add-LabWriterGuard($Method, $Lock, $Enter, $Exit) {
    # These void methods have no exception regions on input. Preserve every
    # switch/branch target, including early returns. No unmanaged lock calls.
    $body = $Method.Body
    if ($Method.ReturnType.FullName -ne 'System.Void' -or $body.ExceptionHandlers.Count -ne 0) {
        throw "Unexpected writer body $Method"
    }
    $ops = $body.Instructions
    $ret = [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ret)
    foreach ($op in $ops) {
        if ($op.OpCode.Name -eq 'ret') {
            $op.OpCode = [Mono.Cecil.Cil.OpCodes]::Leave
            $op.Operand = $ret
        } elseif ($op.OpCode.OperandType -eq 'ShortInlineBrTarget') {
            # A ret becomes a 5-byte leave; widen relative jumps over them.
            $long = $op.OpCode.Code.ToString() -replace '_S$',''
            $op.OpCode = [Mono.Cecil.Cil.OpCodes]::$long
        }
    }
    $body.InitLocals = $true
    $taken = [Mono.Cecil.Cil.VariableDefinition]::new($Method.Module.TypeSystem.Boolean)
    $body.Variables.Add($taken)
    $ops.Insert(0, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldsfld, $Lock))
    $ops.Insert(1, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldloca, $taken))
    $ops.Insert(2, [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call, $Enter))
    $finally = [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldloc, $taken)
    $end = [Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Endfinally)
    $ops.Add($finally)
    $ops.Add([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Brfalse, $end))
    $ops.Add([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Ldsfld, $Lock))
    $ops.Add([Mono.Cecil.Cil.Instruction]::Create([Mono.Cecil.Cil.OpCodes]::Call, $Exit))
    $ops.Add($end)
    $ops.Add($ret)
    $handler = [Mono.Cecil.Cil.ExceptionHandler]::new([Mono.Cecil.Cil.ExceptionHandlerType]::Finally)
    $handler.TryStart = $ops[0]
    $handler.TryEnd = $handler.HandlerStart = $finally
    $handler.HandlerEnd = $ret
    $body.ExceptionHandlers.Add($handler)
}

function Add-OrderedWriters {
    [CmdletBinding()]
    param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$Output,
          [Parameter(Mandatory)][string]$Cecil)
    Set-StrictMode -Version Latest
    $ErrorActionPreference = 'Stop'
    $src = (Resolve-Path -LiteralPath $Source).Path
    $dst = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
    if (Test-Path -LiteralPath $dst) { throw 'Choose a new file outside the source' }
    $inputBytes = [IO.File]::ReadAllBytes($src)
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($inputBytes))
    $structural = $hash -in '45C462D52DDC26F3D69A0C066CD23B28F6985B44639989A26790B51AD9896830',
        '398292B2FBCAC8D4952245FB0486B762B90AAFE38285B00F1AB196C09BAF6152'
    if (!$structural -and $hash -ne '81FFC89F666E6377548D7EDEB27801A03A66BA8CF896272A940416BD1950071C') {
        throw 'Expected the pinned, loopback-only New-LabHost assembly'
    }
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Cecil).Path)
    if ([Mono.Cecil.AssemblyDefinition].Assembly.GetName().Version -ne [version]'0.11.5.0') {
        throw 'This transformation was verified with Mono.Cecil 0.11.5 only. Use a fresh PowerShell process.'
    }
    $m = [Mono.Cecil.AssemblyDefinition]::ReadAssembly([IO.MemoryStream]::new($inputBytes)).MainModule
    $store = $m.GetType('Server.System.VesselStoreSystem')
    $updater = $m.GetType('Server.System.Vessel.VesselDataUpdater')
    $reader = $m.GetType('Server.Message.VesselMsgReader')
    $gate = $store.Fields | Where-Object Name -eq BackupLock
    if (($structural -and !$gate.IsAssembly) -or (!$structural -and !$gate.IsPrivate) -or
        !$gate.IsStatic -or !$gate.IsInitOnly -or $gate.FieldType.FullName -ne 'System.Object') {
        throw 'Unexpected backup lock'
    }
    $gate.IsPublic = $true
    $ops = ($store.Methods | Where-Object Name -eq BackupVessels).Body.Instructions
    $enter = $ops[7].Operand
    $exit = $ops[$ops.Count-3].Operand
    if ($ops[0].Operand.FullName -ne 'System.Void Nsp.Server.CheckpointBridge::Capture()' -or
        $ops[1].Operand -ne $gate -or $ops[8].Operand.Name -ne 'CurrentVessels' -or
        $enter.FullName -ne 'System.Void System.Threading.Monitor::Enter(System.Object,System.Boolean&)' -or
        $exit.FullName -ne 'System.Void System.Threading.Monitor::Exit(System.Object)') { throw 'Unexpected backup method' }
    # Original Capture is outside the lock. Move it before snapshot creation,
    # inside the same try/finally as ToArray, ToString and WriteToFile.
    $capture = $ops[0]
    $ops.RemoveAt(0)
    $ops.Insert(7, $capture)
    $writers = @($updater.Methods | Where-Object { $_.Name -eq 'RawConfigNodeInsertOrUpdate' -or
        $_.Name -like 'Write*DataToFile' }) + @($store.Methods | Where-Object Name -eq RemoveVessel)
    if ($writers.Count -ne 10) { throw 'Unexpected writer set' }
    foreach ($writer in $writers) {
        if ($structural -and $writer.Name -in 'RawConfigNodeInsertOrUpdate','RemoveVessel') { continue }
        Set-LabInlineWriter $writer
        Add-LabWriterGuard $writer $gate $enter $exit
    }
    # Covers key enumeration -> sync serialization, paired removals, shadow,
    # dispatch and queueing. Monitor is re-entrant for the individual setters.
    $handle = $reader.Methods | Where-Object Name -eq HandleMessage
    if (!$structural) { Add-LabWriterGuard $handle $gate $enter $exit }
    $attrs = [Mono.Cecil.FieldAttributes]'Public, Static, Literal, HasDefault'
    $marker = [Mono.Cecil.FieldDefinition]::new('NspOrderedWriters', $attrs, $m.TypeSystem.Boolean)
    $marker.Constant = $true
    $store.Fields.Add($marker)
    $stream = [IO.MemoryStream]::new()
    try {
        $m.Write($stream)
        $stream.Position = 0
        $dest = [IO.File]::Open($dst, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try { $stream.CopyTo($dest) } finally { $dest.Dispose() }
    } finally { $stream.Dispose() }
    Get-FileHash -LiteralPath $dst -Algorithm SHA256
}
