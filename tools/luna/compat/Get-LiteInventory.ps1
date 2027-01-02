#requires -Version 7.2
# Reads PE metadata only. No assemblies from either game enter the PowerShell process.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Lite,
    [Parameter(Mandatory)][string]$Sandbox,
    [switch]$AsJson
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Read-NspAssembly {
    param([IO.FileInfo]$File, [string]$Root, [string]$Profile, [string]$Scope)
    $stream = $File.OpenRead()
    $pe = $null
    try {
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
        if (!$pe.HasMetadata) { return }
        $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
        if (!$md.IsAssembly) { return }
        $def = $md.GetAssemblyDefinition()
        $refs = @()
        $hooks = @()
        if ($Scope -eq 'GameData') {
            $refs = @(foreach ($handle in $md.AssemblyReferences) {
                $ref = $md.GetAssemblyReference($handle)
                [pscustomobject]@{ Name=$md.GetString($ref.Name); Version=$ref.Version.ToString() }
            })
            $hasCampaignType = $false
            foreach ($handle in $md.TypeReferences) {
                if ($md.GetString($md.GetTypeReference($handle).Name) -in 'Funding','ResearchAndDevelopment','Contract','GamePersistence','Strategy','Reputation') {
                    $hasCampaignType = $true
                    break
                }
            }
            $hooks = @(foreach ($handle in $md.MemberReferences) {
                if (!$hasCampaignType) { break }
                $member = $md.GetMemberReference($handle)
                if ($member.Parent.Kind -ne 'TypeReference') { continue }
                $method = $md.GetString($member.Name)
                if ($method -notin 'AddFunds','AddScience','SaveGame','LoadGame','Accept','Complete','AddReputation','Activate','Deactivate') { continue }
                $typeRef = $md.GetTypeReference([System.Reflection.Metadata.TypeReferenceHandle]$member.Parent)
                $owner = $md.GetString($typeRef.Name)
                if ($owner -in 'Funding','ResearchAndDevelopment','Contract','GamePersistence','Strategy','Reputation') {
                    "$owner.$method"
                }
            })
        }
        $stream.Position = 0
        [pscustomobject]@{
            Profile=$Profile
            Scope=$Scope
            Path=[IO.Path]::GetRelativePath($Root,$File.FullName).Replace('\','/')
            Name=$md.GetString($def.Name)
            Version=$def.Version.ToString()
            SHA256=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))
            References=$refs
            Hooks=@($hooks | Sort-Object -Unique)
        }
    } finally {
        if ($pe) { $pe.Dispose() }
        $stream.Dispose()
    }
}

function Get-NspProfile {
    param([string]$Root, [string]$Profile)
    $rootPath = (Get-Item -LiteralPath $Root).FullName
    foreach ($scope in 'GameData','KSP_x64_Data/Managed') {
        $dir = Join-Path $rootPath $scope
        $files = Get-ChildItem -LiteralPath $dir -Filter '*.dll' -File -Recurse:($scope -eq 'GameData') |
            Sort-Object FullName
        foreach ($file in $files) {
            $entry = Read-NspAssembly $file $rootPath $Profile $scope
            if ($entry) { $entry }
            else { Write-Warning "DLL sem metadados .NET em $Profile / $scope / $($file.Name)" }
        }
    }
}

function Get-NspIndex {
    param([object[]]$Entries)
    $index = @{}
    foreach ($entry in $Entries) { $index[$entry.Name] += @($entry) }
    return $index
}

$left = @(Get-NspProfile $Lite 'Lite')
$right = @(Get-NspProfile $Sandbox 'Sandbox')
$profiles = @{ Lite=(Get-NspIndex $left); Sandbox=(Get-NspIndex $right) }
$all = $left + $right
$plugins = @($all | Where-Object Scope -eq 'GameData')
$shared = @(foreach ($group in ($plugins | Group-Object Name | Where-Object Count -gt 1)) {
    [pscustomobject]@{
        Name=$group.Name
        BetweenProfiles=@($group.Group.Profile | Sort-Object -Unique).Count -gt 1
        Identical=@($group.Group.SHA256 | Sort-Object -Unique).Count -eq 1
        Candidates=@($group.Group | Select-Object Profile,Version,Path,SHA256)
    }
})
$managed = @($all | Where-Object Scope -ne 'GameData')
$runtimeDifferences = @(foreach ($group in ($managed | Group-Object Name)) {
    if ($group.Count -ne 2 -or @($group.Group.Profile | Sort-Object -Unique).Count -ne 2 -or
        @($group.Group.SHA256 | Sort-Object -Unique).Count -ne 1) { $group.Name }
})
$runtimeOverlap = @(foreach ($plugin in $plugins) {
    $same = @($managed | Where-Object Name -eq $plugin.Name)
    if ($same.Count) {
        [pscustomobject]@{
            Profile=$plugin.Profile; Name=$plugin.Name; Version=$plugin.Version
            ManagedVersions=@($same.Version | Sort-Object -Unique)
            SameBytesInBoth=(@($same | Where-Object SHA256 -ne $plugin.SHA256).Count -eq 0 -and
                @($same.Profile | Sort-Object -Unique).Count -eq 2)
        }
    }
})
$dependencies = @(foreach ($plugin in $plugins) {
    foreach ($ref in $plugin.References) {
        $index = $profiles[$plugin.Profile]
        if (!$index.ContainsKey($ref.Name)) { $kind = 'NameAbsent'; $versions = @() }
        else {
            $versions = @($index[$ref.Name].Version | Sort-Object -Unique)
            if ($ref.Version -in $versions) { continue }
            $kind = 'DifferentVersion'
        }
        [pscustomobject]@{
            Profile=$plugin.Profile; Source=$plugin.Name; Path=$plugin.Path; Name=$ref.Name; Requested=$ref.Version
            Available=$versions; Kind=$kind
        }
    }
})
$report = [pscustomobject]@{
    LiteGameData=@($left | Where-Object Scope -eq 'GameData').Count
    SandboxGameData=@($right | Where-Object Scope -eq 'GameData').Count
    LiteManaged=@($left | Where-Object Scope -ne 'GameData').Count
    SandboxManaged=@($right | Where-Object Scope -ne 'GameData').Count
    ManagedDifferences=$runtimeDifferences
    DuplicateNames=$shared
    ManagedOverlap=$runtimeOverlap
    DependenciesToReview=$dependencies
    CampaignAndRecovery=@($plugins | Where-Object {
        $_.Hooks.Count -or $_.Name -match 'FMRS|Recovery|Strateg|Contract|Homestead|LmpClient|Kerbalism'
    } | Select-Object Profile,Name,Version,Hooks)
    Plugins=$plugins
}
if ($AsJson) { $report | ConvertTo-Json -Depth 8 }
else { $report }
