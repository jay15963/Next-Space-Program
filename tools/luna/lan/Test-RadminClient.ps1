#requires -Version 7.0
# T01 parcial. Não inicializa o KSP, o servidor ou uma conexão de rede.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LunaSource,
    [Parameter(Mandatory)][string]$StockManaged,
    [Parameter(Mandatory)][string]$ClientZip,
    [string]$Compiler
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$scriptPath = Join-Path $PSScriptRoot 'New-RadminClient.ps1'

function Assert-NspClientRejected([hashtable]$Options, [string]$Reason) {
    try { & $scriptPath @Options | Out-Null }
    catch {
        if ($_.Exception.Message -notlike $Reason) { throw }
        return
    }
    throw "Faltou a recusa esperada por '$Reason'."
}

$tempRoot = Get-Item -LiteralPath ([IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()))
$token = 'nsp-t01-client-' + [guid]::NewGuid().ToString('N')
$temp = New-Item -ItemType Directory -Path (Join-Path $tempRoot.FullName $token)
try {
    $output = Join-Path $temp.FullName 'cliente de teste'
    $base = @{
        LunaSource = $LunaSource
        StockManaged = $StockManaged
        ClientZip = $ClientZip
        HostAddress = 26,11,22,33 -join '.'
        PlayerName = 'Teste_A-1'
        Output = $output
    }
    if ($Compiler) { $base.Compiler = $Compiler }

    foreach ($invalid in 'localhost','*','::1','127.0.0.1','0.0.0.0','192.0.2.1','26.0.0.0','26.255.255.255',
        '26.01.2.3','26.0.256.1','26.1','26.1.2.3:8800','26.1.2.3 ', "26.1.2.3`n") {
        $options = $base.Clone()
        $options.HostAddress = $invalid
        Assert-NspClientRejected $options 'Informe o IPv4*'
    }
    foreach ($invalid in 'xy','Teste01234567890','A/B','A<B','_xyz','Ábc','Initial','server','COM1','NUL') {
        $options = $base.Clone()
        $options.PlayerName = $invalid
        Assert-NspClientRejected $options 'Use um apelido*'
    }
    $options = $base.Clone()
    $options.ClientZip = Join-Path $temp.FullName 'invalido.zip'
    Set-Content -LiteralPath $options.ClientZip -Value 'ZIP inválido'
    Assert-NspClientRejected $options 'O ZIP*'
    foreach ($marker in '.git','KSP_x64.exe') {
        $folder = New-Item -ItemType Directory -Path (Join-Path $temp.FullName "simulado-$marker")
        Set-Content -LiteralPath (Join-Path $folder.FullName $marker) -Value 'simulado'
        $options = $base.Clone()
        $options.Output = Join-Path $folder.FullName 'pacote'
        Assert-NspClientRejected $options 'Use uma pasta externa*'
    }
    if (Test-Path -LiteralPath $output) { throw 'Pacote parcial após entrada inválida.' }

    $summary = & $scriptPath @base | Out-String
    if ($summary.Contains($base.HostAddress)) { throw 'Endereço exposto na saída.' }
    $lmp = Join-Path $output 'GameData\LunaMultiplayer'
    [xml]$settings = Get-Content -LiteralPath "$lmp\Data\settings.xml" -Raw
    $profile = $settings.SettingStructure
    $servers = $settings.SelectNodes('/SettingStructure/Servers/ServerEntry')
    if ($profile.PlayerName -cne $base.PlayerName -or $profile.DisclaimerAccepted -cne 'false' -or
        $profile.HearbeatMsInterval -ne '500' -or $profile.TimeoutSeconds -ne '5' -or
        $servers.Count -ne 1 -or $servers[0].Address -cne $base.HostAddress -or $servers[0].Port -cne '8800' -or
        $servers[0].Password -ne '' -or $settings.SelectSingleNode('//CustomMasterServer') -or
        [IO.File]::ReadAllText("$lmp\Data\nsp-host.txt") -cne $base.HostAddress) {
        throw 'Perfil de conexão direta inválido.'
    }

    # Permitir só os arquivos da distribuição verificada e os três que adicionamos.
    $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $ClientZip).Path)
    try {
        $expected = @($zip.Entries | Where-Object { $_.Name -and $_.Name -ne 'HarmonyInstallChecker.pdb' } |
            ForEach-Object { $_.FullName })
        $expected += 'LICENSE-Luna.txt','GameData/LunaMultiplayer/Data/settings.xml','GameData/LunaMultiplayer/Data/nsp-host.txt'
        $files = Get-ChildItem -LiteralPath $output -Recurse -File -Force |
            ForEach-Object { [IO.Path]::GetRelativePath($output, $_.FullName).Replace('\','/') }
        if (Compare-Object $expected $files) { throw 'O conteúdo do pacote diverge da lista esperada.' }
        $plugin = 'GameData/LunaMultiplayer/Plugins/LmpClient.dll'
        $stock = $zip.GetEntry($plugin).Open()
        try { $original = (Get-FileHash -InputStream $stock).Hash } finally { $stock.Dispose() }
        $patched = Join-Path $output $plugin
        if ((Get-FileHash -LiteralPath $patched).Hash -eq $original -or
            [Reflection.AssemblyName]::GetAssemblyName($patched).Name -cne 'LmpClient') {
            throw 'A DLL do cliente não foi recompilada corretamente.'
        }
        # Ler somente os metadados distingue o perfil Radmin de uma compilação local.
        $reader = [Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead($patched))
        try {
            $metadata = [Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($reader)
            $types = foreach ($type in $metadata.TypeDefinitions) {
                $metadata.GetString($metadata.GetTypeDefinition($type).Name)
            }
            foreach ($expectedType in 'LanTarget','LanClock','ClockClient','NspRetooled') {
                if ($expectedType -cnotin $types) { throw "O cliente não inclui $expectedType." }
            }
        } finally { $reader.Dispose() }
    } finally { $zip.Dispose() }

    Assert-NspClientRejected $base 'Escolha uma pasta*'
    if (Get-ChildItem -LiteralPath $temp.FullName -Filter 'nsp-client-*') { throw 'Sobrou uma área de compilação.' }
    Write-Output "OK T01 cliente. $($files.Count) arquivos, DLL substituída, destino fixo, consentimento pendente e recusas verificadas."
} finally {
    if ($temp.Parent.FullName -ceq $tempRoot.FullName -and $temp.Name -ceq $token) {
        Remove-Item -LiteralPath $temp.FullName -Recurse -Force
    }
}
