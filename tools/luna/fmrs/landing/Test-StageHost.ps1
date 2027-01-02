#requires -Version 7.2
# Compiled host with simulated peer and split ticket. Every write goes into
# a fresh scratch folder. Read the optional archives as immutable fixtures.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ServerPath,
    [Parameter(Mandatory)][string]$Runtime,
    [Parameter(Mandatory,ParameterSetName='archive')][string]$RecordedVessels,
    [Parameter(Mandatory,ParameterSetName='capture')][string]$FlightDir,
    [string]$Output=[IO.Path]::GetTempPath(),
    [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
$ErrorActionPreference='Stop'
$mode=if ($FlightDir) { 'flight' } else { 'archive' }
$folder=if ($FlightDir) { $FlightDir } else { $RecordedVessels }
$inputPath=(Resolve-Path -LiteralPath $folder).Path
$Runtime=(Resolve-Path -LiteralPath $Runtime).Path
if ($FlightDir) {
    foreach($required in 't11-primary.txt','t11-stage.txt','t11-final.txt','t11-wire.txt','t11-returned.txt') {
        if (!(Test-Path -LiteralPath "$inputPath\$required" -PathType Leaf)) { throw "T11 missing $required" }
    }
}
$dir=(New-Item -ItemType Directory -Path (Join-Path $Output ('stage-host-'+[guid]::NewGuid().ToString('N')))).FullName
Copy-Item -LiteralPath "$ServerPath\Server.runtimeconfig.json" -Destination $dir
Get-ChildItem -LiteralPath $ServerPath -File -Filter '*.dll' |
    Where-Object Name -NotMatch 'Tests?\.dll$' | Copy-Item -Destination $dir
$null=New-Item -ItemType Directory -Path "$dir\Plugins"
Copy-Item -LiteralPath "$ServerPath\Plugins\Nsp.Clock.dll" -Destination "$dir\Plugins"
Copy-Item -LiteralPath "$dir\Plugins\Nsp.Clock.dll" -Destination $dir
$refs=foreach($f in Get-ChildItem -LiteralPath "$Runtime\shared\Microsoft.NETCore.App\6.0.36",$dir -Filter '*.dll' -File) {
    try { $null=[Reflection.AssemblyName]::GetAssemblyName($f.FullName); '/r:"'+$f.FullName+'"' }
    catch [BadImageFormatException] {}
}
$refs|Set-Content -LiteralPath "$dir\host.rsp" -Encoding utf8BOM
$sources=foreach($s in 'StageHostTests','..\admission\TrialPeers','..\FmrsWire','..\LandingWire','..\..\time\Wire','..\..\time\FlightWire') {
    Join-Path $PSScriptRoot "$s.cs"
}
& $Compiler "@$dir\host.rsp" /nologo /nostdlib+ /target:exe "/out:$dir\Trial.dll" @sources
if ($LASTEXITCODE) {throw 'T11 host compile failed'}
$null=New-Item -ItemType File -Path "$dir\T11.fixture"
Push-Location -LiteralPath $dir
try {
    foreach($action in 'disconnect','publish','reload') {
        & "$Runtime\dotnet.exe" exec --runtimeconfig "$dir\Server.runtimeconfig.json" "$dir\Trial.dll" $mode $inputPath $action
        if ($LASTEXITCODE) { throw "T11 $action failed. Inspect $dir" }
    }
} finally { Pop-Location }
