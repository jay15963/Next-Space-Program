#requires -Version 7.0
# Compile in separate PowerShell processes for the two server variants.
param([switch]$Ordered, [string]$Output = [IO.Path]::GetTempPath())
$ErrorActionPreference='Stop'
$folder=Join-Path (Resolve-Path -LiteralPath $Output).Path ("store-"+[Guid]::NewGuid().ToString("N"))
$null=New-Item -ItemType Directory -Path $folder
$files=foreach($name in 'ClockPlugin','UniverseClock','Wire','FlightWire','KeySample','FlightHost','RecoveryHost','RecoveryHostTests','RepeatPluginTests','MultiLossTests','ExitStore','ExitStoreTests'){
    Join-Path $PSScriptRoot "$name.cs"
}
$options=@('/nowarn:0649,0414,0169')
if($Ordered){$options+='/define:ORDERED'}
Add-Type -Path $files -CompilerOptions $options
[Nsp.Time.ClockPlugin]::CheckExitStore($folder, $Ordered.IsPresent)
