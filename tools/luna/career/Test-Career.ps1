#requires -Version 7.0
# Offline host checks. All files, including simulated saves, use a fresh scratch directory.
[CmdletBinding()]
param([string]$Output=[IO.Path]::GetTempPath(),
      [string]$Dotnet='dotnet',
      [string]$Compiler='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
$ErrorActionPreference='Stop'
$dir=Join-Path $Output ('career-check-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path "$dir\Universe" -Force
$runtime=& $Dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft\.NETCore\.App 6\.0\.\d+ \[' } | Select-Object -Last 1
if ($runtime -notmatch '^Microsoft\.NETCore\.App ((\d+\.\d+)\.\d+) \[(.+)\]$') {
    throw 'O teste requer Microsoft.NETCore.App 6.0.'
}
$version=$Matches[1]
$target='net'+$Matches[2]
$runtimePath=Join-Path $Matches[3] $version
$refs=foreach ($file in Get-ChildItem -LiteralPath $runtimePath -File -Filter '*.dll') {
    try { $null=[Reflection.AssemblyName]::GetAssemblyName($file.FullName)
          '/r:"'+$file.FullName+'"' } catch [BadImageFormatException] {}
}
$refs | Set-Content -LiteralPath "$dir\test.rsp" -Encoding utf8BOM
& $Compiler "@$dir\test.rsp" /nologo /nostdlib+ /target:exe /langversion:latest /warnaserror+ "/out:$dir\check.dll" "$PSScriptRoot\CareerLedger.cs" "$PSScriptRoot\CareerWire.cs" "$PSScriptRoot\CareerTests.cs"
if ($LASTEXITCODE) { throw 'Falha ao compilar o teste de carreira.' }
@{runtimeOptions=@{tfm=$target;framework=@{name='Microsoft.NETCore.App';version=$version}}} |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$dir\check.runtimeconfig.json" -Encoding ascii
& $Dotnet "$dir\check.dll" "$dir\Universe"
if ($LASTEXITCODE) { throw 'Falha ao testar a carreira.' }
& $Compiler "@$dir\test.rsp" /nologo /nostdlib+ /target:exe /define:NSP_TEST_AGENCY /warnaserror+ "/out:$dir\panel.dll" "$PSScriptRoot\CareerClient.cs" "$PSScriptRoot\CareerWire.cs" "$PSScriptRoot\PanelTests.cs"
if ($LASTEXITCODE) { throw 'Falha ao compilar o painel.' }
& $Dotnet exec --runtimeconfig "$dir\check.runtimeconfig.json" "$dir\panel.dll"
if ($LASTEXITCODE) { throw 'Falha ao testar o painel.' }
