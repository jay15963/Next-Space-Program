# P2 · Estágios, menus e combustível

Complemento de [T03 e T12](p2-tripulacao.md). Três cópias locais do KSP Retooled com nomes fictícios e um servidor Luna isolado no mesmo PC. O ensaio usa uma sonda sem tripulação com um motor Spark, combustível líquido e oxidante, em órbita de Kerbin a 120 km. Não há campanha de carreira, VPN ou instalação completa da Lite neste cenário.

## O que foi medido

Dois copilotos seguraram a tecla de estágio com sobreposição. Uma sonda de teste registrou cada mudança de `currentStage` por quadro usando o mesmo relógio monotônico nos três processos. Os tempos vão da primeira mudança em A até a primeira observação em cada colega. Não incluem a latência do teclado até A nem o tempo de apresentação do monitor. No ensaio anterior a amostragem era periódica e observou até 2,36 s.

| Rodada | A → B | A → C | Transições por cliente |
|---|---|---|---|
| 1 | 48,0 ms | 41,3 ms | 1 |
| 2 | 27,5 ms | 40,1 ms | 1 |
| 3 | 41,3 ms | 41,2 ms | 1 |
| 4, versão final | 65,6 ms | 60,5 ms | 1 |

## Menu das peças

Os comandos passaram pelos controles do menu do KSP, em janelas independentes nos clientes remotos, com a janela do piloto fechada. A instrumentação de teste acionou os controles diretamente. Não medimos o clique físico do mouse.

- Um copiloto alterou o limitador para 37% enquanto o outro bloqueou o gimbal. Os três processos viram os dois valores. O desbloqueio também chegou aos três.
- Em **Só assistir**, a tentativa de alterar o limitador para 11% não gerou ordem no servidor. O botão de desligar desapareceu. Ao voltar à tripulação o botão retornou.
- Duas solicitações simultâneas para desligar produziram uma única execução no simulador. O outro copiloto religou o motor e ajustou o limitador para 69%.
- No primeiro protótipo a cópia remota restaurava **Ligar** a cada passo. Na terceira rodada, a sincronização de métodos do Luna também passou a ativar motores nas cópias remotas. O código final consulta a ignição confirmada na montagem do menu e não retransmite a chamada de motor pelo segundo caminho.

## Consumo e troca de piloto

A comparação é entre a mesma sequência de medição no servidor e a leitura dos recursos na nave depois que o novo piloto recebeu o controle. O teste compara cada quantidade com precisão dupla, incluindo oxidante. A tabela exibe apenas combustível líquido, arredondado a oito casas.

| Rodada | Saída | Sequência | Servidor | Novo piloto |
|---|---|---|---|---|
| 1 | Queda A → B | 706 | 17,74048741 | 17,74048741 |
| 1 | Queda B → C | 385 | 17,52970241 | 17,52970241 |
| 2 | Normal A → C | 469 | 17,80147835 | 17,80147835 |
| 2 | Queda C → B | 417 | 17,54498057 | 17,54498057 |
| 3 | Normal A → B | 628 | 17,64562145 | 17,64562145 |
| 3 | Queda B → C | 225 | 17,53064657 | 17,53064657 |
| 4 | Normal A → B | 540 | 17,73000106 | 17,73000106 |
| 4 | Queda B → C | 211 | 17,62041563 | 17,62041563 |

Na última rodada, depois do religamento pelo menu, o simulador registrou 1,242 kN e os outros dois motores locais permaneceram ociosos. Com o primeiro piloto fora da sessão, C ajustou o limitador para 58% e o motor de B entregou 1,044 kN. Com a queda de B, o servidor indicou a pausa em cerca de 2,01 s e C assumiu em 4,98 s com acelerador zerado. Após a retomada, o motor de C produziu 1,16 kN e o consumo voltou. O programa auxiliar precisou repetir a leitura de uma ordem local de inspeção do menu porque o arquivo estava ocupado por alguns milissegundos. Os registros confirmam a leitura subsequente.

Uma queda abrupta pode interromper o envio do último passo. Por exemplo, na rodada 1 o piloto A registrou mais 0,02 s de queima após a última medição confirmada, cerca de 0,00051 unidade. O servidor conserva a última leitura recebida e não cobra combustível pelo tempo de detecção. A partir da rodada 2, foguetes pequenos em aceleração podem enviar uma medição a cada passo de física observado.

A revisão de uma sequência rápida A → B → C identificou risco de reaplicar o saldo de A depois de B queimar. Na rodada 3, a saída voluntária passou a exigir uma amostra final recente e válida para a primeira aquisição. Uma aquisição por outra pessoa invalida a entrega. A retomada de emergência descarta amostras da revisão anterior. A suíte em memória rejeita uma entrega tardia após mudança de controle.

Após a desconexão do último cliente na rodada 4, o KSP voltou a registrar uma exceção em `KnowledgeBase.OnMapFocusChange` durante o encerramento. Os registros não mostram essa exceção no voo da rodada final.

## Como repetir e o que falta

Compile ambos os lados com o [guia do relógio](../tools/luna/time/README.md). Execute `Test-Clock.ps1` em PowerShell 7. Use três perfis isolados, uma sonda simples com motor religável e dois participantes em **Pilotar junto**. Faça o estágio com as teclas sobrepostas, execute a sequência de menu e desconecte quem simula a nave durante a queima. Compare o registro `fuel freeze` do servidor ao `NSP fuel matched=True acquired=True` do sucessor pela sequência e pela transferência. Confira o acelerador zerado, retome e acelere. Repita com a saída normal.

T03 e T12 continuam parciais. Ainda faltam dois PCs com latência e perda, desconexões quase simultâneas, separação com mudança de nave, peças em simetria, motores especiais, outros tipos de menu, janelas próprias de mods e a Lite completa. A alteração cobre os comandos do menu padrão. Não sincroniza o arraste manual de recursos entre tanques nem toda a telemetria exibida pelo menu.
