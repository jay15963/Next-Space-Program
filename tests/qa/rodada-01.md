# QA • Rodada 1 dos itens 1 e 2

## Conferência na integração do Sandbox

Os resultados abaixo atualizam os achados da [rodada original](#rodada-original). Foram combinados o trabalho de QA até `bbd5092` e a linha de desenvolvimento até `183b237`. As verificações desta integração ocorreram em um PC Windows. Não envolvem uma nova partida com dois jogadores reais.

| Caso | Resultado |
|---|---|
| Saída durante a pausa | 86 verificações aprovadas com as classes do Luna e 96 no modelo. Os testes de gravação passaram com e sem os escritores ordenados, 54 e 40 verificações. |
| Desacoplamento seguido de queda | O controle negativo grava diretamente no Luna original e reproduz 29 peças. Pelo leitor de mensagens do NSP, quatro ordens de separação e queda conservaram 17 identificadores e 850 unidades de LiquidFuel, inclusive ao recarregar e reacoplar. |
| Posição antes da pausa | Seis casos passaram. Um par já recusado não volta a ser válido só porque a partida retomou. O teste de superfície exige também a aceitação de dois pontos novos após a retomada. |
| Entrega dos tanques | As sete diferenças de relógio entre −250 e +250 ms passaram com latência simulada de 2 ms. O cliente calcula a idade no relógio do host. Há testes de expiração e repetição. |
| Recursos | A imagem de saída preserva o Ablator e o IntakeAir do host, que não constam na mensagem do piloto. O gasto de SolidFuel e MonoPropellant exige uma leitura anterior que já confirme ao menos o débito adicional do último pacote. Mantida a recusa se faltar confirmação, mudar a capacidade, houver aumento ou a lista for incompatível. A bateria e a mistura de propelentes foram conferidas no modelo e com o leitor de naves do Luna. Os registros de voo 159 e 162 passaram em 238 e 39 verificações. |
| Repasse ao observador | No servidor ordenado, o repasse da saída normal ocorre após a gravação aceita. A reprodução exige uma entrega igual à gravação válida e nenhuma para aumento ou mistura incompatível. A pausa mantém seu próprio fluxo. |

No ensaio local em UDP com dois clientes simulados, antes da ampliação do suporte a recursos, a saída normal devolveu zero de combustível. Na pausa houve diferença de 0,596 de LiquidFuel entre o último envio do piloto e a amostra aceita antes do congelamento, equivalente a cerca de 0,09 s de queima. A nave recarregou o valor aceito pelo servidor em ambos os casos. Ainda faltam medições em voo com duas máquinas.

Para reproduzir com o runtime do laboratório, use `-CecilPath` com Mono.Cecil 0.11.5 do Retooled ou `-CecilSource` com os fontes dessa versão. A opção `-Port` muda apenas a porta da cópia temporária em loopback.

```powershell
./tools/luna/tests/qa/New-ExitLab.ps1 -ServerRelease $server -Runtime $runtime -CecilPath $cecilDll -Compiler $csc -Output $lab
./tools/luna/tests/qa/Test-LoopbackExit.ps1 -Lab $lab -Dotnet $runtime/dotnet.exe -Output $resultados -Port 18911
./tools/luna/tests/qa/Test-OpenCases.ps1 -Server $server -Config "$lab/config" -Runtime $runtime -Cecil $cecilDll -Compiler $csc
```

Sem `-Config`, o caso de separação só executa o controle no Luna e informa que a versão NSP não foi verificada.

## Rodada original

Testes de 01/01/2027 na branch `qa/regressoes-nsp`, a partir de `1771a01`. Cenários T04, T11 e T12. Um servidor descartável rodou só em 127.0.0.1, com clientes sintéticos e depois com uma cópia do KSP em um PC. Nada foi testado entre dois PCs. Os testes rodaram em Linux e em Windows 11 em português, com PowerShell 7.4.6 e Node 22. Os tipos de evidência estão separados em cada linha.

| Achado | Gravidade | Evidência | Situação |
|---|---|---|---|
| Saída voluntária durante a pausa de emergência devolve combustível | Alta | Host em memória, servidor real em loopback e jogo em um PC | Corrigido |
| Piloto perdido até 0,5 s após a separação deixa peças em duas naves | Crítica | Métodos oficiais do armazenamento, sem servidor | Aberto, área de T04 |
| Pausa antes do primeiro par de posições libera o ponto já recusado | Alta se ocorrer em voo | Política real com dublês do KSP | Aberto, contraria um teste atual |
| Relógios distintos descartam a entrega voluntária dos tanques | Média | Fontes reais do cliente com relógio simulado | Aberto, item 4 |
| Saída recusada inteira com Ablator, IntakeAir, RCS ou sólido em uso | Média, frequente em naves comuns | Host real em memória | Aberto, regra conservadora conhecida |
| Observador recebe o inventário antes da recusa do host | Baixa isoladamente | Host real em memória | Confirmado, sem correção proposta |

## Corrigido: saída voluntária durante a pausa

B queima, C perde a conexão e a partida pausa. B escolhe sair. O cliente pausado não captura a leitura final, porque `FuelTransfer.Sample` devolve nulo durante a pausa, e [Departure](../../tools/luna/time/Departure.cs) envia só o aviso de saída. O host já guardava a última leitura autenticada, mas `CommitExit` exigia uma leitura final com o relógio correndo e retornava sem registro no log. O arquivo ficava com a última gravação de recursos do Luna, que o servidor aceita no máximo a cada 2,5 s.

| Recurso | Armazenado antes da saída | Última leitura aceita | Em `1771a01` | Com a correção |
|---|---:|---:|---:|---:|
| LiquidFuel | 79,542924 | 76,542299 | 79,542924 | 76,542299 |
| Oxidizer | 97,219129 | 93,551699 | 97,219129 | 93,551699 |
| ElectricCharge | 950 | 948,5 | 950 | 948,5 |

Os valores de combustível líquido são os do voo 162. Oxidante e carga são sintéticos.

[ExitStore](../../tools/luna/time/ExitStore.cs) passa a usar a leitura que `CapturePauseSamples` validou na entrada da pausa. A leitura viva anterior continua sendo exigida para comprovar a queima, e `ExitImage` mantém todas as recusas. O piloto precisa conservar as mesmas duas travas e a mesma imagem da nave. Retomar a partida, outro piloto assumir, a nave ser trocada ou removida e a perda do transporte anulam a gravação. O formato das mensagens não mudou.

O [teste](../../tools/luna/tests/qa/PausedExitTests.cs) falhou em 10 de 86 verificações na revisão inicial e passou em 86 com as classes `Vessel` e `LunaConfigNode` do pacote oficial. O modelo sem dependências soma cinco corridas durante a gravação, com 96 verificações.

Ficam fora da correção o trecho queimado entre a última leitura e a chegada da pausa ao cliente, a nave do piloto perdido que nunca volta e a entrega a um observador durante a pausa.

## Abertos

**Separação incompleta no armazenamento.** O Luna envia o proto do estágio novo na hora e o da nave original depois de 0,5 s. O servidor apenas repassa o evento de separação. Se o piloto cair ou sair nesse intervalo, e ninguém mais corrigir a nave, a separação de 17 em 5 e 12 deixa 29 peças gravadas, 12 identificadores repetidos e 1.450 unidades de combustível no lugar de 850. O controle com o proto atrasado volta a 17 peças. A próxima sincronização enviaria as duas naves. Cabe à gravação conjunta das duas saídas em T04.

**Pausa antes do primeiro par.** Atraso, repetição, inversão, ausência de segundo pacote e troca de piloto continuam recusando a posição antiga. Na pausa, `BeginPause` apaga essa recusa na retomada. Com a trava de controle do convidado e sem a de atualização, como no [voo 113](../p2-transferencia.md), não há âncora e o mesmo ponto é aplicado. Exige que o convidado trave antes do primeiro par e que alguém retome antes de o Luna encerrar o transporte, 30 s na configuração padrão. O caso `pause` de [SurfaceTests](../../tools/luna/time/SurfaceGuards/SurfaceTests.cs) espera o comportamento atual. Proposta: preservar a recusa quando ainda não há piloto remoto com as duas travas.

**Relógios distintos.** O host carimba `Released` com o próprio relógio, e `CanTake` recusa qualquer valor à frente do relógio do observador, sem tolerância. Com 2 ms de rede, um observador 5 ms atrasado perde a entrega e assume com a réplica anterior. A diferença costuma ser o último trecho de queima, mas volta ao armazenamento pelo relatório seguinte do novo piloto. Cada processo consulta o horário por conta própria, e os ensaios em um PC escondem o desvio. `ClockClient.Recent` já tolera 1 s. Proposta: a mesma margem para o futuro, com a ordem das entregas decidida pelo carimbo do host. Teclas, menus e escape devolvem o carimbo do último quadro do host e não dependem dessa diferença.

**Naves que nunca confirmam a saída.** O cliente omite Ablator e IntakeAir do inventário, e o host recusa a nave por ter um recurso não informado. MonoPropellant ou SolidFuel em consumo também recusam tudo. A bateria e o combustível ficam com o valor anterior. A nave de 17 peças dos ensaios não exercita esses casos.

**Ordem de entrega ao observador.** A hipótese se confirmou. `TransferFuel` envia a leitura final antes de `CommitExit`. Não convém inverter agora: nas recusas conservadoras a leitura do piloto é a correta, e o armazenamento do Luna aceita em seguida o relatório comum do novo piloto, mesmo com valor maior. Inverter a ordem devolveria consumo ao sucessor sem impedir um valor indevido.

## Descartado

- Sobras de mensagens recicladas no servidor. `WriteResourceDataToFile` percorre o vetor inteiro, mas o servidor não recicla mensagens de recursos. Verificado por leitura.
- Teclas recusadas por relógio adiantado. O convidado usa o carimbo do host, não o próprio relógio. Verificado por leitura.
- Posição antiga aplicada entre a chegada da pausa e o congelamento. O cliente trata a mensagem e congela no mesmo quadro. Verificado por leitura.

## Execução no Windows

Um clone novo no PC do responsável por QA, com KSP 1.12.5 build 3190 da Steam, sem mods. A instalação do jogo foi apenas lida.

- Os testes de entrada, as regressões sem jogo e os de QA passaram. Os 661 testes em Node, as 64 asserções de órbita e as 86 verificações da saída na pausa repetiram o resultado do Linux. A revisão inicial falhou nas mesmas 10 verificações, com os valores escritos com vírgula decimal. O texto do teste passou a independer do idioma.
- O cliente do laboratório compilou contra os assemblies do jogo com as opções `-ObserverPrototype -SharedTimePrototype -LoopbackLab`. O Roslyn foi o do Visual Studio 18 Community, informado em `-Compiler`, porque os scripts procuram os Build Tools 2022.
- `Test-LoadedInstance` não concluiu. O `Mono.Cecil` dessa cópia do jogo não oferece `Dispose`, o que indica uma versão anterior à 0.11.5 exigida por [Add-OrderedWriters](../../tools/luna/lab/Add-OrderedWriters.ps1). O preparo do laboratório não pode contar com a DLL da cópia padrão em qualquer instalação. Nenhum jogo foi aberto com esse cliente.

## Servidor real em loopback

[Test-LoopbackExit](../../tools/luna/tests/qa/Test-LoopbackExit.ps1) liga o servidor do laboratório em 127.0.0.1 com escritores ordenados e o plugin. Dois [clientes sintéticos](../../tools/luna/tests/qa/LoopbackExit.cs) usam o transporte e as mensagens do próprio Luna, na cadência do cliente do jogo. O piloto queima, o parceiro some sem aviso, a partida pausa e o piloto sai. Uma sessão nova pede as naves ao servidor e compara o combustível.

| Três repetições no Linux | Devolvido na volta | Leituras perdidas |
|---|---:|---:|
| `1771a01`, saída na pausa | 8,04 a 8,30 de LiquidFuel, 1,2 a 1,3 s de queima | 58 a 60 |
| Corrigido, saída na pausa | 0,14 a 0,28, até 0,04 s de queima | 1 a 2 |
| Corrigido, saída normal | 0 | 0 |

O resto na versão corrigida são pacotes que chegaram depois de o servidor parar o universo. O valor devolvido na versão antiga depende do instante do último relatório do Luna e vai até 2,5 s de queima. Os binários do servidor reproduziram os dois SHA-256 fixados em [New-LabHost](../../tools/luna/lab/New-LabHost.ps1) e [Add-OrderedWriters](../../tools/luna/lab/Add-OrderedWriters.ps1), com o `Mono.Cecil` 0.11.5 compilado do código marcado no repositório oficial. O Linux não tinha o .NET 6, então a verificação de versão do servidor foi retirada só na cópia executada. Não há física nem KSP neste ensaio.

[Start-ExitLab](../../tools/luna/tests/qa/Start-ExitLab.ps1) conduz o mesmo caso com um jogo real e o parceiro sintético, em um PC. O foguete fica preso ao chão pelo peso e queima na plataforma, com a bolha de segurança do Luna desligada na cópia. O roteiro foi ensaiado com um jogo simulado, passou com a correção e acusou a falha em `1771a01`. Ele não prova o comportamento em voo nem substitui os dois PCs.

## No jogo, em um PC

KSP 1.12.5 build 3190 em cópia descartável, sem as expansões, com o cliente do laboratório compilado nessa máquina, .NET 6.0.36 e a revisão `4366736`. Os três ensaios sintéticos passaram antes no mesmo Windows. A nave tinha Mk1-3, Rockomax X200-32 e Poodle, com o parceiro sintético no lugar do segundo jogador.

| Momento | LiquidFuel | Origem |
|---|---:|---|
| Penúltima leitura da queima | 1333,41052951198 | Servidor |
| Gravado ao fechar a janela na pausa | 1333,2794231522162 | Servidor, `paused=True` |
| Primeiro passo após voltar e acelerar | 1333,1483167924523 | Jogo reaberto |
| Gravado ao fechar com o motor ligado, sem pausa | 1256,9755217696484 | Servidor, `paused=False` |

O jogo voltou com o valor gravado. O consumo do primeiro passo ao religar é igual ao do último passo antes da pausa, 0,1311063597638622, sem diferença na precisão dupla. A mesma tentativa em `1771a01` não foi feita no jogo, só no servidor com clientes sintéticos.

O roteiro marcou a volta como falha, com zero de combustível. Foi um erro do parceiro. Com a nave ainda carregando, o primeiro relatório de recursos do Luna sai vazio, e ele somou a lista vazia como tanque zerado. O ensaio simulado passou a enviar esse relatório, repetiu a falsa falha e passou com o parceiro corrigido. Um relatório vazio não altera o arquivo do servidor.

Observações sem correção proposta:

- A pausa encontrou o relógio do piloto 0,83 s atrás do servidor, depois de quadros de até 0,9 s na troca de janela. A data avançou esse trecho na pausa sem consumo. O valor mostrado na tela no congelamento não foi capturado.
- `SafetyBubbleSystem.FillUpPositions`, código original do Luna, lança `NullReferenceException` ao entrar. A hipótese é um local de lançamento das expansões ausentes. Não foi testado com elas, e a bolha estava desligada no ensaio.

## Como repetir

`$server` é a pasta LMPServer do pacote oficial 0.29.2, com o SHA-256 indicado no [preparo do cliente](../../tools/luna/README.md). Sem ela, o primeiro comando usa o modelo e o segundo pula a separação.

```powershell
pwsh -NoProfile -File tools/luna/tests/qa/Test-PausedExit.ps1 -Server $server
pwsh -NoProfile -File tools/luna/tests/qa/Test-OpenCases.ps1 -Server $server
```

O servidor local precisa do .NET 6.0.36 em `$runtime`, do código do Cecil 0.11.5 em `$cecil` e do Roslyn em `$csc`. `$lab` é uma pasta nova fora do repositório, e `-OldTime` compila também a versão de controle.

```powershell
./tools/luna/tests/qa/New-ExitLab.ps1 -ServerRelease $server -Runtime $runtime -CecilSource $cecil -Compiler $csc -Output $lab -OldTime $base/tools/luna/time
./tools/luna/tests/qa/Test-LoopbackExit.ps1 -Lab $lab -Dotnet $runtime/dotnet.exe -Output $resultados
```

`-TimeSource` executa o primeiro teste contra outra revisão de `tools/luna/time`. O segundo só relata os casos abertos. Com `-RequireFix`, cada caso aberto vira falha para quem assumir a correção.

## Limites

- Os testes de voo arquivados 132, 153 e 162 não estão no clone. `Test-ExitImage` e `Test-Readback` não foram repetidos.
- Nos testes em memória, os escritores ordenados são representados pelo marcador e pela trava. O binário transformado só roda no ensaio em loopback.
- Faltam no jogo a saída na pausa em voo, com estágios e com outro participante real, a comparação com um observador e qualquer validação em dois PCs.
