#requires -Version 7.0
param(
    [string]$SourceRoot=(Split-Path $PSScriptRoot -Parent),
    [string]$WorkRoot=[IO.Path]::GetTempPath()
)
$ErrorActionPreference='Stop'
$clock=[IO.File]::ReadAllText((Join-Path $SourceRoot 'ClockClient.cs'))
function Get-ClockGuard([string]$First,[string]$Next){
    $i=$clock.IndexOf($First,[StringComparison]::Ordinal)
    if($i -lt 0){throw "Expected $First"}
    $j=$clock.IndexOf($Next,$i,[StringComparison]::Ordinal)
    if($j -le $i){throw "Expected $Next"}
    $clock.Substring($i,$j-$i)
}
$guards=Get-ClockGuard 'private static bool Recent(' 'internal static bool Receive(ModMsgData data)'
$resume=Get-ClockGuard 'internal static void Resume(long incident, long warning)' 'internal static void Tick()'
$source=@"
using System;
using Wire=global::Nsp.Time.Wire;
namespace LmpClient.Nsp {
    internal static partial class ClockClient {
        $guards
        $resume
    }
}
"@
$generated=Join-Path $WorkRoot ("panel-guards-"+[Guid]::NewGuid().ToString('N')+".cs")
[IO.File]::WriteAllText($generated,$source)
$files=foreach($f in 'Wire.cs','FlightWire.cs','EmergencyPanel.cs'){Join-Path $SourceRoot $f}
$files+=Join-Path $PSScriptRoot 'PanelStubs.cs'
$files+=Join-Path $PSScriptRoot 'PanelTests.cs'
$files+=$generated
Add-Type -Path $files -CompilerOptions '/nowarn:0649,0414,0169'
[LmpClient.Nsp.PanelTests]::Run()
[LmpClient.Nsp.PanelTests]::RunMeridian()
