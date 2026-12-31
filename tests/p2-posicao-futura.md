# T11 e T12 • Da separação à volta dos controles

Ensaios com duas cópias descartáveis do KSP Retooled em um PC, Waterfall e uma ponte local. A ponte usa 40 ± 10 ms por sentido, descarte aleatório de 1% e bloqueio total do convidado depois de ele assumir. O atraso real varia com a carga do PC. O retorno abre outra sessão em um novo processo. A automação não substitui um ensaio manual em dois computadores.

## Voo 42 • origem da mudança de longitude

O corte durou 49,56 s. A pausa do host durou 99,70 s. O convidado recuperou os recursos e tocou o solo a 0,818 m/s. A órbita final foi de 79,101 × 83,336 km. Os 17 identificadores permaneceram distribuídos em duas naves de 5 e 12 peças. O voo é sem tripulação. Na telemetria, o campo `crew` representa os participantes que enviam comandos.

O verificador de movimento de 80 ms falhou. A mudança vertical entre +1,00 e +1,02 s voltou a 0,973 m. A proteção de idade dos dados recusou parte da correção do passo físico. Só seis amostras receberam o ajuste. Uma falha separada no verificador impedia analisar o caso em que o último registro do estado parado chega depois do comando de retomar. A aferição exige um único comando durante a mesma pausa e nenhum movimento anterior à confirmação.

A peça de referência do convidado estava a 0,011 m da posição do host antes de atualizar a órbita. A atualização mudou a longitude em 40,34 m, com variação de altitude inferior a 2 mm. O centro calculado pela órbita já estava deslocado. As rotações do planeta diferiam em 0,003685° na mesma hora do jogo. Os dois extremos da primeira interpolação com velocidade válida chegaram intactos ao host, que mudou de 7,51 para 47,84 m de separação lateral.

## Voo 44 • perda do estágio superior antes da pausa

A primeira posição do booster recebida pelo convidado correspondia a um instante 605 ms no futuro. As raízes distavam 222,22 m. Mais tarde a interpolação cobriu 980 ms de trajetória em 320 ms. O convidado assumiu com a posição adiantada e o host passou a ver o booster acima do estágio superior. A inversão já era de 89,48 m antes do corte.

A réplica parou no limite de 1,5 s de extrapolação. A distância caiu de 19,82 para 5,85 m em 40 ms. A cerca de 349 m/s, o estágio superior perdeu as cinco peças 0,71 s depois do corte. A cinemática indica colisão, mas o registro de explosão não identifica o objeto atingido. A pausa veio tarde demais. Esse voo falhou antes de testar o retorno.

## Voo 45 • separar sem inverter a ordem

O novo cálculo identifica os estágios separados da sessão e usa a hora local para projetar a posição a partir da velocidade transmitida. Para uma amostra futura exige subida acima de 20 m/s, terreno a mais de 1 km, intervalo de até 1,5 s e margem para parar a projeção antes do solo. Quando as duas velocidades são conhecidas, usa também a mudança de velocidade. Com um único instante, aproxima a gravidade local. Enquanto a posição de qualquer um desses estágios estiver marcada como futura e não for corrigida, a troca de piloto do estágio é recusada. A alteração não desativa colisões.

A primeira versão falhou na verificação da curvatura entre dois pontos próximos ao instante local. Depois do ajuste, os testes de projeção reproduziram os tempos do voo 44, inclusive a antecipação de 605 ms e a interpolação de 980 ms em 320 ms. Os testes de assento recusaram a tomada com a posição futura em qualquer estágio.

O convidado sofreu uma interrupção local de 640 ms ao passar de 24.970 m. Houve 35 amostras adiantadas do booster. A mais adiantada estava 150,5 ms no futuro e recebeu um ajuste de 56,27 m. As primeiras distâncias entre as raízes foram de 3,2716 m em A e 3,3155 m em B, em instantes separados por 4,2 ms. A diferença de 4,39 cm entre distâncias não mede erro de posição em três dimensões.

A e B conservaram a ordem dos estágios. O corte de rede durou 47,76 s. A voltou à órbita de 78,150 × 83,331 km. B pousou a 0,820 m/s. A verificação do modo distante passou em 750 quadros. A verificação integral da pausa falhou por uma lacuna no registro do convidado isolado. Também faltou cobertura para comparar os deslocamentos de 80 ms. Não se deve contar este voo como aprovação dessas duas verificações.

A tentativa de corrigir a longitude estava limitada a 100 m e meio segundo de rotação no laboratório. O deslocamento foi de 137,23 m e o teste lateral falhou. A diferença entre os ângulos dos dois clientes foi de 0,012528° na mesma hora de jogo. O protótipo lateral permaneceu fora da versão principal.

## Voo 46 • pausa após uma segunda separação com o convidado atrasado

Uma travada de 835 ms ao passar de 25.015 m produziu 16 amostras futuras no primeiro segundo de separação. A maior antecipação foi de 169,6 ms. As distâncias iniciais entre raízes foram 3,2722 m e 3,3078 m. As peças mantiveram a ordem até a pausa, sem explosão. A primeira leitura já parada e o marcador de pausa receberam o mesmo horário de parede. O verificador agora separa as linhas pela ordem de emissão, registra a mudança de relógio nesse quadro e avalia a posição antes e depois com o mesmo limite de 15 m usado no restante do voo. Ele ainda rejeita qualquer recuo durante o voo livre, inversão na fronteira ou ausência do primeiro quadro parado.

O relógio do host voltou 0,221756 s na confirmação da pausa. As três medidas de distância variaram no máximo 7,181 m nesse passo. O servidor preservou os seis tanques e manteve a pausa. O corte durou 47,26 s e o host permaneceu parado 88,33 s. B assumiu de novo e pousou a 0,817 m/s. A órbita foi de 78,473 × 83,332 km. Passaram as verificações de retorno, voo propulsivo, réplica e posição distante, esta última com 880 quadros.

O maior passo vertical bruto do convidado foi 2,82 m. A diferença de deslocamento vertical ao liberar a física foi de 0,076 m. A comparação completa de 80 ms reprovou nos limites das raízes e dos centros calculados pelas peças. Também falhou a comparação lateral, com deslocamento de 44,24 m. A conferência adicional exigia que o estágio superior já estivesse carregado, mas o primeiro registro em que isso ocorreu foi a +0,08 s. O ensaio das órbitas não altera a base principal.

Os voos 45 e 46 produziram amostras futuras reais. Nenhum dos dois reproduziu uma antecipação de 500 ms. A duração da travada provocada não equivale à idade dos pacotes.

## Órbitas e posições de retorno

No voo 47, os dados dos dois estágios tinham a mesma época orbital. Uma rotação de 43,915 m no equador local explicou o desvio no retorno. A segunda nave corroborou a direção com cerca de 7 mm de resíduo leste. O ajuste realinhou a peça de referência do booster. O centro de massa calculado pelo KSP ainda ficou deslocado durante a carga. A comparação lateral reprovou. A de movimento vertical passou, com diferença de 0,075 m na volta da física. O booster pousou a 0,817 m/s e a órbita final foi de 79,078 × 83,336 km.

No voo 48, a correção de 38,929 m deixou um resíduo de 0,38 mm na posição da raiz. A posição visual das peças e o centro de massa são medições diferentes. A segunda amostra do estágio superior voltou a usar o centro antigo e a diferença chegou a 38,94 m. O verificador de movimento também reprovou. Durante a espera pelos primeiros pacotes, a extrapolação linear colocou o booster 2,49 m acima do previsto pelo arco balístico. No outro sentido, o estágio superior continuava acelerando. A raiz da réplica recuperou 1,21 m em um passo. O corte durou 47,04 s. B recebeu os seis tanques e pousou a 0,817 m/s, com A em órbita de 78,414 × 83,334 km. O teste geral de voo e a continuidade passaram. A simulação de velocidade zero ficou inconclusiva porque o receptor não observou os pacotes injetados. Houve três intervalos de mais de um segundo sem amostras de relógio do host. A cobertura alternativa `ut+near` exige a sequência numérica completa dos quadros da pausa, as duas identidades, o mesmo tempo simulado, geometria inalterada e amostras nas bordas. Com essa evidência, a pausa de 110,11 s foi confirmada por 18.386 quadros consecutivos e 536 leituras do relógio. Combustível, bateria e força são verificados nas leituras periódicas. A saída `ut-only` distingue os ensaios que dispensam a verificação adicional.

### Correções no cliente de ensaio

- Com o tempo parado, exija controle e atualização confirmados da nave selecionada, subida acima de 5 km, corpo em rotação, órbita coerente com o instante da pausa e outra nave próxima que confirme a fase. Gire posição e velocidade pelo mesmo ângulo. Confira a projeção da peça de referência e restaure os vetores anteriores se falhar. Uma nave muito inclinada pode ficar fora dos limites.
- Na réplica do outro estágio, só restaure o centro quando a mesma rotação explicar a discrepância. Exija confirmação inicial em até 0,25 s, a menos de 0,30 m em três dimensões. Enquanto ambas as naves continuam com a física suspensa, reavalie o mesmo par até 1,10 s. Preserve o limite tangencial. Admita uma diferença radial limitada pela duração da aceleração. Confira a sessão, a nave ativa e o controle a cada passo. Essa operação não move peças.
- Na falta de uma segunda velocidade, projete a curvatura da trajetória do booster somente se a variação de velocidade observada for compatível com a gravidade local. Exija subida acima de 100 m/s e mais de 5 km de altura. O cálculo só muda a posição da réplica. O estágio superior ligado e o pouso em descida precisam de tratamento próprio.

### Controle com rede ativa

O voo 49 usou a primeira compilação com os novos limites e com as [rotinas externas do Luna desativadas](../tools/luna/lab/README.md). O piloto gerou o sinal de corte. A ponte usada neste controle não tinha a opção `--disconnect`, portanto o tráfego continuou. É um ensaio de voo sem interrupção. No primeiro segundo após separar, a maior diferença nas medições de separação foi de 0,216 m. A primeira composição apareceu no convidado cerca de 723 ms depois em tempo de parede. A diferença de 2 ms no tempo simulado não mede a latência do jogador. O pouso foi a 0,443 m/s e a órbita atingiu 79,071 × 83,336 km. A réplica distante passou em 882 quadros.

### Voo 50 com queda em altitude

O simulador confirmou `disconnect=true`, atraso de 40 ± 10 ms por sentido e perda de 1% antes da conexão. O corte total começou 0,915 s após a posse do booster, a 27,02 km de altitude. Durou 47,62 s. A simulação isolada de B congelou após 1,07 s e a pausa do servidor apareceu em A após 1,75 s. A pausa durou 94,56 s em 459 leituras periódicas do host. A nova sessão de B recuperou os seis tanques e o controle antes da retomada. Foram duas mensagens com velocidade zero e 12 aplicações da projeção da posição em A.

| Medida na retomada | Voo 48 | Voo 50 |
| --- | ---: | ---: |
| Ajuste inicial de longitude em B, em metros | 38,929 | 8,145 |
| Maior diferença lateral entre as separações dos centros, em metros | 38,944 | 0,041 |
| Maior passo lateral de B entre medidas consecutivas, em metros | 38,926 | 0,018 |
| Maior variação da diferença vertical na janela inicial de até 80 ms, em metros | 2,578 | 0,323 |
| Maior passo vertical bruto de B até 1 s, em metros | 3,388 | 3,564 |
| Maior passo vertical bruto de B após 1 s e até 1,25 s, em metros | 2,819 | 2,798 |

O valor inicial de 11,51 m era um passo bruto após o primeiro segundo no voo 31. Essa medida inclui o afastamento real das naves e varia com a taxa de quadros. No voo 50, a diferença entre deslocamentos verticais de A e B foi de 0,0757 m entre +1,04 e +1,06 s. O maior desvio de altitude em 15 s foi de 6,94 m em A e 7,08 m em B. A análise dos voos 47, 48 e 50 sugere um passo de aproximadamente 20 ms de movimento relativo entre a aplicação da posição e a leitura feita após a física. É preciso medir antes e depois da integração no mesmo instante do jogo.

Passaram `check-step` contra o voo 37, `check-lateral` contra o 42, `check-emergency-return`, `check-replica --zero-speed` e a verificação básica das posições futuras. A antecipação de 0,9 ms foi insuficiente para o modo `--require-future`. O verificador de origem não aceita o recuo do relógio no início da pausa e o intervalo de medição começou mais cedo em B. A reprodução em voo de uma diferença inicial maior que 30 m segue pendente. O ensaio aritmético cobriu as 18 amostras problemáticas do voo 48. O intervalo em que a previsão de A se esgota antes da pausa do servidor também permanece em investigação.

O estágio superior atingiu órbita de 78,422 × 83,335 km. O booster freou a partir de 2.794,6 m do solo, pousou a 0,819 m/s e ficou de pé. O servidor salvou as 17 peças. O teste de posição distante passou em 890 quadros. Durante a subida ocorreram atrasos temporários do relógio em ambos os clientes, com diferença estimada de até 0,44 s entre as telas em uma das amostras. Os dois voltaram a acompanhar o servidor antes da frenagem. O laboratório estava no mesmo computador que executou as compilações. O resultado não equivale a um teste entre dois PCs.

O arquivo do booster pausado registra estágio 2 nos voos 47, 48 e 50. Na primeira leitura após o retorno aparece estágio 1, e esse índice também fica salvo no pouso. O controle sem queda do voo 49 termina em 2. A distribuição por peça ficou igual. Ainda é preciso separar uma renumeração do KSP de uma ativação indevida.

## Voos 96 e 99 com duas pontes locais

No 96, a pausa ocorreu após interromper a ligação 0,906 s depois de o convidado assumir o booster. A sonda de laboratório confundiu a atualização da réplica pelo piloto de cima com o controle da nave de baixo. O botão para assumir continuou disponível. A rodada foi interrompida com a pausa mantida. Na repetição, a sonda aceitou a atualização passiva após comprovar que o piloto de cima tinha o controle apenas do estágio superior, sem controle alheio do booster. O painel do jogo continuou exigindo as duas travas do novo piloto para confirmar a posse.

No 99, o convidado perdeu a ligação 0,904 s depois de assumir, a 27,034 km de altitude. A interrupção durou 60,20 s. O convidado voltou em outro processo, assumiu o booster e pousou a −0,819 m/s na vertical e 0,062 m/s na horizontal. A órbita do estágio superior foi de 78,845 × 83,334 km. As duas naves saíram com as 17 peças originais. Quatro baterias conferiram nos arquivos e na primeira sincronização offline.

**A medição de posição reprovou.** A [comparação dos passos](../tools/luna/check-near.mjs) encontrou 748 dos 750 instantes comuns após a volta da física do universo. Nos dois primeiros a réplica do superior ainda não estava carregada em C2. O relógio dos dois processos foi comparado pelo tempo do jogo. As medidas seguintes são parciais.

- Na passagem de +1,04 a +1,06 s, o afastamento vertical das peças de referência cresceu 1,345 m em B e 1,351 m em C2. A diferença foi de 6,1 mm. Nos centros de massa armazenados pelo KSP, as mudanças foram 1,337 m e 7,383 m. A diferença de 6,046 m aponta para a fase de atualização desses centros ao liberar a física. Não é possível afirmar que o salto de 11,51 m desapareceu. O voo 50 mediu outra fase e usou uma ponte, enquanto o 99 usou duas.
- A +3,08 s, o centro da réplica do booster em B ficou 45,41 m abaixo do centro observado pelo piloto. A diferença física entre as peças de referência atingiu 47,70 m. A previsão encontrou o teto de 1,5 s com uma leitura de até 1,66 s. O movimento de cerca de 284 m/s por 0,16 s explica 45,44 m. As duas pontes e os clientes sofreram atrasos de centenas de milissegundos. A causa desses atrasos ainda não foi isolada. Aumentar indiscriminadamente o teto poderia introduzir outro salto quando uma nova posição chegar.
- O primeiro cliente do convidado manteve disponível o desacoplador gasto. A confirmação da nave de baixo chegou antes de uma atualização intermediária da contagem de partes do superior. A confirmação definitiva veio 136 ms depois. A atualização intermediária apagava a prova da separação. O servidor e C2 já tinham a peça correta.

A correção posterior aceita no máximo uma atualização intermediária com o motivo exato, verifica sua origem, a ordem e o conjunto de peças e continua exigindo ambas as confirmações originais. O código anterior reproduziu o defeito no teste. A revisão passou nas 588 verificações de origem e desacoplamento. O [voo 117](p2-transferencia.md) confirmou a mesma ordem em jogo e manteve o desacoplador bloqueado. O teste não aciona o desacoplador para provar que ele foi gasto.

## Como reproduzir

- Para a queda prolongada, inicie a ponte com `node tools/luna/guest-link.mjs --disconnect` em uma pasta nova de ensaio, usando o caminho completo para o script. Confirme o evento `ready` e `disconnect=true` antes de iniciar os clientes. Confirme os eventos de início e fim da interrupção e o retorno do convidado. O arquivo de corte por si só não prova perda de conexão.
- Aplique a [sonda lateral](../tools/luna/lab/Lateral.inc) somente no piloto descartável. Chame `LateralSetup(h)` junto à sonda de passo e `LateralNear(a,b,ut)` depois de medir as raízes no método `Near`. Confira `LATREADY` sem `LATFAIL`. A medição tem duração máxima de 1,20 s após a liberação da pausa.
- Execute `node tools/luna/check-future.mjs A B playerA playerB` com os registros da primeira conexão. Acrescente `--require-future` antes dos caminhos para exigir uma amostra futura corrigida com projeção superior a 5 m. A opção `--require-future=0.5` exige pelo menos meio segundo de antecipação. A verificação básica aprova os controles 40 e 42 e reprova o 44. O voo 45 passa a verificação de amostra futura e falha na de meio segundo.
- Use `node tools/luna/check-lateral.mjs A42 B42 A B` com a segunda sessão de cada convidado. A comparação usa a posição das peças de referência e dos centros nos dois clientes. Informar só dois registros produz um diagnóstico individual, sem comparar nem aprovar a correção.
- Use também [as verificações de retomada e pouso](p2-queda-dupla.md). Os resultados de integridade, pausa, movimento e pouso são independentes.
