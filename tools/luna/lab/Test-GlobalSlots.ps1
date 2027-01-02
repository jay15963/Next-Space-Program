#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Runtime,
    [switch]$CheckJunction,
    [string]$Output = [IO.Path]::GetTempPath(),
    [string]$Compiler = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$fx = (Resolve-Path -LiteralPath "$Runtime\shared\Microsoft.NETCore.App\6.0.36").Path
$test = Join-Path $Output ("slot-tests-" + [guid]::NewGuid().ToString("N"))
$null = New-Item -ItemType Directory -Path $test
if ($CheckJunction) {
    $null = New-Item -ItemType Directory -Path "$test\links\Universe","$test\links\outside"
    Set-Content -LiteralPath "$test\links\Universe\NSP-Clock.txt" -Value '10'
    $null = New-Item -ItemType Junction -Path "$test\links\Universe\jump" -Target "$test\links\outside"
}
$refs = foreach ($file in Get-ChildItem -LiteralPath $fx -Filter '*.dll' -File) {
    try {
        $null = [Reflection.AssemblyName]::GetAssemblyName($file.FullName)
        '/r:"' + $file.FullName + '"'
    } catch [BadImageFormatException] { continue }
}
$refs | Set-Content -LiteralPath "$test\slots.rsp" -Encoding utf8BOM
& $Compiler "@$test\slots.rsp" /nologo /nostdlib+ /target:exe /langversion:latest "/out:$test\slots.dll" "$PSScriptRoot\GlobalSlots.cs" "$PSScriptRoot\GlobalSlotsTests.cs"
if ($LASTEXITCODE) { throw 'GlobalSlots compilation failed.' }
'{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"6.0.36"}}}' |
    Set-Content -LiteralPath "$test\slots.runtimeconfig.json" -Encoding utf8
& "$Runtime\dotnet.exe" "$test\slots.dll"
if ($LASTEXITCODE) { throw 'GlobalSlots tests failed.' }
