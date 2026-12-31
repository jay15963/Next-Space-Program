#requires -Version 7
# Offline. Compile the real generated TimeSyncSystem alongside small game stubs.
param(
    [Parameter(Mandatory)][string]$LunaSource,
    [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
. "$PSScriptRoot\ClockSource.ps1"
$source=(Resolve-Path -LiteralPath "$LunaSource\LmpClient\Systems\TimeSync\TimeSyncSystem.cs").Path
$out=New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('time-drift-'+[guid]::NewGuid().ToString('N')))
try {
    $cs=New-NspClockSource $source $out.FullName
    $original=[IO.File]::ReadAllText($source).Replace("`r`n","`n")
    $generated=[IO.File]::ReadAllText($cs).Replace("`r`n","`n")
    $method='public void ForceTimeSync()'
    if($original.IndexOf($method) -lt 0 -or $generated.IndexOf($method) -lt 0 -or
       $original.Substring($original.IndexOf($method)) -cne $generated.Substring($generated.IndexOf($method))){
        throw 'ForceTimeSync, SetGameTime or SkewClock changed'
    }
    & $Compiler /nologo /langversion:latest /target:exe "/out:$out\Drift.exe" "$PSScriptRoot\TimeSyncStubs.cs" "$PSScriptRoot\TimeSyncTests.cs" $cs
    if($LASTEXITCODE){throw 'Drift test compilation failed'}
    & "$out\Drift.exe"
    if($LASTEXITCODE){throw 'Drift test failed'}
} finally {
    foreach($name in 'Drift.exe','TimeSyncSystem.cs'){
        $file=Join-Path $out.FullName $name
        if(Test-Path -LiteralPath $file -PathType Leaf){Remove-Item -LiteralPath $file}
    }
    [IO.Directory]::Delete($out.FullName)
}
