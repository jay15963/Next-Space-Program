#requires -Version 7.2
param([Parameter(Mandatory)][string]$ServerPath,[Parameter(Mandatory)][string]$Runtime,
      [string]$Output=[IO.Path]::GetTempPath(),[string]$RecordedVessels,
      [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'))
$ErrorActionPreference='Stop'
$dir=Join-Path $Output ('fmrs-landing-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $dir
foreach ($name in 'Server.runtimeconfig.json','Server.dll','LunaConfigNode.dll') {
    Copy-Item -LiteralPath "$ServerPath\$name" -Destination $dir
}
$refs=foreach ($f in Get-ChildItem -LiteralPath "$Runtime\shared\Microsoft.NETCore.App\6.0.36" -Filter '*.dll' -File) {
    try { $null=[Reflection.AssemblyName]::GetAssemblyName($f.FullName); '/r:"'+$f.FullName+'"' }
    catch [BadImageFormatException] {}
}
$refs | Set-Content -LiteralPath "$dir\refs.rsp" -Encoding utf8BOM
& $Compiler "@$dir\refs.rsp" /nologo /nostdlib+ /target:exe "/out:$dir\Trial.dll" "/r:$dir\Server.dll" "/r:$dir\LunaConfigNode.dll" "$PSScriptRoot\LandingProof.cs" "$PSScriptRoot\LandingTests.cs"
if ($LASTEXITCODE) { throw 'T11 landing test build failed.' }
$extra=@()
if ($RecordedVessels) { $extra+= (Resolve-Path -LiteralPath $RecordedVessels).Path }
Push-Location -LiteralPath $dir
try {
    & "$Runtime\dotnet.exe" exec --runtimeconfig "$dir\Server.runtimeconfig.json" "$dir\Trial.dll" @extra
    if ($LASTEXITCODE) { throw "T11 landing test failed. Inspect $dir" }
} finally { Pop-Location }
