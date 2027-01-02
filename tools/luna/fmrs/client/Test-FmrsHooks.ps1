#requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$HarmonyDll,
    [string]$Output=[IO.Path]::GetTempPath(),
    [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
$ErrorActionPreference='Stop'
$dir=New-Item -ItemType Directory -Path (Join-Path $Output ('fmrs-hooks-'+[guid]::NewGuid().ToString('N')))
Copy-Item -LiteralPath $HarmonyDll -Destination "$dir\0Harmony.dll"
& $Compiler /nologo /define:NSP_TEST_FMRS_HOOKS /target:exe "/out:$dir\Trial.exe" "/r:$dir\0Harmony.dll" "$PSScriptRoot\FmrsHooks.cs" "$PSScriptRoot\FmrsJourney.cs" "$PSScriptRoot\HookTests.cs"
if ($LASTEXITCODE) { throw 'T11 hooks build failed.' }
& "$dir\Trial.exe"
if ($LASTEXITCODE) { throw "T11 hooks failed. Inspect $dir" }
