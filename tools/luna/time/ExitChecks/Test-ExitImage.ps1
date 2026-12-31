#requires -Version 7.0
# Only use trusted, offline lab archives. Neither the server nor the plug-in runs.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$Runtime,
    [string]$TimeSource=(Join-Path $PSScriptRoot '..'),
    [string]$ImageSource=(Join-Path $TimeSource 'ExitImage.cs'),
    [string]$Output=[IO.Path]::GetTempPath(),
    [switch]$WithClock,
    [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
$ErrorActionPreference='Stop'
$net=(Resolve-Path -LiteralPath $Archive).Path
$srv=Join-Path $net 'LMPServer'
$runtimeRoot=(Resolve-Path -LiteralPath $Runtime).Path
$fx=(Resolve-Path -LiteralPath "$runtimeRoot\shared\Microsoft.NETCore.App\6.0.36").Path
$src=(Resolve-Path -LiteralPath $TimeSource).Path
$image=(Resolve-Path -LiteralPath $ImageSource).Path
$work=Join-Path (Resolve-Path -LiteralPath $Output).Path ('exit-image-'+[Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $work
try {
    $options=@('/nologo','/nostdlib+','/langversion:latest','/optimize+','/deterministic+')
    foreach($dll in Get-ChildItem -LiteralPath $fx -File -Filter '*.dll'){
        try{[void][Reflection.AssemblyName]::GetAssemblyName($dll.FullName)}
        catch [BadImageFormatException]{continue}
        $options+='/r:"'+$dll.FullName+'"'
    }
    foreach($name in 'LunaConfigNode.dll','Server.dll'){
        Copy-Item -LiteralPath "$srv\$name" -Destination "$work\$name"
        $options+='/r:"'+$work+'\'+$name+'"'
    }
    $options+='"'+$image+'"'
    $options+='"'+$src+'\FlightWire.cs"'
    if($WithClock){
        $plugin=$options+@('/target:library',('/out:"'+$work+'\Nsp.Clock.dll"'))
        foreach($name in 'Wire','UniverseClock','ClockPlugin','KeySample','CrewHost','FlightHost','RecoveryHost','FxHost','FxSample','ExitStore'){
            $plugin+='"'+$src+'\'+$name+'.cs"'
        }
        $plugin | Set-Content -LiteralPath "$work\plugin.rsp" -Encoding utf8BOM
        & $Compiler "@$work\plugin.rsp"
        if($LASTEXITCODE){throw 'Clock composition failed'}
        Write-Output 'PASS Nsp.Clock.dll with ExitStore and ExitImage'
    }
    $test=$options+@('/target:exe','/main:Nsp.Time.ExitImageTests',('/out:"'+$work+'\ExitImageTests.dll"'))
    $test+='"'+$PSScriptRoot+'\ExitImageTests.cs"'
    $test | Set-Content -LiteralPath "$work\test.rsp" -Encoding utf8BOM
    '{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"6.0.36"}}}' |
        Set-Content -LiteralPath "$work\ExitImageTests.runtimeconfig.json" -Encoding ascii
    & $Compiler "@$work\test.rsp"
    if($LASTEXITCODE){throw 'Test compilation failed'}
    & "$runtimeRoot\dotnet.exe" "$work\ExitImageTests.dll" $net
    if($LASTEXITCODE){throw 'Exit image test failed'}
} finally {
    # Clean up only known files in the fresh, private directory.
    foreach($name in 'test.rsp','plugin.rsp','Nsp.Clock.dll','ExitImageTests.dll','ExitImageTests.runtimeconfig.json','LunaConfigNode.dll','Server.dll'){
        $file=Join-Path $work $name
        if(Test-Path -LiteralPath $file -PathType Leaf){Remove-Item -LiteralPath $file}
    }
    [IO.Directory]::Delete($work,$false)
}
