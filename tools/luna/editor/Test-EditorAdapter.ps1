#requires -Version 7.0
# Run once per installation in a fresh pwsh process. This exercises the
# real KSP serializer and private method bindings, not a live editor scene.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$KspRoot,
      [string]$Output=[IO.Path]::GetTempPath(),
      [string]$Compiler='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $KspRoot).ProviderPath
$managed=Join-Path $root 'KSP_x64_Data\Managed'
$assembly=Join-Path $managed 'Assembly-CSharp.dll'
if ([AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq 'Assembly-CSharp' }) {
    throw 'Start a fresh pwsh process to avoid reusing another KSP installation.'
}
$refs=foreach ($name in 'Assembly-CSharp','UnityEngine','UnityEngine.CoreModule','UnityEngine.InputLegacyModule',
                        'UnityEngine.UI','UnityEngine.IMGUIModule','UnityEngine.PhysicsModule','netstandard') {
    $dll=Join-Path $managed "$name.dll"
    if (Test-Path -LiteralPath $dll) { "/r:$dll" }
}
$binary=Join-Path $Output ('EditorAdapter-'+[guid]::NewGuid().ToString('N')+'.dll')
& $Compiler /nologo /target:library "/out:$binary" @refs "$PSScriptRoot\EditorAdapter.cs" "$PSScriptRoot\CraftMerge.cs"
if ($LASTEXITCODE) { throw 'EditorAdapter compilation failed.' }

$ksp=[Reflection.Assembly]::LoadFrom($assembly)
$client=[Reflection.Assembly]::LoadFrom($binary)
$adapter=$client.GetType('LmpClient.Nsp.EditorAdapter')
$flags=[Reflection.BindingFlags]'NonPublic,Static'
foreach ($name in 'Load','Clear','Write') {
    if (!$adapter.GetField($name,$flags).GetValue($null)) { throw "Hook $name unavailable." }
}
$parse=$ksp.GetType('ConfigNode').GetMethod('Parse',[type[]]@([string]))
$serialize=$adapter.GetMethod('Serialize',$flags)
$valid=$client.GetType('Nsp.Editor.CraftMerge').GetMethod('Valid',$flags)
$count=0
foreach ($ship in Get-ChildItem -LiteralPath "$root\Ships" -File -Recurse -Filter '*.craft') {
    $native=$parse.Invoke($null,@([IO.File]::ReadAllText($ship.FullName)))
    $first=$serialize.Invoke($null,@($native))
    $second=$serialize.Invoke($null,@($parse.Invoke($null,@($first))))
    if ($first -cne $second -or !$valid.Invoke($null,@($first))) { throw "Invalid round trip for $($ship.Name)." }
    $count++
}
if (!$count) { throw 'No stock craft found.' }
"EditorAdapter resolved all three hooks and passed $count native craft round trips."
