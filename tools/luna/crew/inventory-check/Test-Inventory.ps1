#requires -Version 7.2
# T05. Compare vessel cargo to the separate Kerbal record after reconnect.
# No server is started. Each scenario runs with fresh queues and a throwaway Universe.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ServerPath,
    [Parameter(Mandatory)][string]$Runtime,
    [string]$Output = [IO.Path]::GetTempPath(),
    [switch]$RequireConservation,
    [switch]$Extended,
    [string]$Compiler = (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
$ErrorActionPreference='Stop'
$Runtime=(Resolve-Path -LiteralPath $Runtime).Path
$trial=(New-Item -Path (Join-Path $Output ('cargo-'+[guid]::NewGuid().ToString('N'))) -ItemType Directory).FullName
foreach ($name in 'Server.runtimeconfig.json','Server.deps.json') {
    Copy-Item -LiteralPath (Join-Path $ServerPath $name) -Destination $trial
}
Get-ChildItem -LiteralPath $ServerPath -File -Filter '*.dll' | Where-Object Name -NotMatch 'Tests?\.dll$' |
    Copy-Item -Destination $trial
$refs=foreach ($file in Get-ChildItem -LiteralPath "$Runtime\shared\Microsoft.NETCore.App\6.0.36" -File -Filter '*.dll') {
    try { $null=[Reflection.AssemblyName]::GetAssemblyName($file.FullName)
          '/r:"'+$file.FullName+'"' } catch [BadImageFormatException] {}
}
foreach ($file in 'Server.dll','LunaConfigNode.dll','Nsp.Checkpoint.dll') { $refs+='/r:"'+$trial+'\'+$file+'"' }
$refs | Set-Content -LiteralPath "$trial\probe.rsp" -Encoding utf8BOM
& $Compiler "@$trial\probe.rsp" /nologo /nostdlib+ /target:exe "/out:$trial\InventoryProbe.dll" "$PSScriptRoot\InventoryProbe.cs"
if($LASTEXITCODE){throw 'Falha ao compilar o teste de inventário.'}
$null=New-Item -ItemType File -Path "$trial\NSP-HookTest.flag"
$issues=@()
Push-Location -LiteralPath $trial
try {
    $cases=@('normal','personal-only','hold-only','replay-personal','older-cargo','replay-cargo')
    if($Extended) {
        $cases+='reverse','cancel','reconnect','eva-PHS','eva-PSH','eva-HSP','eva-HPS','eva-SHP','eva-SPH',
            'eva-SP','eva-PH','eva-HS','seed','redo','mismatch'
    }
    foreach($case in $cases){
        & "$Runtime\dotnet.exe" exec --runtimeconfig "$trial\Server.runtimeconfig.json" --depsfile "$trial\Server.deps.json" "$trial\InventoryProbe.dll" $case 2>&1 |
            Tee-Object -FilePath "$trial\$case.log" | Select-String -Pattern '^T05 (?!init-)' | ForEach-Object Line
        if ($LASTEXITCODE -eq 2) { $issues+=$case }
        elseif ($LASTEXITCODE) { throw "Erro de execução no caso $case. Veja $trial" }
    }
} finally { Pop-Location }
if($issues.Count) {
    $message="T05 não conservou o total de duas luminárias em $($issues.Count) de $($cases.Count) cenários simulados. Casos com divergência em $trial — $($issues -join ', ')"
    if($RequireConservation){ throw $message }
    Write-Warning $message
} else {
    "PASS T05 inventário sintético, dois itens após recarga e sincronização em $($cases.Count) cenários."
}
