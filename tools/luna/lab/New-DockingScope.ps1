#requires -Version 7.0
# T04. Read one merged or two separate archived Luna vessels. No game writes.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$Vessel,
    [ValidateNotNullOrEmpty()][string]$Partner,
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$Output
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$dest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if ((Test-Path -LiteralPath $dest) -or ![IO.Directory]::Exists([IO.Path]::GetDirectoryName($dest))) {
    throw 'Choose a new output folder under an existing directory.'
}

# Compile the same parser as the host. Inspect is internal to the assembly.
if (!('Nsp.Server.VesselCheckpoint' -as [type])) {
    Add-Type -Path "$PSScriptRoot/VesselCheckpoint.cs"
}
$inspect = [Nsp.Server.VesselCheckpoint].GetMethod('Inspect', [Reflection.BindingFlags]'Static,NonPublic')
$ships = [Collections.Generic.HashSet[guid]]::new()
$parts = [Collections.Generic.SortedSet[uint32]]::new()
$paths = @($Vessel)
if ($PSBoundParameters.ContainsKey('Partner')) { $paths += $Partner }
foreach ($path in $paths) {
    $file = Get-Item -LiteralPath $path
    $id = [guid]::Empty
    if ($file -isnot [IO.FileInfo] -or $file.Extension -ne '.txt' -or
        ![guid]::TryParse($file.BaseName, [ref]$id) -or $id -eq [guid]::Empty -or !$ships.Add($id)) {
        throw 'Expected distinct Luna vessel files named <GUID>.txt.'
    }
    if ($file.Length -gt 8MB) { throw 'Vessel exceeds 8 MiB.' }
    $call = [object[]]@($id, [IO.File]::ReadAllBytes($file.FullName), $null, $false)
    if (!$inspect.Invoke($null, $call) -or $call[3]) {
        throw 'Invalid, mismatched or transient vessel snapshot.'
    }
    foreach ($uid in $call[2]) {
        if (!$parts.Add($uid)) { throw "Duplicate flight ID $uid." }
        if ($parts.Count -gt 65536) { throw 'Combined group exceeds 65536 parts.' }
    }
}
if ($parts.Count -lt 2) { throw 'The group must contain at least two parts.' }

# Publish only the completed directory. Directory.Move refuses an existing target.
$parent = [IO.Path]::GetDirectoryName($dest)
$stage = [IO.Path]::Combine($parent, 'scope-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $stage
$file = [IO.Path]::Combine($stage, 'NSP-Parts.txt')
try {
    [IO.File]::WriteAllText($file, ($parts -join '.'), [Text.UTF8Encoding]::new($false))
    [IO.Directory]::Move($stage, $dest)
} finally {
    if ([IO.Directory]::Exists($stage)) {
        [IO.File]::Delete($file)
        [IO.Directory]::Delete($stage, $false)
    }
}
[pscustomobject]@{ Vessels = $ships.Count; Parts = $parts.Count; File = [IO.Path]::Combine($dest, 'NSP-Parts.txt') }