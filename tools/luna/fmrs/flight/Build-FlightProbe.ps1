#requires -Version 7.2
# Compiles a private local or connected harness. It never starts or installs a game.
param([Parameter(Mandatory)][string]$StockManaged,
      [Parameter(Mandatory)][string]$HarmonyDll,
      [Parameter(Mandatory)][string]$Output,
      [switch]$Connected,
      [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'))
$ErrorActionPreference='Stop'
$dir=New-Item -ItemType Directory -Path (Join-Path $Output ('flight-'+[guid]::NewGuid().ToString('N')))
$inputFiles=@('Assembly-CSharp','UnityEngine','UnityEngine.CoreModule','UnityEngine.PhysicsModule',
    'UnityEngine.IMGUIModule','UnityEngine.UI','UnityEngine.AnimationModule','UnityEngine.ScreenCaptureModule',
    'UnityEngine.ImageConversionModule','UnityEngine.TextRenderingModule','UnityEngine.InputLegacyModule','UnityEngine.UnityWebRequestModule')
$refs=foreach($name in $inputFiles) { '/r:"'+(Resolve-Path -LiteralPath "$StockManaged\$name.dll").Path+'"' }
$refs | Set-Content -LiteralPath "$dir\probe.rsp" -Encoding utf8BOM
$opts=@("@$dir\probe.rsp",'/r:System.Numerics.dll','/r:System.Xml.dll','/define:NSP_LOCAL_FMRS','/nologo','/target:library')
if ($Connected) {
    $opts=$opts -replace '/define:NSP_LOCAL_FMRS','/define:NSP_CONNECTED_FMRS'
    & $Compiler @opts "/out:$dir\NspT11Connected.dll" "$PSScriptRoot\ConnectedProbe.cs"
    if ($LASTEXITCODE) { throw 'Falha ao compilar sonda conectada.' }
}
& $Compiler @opts "/out:$dir\Pilot.dll" "$PSScriptRoot\Pilot.cs"
if ($LASTEXITCODE) { throw 'Falha ao compilar piloto de ensaio.' }
if ($Connected) { $dir.FullName; return }
& $Compiler @opts "/r:$HarmonyDll" "/out:$dir\NspT11Probe.dll" "$PSScriptRoot\FlightProbe.cs" "$PSScriptRoot\..\client\SoloWorld.cs" "$PSScriptRoot\..\client\FmrsJourney.cs" "$PSScriptRoot\..\client\FmrsHooks.cs"
if ($LASTEXITCODE) { throw 'Falha ao compilar ensaio do FMRS.' }
$dir.FullName
