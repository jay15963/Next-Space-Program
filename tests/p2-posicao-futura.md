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

## Como reproduzir

- Aplique a [sonda lateral](../tools/luna/lab/Lateral.inc) somente no piloto descartável. Chame `LateralSetup(h)` junto à sonda de passo e `LateralNear(a,b,ut)` depois de medir as raízes no método `Near`. Confira `LATREADY` sem `LATFAIL`. A medição tem duração máxima de 1,20 s após a liberação da pausa.
- Execute `node tools/luna/check-future.mjs A B playerA playerB` com os registros da primeira conexão. Acrescente `--require-future` antes dos caminhos para exigir uma amostra futura corrigida com projeção superior a 5 m. A opção `--require-future=0.5` exige pelo menos meio segundo de antecipação. A verificação básica aprova os controles 40 e 42 e reprova o 44. O voo 45 passa a verificação de amostra futura e falha na de meio segundo.
- Use `node tools/luna/check-lateral.mjs A42 B42 A B` com a segunda sessão de cada convidado. A comparação usa a posição das peças de referência e dos centros nos dois clientes. Informar só dois registros produz um diagnóstico individual, sem comparar nem aprovar a correção.
- Use também [as verificações de retomada e pouso](p2-queda-dupla.md). Os resultados de integridade, pausa, movimento e pouso são independentes.
