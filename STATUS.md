# Estado do projeto

**P2 • relógio, pausa e pilotagem compartilhada em laboratório**

O [voo 98](tests/p2-retorno-dupla.md) passou na verificação da pausa e da frenagem propulsiva após o retorno do convidado. O [voo 99](tests/p2-posicao-futura.md) terminou em pouso e órbita, com quatro baterias exatas após nova leitura. A posição reprovou. Houve diferença de 6,05 m no deslocamento dos centros armazenados pelo KSP na transição e de 45,41 m na réplica do booster após esgotar o tempo de previsão. A correção do desacoplador para uma atualização intermediária passou em testes isolados. Ainda falta repeti-la em voo.

Os testes de frenagem a cerca de 324 m de altura usam cópias de laboratório com clientes no mesmo computador. O voo 80 revelou um estágio duplo após a expiração do teclado. A correção foi testada nos voos 84, 87, 95 e 98. A gravação ordenada corrigiu o atraso de energia do voo 87. O ensaio 98 cobriu os dois passos de física ausentes no 95. A correção gradual de atrasos de mais de 3,5 s foi confirmada apenas em simulação.

A [verificação do desacoplador](tests/p2-desacoplador.md) confirmou o defeito na réplica dos voos 58 e 66. No 61 o menu permaneceu desativado nas amostras, com lacuna de 1,57 s. Nos três resgates o host pousou enquanto o outro piloto permaneceu em órbita. A versão 72 acompanhou os 17 identificadores trocados na plataforma. O primeiro cálculo orbital inválido no convidado registrou um sobrevoo falso de Moho e bloqueou a confirmação do menu. Na repetição 77 a proteção do primeiro cálculo orbital eliminou o falso progresso de Moho e o menu indevido. A verificação da fila confirmou que a posição foi aplicada antes da entrada do piloto. O host pousou a 0,817 m/s e a outra nave ficou em órbita de 78,818 × 83,334 km. A conferência separa a falta de leituras de uma perda efetiva de controle.

Nos [resgates por um terceiro piloto](tests/p2-resgate.md), o host assumiu o booster enquanto o convidado original permaneceu fora. O outro convidado retomou a partida da órbita. Os pousos foram a 0,818 e 0,823 m/s. O monitor confirmou a mudança 2 → 1 durante a reorganização local dos estágios, sem novo evento de estágio. O desacoplador gasto no servidor ainda aparecia disponível na primeira réplica. Houve diferença estimada de 1,113 s entre os relógios no segundo toque. O primeiro empuxo observado ocorreu a +1,08 e +1,06 s. T12 permanece parcial.

No [voo 50](tests/p2-posicao-futura.md), o passo vertical bruto do convidado após 1 s foi de 2,798 m, ante 11,51 m no voo 31. Esse valor inclui o movimento das naves. A diferença entre os deslocamentos no instante de liberação foi de 0,076 m. A diferença lateral entre as separações dos centros chegou a 0,041 m. Ocorreu pausa de 94,56 s após corte de 47,62 s. O teste cobriu uma correção inicial de 8,15 m. Falta repetir o caso de 39 m e medir a diferença de altitude de até 7,08 m em voo livre.

Nos [voos 42 a 46](tests/p2-posicao-futura.md), posições futuras inverteram os estágios no voo 44. O estágio superior explodiu 0,71 s depois do corte. A correção preservou a ordem e as 17 peças nos voos 45 e 46. A maior antecipação medida depois da correção foi 170 ms. Falta repetir em voo o caso de 605 ms. No 46, a recuperação e o pouso passaram. A comparação de movimento ainda falhou. O desvio lateral de 44 m acompanha a divergência de rotação do planeta na entrada da pausa.

No [voo com três clientes](tests/p2-duas-naves.md), os dois pilotos caíram com intervalo de 0,81 s. A pausa durou 150,48 s. Cada piloto retornou à sua nave, com os recursos da respectiva amostra. As 17 peças terminaram em órbita e em solo. O estágio do booster mudou de 2 para 1 na volta. A órbita do estágio em queima era 1,02 s anterior ao combustível confirmado. O último registro de carga elétrica no servidor antecede a leitura final dos pilotos. T11 e T12 continuam parciais.

No [voo 40 em altitude](tests/p2-queda-dupla.md), o maior passo vertical bruto de B foi 2,66 m. A diferença de deslocamento na volta da física caiu de 1,11 m para 0,075 m. O intervalo anterior ainda apresenta 1,30 m de diferença vertical e uma transição lateral de cerca de 38 m em A. O teste não estabelece precisão centimétrica geral.

O [teste de duas quedas do mesmo piloto](tests/p2-queda-dupla.md) passou no voo 39. O cliente desconectado ficou congelado, o host manteve a pausa e o convidado retornou e pousou a 0,817 m/s. Outra entrada recuperou as 17 peças. O primeiro empuxo ocorreu a +1,04 s, no primeiro passo físico livre. A redução da espera e o teste de empuxo imediato ainda falham. A distância espúria de 40,4 m na tela de A desapareceu em 883 imagens acompanhadas durante o pouso. O voo 37 não produziu avisos de velocidade de corpos cinemáticos e ainda apresentou diferença de 1,11 m de deslocamento vertical na volta da física.

O [observador opcional de T04](tools/luna/lab/README.md) identificou uma única separação de 17 em 5 e 12 peças nos voos 38 e 39. Continua passivo. Os 13 cenários do registro e os testes do servidor com nomes Unicode e mensagens reordenadas passaram. A entrega atômica das duas naves ao cliente permanece pendente.

Nos [voos de retomada e frenagem](tests/p2-frenagem.md), o maior passo vertical de B na transição caiu de 11,51 para 2,72 m. A diferença entre o centro informado e o calculado pelas peças deixou de aparecer na janela medida. No voo 35, B voltou após um corte de 61,47 s a 299,77 m do terreno e pousou a 0,82 m/s enquanto A manteve a órbita. A física demorou 1 s para voltar. Nesse intervalo o booster preservou a altitude com uma diferença de 18 cm. O teste de empuxo imediato ainda falha. Quedas repetidas do mesmo jogador passaram no teste isolado de eventos. T11 e T12 seguem parciais.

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

Antes de integrar o Homestead Lite, medir os dois estágios antes e depois da física no mesmo instante. Comparar o índice de estágio e as ativações no carregamento do booster. Repetir a retomada com diferença inicial de longitude acima de 30 m e investigar o fim da previsão antes de a pausa chegar. Repetir a entrega com 500 ms ou mais de antecipação medida no convidado. A revisão posterior ao voo 77 protegeu a primeira órbita em 58 verificações simuladas. Repetir em voo a perda de autoridade antes da primeira posição. Testar a gravação ordenada em uma nova entrada no jogo com e sem réplica prévia. Reproduzir o atraso de mais de 3,5 s em voo. Medir o desvio do relógio a 1× após a pausa. Medir a trajetória e o combustível no mesmo instante da captura e confrontar as gravações com a leitura de carga elétrica no mesmo tempo universal. Testar frenagem com mais de um motor, atitude variável e perda dos dados de velocidade. Repetir T02, T03, T11 e T12 em dois PCs com atraso, alarmes, SOI e ordens de chegada diferentes.

Para T04, passar da observação à confirmação persistente no host e aplicar as duas saídas como uma única operação no receptor. Importar uma cópia validada do cadastro antigo sem sobrescrever o original. Verificar troca de piloto, recursos, interrupções e tripulação. Manter o bloqueio de entradas durante a recuperação do FMRS na fila, junto dos menus restantes e da simetria.

A campanha e a instalação de uso diário ficam fora dos ensaios. A restauração global e as janelas próprias de mods continuam pendentes.
