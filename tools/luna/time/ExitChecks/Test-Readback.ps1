# PowerShell 7. Two independent cold starts, without server startup or sockets.
# The host DLLs are executable code. Use only a trusted local laboratory build.
[CmdletBinding()]
param(
    [string]$Archive,
    [string]$NegativeArchive,
    [string]$HostDirectory,
    [string]$Runtime,
    [string]$WorkRoot = [IO.Path]::GetTempPath(),
    [string]$Compiler = (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
$ErrorActionPreference='Stop'
if(Test-Path Variable:PSNativeCommandUseErrorActionPreference){$PSNativeCommandUseErrorActionPreference=$false}
if(!$Archive -and !$NegativeArchive){throw 'Supply -Archive NETWORK and/or -NegativeArchive NETWORK'}
$sample=if($Archive){(Resolve-Path -LiteralPath $Archive).Path}else{(Resolve-Path -LiteralPath $NegativeArchive).Path}
if(!$HostDirectory){$HostDirectory=Join-Path $sample 'LMPServer'}
if(!$Runtime){$Runtime=Join-Path (Split-Path -Parent (Split-Path -Parent $sample)) 'kit\runtime'}
$hostDir=(Resolve-Path -LiteralPath $HostDirectory).Path
$root=(Resolve-Path -LiteralPath $WorkRoot).Path
if((Get-Item -LiteralPath $root).Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'No junctions for scratch root'}
$dotnet=(Resolve-Path -LiteralPath "$Runtime\dotnet.exe").Path
$fx=(Resolve-Path -LiteralPath "$Runtime\shared\Microsoft.NETCore.App\6.0.36").Path
$src=(Resolve-Path -LiteralPath "$PSScriptRoot\ReadbackTests.cs").Path
$serverHash=(Get-FileHash -LiteralPath "$hostDir\Server.dll").Hash
Write-Output "Read-only host protocol test with Server.dll $serverHash"
$framework=foreach($file in Get-ChildItem -LiteralPath $fx -File -Filter '*.dll'){
    try{[void][Reflection.AssemblyName]::GetAssemblyName($file.FullName);'/r:"'+$file.FullName+'"'}
    catch [BadImageFormatException]{continue}
}
function Invoke-ArchiveReadback([string]$Network,[bool]$ExpectStale){
    $net=(Resolve-Path -LiteralPath $Network).Path
    if(($root+'\').StartsWith(($net+'\'),[StringComparison]::OrdinalIgnoreCase)){throw 'Choose a scratch folder outside the archive'}
    $dest=Join-Path $root ('case-'+[Guid]::NewGuid().ToString('N'))
    [void](New-Item -ItemType Directory -Path $dest)
    $refs=@()
    foreach($file in Get-ChildItem -LiteralPath $hostDir -File -Filter '*.dll'){
        Copy-Item -LiteralPath $file.FullName -Destination "$dest\$($file.Name)"
        if($file.Name -in 'Server.dll','Lidgren.Core.dll','LunaConfigNode.dll'){$refs+='/r:"'+$dest+'\'+$file.Name+'"'}
    }
    if((Get-FileHash -LiteralPath "$dest\Server.dll").Hash -ne $serverHash){throw 'Host changed'}
    $lines=@('/target:exe','/nologo','/nostdlib+','/langversion:latest','/optimize+','/deterministic+','/main:ReadbackTests')
    $lines+=$framework
    $lines+=$refs
    $lines+='/out:"'+$dest+'\ReadbackTests.dll"'
    $lines+='"'+$src+'"'
    $lines|Set-Content -LiteralPath "$dest\test.rsp" -Encoding utf8BOM
    '{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"6.0.36"}}}' |
        Set-Content -LiteralPath "$dest\ReadbackTests.runtimeconfig.json" -Encoding ascii
    Write-Output "Input $net (negative control $ExpectStale), fresh test folder $dest"
    Push-Location -LiteralPath $dest
    try{
        & $Compiler "@$dest\test.rsp"
        if($LASTEXITCODE){throw 'Readback test compilation failed'}
        & $dotnet "$dest\ReadbackTests.dll" $net
        $rc=$LASTEXITCODE
        if($ExpectStale){
            if($rc -ne 2){throw "Expected four stale batteries on disk and wire, got exit $rc"}
            Write-Output 'PASS negative control: all four stale resource slots were rejected'
        }elseif($rc -ne 0){throw "Readback verification failed (exit $rc)"}
    }finally{Pop-Location}
}
if($NegativeArchive){Invoke-ArchiveReadback $NegativeArchive $true}
if($Archive){Invoke-ArchiveReadback $Archive $false}
exit 0
