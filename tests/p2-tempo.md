# P2 • Tempo e alarmes em duas instâncias

**T01 e T02 parciais.** Duas cópias de KSP Retooled 1.13.0.11134, Luna 0.29.2 e um servidor local no mesmo PC, com perfis fictícios, sandbox e sondas sem tripulação. As cópias usaram os [fontes de tempo](../tools/luna/time/README.md), sem a instalação cotidiana nem uma campanha do Homestead. O laboratório restringiu a descoberta de servidores, o relógio de rede externo e a verificação de atualização. O binário local do cliente tem essas alterações adicionais de isolamento.

Um instrumento local acionou as APIs de velocidade, alarmes e menu do KSP e registrou hora universal, cena, taxa aplicada, linha do tempo e corpo da nave. Os comandos não foram simulados diretamente no núcleo do relógio. O instrumento de voo, as cópias do jogo e os registros brutos ficam fora do Git.

## Pausa e reinício

No primeiro ciclo, o último jogador saiu em UT 436,904402 s. Após fechar e reabrir o servidor, o primeiro entrou em UT 436,904402 s. Na repetição com a versão atual do host, o grupo estava a 10×. Com uma saída, o servidor reduziu para 1× em UT 641,599129 s. Com a última saída, parou em UT 645,842418 s.

- O arquivo de tempo ficou idêntico durante oito segundos de observação sem clientes.
- O processo foi encerrado e reiniciado. O host vazio e a primeira entrada registraram UT 645,842418 s, com taxas de 0× e 1× respectivamente. Entre a saída e a volta transcorreram cerca de 65 segundos reais.
- A partida avançou somente depois da primeira autenticação. Não se mediu consistência transacional de naves e relógio em queda abrupta.

## Controles e eventos

| Ensaio | Observação |
|---|---|
| Comando manual | A pediu 10× e B voltou a 1×. Na direção inversa B pediu 50×, A reduziu para 5× e depois para 1×. |
| Avanço automático | Os dois clientes registraram 100×. O outro jogador interrompeu a ordem sem que ela voltasse a acelerar. Na rodada final os erros individuais medidos cerca de um segundo após a parada foram +0,003 e −0,011 s. |
| Aceleração física | Os dois jogos registraram 2× no centro espacial. Isso não mede manobras de duas naves sob propulsão. |
| Dois alarmes de B | A pediu 50×. O servidor registrou 50×, 10×, 5× e 1×. Dois alarmes nativos distintos para UT 963,2477 s dispararam uma vez cada em UT 963,2528 s. |
| Menu em voo | O instrumento abriu e fechou o menu pela API. A hora seguiu avançando nos dois jogos. Não se injetou a tecla física Esc. |
| Saída de Kerbin | A acelerou para 50× com B em voo. O servidor voltou a 1× em UT 1171,545837 s, antes da saída prevista em UT 1173,272810 s. Os dois clientes registraram uma transição cada, e a sonda terminou em órbita solar. |
| Um alarme de cada jogador | Com B em voo e A no centro espacial, os alarmes para UT 1279,1515 e 1279,1842 s dispararam uma vez cada em UT 1279,1685 e 1279,1870 s. A redução a 1× ocorreu antes dos dois. |

## Regressões e limites

O teste isolado do relógio passou em 14 grupos, incluindo restauração com arquivo danificado, relógio vazio, disputa de comandos, atraso, repetição, limite durante uma aceleração e mudança de participantes. A suíte de mensagens testou tamanhos, contadores, taxas e instantes inválidos. Os quatro pontos de integração no cliente foram comparados com o código gerado no laboratório. A compilação do plugin do servidor a partir do projeto produziu o mesmo hash do ensaio.

Durante a implementação foram corrigidos o registro de eventos no Retooled, a escolha indevida da linha de tempo de warp independente, o cancelamento do avanço automático por outro jogador e a aceleração em etapas do KSP. A espera por confirmação agora limita o avanço local em órbita. Em uma rodada anterior houve atraso de inicialização de quase um segundo. Ainda falta reproduzir atrasos controlados, perda de mensagens e uma queda durante manobra em computadores separados.

A margem de sincronização é medida em tempo real. A 100×, 40 ms equivalem a quatro segundos de jogo. Os erros depois da parada não representam um limite durante toda a aceleração.

Uma saída lenta de Kerbin apresentou a sequência Kerbin → Sol → Kerbin → Sol perto da fronteira em cerca de dois segundos, já a 1×. A reprodução usou semieixo de 0,8 do raio da esfera de influência e excentricidade 0,45. Com 0,98 e 0,91 houve apenas uma transição por cliente nas repetições. O motivo da oscilação continua aberto. Repetir sem o Luna e comparar a trajetória antes de filtrar eventos legítimos.

Faltam a validação com o conjunto de mods do Homestead Lite, alarmes de outras extensões, 3 a 5 participantes e rede entre PCs. A pausa por queda de R36 e a restauração global por F5/F9 são etapas separadas. O [plano de aceitação](aceitacao.md) continua em vigor.
