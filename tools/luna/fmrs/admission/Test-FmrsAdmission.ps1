#requires -Version 7.2
# T11. Feed serialized handshakes to Luna's real reader, with no sockets or live universe.
param(
    [Parameter(Mandatory)][string]$ServerPath,
    [Parameter(Mandatory)][string]$Runtime,
    [string]$Output=[IO.Path]::GetTempPath(),
    [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
$ErrorActionPreference='Stop'
$Runtime=(Resolve-Path -LiteralPath $Runtime).Path
$dir=(New-Item -ItemType Directory -Path (Join-Path $Output ('fmrs-admission-'+[guid]::NewGuid().ToString('N')))).FullName
Copy-Item -LiteralPath "$ServerPath\Server.runtimeconfig.json" -Destination $dir
Get-ChildItem -LiteralPath $ServerPath -Filter '*.dll' -File | Copy-Item -Destination $dir
$refs=foreach($file in Get-ChildItem -LiteralPath "$Runtime\shared\Microsoft.NETCore.App\6.0.36" -Filter '*.dll' -File) {
    try { $null=[Reflection.AssemblyName]::GetAssemblyName($file.FullName); '/r:"'+$file.FullName+'"' }
    catch [BadImageFormatException] {}
}
$refs | Set-Content -LiteralPath "$dir\refs.rsp" -Encoding utf8BOM
& $Compiler "@$dir\refs.rsp" /nologo /nostdlib+ /target:exe "/out:$dir\Trial.dll" "/r:$dir\Server.dll" "/r:$dir\Lidgren.Core.dll" "$PSScriptRoot\FmrsAdmission.cs" "$PSScriptRoot\AdmissionTests.cs" "$PSScriptRoot\TrialPeers.cs"
if ($LASTEXITCODE) { throw 'T11 admission build failed.' }
Push-Location -LiteralPath $dir
try {
    & "$Runtime\dotnet.exe" exec --runtimeconfig "$dir\Server.runtimeconfig.json" "$dir\Trial.dll"
    if ($LASTEXITCODE) { throw "T11 admission failed. Inspect $dir" }
} finally { Pop-Location }
