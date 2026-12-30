# Relógio compartilhado do laboratório

O protótipo atende a R05, R06 e R07. A [rodada com dois jogos](../../../tests/p2-tempo.md) registra os limites da evidência. As decisões de D02 continuam experimentais.

## Compilação e teste

No PowerShell 7, use os mesmos caminhos locais do [cliente](../README.md) e o servidor recém-criado pelo [laboratório](../lab/README.md). O comando do host instala um plugin na cópia descartável antes da primeira inicialização. Escolha uma pasta de saída nova para o cliente e repita a compilação com os mesmos parâmetros nos dois lados.

```powershell
pwsh -NoProfile -File tools/luna/time/Test-Clock.ps1
& ./tools/luna/Build-Client.ps1 -LunaSource $luna -StockManaged $managed -ReleaseData $gameData -Output $out -ObserverPrototype -SharedTimePrototype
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

O [ensaio de emergência](../../../tests/p2-emergencia.md) cobre a mudança em R36, R31 e a correção experimental da travessia de SOI. A opção de tempo também ativa essas funções. A versão 2 do canal requer a recompilação dos dois lados.

- Uma nave ativa em voo abaixo da altura da atmosfera do planeta anuncia a restrição imediatamente e nas atualizações regulares. O host rejeita pedidos acima de 4× enquanto durar o aviso e interrompe em 1× uma aceleração orbital em curso. Os limites locais mais estritos continuam valendo.
- A saída voluntária envia uma mensagem antes de encerrar a conexão. A falta desse aviso e a desconexão confirmada pelo Luna disparam a pausa quando ainda há participantes. Se o aviso se perder, prevalece a segurança.
- O host também observa falta de atualização por dois segundos com uma nave em voo ou oito segundos sem nave ativa. Uma troca de cena anunciada suspende esse detector enquanto o jogo carrega. O aviso de queda do próprio transporte continua válido. A falta de atualização por dois segundos ainda freia o warp.
- A simulação para em 0×. O cliente mantém os eventos de interface e a comunicação ativos. Cada incidente tem identificador próprio. A retomada exige uma mensagem explícita de uma conexão autenticada para o incidente aberto. Ela volta a 1×. O retorno do piloto não inicia a queima.
- O host identifica a nave pelo controle atribuído pelo Luna. Na ausência desse vínculo, a nave informada pelo cliente só serve se o servidor confirmar que ele tinha autoridade de atualização. A troca de piloto não força um bloqueio ocupado. É preciso aguardar a liberação, escolher **Assumir nave** e, depois da confirmação, **Retomar em 1×**. Confira a potência antes de seguir a manobra.
- A atualização de recursos de uma nave com acelerador acionado é solicitada a cada 100 ms, com o intervalo original de 2,5 s em repouso. Isso reduz a diferença até o último dado conhecido pelos colegas já conectados. Não altera o intervalo de gravação de recursos no servidor.
- A saída de Kerbin usa os arquivos `SoiBoundary.cs`, `SoiPosition.cs` e `SoiCheck.cs`. O teste numérico da fronteira roda em `Test-Clock.ps1` junto das verificações do relógio e das mensagens.

O protótipo não mantém um histórico de várias naves desconectadas ao mesmo tempo. Uma segunda queda confirmada pode substituir a indicação da primeira e invalida uma retomada antiga. A emergência é de sessão. Se todos saírem, volta a regra do universo vazio.

## Pilotagem compartilhada

A opção de relógio inclui o [teclado coletivo de T03](../../../tests/p2-tripulacao.md). Use **NSP · Tripulação** no centro espacial, na estação de rastreio ou no voo. Escolha **Pilotar junto** na nave de alguém ou **Assistir** para apenas observar. Para deixar de enviar comandos sem sair da nave, escolha **Só assistir**.

- Cada jogo participante lê 41 controles digitais de voo, entre eles movimentos, acelerador, translação, rodas, SAS, RCS, freios, luzes, estágio e grupos de ação. Câmera e menus permanecem locais. A intercepção se limita à leitura de teclas de voo pelo KSP. O cliente descarta comandos ao perder foco ou abrir o chat e pede uma nova pressão após a volta.
- O servidor valida sessão, foco, nave, ordem, controle ou condição de espectador e a revisão após uma pausa. O canal confiável `NSP.Keys.1` transmite o estado inteiro quando ele muda e a cada 100 ms. Uma contribuição expira após 450 ms sem renovação. O host combina os bits por tecla e por nave. Um comando mantido por duas pessoas só termina após ambas soltarem a tecla.
- O cliente que tem o controle físico do Luna usa o teclado combinado, incluindo suas próprias teclas. Os demais colaboradores observam a simulação da mesma nave. Não há votação nem desempate por jogador. O KSP determina os efeitos das teclas opostas. A simulação de voo solo usa os controles locais.
- O prazo do transporte no servidor de laboratório passa a 5 s, com intervalo de 500 ms entre verificações de conexão. A pausa do relógio continua independente desse prazo. Uma perda de rede longa pode desconectar o cliente. Depois que o Luna confirma uma nova autoridade, a tripulação ainda precisa retomar a partida.
- Na troca de piloto, a reconciliação de ignição cobre um único módulo de motor padrão por peça, religável e com acelerador livre. O acelerador começa zerado. Confirme a ignição e o empuxo antes de continuar. Não se reproduz o disparo de um estágio.
