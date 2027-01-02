#requires -Version 7.2
param(
    [string]$Output=[IO.Path]::GetTempPath(),
    [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
$ErrorActionPreference='Stop'
$dir=New-Item -ItemType Directory -Path (Join-Path $Output ('fmrs-client-'+[guid]::NewGuid().ToString('N')))
& $Compiler /nologo "/define:NSP_TEST_FMRS_CLIENT,NSP_RADMIN_CLIENT" /target:exe "/out:$dir\Trial.exe" "$PSScriptRoot\..\FmrsClient.cs" "$PSScriptRoot\..\FmrsWire.cs" "$PSScriptRoot\..\LandingWire.cs" "$PSScriptRoot\..\LandingClient.cs" "$PSScriptRoot\ClientTests.cs"
if ($LASTEXITCODE) { throw 'T11 client build failed.' }
# A held world must stay isolated. Each failure scenario needs a fresh process.
foreach($case in 'normal','isolate-throw','reconcile-false','reconcile-throw','disconnected','denied'){
    & "$dir\Trial.exe" $case
    if ($LASTEXITCODE) { throw "T11 client failed ($case). Inspect $dir" }
}
