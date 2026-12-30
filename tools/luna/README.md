# Cliente experimental para Retooled

O [resultado do ensaio P1](../../tests/p1-retooled.md) delimita o suporte. Esta ferramenta gera uma DLL em uma pasta nova. Não instala no jogo nem baixa dependências.

## Compilar no Windows

Requer Git, PowerShell 7, Roslyn dos Build Tools 2022 com componentes .NET Framework, os assemblies locais de uma cópia legítima de KSP 1.12.5 e o [pacote oficial Luna 0.29.2](https://github.com/LunaMultiplayer/LunaMultiplayer/releases/tag/0.29.2). Use uma pasta de laboratório separada, fora do repositório e da instalação habitual.

Execute da raiz do NSP. No exemplo, `$lab` aponta para o laboratório, `Client` contém o ZIP de cliente extraído e `KSP-112` é a cópia de controle. O endereço e os nomes locais podem ser diferentes.

```powershell
$lab = 'D:\NSP-Lab'
# Apenas se a cópia local do código ainda não existir
git clone --depth 1 --branch 0.29.2 https://github.com/LunaMultiplayer/LunaMultiplayer.git "$lab\Luna"
# Se o ZIP foi obtido separadamente, verifique o SHA-256 antes de usar o conteúdo
if ((Get-FileHash "$lab\LunaMultiplayer-Client-Release.zip").Hash -ne 'd944ec93df1891dbc136d0d59b69ba9adc8c215d1c0cbaa15b7742ad0babb9c4') { throw 'ZIP divergente' }
$params = @{
  LunaSource = "$lab\Luna"
  StockManaged = "$lab\KSP-112\KSP_x64_Data\Managed"
  ReleaseData = "$lab\Client\GameData"
  Output = "$lab\nova-build"
}
./tools/luna/Build-Client.ps1 @params
./tools/luna/Test-Gate.ps1
```

O script confere o commit 60a2ed5 e a condição original. Lê os itens Compile dos projetos e adapta uma cópia de CompatibilityChecker na saída. O parâmetro Compiler aceita outro caminho para o csc.exe do Roslyn. Não reutilizar uma pasta de saída existente. O pacote de servidor usado no ensaio foi LunaMultiplayer-Server-Release.zip, SHA-256 `6d35dc866de56875d85fd7491fc6993ff4837ea4b30bd5c2ee914bd04e678f32`.

Para ensaiar, aplicar o GameData do pacote oficial apenas numa instalação descartável e substituir exclusivamente `GameData/LunaMultiplayer/Plugins/LmpClient.dll` dessa cópia pelo resultado. Manter Harmony e as dependências originais. Para reverter, restaurar a DLL do ZIP. Não copiar assemblies do jogo para o Git. Preservar a [licença e os avisos do Luna](https://github.com/LunaMultiplayer/LunaMultiplayer/blob/0.29.2/LICENSE) se houver distribuição futura.

O build normal preserva o consentimento, a rede e os padrões do Luna. Não há modo de privacidade automático. Para um teste local, antes da primeira conexão, configurar e conferir a escuta do servidor em loopback, UPnP e registro público desligados, site desabilitado e endereço do mestre de teste local. Nunca publicar tokens, IPs, registros individuais ou nomes dos amigos.

## Verificar

- `Test-Gate.ps1` testa com objetos simulados sete casos em processos distintos. Um sucesso, build incorreto, outra versão, método ausente, retorno vazio, comprimento inválido e corrupção no segundo caminho. Não exige KSP aberto.
- `node tools/luna/measure-session.mjs controle.log original.log corrigido.log` compara registros KSP.log completos de sessões individuais. Use o controle como primeiro argumento. A ferramenta só exibe métricas e não modifica arquivos. A contagem de ajustes representa tentativas registradas. A sequência de entrada exige inicialização, handshake, início da partida, interface do KSC e atualização posterior.
- O valor `testedSerializer` indica a presença de um registro de sucesso do adaptador exclusivo do Retooled. Em 1.12.5, o Luna usa a verificação original e esse valor fica falso.
- Os resultados não atestam voo próximo, compatibilidade da Lite inteira, suporte entre PCs ou segurança para um save real.
