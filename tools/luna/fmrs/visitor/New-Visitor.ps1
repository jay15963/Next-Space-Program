#requires -Version 7.2
# Build only. No socket is opened. Each optional invocation of Visitor.dll
# requires an explicit scenario and makes one connection to the local lab.
param([Parameter(Mandatory)][string]$ServerPath,[Parameter(Mandatory)][string]$Runtime,
      [string]$Output=[IO.Path]::GetTempPath(),
      [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'))
$ErrorActionPreference='Stop'
$dir=(New-Item -ItemType Directory -Path (Join-Path $Output ('visitor-'+[guid]::NewGuid().ToString('N')))).FullName
Get-ChildItem -LiteralPath $ServerPath -File -Filter '*.dll' |
    Where-Object Name -NotMatch 'Tests?\.dll$' | Copy-Item -Destination $dir
Copy-Item -LiteralPath "$ServerPath\Server.runtimeconfig.json" -Destination "$dir\Visitor.runtimeconfig.json"
$refs=foreach($f in Get-ChildItem -LiteralPath "$Runtime\shared\Microsoft.NETCore.App\6.0.36" -Filter '*.dll' -File) {
    try { $null=[Reflection.AssemblyName]::GetAssemblyName($f.FullName); '/r:"'+$f.FullName+'"' }
    catch [BadImageFormatException] {}
}
$refs|Set-Content -LiteralPath "$dir\refs.rsp" -Encoding utf8BOM
& $Compiler "@$dir\refs.rsp" /nologo /nostdlib+ /target:exe "/out:$dir\Visitor.dll" "/r:$dir\Server.dll" "/r:$dir\Lidgren.Core.dll" "/r:$dir\LunaConfigNode.dll" "$PSScriptRoot\Visitor.cs" "$PSScriptRoot\..\..\time\Wire.cs" "$PSScriptRoot\..\..\time\FlightWire.cs"
if ($LASTEXITCODE) { throw 'Visitor build failed.' }
$dir
