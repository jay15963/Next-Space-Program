# Item 4 • computadores diferentes pelo Radmin VPN

**Estado** — Preparado para o primeiro ensaio com dois PCs. O servidor não foi iniciado. Não há evidência de tráfego real, latência da VPN ou desempenho com dois jogadores. Use o [guia da dupla](../tools/luna/lan/README.md).

## O que mudou

- A opção `-Radmin` inclui os protótipos de tempo, controle e acoplagem. [RadminSource.ps1](../tools/luna/lan/RadminSource.ps1) remove a consulta à lista pública, a introdução NAT e a busca de atualizações do cliente. O perfil mantém a supressão do NTP externo do laboratório. A configuração de loopback continua disponível em separado.
- [RadminGuard.cs](../tools/luna/lan/RadminGuard.cs) seleciona a interface nas duas pontas. [LanTarget.cs](../tools/luna/lan/LanTarget.cs) compara também IP de destino, porta e consentimento no fluxo de conexão. A montagem do host substitui o retorno automático do Luna à escuta em todas as interfaces. Heartbeat de 500 ms e timeout de transporte de 5 s. O limite configurado de 65.536 peças não comprova desempenho nesse tamanho.
- [LanClock.cs](../tools/luna/lan/LanClock.cs) ancora o UTC do cliente no carimbo de envio da resposta de conexão bem-sucedida e estima o atraso pela metade do tempo de ida e volta quando disponível. Depois usa o cronômetro monotônico, com ajustes de até 10 ms por janela de 5 s, distribuídos por 1 s. Mensagens antigas ou a mais de 500 ms do esperado não recalibram o relógio. Uma nova conexão reinicia a medição. Assimetria, atraso na primeira resposta e saltos grandes no host ainda precisam de teste real.
- [FlightWire.cs](../tools/luna/time/FlightWire.cs) aceita a entrega voluntária final com até 10 ms de diferença residual à frente do observador. [FuelTransfer.cs](../tools/luna/time/FuelTransfer.cs) registra o maior carimbo consumido por nave, inclusive quando outro jogador obtém o controle. A janela de 2 s para rejeitar amostra antiga continua. O formato das mensagens permanece igual.
- [FleetSync.cs](../tools/luna/lan/FleetSync.cs) examina o conjunto de naves do host antes da resposta `HandleVesselsSync`, inclusive as que o cliente já conhece. Se duas naves reivindicam o mesmo ID de peça, retém as duas e envia as demais. O Luna volta a pedir o que falta a cada 10 s quando o sistema está ativo. Essa contenção não corrige o dicionário do servidor, os pacotes de atualização em voo, o cache de uma nave já recebida ou a gravação incompleta.

## Evidência desta rodada

| Ensaio | Resultado |
|---|---|
| `Test-Radmin.ps1` | 3.205 verificações em memória. Épocas distintas, latência, lacunas, relógio em avanço e atraso, destino e nova conexão. |
| `Test-RadminHost.ps1` | 46 verificações com adaptador simulado e 8 cenários no método real de sincronização do servidor alterado. Fila em memória, sem socket. |
| `Test-RadminClient.ps1` e `Test-RadminProfile.ps1` | Cliente recompilado, consentimento pendente. Divergências de física, jogo e mods detectadas. |
| Montagem local | Host e dois clientes com DLLs iguais. Uma cópia separada dos XML passou pelo leitor real do Luna no .NET 6 e pela guarda com o adaptador presente. O teste recusou a escuta genérica. |
| `Test-Clock.ps1` | Antes da correção, falha reproduzida com 5 ms. Depois, 5 e 10 ms aceitos, 11 ms e 2 s de idade recusados. Repetição sem reposição da bateria. |
| `Test-RepeatPlugin.ps1` e `Test-TimeSync.ps1` | Pausa e retomada simuladas e 29 cenários de tempo passaram. O PC que não sustenta a física ainda pode ficar para trás. |
| Regressões | 662 testes Node, `Test-DockingBase.ps1` e `Test-LabHost.ps1` regular passaram. |

## Histórico do bloqueio de integridade em T04

A [correção posterior](t04-queda-separacao.md) protege a publicação da frota nos dois perfis. O relato abaixo descreve a versão inicial do item 4.

O relato de QA chegou por imagem, sem os commits da outra branch. A reprodução independente usou os métodos reais do servidor em memória. Após chegar só a filha de 12 peças, a principal ainda tinha 17. Havia 29 registros, 17 IDs distintos e 12 duplicados. O último checkpoint do grupo cadastrado não foi substituído. O teste interrompe o fluxo entre as duas atualizações. Não mede quanto a janela dura na VPN nem confirma o valor de combustível relatado. A sessão nova não tem um grupo cadastrado automaticamente.

No perfil Radmin, a resposta de sincronização omitiu o par conflitante e preservou a nave independente. Após receber a configuração de 5 + 12, a próxima consulta recebeu o que faltava. Naquela revisão o servidor ainda podia manter as duas metades sobrepostas em memória. Os outros casos relatados por QA, incluindo a correção de saída durante pausa, dependem de revisão do código deles antes de integração.

## Como repetir

Execute os dois testes sem dependências externas em processos separados.

```powershell
pwsh -NoProfile -File tools/luna/lan/Test-Radmin.ps1
pwsh -NoProfile -File tools/luna/lan/Test-RadminProfile.ps1
```

Para os testes de montagem, use a mesma estrutura de laboratório do guia, com uma pasta de saída nova por ensaio. A VPN não é necessária para a montagem simulada.

```powershell
$lab = Read-Host 'Pasta do laboratório'
$saida = Join-Path $lab ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $saida | Out-Null
./tools/luna/lan/New-RadminConfig.ps1 -Output "$saida\Base"
$hostArgs = @{
    Source = "$lab\Server\LMPServer"
    Config = "$saida\Base"
    Runtime = "$lab\kit\runtime"
    Cecil = "$lab\KSP-113\KSP_x64_Data\Managed\Mono.Cecil.dll"
}
./tools/luna/lan/Test-RadminHost.ps1 @hostArgs -Output "$saida\Teste"
./tools/luna/lan/Test-RadminClient.ps1 -LunaSource "$lab\Luna" -StockManaged "$lab\KSP-112\KSP_x64_Data\Managed" -ClientZip "$lab\LunaMultiplayer-Client-Release.zip"
```

A verificação adicional abaixo falhava em `d88fe45`. Com a correção, deve passar antes e depois da confirmação do par. O teste do host Radmin também executa esses casos.

```powershell
./tools/luna/lab/Test-LabHost.ps1 @hostArgs -Checkpoint "$PWD\tools\luna\lab\VesselCheckpoint.cs" -Output "$saida\Intervalo" -CheckSplitWindow
```
