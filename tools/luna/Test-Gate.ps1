#requires -Version 7.0
param([string]$Compiler='C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe')
$ErrorActionPreference = 'Stop'
$exe = Join-Path ([IO.Path]::GetTempPath()) ("nsp-gate-" + [guid]::NewGuid() + ".exe")
try {
    & $Compiler /nologo /target:exe "/out:$exe" "$PSScriptRoot\NspRetooled.cs" "$PSScriptRoot\tests\GateTests.cs"
    if ($LASTEXITCODE) { throw 'Could not compile gate tests' }
    foreach ($mode in 'success','wrongbuild','unknown','missing','empty','oversize','corrupt') {
        & $exe $mode
        if ($LASTEXITCODE) { throw "Failed $mode" }
    }
} finally {
    if (Test-Path -LiteralPath $exe -PathType Leaf) { Remove-Item -LiteralPath $exe }
}
