#requires -Version 7.0
# Synthetic copies only. Run in a fresh PowerShell 7 process.
[CmdletBinding()]
param([string]$Output = [IO.Path]::GetTempPath())
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$tool = Join-Path $PSScriptRoot 'New-DockingScope.ps1'
$work = Join-Path (Resolve-Path -LiteralPath $Output).Path ('scope-tests-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work

function New-ScopeFixture([uint32[]]$Ids, [string]$State = 'Ready', [switch]$Mismatch) {
    $id = [guid]::NewGuid()
    $path = Join-Path $work "$id.txt"
    if ($Mismatch) { $id = [guid]::NewGuid() }
    $body = [Text.StringBuilder]::new()
    [void]$body.AppendLine('pid = ' + $id.ToString('N'))
    foreach ($part in $Ids) {
        [void]$body.Append("PART`n{`n uid = $part`n MODULE`n {`n uid = 8`n state = $State`n }`n}`n")
    }
    [IO.File]::WriteAllText($path, $body.ToString())
    return $path
}
function Assert-ScopeRefused([string]$Ship, [string]$Other, [string]$Pattern) {
    $dir = Join-Path $work ('bad-' + [guid]::NewGuid().ToString('N'))
    $params = @{ Vessel = $Ship; Output = $dir }
    if ($Other) { $params.Partner = $Other }
    try {
        $null = & $tool @params
    } catch {
        if ($_.Exception.Message -notmatch $Pattern -or (Test-Path -LiteralPath $dir)) { throw }
        return
    }
    throw "Unexpected success for $Pattern"
}

$a = New-ScopeFixture @(4294967295)
$b = New-ScopeFixture @(42, 1, 8, 100, 12, 3, 11)
$joined = New-ScopeFixture @(8, 11, 1, 12, 100, 42, 4294967295, 3)
$before = (Get-FileHash -LiteralPath $a,$b,$joined).Hash
$out = Join-Path $work 'pair'
$pair = & $tool -Vessel $a -Partner $b -Output $out
$reverse = & $tool -Vessel $b -Partner $a -Output (Join-Path $work 'reverse')
$single = & $tool -Vessel $joined -Output (Join-Path $work 'joined')
foreach ($result in @($pair, $reverse, $single)) {
    if ($result.Parts -ne 8 -or [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($result.File)) -cne '1.3.8.11.12.42.100.4294967295') {
        throw 'Unstable ID selection or unexpected encoding'
    }
}
try {
    $null = & $tool -Vessel $b -Output $out
    throw 'Overwrote a scope'
} catch {
    if ($_.Exception.Message -notmatch 'new output folder') { throw }
}
if ((Get-FileHash $pair.File).Hash -ne (Get-FileHash $single.File).Hash) { throw 'Existing scope changed' }
Assert-ScopeRefused $a '' 'at least two'
Assert-ScopeRefused $b $b 'distinct Luna'
Assert-ScopeRefused $b $joined 'Duplicate'
Assert-ScopeRefused (New-ScopeFixture @(1,1)) '' 'Duplicate|Invalid'
Assert-ScopeRefused (New-ScopeFixture @(1,0)) '' 'Invalid'
Assert-ScopeRefused (New-ScopeFixture @(1,2) 'Acquire (dockee)') '' 'transient'
Assert-ScopeRefused $b (New-ScopeFixture @(99) 'Disengage') 'transient'
Assert-ScopeRefused $b (New-ScopeFixture @(99) -Mismatch) 'mismatched'
$big = New-ScopeFixture (1..65535)
$limit = & $tool -Vessel $big -Partner $a -Output (Join-Path $work 'limit')
if ($limit.Parts -ne 65536) { throw 'Unexpected limit' }
Assert-ScopeRefused $big (New-ScopeFixture @(70000,70001)) 'exceeds 65536'
$over = New-ScopeFixture @(77,88)
$stream = [IO.File]::OpenWrite($over)
try { $stream.SetLength(8MB + 1) } finally { $stream.Dispose() }
Assert-ScopeRefused $over '' 'exceeds 8 MiB'
if (Compare-Object $before (Get-FileHash -LiteralPath $a,$b,$joined).Hash) { throw 'Changed source' }
'PASS T04 scope: 1+7, reversed, merged, 65535+1, exclusions, file limits and no overwrite'