# Inspect the compiled client without loading it or starting KSP.
# Supply -NegativeControl with the old client to require the specific null-target failure.
param(
    [Parameter(Mandatory)][string]$Client,
    [Parameter(Mandatory)][string]$Cecil,
    [string]$NegativeControl
)
$ErrorActionPreference = 'Stop'
[void][System.Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Cecil).ProviderPath)

function Assert-LoadedInstance([string]$Path) {
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path -LiteralPath $Path).ProviderPath)
    try {
        $type = $assembly.MainModule.GetType('LmpClient.Systems.VesselProtoSys.VesselProtoSystem')
        if ($null -eq $type) { throw 'Missing VesselProtoSystem' }
        $callback = 'System.Void LmpClient.Nsp.SpentOrigin::Loaded(Vessel)'
        $eventType = 'EventData`1<Vessel>'
        $eventField = "$eventType GameEvents::onVesselLoaded"
        $wrapper = 'System.Void ' + $type.FullName + '::NspTrackLoaded(Vessel)'
        foreach ($methodName in 'OnEnabled','OnDisabled') {
            $verb = if ($methodName -eq 'OnEnabled') { 'Add' } else { 'Remove' }
            $methods = @($type.Methods | Where-Object Name -EQ $methodName)
            if ($methods.Count -ne 1 -or $methods[0].IsStatic -or !$methods[0].HasBody) {
                throw "Invalid $methodName"
            }
            $il = @($methods[0].Body.Instructions | Where-Object { $_.OpCode.Name -ne 'nop' })
            $found = 0
            for ($i=0; $i -lt $il.Count; ++$i) {
                if ($il[$i].OpCode.Name -ne 'ldsfld' -or
                    $il[$i].Operand.FullName -cne $eventField) { continue }
                ++$found
                # The old compiler caches its static delegate. Check the actual
                # ldnull/ldftn pair within this event's registration sequence.
                for ($j=$i+1; $j+1 -lt $il.Count -and $j -le $i+10; ++$j) {
                    if ($il[$j].OpCode.Name -eq 'callvirt') { break }
                    if ($il[$j].OpCode.Name -eq 'ldnull' -and $il[$j+1].OpCode.Name -eq 'ldftn' -and
                        $il[$j+1].Operand.FullName -ceq $callback) {
                        throw "NULL_TARGET $methodName SpentOrigin.Loaded"
                    }
                }
                if ($i+4 -ge $il.Count -or $il[$i+1].OpCode.Name -ne 'ldarg.0' -or
                    $il[$i+2].OpCode.Name -ne 'ldftn' -or $il[$i+2].Operand.FullName -cne $wrapper -or
                    !$il[$i+2].Operand.HasThis -or $il[$i+3].OpCode.Name -ne 'newobj' -or
                    $il[$i+3].Operand.DeclaringType.FullName -cne 'EventData`1/OnEvent<Vessel>' -or
                    $il[$i+4].OpCode.Name -ne 'callvirt' -or $il[$i+4].Operand.Name -cne $verb -or
                    $il[$i+4].Operand.DeclaringType.FullName -cne $eventType) {
                    throw "Invalid onVesselLoaded.$verb instance delegate in $methodName"
                }
            }
            if ($found -ne 1) { throw "Expected one onVesselLoaded.$verb in $methodName, found $found" }
        }
        $handlers = @($type.Methods | Where-Object FullName -CEQ $wrapper)
        if ($handlers.Count -ne 1 -or $handlers[0].IsStatic -or !$handlers[0].HasBody) {
            throw 'Missing instance NspTrackLoaded(Vessel)'
        }
        $body = @($handlers[0].Body.Instructions | Where-Object { $_.OpCode.Name -ne 'nop' })
        if ($body.Count -ne 3 -or $body[0].OpCode.Name -ne 'ldarg.1' -or $body[1].OpCode.Name -ne 'call' -or
            $body[1].Operand.FullName -cne $callback -or $body[2].OpCode.Name -ne 'ret') {
            throw 'Expected NspTrackLoaded to forward its Vessel to SpentOrigin.Loaded'
        }
    } finally {
        $assembly.Dispose()
    }
}

Assert-LoadedInstance $Client
"PASS instance Add + Remove + forwarding: $Client"
if ($NegativeControl) {
    $detected = $false
    try { Assert-LoadedInstance $NegativeControl }
    catch {
        if ($_.Exception.Message -cne 'NULL_TARGET OnEnabled SpentOrigin.Loaded') { throw }
        $detected = $true
    }
    if (!$detected) { throw 'The known failing DLL was not rejected.' }
    "PASS negative control, static null target rejected: $NegativeControl"
}
