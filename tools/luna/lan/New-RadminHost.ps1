#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Config,
    [Parameter(Mandatory)][string]$Runtime,
    [Parameter(Mandatory)][string]$Cecil,
    [Parameter(Mandatory)][string]$Output,
    [string]$Compiler = (Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\HostProfile.ps1"
New-NspRadminHost $PSBoundParameters $Compiler
