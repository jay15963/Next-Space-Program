#requires -Version 7.0
# Use a fresh PowerShell process per KSP version. The client tests also run
# without Luna or KSP. Supply both paths to verify the generated lock mask.
param(
    [string]$LunaSource,
    [string]$Managed,
    [string]$Output = [IO.Path]::GetTempPath()
)
$ErrorActionPreference = 'Stop'
$source = Split-Path $PSScriptRoot -Parent
$client = [IO.File]::ReadAllText("$source\ClockClient.cs")
$start = $client.IndexOf('private static double Deadline()', [StringComparison]::Ordinal)
$end = $client.IndexOf('internal static void OnRate()', [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'Shared time methods not found' }
$test = [IO.File]::ReadAllText("$PSScriptRoot\TimeMenuTests.cs").Replace('//TIME-MENU',$client.Substring($start,$end-$start))
Add-Type -TypeDefinition $test -CompilerOptions '/nowarn:0649'
[TimeMenuTests]::Run()
if (!$LunaSource -and !$Managed) { return }
if (!$LunaSource -or !$Managed) { throw 'Supply both -LunaSource (Luna root) and -Managed (KSP managed assemblies)' }

. "$source\ClockSource.ps1"
$folder = New-Item -ItemType Directory -Path (Join-Path $Output ("time-menu-" + [Guid]::NewGuid().ToString('N')))
$file = New-NspClockSource "$LunaSource\LmpClient\Systems\VesselLockSys\VesselLockSystem.cs" $folder.FullName
$code = [IO.File]::ReadAllText($file)
$mask = [regex]::Match($code,'public const ControlTypes BlockAllControls = [^;]+;').Value
$guard = [regex]::Match($code,'InputLockManager.SetControlLock\(([^,]+), SpectateLock\);').Groups[1].Value
if (!$mask -or !$guard) { throw 'Spectator lock hook not found' }
[void][Reflection.Assembly]::LoadFrom("$Managed\Mono.Cecil.dll")
$game = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$Managed\Assembly-CSharp.dll")
try {
    $enum = ($game.MainModule.GetType('ControlTypes').Fields | Where-Object HasConstant |
        ForEach-Object { "$($_.Name) = $($_.Constant)UL" }) -join ','
} finally {
    if ($game -is [IDisposable]) { $game.Dispose() }
}
Add-Type -TypeDefinition @"
public enum ControlTypes : ulong { $enum }
namespace LmpClient.Nsp { public static class ClockClient { public static bool Active; } }
public static class LockCheck {
    $mask
    public static void Run() {
        foreach (bool active in new[] { true, false }) {
            LmpClient.Nsp.ClockClient.Active = active;
            ControlTypes applied = $guard;
            var allowed = ControlTypes.TIMEWARP | ControlTypes.VESSEL_SWITCHING | ControlTypes.TARGETING;
            if (applied != (active ? BlockAllControls & ~allowed : BlockAllControls) ||
                (applied & ControlTypes.THROTTLE) == 0 || (applied & ControlTypes.STAGING) == 0)
                throw new System.Exception("Spectator mask changed other controls or blocked shared time");
        }
    }
}
"@
[LockCheck]::Run()
Write-Output 'PASS generated Luna spectator lock with KSP control mask, time, local targeting and switching allowed without piloting'
