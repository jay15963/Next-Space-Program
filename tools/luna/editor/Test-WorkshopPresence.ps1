#requires -Version 7.0
# Exercises the real visual client with a draw-call recorder. No KSP process,
# card, save, game binary copy or server is required.
param([string]$Managed)
$ErrorActionPreference='Stop'
Add-Type -Path @("$PSScriptRoot\WorkshopWire.cs","$PSScriptRoot\WorkshopPresence.cs",
    "$PSScriptRoot\tests\PresenceTests.cs") -CompilerOptions '/nowarn:0649'
[PresenceTests]::Run()
if ($Managed) {
    [void][Reflection.Assembly]::LoadFrom("$Managed\Mono.Cecil.dll")
    $game=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$Managed\Assembly-CSharp.dll")
    try {
        foreach ($building in 'VABCamera','SPHCamera') {
            $camera=$game.MainModule.GetType($building)
            foreach ($method in 'OnEditorRestart','OnEditorShipLoad') {
                $target=@($camera.Methods | Where-Object Name -eq $method)
                if($target.Count -ne 1 -or $target[0].ReturnType.FullName -ne 'System.Void') {
                    throw "Unexpected KSP camera hook $building.$method"
                }
            }
        }
        'PASS editor cameras, all four native hooks resolved'
    } finally { if ($game -is [IDisposable]) { $game.Dispose() } }
}
