#requires -Version 7.2
# Creates a new local input profile. No dependency on a previous test campaign.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Output)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\HostProfile.ps1"
$path = Get-NspHostDestination $Output
$settings = @{
    Connection = @{
        ListenAddress='127.0.0.1'; Port=8800; HearbeatMsInterval=500
        ConnectionMsTimeout=5000; Upnp='false'; AutoExpandMtu='false'
    }
    MasterServer = @{ RegisterWithMasterServer='false' }
    Website = @{ EnableWebsite='false'; ListenAddress='127.0.0.1' }
    Debug = @{ CustomMasterServer='127.0.0.1:18880' }
    General = @{
        ServerName='Next Space Program'; Password=''; AdminPassword=''; GameMode='Sandbox'
        MaxPlayers=5; MaxVesselParts=65536; ModControl='false'; TerrainQuality='Ignore'
    }
}
$null = New-Item -ItemType Directory -Path $path
foreach($name in $settings.Keys){
    $doc = [Xml.XmlDocument]::new()
    $root = $doc.AppendChild($doc.CreateElement($name+'SettingsDefinition'))
    foreach($key in ($settings[$name].Keys | Sort-Object)){
        $child = $root.AppendChild($doc.CreateElement($key))
        $child.InnerText = [string]$settings[$name][$key]
    }
    $doc.Save((Join-Path $path ($name+'Settings.xml')))
}
Assert-NspRadminConfig -Config $path
'Perfil de origem local criado e validado.'
