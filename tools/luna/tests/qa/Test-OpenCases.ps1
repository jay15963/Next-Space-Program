#requires -Version 7.0
# Minimal reproductions of findings that QA has not fixed. Each case runs in its
# own PowerShell process because the test doubles reuse the same type names.
# The default only reports the current behaviour. -RequireFix turns every open
# case into a failure, to be used by whoever takes the correction.
# 'split' uses -Server for the upstream control. Supply a new lab config,
# runtime and Cecil to also exercise the actual NSP message reader.
[CmdletBinding()]
param(
    [ValidateSet('observer','coverage','clock','first','split')][string]$Case,
    [string]$Server,
    [string]$Config,
    [string]$Runtime,
    [string]$Cecil,
    [string]$Compiler,
    [string]$SourceRoot = (Join-Path $PSScriptRoot '../..'),
    [switch]$RequireFix
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $SourceRoot).Path
if (!$Case) {
    $failed = 0
    foreach ($name in 'observer','coverage','clock','first','split') {
        if ($name -eq 'split' -and !$Server) { 'SKIP split: supply -Server'; continue }
        $next = @('-NoProfile','-File',$PSCommandPath,'-Case',$name,'-SourceRoot',$root)
        if ($Server) { $next += '-Server',$Server }
        if ($Config) { $next += '-Config',$Config,'-Runtime',$Runtime,'-Cecil',$Cecil }
        if ($Compiler) { $next += '-Compiler',$Compiler }
        if ($RequireFix) { $next += '-RequireFix' }
        & (Join-Path $PSHOME ($IsWindows ? 'pwsh.exe' : 'pwsh')) @next
        if ($LASTEXITCODE) { $failed++ }
    }
    if ($failed) { throw "$failed case(s) failed" }
    return
}
$time = Join-Path $root 'time'
$quiet = '/nowarn:0649,0414,0169,0436,1701'
switch ($Case) {
    { $_ -in 'observer','coverage' } {
        $files = @(foreach ($name in 'ClockPlugin','UniverseClock','Wire','FlightWire','FlightHost','RecoveryHost',
            'RecoveryHostTests','RepeatPluginTests','MultiLossTests','ExitStore','ExitImage') { Join-Path $time "$name.cs" })
        if (Test-Path -LiteralPath "$time/KeySample.cs") { $files += Join-Path $time 'KeySample.cs' }
        $files += foreach ($name in 'StoreDoubles','PausedExitTests','ObserverOrderCase') { Join-Path $PSScriptRoot "$name.cs" }
        $build = @{ Path = $files; CompilerOptions = @($quiet) }
        if ($Server) {
            $refs = foreach ($name in 'LunaConfigNode.dll','Server.dll') { (Resolve-Path -LiteralPath (Join-Path $Server $name)).Path }
            foreach ($ref in $refs) { $null = [Reflection.Assembly]::LoadFrom($ref) }
            $build.ReferencedAssemblies = @((Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll').FullName) + $refs
            $build.CompilerOptions += '/define:LUNA'
        }
        Add-Type @build
        $folder = Join-Path ([IO.Path]::GetTempPath()) ('qa-observer-' + [Guid]::NewGuid().ToString('N'))
        $null = New-Item -ItemType Directory -Path $folder
        $prior = [Console]::Out
        try {
            [Console]::SetOut([IO.TextWriter]::Null)
            $open = if ($Case -eq 'observer') { [Nsp.Time.ClockPlugin]::ObserverOrder($folder) } else { [Nsp.Time.ClockPlugin]::ExitCoverage($folder) }
        } finally {
            [Console]::SetOut($prior)
            Remove-Item -LiteralPath $folder -Recurse
        }
    }
    'clock' {
        $source = @(foreach ($name in 'Wire','FlightWire','FuelTanks','FuelTransfer','FuelStubs') { Join-Path $time "$name.cs" })
        $source += Join-Path $PSScriptRoot 'HandoffClockCase.cs'
        $code = foreach ($file in $source) {
            "namespace QaClock {`n" + [IO.File]::ReadAllText($file).Replace('global::Nsp.Time.','global::QaClock.Nsp.Time.') + "`n}"
        }
        Add-Type -TypeDefinition ($code -join "`n") -CompilerOptions $quiet
        $open = [QaClock.HandoffClockCase]::Run()
    }
    'first' {
        $files = @(foreach ($name in 'SurfaceLead.cs','SurfaceReplica.cs','Wire.cs','FlightWire.cs','SurfaceGuards/SurfaceDoubles.cs') { Join-Path $time $name })
        $files += Join-Path $PSScriptRoot 'FirstPositionCase.cs'
        Add-Type -Path $files -CompilerOptions $quiet
        $held = 0
        $open = [FirstPositionCase]::Run([ref]$held)
        "PASS first: $held of 6 handoff cases keep refusing the stale position"
    }
    'split' {
        if (!$Server) { throw 'Supply -Server' }
        $refs = foreach ($name in 'LunaConfigNode.dll','Lidgren.Core.dll','Server.dll') { (Resolve-Path -LiteralPath (Join-Path $Server $name)).Path }
        foreach ($ref in $refs) { $null = [Reflection.Assembly]::LoadFrom($ref) }
        $base = (Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll').FullName
        Add-Type -Path (Join-Path $PSScriptRoot 'SplitWindowCase.cs') -ReferencedAssemblies (@($base) + $refs) -CompilerOptions $quiet
        $control = [SplitWindowCase]::Run()
        if (!$control) { throw 'The stock Luna negative control did not reproduce the duplicate' }
        "CONTROL Luna 0.29.2 | $control"
        if (!$Config) {
            if ($RequireFix) { throw 'Supply -Config, -Runtime and -Cecil to verify NSP' }
            'SKIP split NSP: supply -Config, -Runtime and -Cecil'
            return
        }
        if (!$Runtime -or !$Cecil) { throw 'Supply -Runtime and -Cecil' }
        $destination = Join-Path ([IO.Path]::GetTempPath()) ('qa-split-' + [Guid]::NewGuid().ToString('N'))
        $options = @('-NoProfile','-File',(Join-Path $root 'lab/Test-LabHost.ps1'),
            '-Source',$Server,'-Output',$destination,'-Config',$Config,'-Runtime',$Runtime,
            '-Cecil',$Cecil,'-Checkpoint',(Join-Path $root 'lab/VesselCheckpoint.cs'),'-CheckSplitWindow')
        if ($Compiler) { $options += '-Compiler',$Compiler }
        & (Join-Path $PSHOME ($IsWindows ? 'pwsh.exe' : 'pwsh')) @options
        if ($LASTEXITCODE) { throw 'NSP split verification failed' }
        $open = @()
    }
}
foreach ($line in $open) { "OPEN $Case | $line" }
if (!$open) { "CLOSED $Case" }
elseif ($RequireFix) { throw "$Case is still open" }
