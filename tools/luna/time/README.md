# Relógio compartilhado do laboratório

O protótipo atende a R05, R06 e R07. A [rodada com dois jogos](../../../tests/p2-tempo.md) registra os limites da evidência. As decisões de D02 continuam experimentais.

## Compilação e teste

No PowerShell 7, use os mesmos caminhos locais do [cliente](../README.md) e o servidor recém-criado pelo [laboratório](../lab/README.md). O comando do host instala um plugin na cópia descartável antes da primeira inicialização. Escolha uma pasta de saída nova para o cliente e repita a compilação com os mesmos parâmetros nos dois lados.

```powershell
pwsh -NoProfile -File tools/luna/time/Test-Clock.ps1
pwsh -NoProfile -File tools/luna/time/Test-Orphan.ps1
pwsh -NoProfile -File tools/luna/time/Test-RepeatPlugin.ps1
pwsh -NoProfile -File tools/luna/time/PanelGuards/Test-Panel.ps1
pwsh -NoProfile -File tools/luna/time/SurfaceGuards/Test-Surface.ps1
& ./tools/luna/Build-Client.ps1 -LunaSource $luna -StockManaged $managed -ReleaseData $gameData -Output $out -LoopbackLab -ObserverPrototype -SharedTimePrototype
& ./tools/luna/time/Build-ClockHost.ps1 -ServerPath $server -Runtime $runtime
```

Os comandos não iniciam processos de jogo. O teste cria pastas sintéticas no diretório temporário ou em `-Output`. O compilador usa a versão do Luna fixada pelo projeto e o runtime local do laboratório. O cliente padrão continua disponível sem a opção. O servidor com relógio e todos os clientes devem usar o mesmo protocolo. Não misturar com clientes comuns ou universos de campanha. Ainda falta o bloqueio de entrada por perfil divergente.

## Como funciona

- O plugin do host controla o tempo universal em segundos com um cronômetro monotônico. Entrar ou sair reduz a 1×. A saída do último jogador autenticado congela o relógio em 0×. Só a primeira entrada o reativa. Abrir o servidor por si só deixa o universo vazio em pausa.
- O cliente mantém a linha do tempo 0 do Luna. A nova comunicação usa o canal de mods confiável do próprio Luna, sem retransmissão entre clientes. O host associa cada comando à conexão autenticada. Sessão, sequência, revisão e confirmação permitem rejeitar comandos de outra sessão, repetições e aumentos atrasados.
- Uma redução tem prioridade em pedidos concorrentes. O avanço automático do KSP pode solicitar vários aumentos seguidos durante 250 ms com a mesma revisão enquanto ninguém intervier. Uma freada, um alarme ou uma troca de participantes encerra essa sequência. Qualquer jogador pode retomar a aceleração com uma revisão atual.
- Cada cliente envia o primeiro limite conhecido e repete a informação a cada 400 ms. Entram no cálculo os alarmes nativos, o avanço automático e a próxima transição orbital prevista da nave ativa. O evento de mudança de corpo também interrompe o grupo. A programação e as ações dos alarmes continuam pertencendo ao KSP local.
- O host publica o relógio a cada 250 ms em 1× e 50 ms durante a aceleração, além das mudanças. O cliente modula o avanço em órbita com uma margem de 40 ms reais e freia em etapas perto do limite. Um evento recebido interrompe o avanço automático. A 1× o Luna corrige a diferença residual. Não há garantia de igualdade quadro a quadro.
- Uma cena sem suporte ou a falta de atualização por dois segundos impede a aceleração ou a reduz a 1×. A detecção de queda acrescenta a pausa de emergência descrita abaixo.

## Persistência e falhas

`Universe/NSP-Clock.txt` contém versão, instante universal, revisão e soma de verificação. A troca do arquivo usa uma gravação temporária no mesmo volume. Há gravações nas mudanças, na saída e periodicamente durante a simulação. Uma captura inválida interrompe a inicialização. Preserve o arquivo junto com o universo. O protótipo parte de zero quando o arquivo está ausente.

O horário de calendário não entra na recuperação. Uma interrupção abrupta pode perder o progresso desde a última gravação. O relógio e os arquivos de naves ainda têm gravações independentes. F5/F9 global exige um ponto de restauração consistente para esses dados e os demais sistemas da campanha.

## Pausa de emergência e transição orbital

O [ensaio de emergência](../../../tests/p2-emergencia.md) cobre a mudança em R36, R31 e a correção experimental da travessia de SOI. A opção de tempo também ativa essas funções. Use `NSP.Clock.3` e `NSP.Recovery.1` nos dois lados. A versão anterior não negocia a atualização. Recompile todo o laboratório antes de usá-lo.

- Uma nave ativa em voo abaixo da altura da atmosfera do planeta anuncia a restrição imediatamente e nas atualizações regulares. O host rejeita pedidos acima de 4× enquanto durar o aviso e interrompe em 1× uma aceleração orbital em curso. Os limites locais mais estritos continuam valendo.
- A saída voluntária envia uma mensagem antes de encerrar a conexão. A falta desse aviso e a desconexão confirmada pelo Luna disparam a pausa quando ainda há participantes. Se o aviso se perder, prevalece a segurança.
- O host também observa falta de atualização por dois segundos com uma nave em voo ou oito segundos sem nave ativa. Uma troca de cena anunciada suspende esse detector enquanto o jogo carrega. O aviso de queda do próprio transporte continua válido. A falta de atualização por dois segundos ainda freia o warp.
- A simulação para em 0×. O cliente mantém os eventos de interface e a comunicação ativos. Cada incidente tem identificador próprio. A retomada exige uma mensagem explícita de uma conexão autenticada para o incidente aberto. Ela volta a 1×. O retorno do piloto não inicia a queima.
- No [ensaio de retorno ao booster](../../../tests/p2-retorno.md), a proteção local congela o voo atmosférico a 1× se o piloto ficar um segundo sem receber o relógio com mais de um jogador. Ela evita que o piloto atravesse uma réplica parada. O aviso local continua distinguindo a espera pela rede da pausa confirmada do servidor. Se o tempo da conexão expirar, volte ao menu e entre novamente.
- Enquanto o relógio compartilhado está ativo, subespaço zero não recebe ajuste de fase na entrada. A retomada verifica a trajetória e evita forçar uma recarga das peças de outra nave enquanto a física está parada.
- O host identifica a nave pelo controle atribuído pelo Luna. Na ausência desse vínculo, a nave informada pelo cliente só serve se o servidor confirmar que ele tinha autoridade de atualização. A troca de piloto não força um bloqueio ocupado. É preciso aguardar a liberação, escolher **Assumir nave** e, depois da confirmação, **Retomar em 1×**. Confira a potência antes de seguir a manobra.
- A atualização de recursos de uma nave com acelerador acionado é solicitada a cada 100 ms, com o intervalo original de 2,5 s em repouso. Isso reduz a diferença até o último dado conhecido pelos colegas já conectados. Não altera o intervalo de gravação de recursos no servidor.
- A saída de Kerbin usa os arquivos `SoiBoundary.cs`, `SoiPosition.cs` e `SoiCheck.cs`. O teste numérico da fronteira roda em `Test-Clock.ps1` junto das verificações do relógio e das mensagens.

### Mais de uma nave na mesma pausa

No [voo com três jogadores](../../../tests/p2-duas-naves.md), o servidor manteve uma amostra por nave e entregou cada uma por canal confiável. Uma nova perda atualiza o aviso e preserva os demais registros em memória. A lista exibe até oito ocorrências e informa quantas ficaram de fora. Se todos saírem, prevalece a pausa por universo vazio. Os registros de emergência pertencem à sessão.

- Voltar ao servidor é diferente de assumir o controle. Aguarde a entrega, escolha a nave e confirme uma troca de foco. Para sinalizar prontidão, o piloto precisa dos dois bloqueios de controle e atualização do Luna e dos dados da nave. A prova expira em dois segundos sem renovação. Uma perda de prontidão invalida cliques antigos.
- Cada piloto deve conferir a sua linha. No estado de risco, qualquer participante com o aviso atual ainda pode escolher **Retomar mesmo assim**. O botão afeta a partida inteira. Voltar ao jogo ou assumir uma das naves mantém a pausa.
- A amostra de recursos pode estar em um instante diferente da órbita persistida. Não use o acordo entre clientes como prova de que a trajetória se manteve durante a queda.

## Atraso em voo

Com a nave local em física a 1×, o ajuste periódico do Luna usa a escala gradual também quando a diferença chega a 3,5 s. Um salto do tempo universal não aplicava a física equivalente na nave ativa. A proteção requer a posse local e mantém o comportamento da entrada, da troca de velocidade e da sincronização explícita. Em sobrecarga contínua o atraso pode crescer. O limite de 1,20 da escala exige que a máquina alcance mais de 5/6 do ritmo solicitado para recuperar tempo perdido.

Execute em processos separados de PowerShell 7 a partir da raiz do projeto.

```powershell
pwsh -NoProfile -File tools/luna/time/Test-TimeSync.ps1 -LunaSource $Luna
pwsh -NoProfile -File tools/luna/time/InputGuards/Test-Input.ps1
```

O primeiro teste gera o código do Luna e simula avanços do relógio. O segundo usa as classes reais de teclado com um relógio de teste. Ambos dispensam a abertura de um jogo.

## Pilotagem compartilhada

Quando o teclado conjunto perde a confirmação por 450 ms, o piloto volta a usar os controles locais. Uma ação pontual mantida na volta precisa de uma soltura confirmada antes de outro acionamento. Isso protege inclusive o estágio e o aborto. A direção e o ajuste progressivo do acelerador voltam com o estado atual. Freios e SAS momentâneo conservam a soltura que o jogo ainda precisa ler.

Na tomada de um estágio recém-separado, a confirmação das duas metades e do módulo padrão gasto permite desativar também a via de estágio desse módulo. O código preserva o índice recalculado pelo KSP. Na recuperação de uma queda, `applied` indica se a verificação de recursos precisou gravar os reservatórios. A linha `fuel exit` informa as baterias por peça na amostra aceita de uma saída voluntária e não altera o arquivo da nave.

A opção de relógio inclui o [teclado coletivo de T03](../../../tests/p2-tripulacao.md). Use **NSP · Tripulação** no centro espacial, na estação de rastreio ou no voo. Escolha **Pilotar junto** na nave de alguém ou **Assistir** para apenas observar. Para deixar de enviar comandos sem sair da nave, escolha **Só assistir**.

- Cada jogo participante lê 41 controles digitais de voo, entre eles movimentos, acelerador, translação, rodas, SAS, RCS, freios, luzes, estágio e grupos de ação. A câmera e a abertura de menus permanecem locais. Os comandos do menu da peça têm um canal separado. O cliente descarta comandos ao perder foco ou abrir o chat e pede uma nova pressão após a volta.
- O servidor valida sessão, foco, nave, ordem, controle ou condição de espectador e a revisão após uma pausa. O canal confiável `NSP.Keys.1` transmite o estado inteiro quando ele muda e a cada 100 ms. Uma contribuição expira após 450 ms sem renovação. O host combina os bits por tecla e por nave. Um comando mantido por duas pessoas só termina após ambas soltarem a tecla.
- O cliente que tem o controle físico do Luna usa o teclado combinado, incluindo suas próprias teclas. Os demais colaboradores observam a simulação da mesma nave. Não há votação nem desempate por jogador. O KSP determina os efeitos das teclas opostas. A simulação de voo solo usa os controles locais.
- O prazo do transporte no servidor de laboratório passa a 5 s, com intervalo de 500 ms entre verificações de conexão. A pausa do relógio continua independente desse prazo. Uma perda de rede longa pode desconectar o cliente. Depois que o Luna confirma uma nova autoridade, a tripulação ainda precisa retomar a partida.
- Na troca de piloto, a reconciliação de ignição cobre um único módulo de motor padrão por peça, religável e com acelerador livre. O acelerador começa zerado. Confirme a ignição e o empuxo antes de continuar. Não se reproduz o disparo de um estágio.

## Menus, estágios e tanques

Em **Pilotar junto**, abra o menu da peça com o botão direito. A janela e a câmera pertencem a cada jogador. A mudança de valor ou o clique em uma ação disponível em voo segue pelo canal confiável `NSP.Part.1`. O servidor confirma sessão, nave e foco e encaminha a solicitação ao único cliente que calcula a física. O resultado volta aos demais participantes. Dois cliques no mesmo botão da mesma peça em menos de 250 ms geram uma única ação. Mover um controle deslizante pode enviar vários valores. **Só assistir** não dá permissão de comando.

- A atualização rápida monitora o estágio da nave ativa a cada 20 ms quando há quadros disponíveis. Envia uma mudança e repete a indicação uma vez após 120 ms. O observador atualiza o número sem disparar o estágio. As outras naves conservam a atualização periódica do Luna.
- O canal confiável `NSP.Tanks.2` envia até 512 pares de peça e recurso. A frequência de amostragem aumenta durante a aceleração e diminui com o tamanho da nave. Em uma queda, o servidor associa o último inventário confirmado à pausa. Na saída normal, apenas uma leitura final pode ser usada na primeira aquisição de controle. Se ela chegar tarde, a sincronização comum do Luna continua valendo.
- O cliente confere identificador, tipo, capacidade e quantidade de todos os tanques antes de atualizar a nave e a cópia de salvamento. Não extrapola queima durante o prazo de desconexão. A recuperação inclui a carga elétrica dos tanques registrados. Ainda falta comprovar a mesma carga na gravação final. Suporte à vida e transferências manuais entre tanques continuam fora do ensaio.
- O [ensaio de menus e transferências](../../../tests/p2-pecas.md) delimita os controles testados. Ações que abrem outras janelas podem exigir interação no cliente que calcula a física. O estado da ignição usa o motor remoto. A leitura de empuxo no painel do observador ainda pode exibir o motor local ocioso.

## Assumir um estágio separado

1. O segundo jogador escolhe **Pilotar junto** antes de separar a nave. O estágio que vai retornar precisa ter um núcleo de comando ou uma cápsula.
2. A 1×, após a separação, abra **NSP · Tripulação** e procure **Estágio livre**. O botão **Assumir estágio** aparece quando as peças estão afastadas e o Luna já acompanha o novo veículo. A janela de seleção é de até 45 segundos reais, apenas enquanto o estágio está carregado e livre.
3. Aguarde a confirmação de controle. A troca zera os aceleradores de voo e das rodas. A nave principal continua com o outro piloto. Verifique o motor e o combustível do booster antes de comandar uma queima.

A opção vale para uma separação ao vivo. Não reverte o mundo. O [primeiro ensaio](../../../tests/p2-separacao.md) usou paraquedas. No [voo desde a plataforma](../../../tests/p2-pouso.md), B religou o motor e pousou de pé. O [ensaio de posição](../../../tests/p2-posicao.md) compara as distâncias entre os estágios no mesmo instante. O protótipo compensa o atraso de interpolação de réplicas em voo atmosférico a 1×. Falta validar a precisão para acoplagem e em rede entre computadores. Para executar o teste em memória sem iniciar o jogo, use `pwsh -NoProfile -File tools/luna/Test-Split.ps1` a partir da raiz do repositório.
