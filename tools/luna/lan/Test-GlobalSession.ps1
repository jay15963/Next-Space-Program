#requires -Version 7.2
# Use only an isolated copy of binaries. No sockets, no KSP, no live Universe.
param([Parameter(Mandatory)][string]$ServerPath,[Parameter(Mandatory)][string]$Runtime,
    [string]$Output=[IO.Path]::GetTempPath(),
    [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'))
$ErrorActionPreference='Stop'
$dir=Join-Path $Output ('global-session-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $dir
foreach($name in @('Server.runtimeconfig.json') + @(Get-ChildItem -LiteralPath $ServerPath -Filter '*.dll' -File | Where-Object Name -notmatch 'Tests?\.dll$' | ForEach-Object Name)){
    Copy-Item -LiteralPath "$ServerPath\$name" -Destination $dir
}
$null=New-Item -ItemType Directory -Path "$dir\Plugins"
Copy-Item -LiteralPath "$ServerPath\Plugins\Nsp.Clock.dll" -Destination "$dir\Plugins"
Copy-Item -LiteralPath "$dir\Plugins\Nsp.Clock.dll" -Destination $dir
$refs=foreach($f in Get-ChildItem "$Runtime\shared\Microsoft.NETCore.App\6.0.36","$dir" -Filter '*.dll' -File){
    try { $null=[Reflection.AssemblyName]::GetAssemblyName($f.FullName); '/r:"'+$f.FullName+'"' } catch [BadImageFormatException] {}
}
$refs|Set-Content -LiteralPath "$dir\host.rsp" -Encoding utf8BOM
& $Compiler "@$dir\host.rsp" /nologo /nostdlib+ /target:exe "/out:$dir\Trial.dll" "$PSScriptRoot\GlobalSessionTests.cs" "$PSScriptRoot\QuickWire.cs" "$PSScriptRoot\..\fmrs\FmrsWire.cs" "$PSScriptRoot\..\fmrs\admission\TrialPeers.cs" "$PSScriptRoot\..\career\CareerLedger.cs" "$PSScriptRoot\..\career\CareerWire.cs" "$PSScriptRoot\..\time\Wire.cs" "$PSScriptRoot\..\time\FlightWire.cs" "$PSScriptRoot\..\editor\WorkshopWire.cs" "$PSScriptRoot\..\maneuver\ManeuverWire.cs"
if ($LASTEXITCODE) {throw 'Compilação T10'}
Set-Content -LiteralPath "$dir\Sandbox.profile" -Value ('B'*64) -Encoding ascii
$null=New-Item -ItemType File -Path "$dir\T10.fixture"
foreach($profile in 'sandbox','career') {
    $run=Join-Path $dir $profile
    $null=New-Item -ItemType Directory -Path $run
    Get-ChildItem -LiteralPath $dir -File | Copy-Item -Destination $run
    Copy-Item -LiteralPath "$dir\Plugins" -Destination $run -Recurse
    Push-Location -LiteralPath $run
    try {
        foreach($mode in 'save','restore') {
            & "$Runtime\dotnet.exe" exec --runtimeconfig "$run\Server.runtimeconfig.json" "$run\Trial.dll" $mode $profile
            $expected=if ($mode -eq 'save') {59} else {0}
            if ($LASTEXITCODE -ne $expected) { throw "T10 $profile $mode ($LASTEXITCODE). Arquivos em $run" }
        }
    } finally { Pop-Location }
    "PASS T10 $profile em duas sessões do plugin, clientes simulados e arquivos da cópia isolada."
}
