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

## Protótipo opcional de acoplagem

A opção `-ObserverPrototype` inclui `-DockingPrototype` e habilita o [laboratório com grupos de tamanho variável](lab/README.md). Veja os [resultados e limites](../../tests/rodada-03.md) e o [mapa do código](../../docs/codigo-luna.md). Sem essas opções o build padrão continua disponível.

Para compilar o cliente com a correção, use uma nova pasta em `$params.Output` e execute `./tools/luna/Build-Client.ps1 @params -DockingPrototype`. A opção gera três fontes modificadas apenas na saída. O [adaptador](NspDocking.cs) aguarda as duas portas recíprocas em estados complementares por duas observações de física antes de enviar a união. Quando a divisão termina, ele atualiza os encaixes livres. No receptor, usa a ação nativa da porta quando há um par válido e preserva o caminho do Luna para outros tipos de peça.

O envio pode expirar em cinco segundos ou ser cancelado por mudança de cena, permissão ou composição. Não há transação no servidor. Veja [limitações e medições](../../tests/p1-acoplagem.md). Manter o protótipo fora de campanhas.

```powershell
pwsh -NoProfile -File tools/luna/Test-Docking.ps1
node --test tools/luna/tests/clock-pair.test.mjs tools/luna/tests/check-parts.test.mjs
node tools/luna/clock-pair.mjs observador.csv piloto.csv 12054 12102
node tools/luna/check-parts.mjs piloto.trace 11.12.13.14.15.16
```

- Os dois primeiros comandos são testes isolados. Os dois últimos exigem telemetria privada do ensaio e os limites ou IDs reais da coleta. Nenhum comando inicia o jogo.
- CSV sem cabeçalho por cliente, com ponto decimal. Os campos são tempo monotônico em segundos na mesma máquina, quadro, cena (`SPACECENTER` ou `FLIGHT`), tempo universal do KSP em segundos, subespaço, fator de warp, escala de tempo e erro de relógio local em segundos.
- Cada amostra de peças segue o formato `12.300 UT=90.000 nave:ORBITING:True:False:120000:210:11.12.13`. Repetir o grupo por nave, separado por espaço. O último campo contém os IDs de voo. O verificador retorna código 1 se qualquer amostra tiver peças repetidas, extras ou ausentes. Usar um cenário isolado com o conjunto de peças conhecido. O instrumento que cria e move as sondas permanece apenas no laboratório.

## Tempo compartilhado

O [protótipo de relógio](time/README.md) acrescenta a opção `-SharedTimePrototype` e um plugin para o host descartável. Veja os [resultados e limites do ensaio](../../tests/p2-tempo.md).
