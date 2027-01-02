#requires -Version 7.0
# Offline synthetic suite. Optionally read local stock .craft examples.
[CmdletBinding()]
param([string]$Ships,[string]$Runtime,[string]$Output=[IO.Path]::GetTempPath(),
      [string]$Compiler='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
$ErrorActionPreference='Stop'
if ($Ships) { $Ships=(Resolve-Path -LiteralPath $Ships).ProviderPath }
Add-Type -Path "$PSScriptRoot\CraftMerge.cs","$PSScriptRoot\CraftMergeTests.cs"
[Nsp.Editor.CraftMergeTests]::Run($Ships)

# Test the same host store on disk in a separate .NET 6 process.
if ($Runtime) {
    if (!$Ships) { throw 'Supply -Ships for the optional WorkshopStore test.' }
    $fx=(Resolve-Path -LiteralPath "$Runtime\shared\Microsoft.NETCore.App\6.0.36").ProviderPath
    $dir=Join-Path $Output ('workshop-'+[guid]::NewGuid().ToString('N'))
    $null=New-Item -ItemType Directory -Path "$dir\empty"
    $refs=foreach($file in Get-ChildItem -LiteralPath $fx -File -Filter '*.dll') {
        try { $null=[Reflection.AssemblyName]::GetAssemblyName($file.FullName)
              '/r:"'+$file.FullName+'"' } catch [BadImageFormatException] {}
    }
    $refs|Set-Content -LiteralPath "$dir\test.rsp" -Encoding utf8BOM
    $sources=foreach($name in 'CraftMerge','WorkshopWire','WorkshopStore','CraftMergeTests') {
        Join-Path $PSScriptRoot "$name.cs"
    }
    & $Compiler "@$dir\test.rsp" /nologo /nostdlib+ /target:exe /langversion:latest /define:ACTUAL_STORE "/out:$dir\test.dll" @sources
    if ($LASTEXITCODE) {throw 'WorkshopStore compilation failed.'}
    '{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"6.0.36"}}}' |
        Set-Content -LiteralPath "$dir\test.runtimeconfig.json" -Encoding ascii
    & "$Runtime\dotnet.exe" "$dir\test.dll" "$dir\empty" $Ships
    if ($LASTEXITCODE) {throw 'WorkshopStore round-trip test failed.'}
}
