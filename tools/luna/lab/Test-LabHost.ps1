#requires -Version 7.0
# Create a disposable host and exercise its storage methods without starting the server.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$Config,
    [Parameter(Mandatory)][string]$Checkpoint,
    [Parameter(Mandatory)][string]$Runtime,
    [Parameter(Mandatory)][string]$Cecil,
    [switch]$CheckSplitWindow,
    [string]$Compiler = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$null = $PSBoundParameters.Remove('CheckSplitWindow')
& "$PSScriptRoot\New-LabHost.ps1" @PSBoundParameters
$test = (Resolve-Path -LiteralPath $Output).Path
$refs = Get-Content -LiteralPath "$test\checkpoint.rsp" | Where-Object { $_ -match '^/r:' -and $_ -notlike '*\Server.dll"' }
$refs += '/r:"' + $test + '\Server.dll"'
$refs += '/r:"' + $test + '\Nsp.Checkpoint.dll"'
$refs | Set-Content -LiteralPath "$test\tests.rsp" -Encoding utf8BOM
& $Compiler "@$test\tests.rsp" /nologo /nostdlib+ /target:exe "/out:$test\HostHookTests.dll" "$PSScriptRoot\HostHookTests.cs"
if ($LASTEXITCODE) { throw 'Could not compile host method tests' }
$null = New-Item -ItemType File -Path "$test\NSP-HookTest.flag"
& "$PSScriptRoot\..\crew\Invoke-CrewTests.ps1" -Folder $test -References "$test\tests.rsp" -Compiler $Compiler -Runtime $Runtime
$options = @()
if ($CheckSplitWindow) { $options += '--check-split-window' }
& "$Runtime\dotnet.exe" exec --runtimeconfig "$test\Server.runtimeconfig.json" --depsfile "$test\Server.deps.json" "$test\HostHookTests.dll" @options
if ($CheckSplitWindow -and $LASTEXITCODE -eq 4) { throw 'T04: inventário transitório incorreto durante a separação.' }
if ($LASTEXITCODE) { throw 'Host method tests failed' }
