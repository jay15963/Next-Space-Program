# P2 • Pilotagem compartilhada e liberação da nave

## Escopo

T03 e T12 em KSP Retooled 1.13.0.11134 e Luna 0.29.2, três clientes no mesmo computador e servidor separado por loopback. Universo descartável, nave sem tripulação de quatro peças com motor Spark a 120 km de Kerbin. As cópias não incluem o Homestead Lite completo. Mesmas restrições de rede e isolamento do [ensaio do relógio](p2-tempo.md).

Um instrumento local de ensaio forneceu estados de tecla em cada processo, simulou foco de janela e chamou as rotinas dos botões. A leitura de controles de voo, a aplicação pelo KSP, o tráfego do Luna e a física da nave ocorreram nos processos do jogo. Não foram três teclados físicos. O instrumento não faz parte do cliente distribuível.

## T03 • Uma nave e três teclados

1. A lança a sonda e o instrumento a coloca em órbita. Com a nave ainda em voo solo, estabelecer 50% de potência e acionar Shift e Ctrl na mesma instância. Comparar o primeiro passo de 0,02 s de física a partir de 50% com as teclas conjuntas, à precisão de quatro casas decimais.
2. B abre a lista no centro espacial e escolhe **Pilotar junto**. Atrasar em 5,8 s a entrada de B em voo. Confirmar uma única nave pelo identificador, um único controle físico e dois pilotos no teclado compartilhado.
3. Alternar quem começa a pressionar as teclas opostas. Soltar uma por vez. Repetir com Shift nos dois clientes e testar a perda de foco. Uma tecla solta por todos deve parar de atuar. A potência escolhida permanece até surgir outro comando.
4. C entra na mesma nave. Aplicar potência, arfagem e guinada simultâneas. B e C acionam juntos o RCS e o estágio. Confirmar uma transição de estado por ação, com o mesmo estágio nas três cópias. Não usar uma nave com separação neste ensaio.
5. Deixar o motor em queima e encerrar apenas o processo responsável pela física, sem despedida. Medir a pausa e a liberação do controle, conferir a nave pelo identificador e a potência zerada. Retomar em 1× e acelerar a partir do outro teclado. Conferir empuxo e consumo efetivos, além do valor do acelerador.

## Medições

| Caso | Resultado observado |
|---|---|
| Referência solo | Shift e Ctrl juntos elevaram a potência de 0,5000 para 0,5100 em um passo |
| Teclas divididas | Mesmo resultado com as duas ordens de início e trocando qual jogador segurava Shift |
| Soltura | Só Ctrl diminuiu a potência. Só Shift aumentou. Ao soltar uma de duas teclas Shift, a outra continuou atuando sem duplicar o incremento |
| Três pilotos | A potência subiu com arfagem +1 e guinada −1 no mesmo passo físico |
| RCS e estágio | Um acionamento de RCS e uma passagem de estágio 1 para 0, com os três clientes de acordo após a replicação |
| Carregamento | O atraso intencional de 5,8 s do jogo não derrubou a conexão. A comunicação do transporte continuou ativa |
| Primeira queda | Alerta observado por volta de 1,84 s e liberação em 5,12 s. O Luna anterior levava cerca de 30 s |
| Segunda rodada | Alerta observado em 2,49 s e controle liberado em 5,20 s. A troca preservou a pausa e o motor produziu 3,6 kN após comando remoto |

Os intervalos foram observados consultando o log do servidor durante o ensaio, a partir do comando de encerramento do piloto. Incluem a demora de observação e agendamento local. A redução nominal do prazo de transporte de 30 para 5 segundos aumenta a chance de desconexão em redes instáveis.

## Divergências encontradas

- Na primeira rodada o estágio já estava em 0 e o novo acelerador chegou a 15%, mas a cópia do motor não recebeu a ignição. O teste de retomada falhou.
- O Luna tinha atualizado a representação salva do motor no observador. A cópia física dele ainda estava desligada. Reaplicar a confirmação ao receber controle funcionou na primeira troca da segunda rodada. Ao repetir a queda com o piloto seguinte, a gravação local já tinha substituído essa informação no último cliente.
- Para tratar a segunda falha, a nave que calcula a física reenvia o estado dos motores suportados enquanto há copilotagem. O observador conserva as confirmações recebidas do Luna separadas da gravação local. A transferência mantém potência zero, sem repetir um estágio nem iniciar uma queima por conta própria.

## Duas quedas consecutivas após a correção

Na última rodada os três processos usaram o mesmo identificador da sonda. Os registros voltaram a confirmar 0,5000 → 0,5100 nos três casos de teclas opostas, movimento nos três eixos de comando ensaiados e uma transição de estágio. A primeira amostra do estágio 0 apareceu nos outros clientes aproximadamente 1,28 e 2,36 s depois de A. Não confundir o atraso visual do estágio com o tempo para o jogo local aplicar uma tecla. Com C em **Só assistir**, Ctrl de C não alterou a potência. Com C novamente na tripulação, os comandos foram processados.

Forçamos a atualização local do estado salvo da nave em cada pausa, após a queda e antes da liberação do controle. Os dois sucessores viram a representação local do motor desligada e receberam a confirmação remota da ignição. Ambos assumiram a mesma nave com o acelerador zerado. O ensaio observou empuxo e queda de combustível nos dois casos após a ordem explícita de retomada e um novo comando de aceleração.

| Transferência | Pausa observada | Controle liberado | UT pausada e retomada | Empuxo após acelerar |
|---|---|---|---|---|
| A → B com C ainda conectado | 1,91 s | 5,01 s | 78,239303 | 1,8 kN por comando de C |
| B → C com C passando a jogar sozinho | 1,80 s | 5,17 s | 94,781903 | 2,4 kN por comando de C |

A última amostra do piloto e a leitura na pausa do sucessor passaram de 17,30572717 a 17,30389169 e de 16,65240863 a 16,65137617 de combustível. Os instantes de amostragem são diferentes e não demonstram conservação exata. O motor foi cortado ao fim. O último jogador saiu voluntariamente e o servidor foi encerrado com zero participantes. Na saída do último cliente, depois da desconexão, o jogo registrou uma exceção em `KnowledgeBase.OnMapFocusChange`. Não houve essa exceção durante os comandos e as duas retomadas. A causa no encerramento ainda precisa de investigação.

## Limites e repetição

T03 e T12 permanecem parciais. Os ensaios cobrem os comandos indicados acima e um motor padrão. Faltam dois computadores em rede com latência e perda, teclados físicos, os outros comandos mapeados, naves com tripulação, motores especiais, separação com mudança de veículo, uma queda do próprio servidor e a Lite completa. Naquela rodada o código ainda não retransmitia cliques nos menus, eixos analógicos ou interfaces dos mods. O [ensaio posterior](p2-pecas.md) cobre o menu de peças e compara as medições dos tanques no mesmo instante. Um grupo de ação já configurado pode ser usado pelo teclado.

Para repetir, compile o cliente e o servidor conforme o [guia de tempo e pilotagem](../tools/luna/time/README.md). Preserve o isolamento do [roteiro para duas máquinas](dois-pcs.md). Os testes de teclado em memória verificam também repetição, troca de foco, prazo de validade, troca de sessão e reordenação.
