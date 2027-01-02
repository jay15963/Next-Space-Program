# Run in a new process with the exact same references as HostHookTests.
param(
    [Parameter(Mandatory)][string]$Folder,
    [Parameter(Mandatory)][string]$References,
    [Parameter(Mandatory)][string]$Compiler,
    [Parameter(Mandatory)][string]$Runtime
)
$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath "$Folder\NSP-HookTest.flag" -PathType Leaf) -or
    (Test-Path -LiteralPath "$Folder\Universe-T05")) { throw 'T05 requer uma cópia nova de teste.' }
& $Compiler "@$References" /nologo /nostdlib+ /target:exe "/out:$Folder\CrewHostTests.dll" "$PSScriptRoot\CrewHostTests.cs"
if ($LASTEXITCODE) { throw 'Falha ao compilar o teste de tripulação.' }
& "$Runtime\dotnet.exe" exec --runtimeconfig "$Folder\Server.runtimeconfig.json" --depsfile "$Folder\Server.deps.json" "$Folder\CrewHostTests.dll"
if ($LASTEXITCODE) { throw 'Falha em T05, tripulação e EVA.' }

# Same client source, deterministic event doubles. No Server.dll, KSP or Unity.
$framework = Get-Content -LiteralPath $References | Where-Object { $_ -like '*\Microsoft.NETCore.App\*' }
$framework | Set-Content -LiteralPath "$Folder\crew-client.rsp" -Encoding utf8BOM
& $Compiler "@$Folder\crew-client.rsp" /nologo /nostdlib+ /target:exe "/out:$Folder\CrewClientTests.dll" `
    "$PSScriptRoot\CrewClient.cs" "$PSScriptRoot\CrewClientTests.cs"
if ($LASTEXITCODE) { throw 'Falha ao compilar o ensaio de eventos do cliente.' }
& "$Runtime\dotnet.exe" exec --runtimeconfig "$Folder\Server.runtimeconfig.json" "$Folder\CrewClientTests.dll"
if ($LASTEXITCODE) { throw 'Falha em T05 nos eventos do cliente.' }
