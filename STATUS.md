# Estado do projeto

**P2 • relógio, pausa e pilotagem compartilhada em laboratório**

Nos [testes de retorno ao booster](tests/p2-retorno.md), os voos 30 e 31 passaram nas verificações de continuidade, órbita e pouso com 17 peças. Ambos os clientes aplicaram a mesma carga por bateria e preservaram os propelentes na troca. Com velocidade zero forçada nas duas primeiras mensagens do voo 31, o maior passo de separação vertical no host caiu de 490,78 m no voo 28 para 2,57 m no primeiro segundo. O erro máximo de altitude em 15 s foi de 7,25 m no host e 7,20 m no convidado. Ainda houve uma variação de 11,51 m na separação vista pelo convidado a 1,04 s. T11 e T12 seguem parciais em um único PC.

Na [nova rodada com Waterfall e interrupção de rede](tests/p2-waterfall.md), o voo 23 passou nas quatro verificações. A espera coordenada das posições reduziu o salto no convidado de 4,94 para 0,46 m na retomada de um corte de 1,2 s. A primeira tentativa revelou uma posição adiantada que invertia os estágios. O último voo preservou a ordem e as 17 peças, com órbita e pouso. A chama do Swivel apareceu nas 479 leituras de subida e na captura durante a perda de seis mensagens de efeito. T11 continua parcial em um PC.

Em [dois voos com atraso e perda de pacotes](tests/p2-rede.md), o maior passo no host após a separação caiu de 4,89 m para 1,04 cm. As duas missões terminaram com órbita, pouso propulsivo e as 17 peças salvas. O convidado viu a chama do Swivel e do Terrier sem empuxo duplicado. Houve lacunas de telemetria na frenagem do primeiro voo. O segundo passou na verificação completa dos efeitos.

No [ensaio de posição](tests/p2-posicao.md), a mediana da divergência entre as distâncias vistas pelos jogadores nos primeiros 35 s após a troca caiu de 199,51 m para 0,10 m no último lançamento. A revisão final passou duas vezes na verificação de posição no mesmo PC. O último voo também passou nos testes de órbita e pouso propulsivo. Houve diferença de 4,3 m na primeira amostra após a separação, antes de B assumir.

O [voo desde a plataforma](tests/p2-pouso.md) terminou com A em órbita e B de pé nas quatro pernas depois de um pouso propulsivo sem paraquedas. O terceiro lançamento de laboratório conservou as 17 peças e os saldos finais no servidor. Os dois pilotos automatizados estavam no mesmo PC. Logo após a troca, as estimativas locais da distância entre os veículos divergiram em 176 m.

O [ensaio de separação](tests/p2-separacao.md) confirmou o controle independente dos dois estágios em uma missão automatizada no mesmo PC. A nave entrou em órbita e o booster pousou de paraquedas com as sete peças. Depois de duas tentativas interrompidas, a terceira preservou os onze identificadores de voo até o salvamento final. A correção da interface do mapa passou em quatro encerramentos.

O [ensaio de estágios, menus e tanques](tests/p2-pecas.md) mediu de 27,5 a 65,6 ms para a mudança de estágio aparecer nos outros clientes em quatro rodadas no mesmo PC. Dois copilotos comandaram o motor Spark no menu padrão. Nas oito trocas o sucessor recebeu as quantidades confirmadas pelo servidor. Uma queda pode perder o último passo ainda sem confirmação.

O [ensaio de pilotagem](tests/p2-tripulacao.md) reuniu três pilotos na mesma nave e confirmou a retomada do empuxo após duas quedas consecutivas. O servidor local liberou o controle em 5,01 e 5,17 s na rodada final. A transferência foi testada com o motor Spark e a simulação de teclas em três processos.

O [ensaio de tempo](tests/p2-tempo.md) confirmou a pausa do universo vazio e a retomada sem contar o tempo offline. O [ensaio de emergência](tests/p2-emergencia.md) adicionou uma reprodução sem o Luna, a correção do escape lento em três clientes e a pausa com troca de piloto. O servidor limita o grupo a 4× quando alguém está em voo atmosférico. A prioridade da redução simultânea e o menu local seguem a proposta D02.

O [primeiro ensaio](tests/p1-retooled.md) validou conexão, lançamento e reconexão. O [controle de acoplagem](tests/p1-acoplagem.md) revelou contagens erradas durante manobras. Na [nova rodada de recuperação](tests/p1-recuperacao.md), os 69.229 quadros dos clientes mantiveram o conjunto esperado. O servidor recompôs a nave depois de uma interrupção deliberada. Foram duas instâncias no mesmo computador com sondas sem tripulação.

| Área | Estado |
|---|---|
| Produto | [42 regras](specs/01-regras.md) e [decisões abertas](docs/decisoes.md) |
| Base | LunaMultiplayer 0.29.2, revisão definida em D06 |
| Implementação | [Cliente](tools/luna/README.md) e [recuperação experimental](tools/luna/lab/README.md) opcionais. Sem launcher próprio |
| Evidência | T01 e T14 parciais. T02, T03, T11 e T12 parciais em um PC. T04 parcial, sem troca de piloto na acoplagem ou dois PCs |
| Alvo | O Retooled segue em laboratório. A [Lite completa](docs/compatibilidade.md) continua sem validação multiplayer |

## Próximo passo

Repetir T02, T03 e T12 em dois PCs com latência, alarmes ativos, retorno real à SOI e consumo de vida e logística do Homestead. Medir a perda de atualizações de recursos em quedas com naves maiores. Validar quedas simultâneas de dois pilotos. Repetir T11 com dois PCs, variando a ordem de chegada e o adiantamento da primeira posição do booster. Repetir o corte prolongado em dois PCs, medir a transição do convidado para a física local após 1 s e testar a perda durante a frenagem, inclusive sem velocidade válida no host. Testar a perda perto do solo, a interrupção curta depois da troca de piloto e uma nova entrada após o pouso. Medir o estágio em rede, validar o bloqueio do FMRS e testar outros menus de peças e controles em simetria.

Para T04, substituir o cadastro de seis peças por grupos dinâmicos com uma versão por operação confirmada no host. Testar falhas durante o carregamento do segundo veículo, troca de piloto, atraso de rede e tripulação.

A campanha e a instalação de uso diário ficam fora dos ensaios. A restauração global e as janelas próprias de mods continuam pendentes.
