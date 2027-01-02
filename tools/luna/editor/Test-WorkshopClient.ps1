#requires -Version 7.0
# Offline two-client exercise with real protocol, host and store. No Unity,
# network sockets or existing universe files are used.
[CmdletBinding()]
param([string]$Output=[IO.Path]::GetTempPath(),
      [string]$Dotnet='dotnet',
      [string]$Compiler='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
$ErrorActionPreference='Stop'
$dir=Join-Path $Output ('workshop-check-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path "$dir\universe"
$runtime=& $Dotnet --list-runtimes | Where-Object {$_ -match '^Microsoft\.NETCore\.App [0-9]+\.[0-9]+\.[0-9]+ \['} | Select-Object -Last 1
if ($runtime -notmatch '^Microsoft\.NETCore\.App ((\d+\.\d+)\.\d+) \[(.+)\]$' -or [version]$Matches[1] -lt [version]'6.0.0') {
    throw 'A .NET runtime version 6 or newer is required.'
}
$version=$Matches[1]
$target='net'+$Matches[2]
$runtimePath=Join-Path $Matches[3] $version
$refs=foreach ($file in Get-ChildItem -LiteralPath $runtimePath -File -Filter '*.dll') {
    try { $null=[Reflection.AssemblyName]::GetAssemblyName($file.FullName)
          '/r:"'+$file.FullName+'"' } catch [BadImageFormatException] {}
}
$refs | Set-Content -LiteralPath "$dir\test.rsp" -Encoding utf8BOM
# Use a deterministic stopwatch in the scratch copy only.
$client=Get-Content -LiteralPath "$PSScriptRoot\WorkshopClient.cs" -Raw
$pattern='(?m)(private static double Now\s*=>\s*)[^;]+;'
if ([regex]::Matches($client,$pattern).Count -ne 1) { throw 'Inspect WorkshopClient.Now before updating the test clock.' }
($client -replace $pattern,'$1OfflineClock.Now;') | Set-Content -LiteralPath "$dir\WorkshopClient.cs" -Encoding utf8BOM
$sources=foreach ($name in 'WorkshopWire','CraftMerge','WorkshopHost','WorkshopStore','tests\WorkshopStubs','tests\WorkshopTests') {
    Join-Path $PSScriptRoot "$name.cs"
}
& $Compiler "@$dir\test.rsp" /nologo /nostdlib+ /target:exe /langversion:latest "/out:$dir\check.dll" @sources "$dir\WorkshopClient.cs"
if ($LASTEXITCODE) {throw 'Workshop client test compilation failed.'}
@{runtimeOptions=@{tfm=$target;framework=@{name='Microsoft.NETCore.App';version=$version}}} |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$dir\check.runtimeconfig.json" -Encoding ascii
& $Dotnet "$dir\check.dll" "$dir\universe"
if ($LASTEXITCODE) {throw 'Workshop client offline checks failed.'}
