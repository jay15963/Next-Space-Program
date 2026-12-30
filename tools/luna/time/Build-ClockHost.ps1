param(
    [Parameter(Mandatory)][string]$ServerPath,
    [Parameter(Mandatory)][string]$Runtime,
    [string]$Compiler='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
)
$ErrorActionPreference='Stop'
$fx=(Resolve-Path "$Runtime\shared\Microsoft.NETCore.App\6.0.36").Path
$ServerPath=(Resolve-Path -LiteralPath $ServerPath).Path
$dst=Join-Path $ServerPath 'Plugins\Nsp.Clock.dll'
if(Test-Path -LiteralPath $dst){throw 'Choose a clean lab server'}
if(!(Test-Path "$ServerPath\Nsp.Checkpoint.dll") -or (Test-Path "$ServerPath\Universe\StartTime.txt")){ throw 'Use a fresh lab universe' }
$refs=foreach($f in Get-ChildItem -LiteralPath $fx -Filter '*.dll' -File){
    try{$null=[Reflection.AssemblyName]::GetAssemblyName($f.FullName); '/r:"'+$f.FullName+'"'}catch [BadImageFormatException]{continue}
}
$lines=@('/target:library','/nologo','/nostdlib+','/langversion:latest','/optimize+','/deterministic+')
$lines+=$refs
$lines+='/r:"'+$ServerPath+'\Server.dll"'
$lines+='/out:"'+$dst+'"'
foreach($f in 'Wire.cs','UniverseClock.cs','ClockPlugin.cs'){$lines+='"'+$PSScriptRoot+'\'+$f+'"'}
$lines|Set-Content -LiteralPath "$ServerPath\clock.rsp" -Encoding utf8BOM
& $Compiler "@$ServerPath\clock.rsp"
if($LASTEXITCODE){throw 'Clock plugin build failed'}
Get-FileHash -LiteralPath $dst
