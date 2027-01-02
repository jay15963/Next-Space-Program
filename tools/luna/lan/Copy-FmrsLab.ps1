#requires -Version 7.0
# Optional local overlay for a NEW test game only. Never archive these files.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$FmrsSource,[Parameter(Mandatory)][string]$Game)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$sourceRoot=(Get-Item -LiteralPath $FmrsSource).FullName
$dst=(Get-Item -LiteralPath "$Game\GameData").FullName
$folders=@('FMRS','RecoveryController','000_ClickThroughBlocker','001_ToolbarControl')
$mm='ModuleManager.4.4.0.dll'
foreach ($entry in $Game,$dst,$sourceRoot) {
    if ((Get-Item -LiteralPath $entry -Force).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {
        throw 'Use uma cópia física para o ensaio do FMRS.'
    }
}
if ((Test-Path -LiteralPath "$Game\KSP.log") -or !(Test-Path -LiteralPath "$dst\LunaMultiplayer") -or
    @(Get-ChildItem -LiteralPath $dst -Force | Where-Object Name -notin 'Squad','Retooled','LunaMultiplayer','000_Harmony').Count) {
    throw 'Esta preparação exige um Sandbox novo e sem uso.'
}
$plugins=@('FMRS\Plugins\FMRSContinued.dll','RecoveryController\Plugins\RecoveryController.dll',
    '000_ClickThroughBlocker\Plugins\ClickThroughBlocker.dll','001_ToolbarControl\Plugins\ToolbarControl.dll',$mm)
$files=@(Get-Item -LiteralPath "$sourceRoot\$mm")
foreach ($folder in $folders) {
    $dir=Get-Item -LiteralPath "$sourceRoot\$folder"
    if ($dir.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {throw 'Link em mod do FMRS.'}
    foreach ($item in Get-ChildItem -LiteralPath $dir.FullName -Recurse -Force) {
        if ($item.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) {throw 'Link em mod do FMRS.'}
        if ($item.PSIsContainer) {continue}
        $name=[IO.Path]::GetRelativePath($sourceRoot,$item.FullName)
        if ($item.Extension -eq '.dll' -and $name -notin $plugins) {throw "DLL inesperada em $folder."}
        if ($item.Extension -in '.dll','.png','.dds','.version','.cfg' -and
            $name -notmatch '\\PluginData\\.*\.cfg$' -and $name -notmatch '^FMRS\\Plugins\\PluginData\\') {
            $files+=$item
        }
    }
}
$names=@($files|ForEach-Object { [IO.Path]::GetRelativePath($sourceRoot,$_.FullName) })
foreach ($required in ($plugins+@('FMRS\FMRS_MM.cfg','RecoveryController\RecoveryController_MM.cfg'))) {
    if ($required -notin $names) {throw "Falta $required no GameData de origem."}
}
if ($files[0].Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -or
    [Reflection.AssemblyName]::GetAssemblyName("$sourceRoot\$($plugins[0])").Version.ToString() -ne '1.2.9.6') {
    throw 'Use o FMRSContinued 1.2.9.6 e ModuleManager local.'
}
for ($i=0;$i -lt $files.Count;$i++) {
    $path=Join-Path $dst $names[$i]
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    [IO.File]::Copy($files[$i].FullName,$path,$false)
}
