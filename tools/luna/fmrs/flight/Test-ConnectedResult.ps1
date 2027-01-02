#requires -Version 7.2
# Read-only checks on a completed 17-part T11 run and a host backup.
param([Parameter(Mandatory)][string]$FlightDir,[Parameter(Mandatory)][string]$Vessels)
$ErrorActionPreference='Stop'
function Read-NspFlightImage([string]$path) {
    $lines=Get-Content -LiteralPath $path
    $fields=@{}
    foreach ($line in $lines) {
        if ($line -match '^(pid|sit|lastUT|landed) = (.+)$') { $fields[$Matches[1]]=$Matches[2].Trim() }
    }
    $identities=@($lines | Where-Object {$_ -match '^\s*(uid|persistentId) = '} | ForEach-Object { $_.Trim() })
    $fields.Parts=@($identities | Where-Object { $_ -match '^uid = ' })
    $fields.Identity=$identities -join '|'
    foreach ($resource in 'LiquidFuel','Oxidizer') {
        $amounts=[regex]::Matches(($lines -join [char]10),'(?m)^\s*name = '+$resource+'\s+amount = (\S+)')
        if (!$amounts.Count) { throw "Missing $resource in capture" }
        $fields[$resource]=($amounts | ForEach-Object { [double]::Parse($_.Groups[1].Value,[Globalization.CultureInfo]::InvariantCulture) } | Measure-Object -Sum).Sum
    }
    if (!$fields.pid -or !$fields.lastUT) { throw 'Missing vessel identity or UT' }
    $fields
}
function Assert-NspHull($original,$after,[int]$count,[string]$state,[switch]$Fuel) {
    if ($original.pid -ne $after.pid -or $after.sit -ne $state -or $after.Parts.Count -ne $count -or
        $original.Identity -cne $after.Identity) {throw "Unexpected $state identity or hull"}
    foreach ($key in 'LiquidFuel','Oxidizer') {
        if ($after[$key] -gt $original[$key]+0.001 -or ($Fuel -and [math]::Abs($original[$key]-$after[$key]) -gt 0.001)) {
            throw "Unexpected $key in $state"
        }
    }
}
if (!(Test-Path -LiteralPath "$FlightDir\t11-accepted.flag")) {throw 'Missing confirmation in real client'}
$images=@{}
foreach($n in 'primary','returned','stage','touchdown','final') {
    $images[$n]=Read-NspFlightImage "$FlightDir\t11-$n.txt"
}
Assert-NspHull $images.primary $images.returned 5 ORBITING -Fuel
Assert-NspHull $images.stage $images.touchdown 12 LANDED
Assert-NspHull $images.touchdown $images.final 12 LANDED -Fuel
if ([double]$images.returned.lastUT+0.001 -lt [double]$images.primary.lastUT) {throw 'Primary moved backwards'}
$ids=@($images.returned.Parts+$images.final.Parts)
if (@($ids | Sort-Object -Unique).Count -ne 17) { throw 'Duplicated part' }
foreach ($key in 'returned','final') {
    $image=$images[$key]
    $disk=Read-NspFlightImage (Join-Path $Vessels (([guid]$image.pid).ToString()+'.txt'))
    Assert-NspHull $image $disk $image.Parts.Count $image.sit -Fuel
    Write-Output "PASS $($image.sit) n=$($image.Parts.Count) LF=$($disk.LiquidFuel) Ox=$($disk.Oxidizer)"
}
Write-Output 'PASS T11 connected flight, stable IDs and 17 distinct parts on disk'
