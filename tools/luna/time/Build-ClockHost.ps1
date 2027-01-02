param(
    [Parameter(Mandatory)][string]$ServerPath,
    [Parameter(Mandatory)][string]$Runtime,
    [switch]$OrderedExit,
    [switch]$GlobalSave,
    [string]$Compiler=(Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
$ErrorActionPreference='Stop'
$fx=(Resolve-Path "$Runtime\shared\Microsoft.NETCore.App\6.0.36").Path
$ServerPath=(Resolve-Path -LiteralPath $ServerPath).Path
$dst=Join-Path $ServerPath 'Plugins\Nsp.Clock.dll'
if(Test-Path -LiteralPath $dst){throw 'Choose a clean lab server'}
if(!(Test-Path "$ServerPath\Nsp.Checkpoint.dll") -or (Test-Path "$ServerPath\Universe\StartTime.txt")){ throw 'Use a fresh lab universe' }
$refs=foreach($f in Get-ChildItem -LiteralPath $fx -Filter '*.dll' -File){
    try{$null=[Reflection.AssemblyName]::GetAssemblyName($f.FullName); '/r:"'+$f.FullName+'"'}catch [BadImageFormatException]{continue}
}
$lines=@('/target:library','/nologo','/nostdlib+','/langversion:latest','/optimize+','/deterministic+')
$lines+=$refs
$lines+='/r:"'+$ServerPath+'\Server.dll"'
$lines+='/out:"'+$dst+'"'
foreach($f in 'Wire.cs','UniverseClock.cs','ClockPlugin.cs','FlightWire.cs','FlightHost.cs','RecoveryHost.cs','FxHost.cs','FxSample.cs'){$lines+='"'+$PSScriptRoot+'\'+$f+'"'}
if ($GlobalSave) {
    if (!$OrderedExit) { throw 'F5 requires the ordered server' }
    $lines+='/define:NSP_GLOBAL'
    $lines+='/r:"'+$ServerPath+'\Nsp.Checkpoint.dll"'
    $lines+='"'+$PSScriptRoot+'\..\lan\QuickWire.cs"'
    $lines+='"'+$PSScriptRoot+'\QuickHost.cs"'
    foreach($file in 'CareerWire','CareerLedger','CareerHost'){
        $lines+='"'+$PSScriptRoot+'\..\career\'+$file+'.cs"'
    }
    foreach($file in 'FmrsWire','FmrsHost','admission\FmrsAdmission','landing\LandingProof','LandingWire','LandingHost'){
        $lines+='"'+$PSScriptRoot+'\..\fmrs\'+$file+'.cs"'
    }
    foreach($file in 'ManeuverWire','ManeuverHost'){
        $lines+='"'+$PSScriptRoot+'\..\maneuver\'+$file+'.cs"'
    }
    foreach($file in 'WorkshopWire','WorkshopHost','WorkshopStore','CraftMerge'){
        $lines+='"'+$PSScriptRoot+'\..\editor\'+$file+'.cs"'
    }
}
if ($OrderedExit) {
    $lines+='/r:"'+$ServerPath+'\LunaConfigNode.dll"'
    foreach($f in 'ExitImage.cs','ExitStore.cs'){$lines+='"'+$PSScriptRoot+'\'+$f+'"'}
}
$lines|Set-Content -LiteralPath "$ServerPath\clock.rsp" -Encoding utf8BOM
& $Compiler "@$ServerPath\clock.rsp"
if($LASTEXITCODE){throw 'Clock plugin build failed'}
# Shorten the host's transport timeout only in the disposable loopback copy.
# Luna writes a UTF-16 declaration even for UTF-8 files. Match its StreamReader.
$configPath = Join-Path $ServerPath 'Config\ConnectionSettings.xml'
if (Test-Path -LiteralPath $configPath -PathType Leaf) {
    $reader = [IO.StreamReader]::new($configPath, [Text.UTF8Encoding]::new($false, $true), $true)
    try {
        $xml = [Xml.XmlDocument]::new()
        $xml.PreserveWhitespace = $true
        $xml.XmlResolver = $null
        $xml.LoadXml($reader.ReadToEnd())
        $encoding = $reader.CurrentEncoding
    } finally { $reader.Dispose() }
    $link = $xml.SelectSingleNode('/ConnectionSettingsDefinition')
    if (!$link -or $xml.DocumentType) { throw 'Invalid lab connection settings' }
    foreach ($field in 'ListenAddress','Upnp','HearbeatMsInterval','ConnectionMsTimeout') {
        if ($link.SelectNodes($field).Count -ne 1) { throw "Missing or duplicate setting $field" }
    }
    if ($link.ListenAddress -ne [Net.IPAddress]::Loopback.ToString() -or $link.Upnp -ne 'false' -or
        $link.HearbeatMsInterval -notmatch '^\d+$' -or $link.ConnectionMsTimeout -notmatch '^\d+$') {
        throw 'Expected an isolated loopback host and numeric transport intervals'
    }
    $link.HearbeatMsInterval = '500'
    $link.ConnectionMsTimeout = '5000'
    [IO.File]::WriteAllText($configPath, $xml.OuterXml, $encoding)
} else {
    Write-Warning 'No Config\ConnectionSettings.xml. The lab transport timeout was not changed.'
}
Get-FileHash -LiteralPath $dst
