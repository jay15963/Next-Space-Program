# P2 • Fronteira orbital e queda de conexão

**T02 e T12 parciais.** Ensaios com KSP Retooled 1.13.0.11134, Luna 0.29.2, sondas sem tripulação e perfis fictícios. O controle foi uma terceira cópia descartável do Retooled sem o Luna. Os ensaios seguintes usaram até três processos de jogo no mesmo PC por loopback e um processo separado para o host. As cópias não incluem o Homestead Lite completo. Foram mantidas as alterações de isolamento do [laboratório de tempo](p2-tempo.md).

## T02 • Reprodução e correção

Usamos a mesma sonda de seis peças e o escape lento do ensaio anterior. Semieixo de 0,8 do raio da esfera de influência de Kerbin, excentricidade 0,45, primeiro trecho em aceleração e transição em 1×. Critério de sucesso de uma saída contínua, uma única troca de corpo em cada cliente, com a nave no Sol. Cada medição abaixo usa o evento de mudança de corpo em segundos de tempo universal.

| Configuração | Resultado |
|---|---|
| Retooled sem Luna | Kerbin → Sol em 1171,112810, Sol → Kerbin em 1172,132810 e nova saída em 1173,152810 |
| Correção física apenas | O piloto saiu uma vez. Os dois observadores ainda viram um retorno em aproximadamente um segundo |
| Correção física e de posições de rede | Uma saída no piloto em 196,500351 e uma em cada observador em 196,499350 |
| Repetição com atualização de recursos | Um evento no piloto em 198,253985 e um em cada observador em 198,259894 e 198,259895 |

O desvio observado na passagem é compatível com a projeção de um passo físico da velocidade de Kerbin. Esse mecanismo é uma hipótese sustentada pelas medições. No piloto, o código conserva o referencial do corpo pai só se a nave ainda se afasta e a penetração aparente coincide com esse desvio logo após a saída. O transmissor adia elementos inconsistentes nessa janela. O receptor descarta uma previsão já vencida e evita interpolar posições expressas em corpos diferentes. O KSP continua emitindo as transições e os alarmes. Aproximações legítimas, cruzamentos tangenciais, SOIs de luas e outros planetas ainda precisam de voos de controle.

## T12 • Pausa e recuperação

- Saída normal. Um cliente encerrou pelo fluxo de saída do jogo e o servidor manteve os dois demais em 1×. A saída do último continuou acionando a pausa de universo vazio.
- Queda simulada. Um processo convidado foi encerrado sem despedida. Uma sonda de outro participante em queima a 3,5% ficou em UT 242,342115 durante mais de 20 s, com 17,72777416 de combustível e 209,590800 de carga elétrica nas amostras. O consumo recomeçou após a retomada. O primeiro ensaio gerou avisos sobrepostos durante o congelamento. O host passou a identificar o primeiro jogador atrasado e a ignorar novos atrasos de atualização durante uma emergência já aberta. Desconexões confirmadas ainda contam.
- Reconexão. A e B registraram UT 232,995416 e escala física zero depois da volta de B. B conseguiu retomar a partida no mesmo instante. Uma sessão nova sozinha não desfaz a pausa.
- Transferência. Simulamos a queda do piloto durante outra queima. O terceiro participante escolheu assumir a nave a partir do centro espacial. O host confirmou a posse da mesma nave por identificador. A hora permaneceu em 229,858680 até a ordem de retomada. O acelerador estava zerado após assumir. A tela foi conferida em captura interna. O ensaio acionou os caminhos dos botões por instrumento local.
- Antes de encurtar o intervalo, a última amostra do piloto tinha 17,19938300 de combustível e a primeira do sucessor tinha 17,22186773. Na repetição, foram 17,75788764 e 17,75828915. A diferença de 0,00040151 é compatível com um passo da queima observada. A energia das duas amostras coincidiu em 209,602800. A medição não comprova conservação exata entre computadores. O servidor do Luna ainda limita a atualização do arquivo de recursos para novos clientes.
- Carga lenta. Uma espera intencional de 3,3 s ao entrar em voo causou uma pausa indevida no primeiro teste. Após anunciar a troca de cena ao servidor e diferenciar as tolerâncias em voo e fora dele, repetimos a espera e os três jogadores continuaram sem alerta. Houve uma saída de Kerbin por cliente em UT 197,720696, 197,737398 e 197,737392. A dispersão de UT foi inferior a 0,017 s, mas as notificações chegaram em quadros separados por até 2,84 s de tempo real no mesmo computador.
- Repetição após o ajuste de carga. Interrompemos o piloto com 0,7 kN de empuxo. Os dois clientes restantes estacionaram na mesma UT 229,487894. O transporte do Luna levou cerca de 30 s para liberar o controle após a queda. O terceiro jogador recebeu o controle com o tempo ainda parado, retomou em 1× e encontrou a mesma sonda com acelerador zerado. A última amostra do piloto e a primeira do sucessor registraram 17,91487924 de combustível. A carga elétrica passou de 209,755200 para 209,754800. A pausa não retrocede o intervalo entre a perda de contato e a detecção.

## T02 • Voo atmosférico

- A sonda em atmosfera voou em Kerbin a cerca de 46 km. Outro cliente controlava uma nave fora da atmosfera. Na versão inicial, os três jogos aceitaram 4×, mas o pedido orbital de 5× foi aceito durante cerca de 62 ms reais pelo host antes de o jogo atmosférico devolver 1×. Esse intervalo seria particularmente perigoso em taxas altas.
- Agora cada piloto anuncia quando a nave ativa está em voo abaixo do limite atmosférico do seu planeta. O host usa o último informe válido de cada sessão e rejeita qualquer pedido acima de 4× enquanto um deles estiver nessa situação. Mantém a velocidade atual se já for segura. Se alguém entrar na atmosfera durante aceleração orbital, o host volta a 1× ao receber o aviso. O limite do KSP em cada nave pode ser menor. A regra não afeta uma nave pousada, na água ou antes do lançamento.
- Na repetição, com a sonda a 46,4 km e a outra em órbita de Kerbin a 120 km, o servidor manteve 1× tanto no pedido de 5× da órbita quanto no pedido de 1.000× do centro espacial. Os três clientes atingiram 4× por solicitação da nave em órbita. O piloto na atmosfera voltou a 1× e todos acompanharam. Depois de reposicionar a sonda em órbita pelo instrumento local, os três aceitaram 5×. Entrada atmosférica natural durante aceleração é um teste pendente. O teste de relógio simulou a chegada desse aviso em 100× e a interrupção em 1×.
- O veto depende da chegada do informe. Não elimina o atraso entre o cruzamento da fronteira e o processamento da mensagem no host. O cliente que pede a aceleração também pode indicar uma nova taxa local antes da confirmação.

## Regressão na versão com limite atmosférico

Os três clientes registraram uma única saída de Kerbin, em UT 242,184780, 242,195436 e 242,197676. Na queda seguinte, a última amostra do piloto indicava UT 258,4954, empuxo de 0,7 kN e 17,95864416 de combustível. Os dois participantes restantes pararam em UT 260,541388 e escala física zero. O servidor liberou o controle da nave cerca de 30 s após a perda da conexão. O terceiro participante assumiu a mesma sonda com o jogo pausado. A retomada ocorreu em 1× a partir da hora congelada. A primeira leitura no novo piloto mostrou o acelerador zerado, 17,95904567 de combustível e a mesma carga elétrica de 205,221202. A diferença de combustível foi de 0,00040151 a mais no sucessor.

Ainda faltam duas máquinas com latência de rede, naves tripuladas, quedas simultâneas, desconexão do próprio host e validação com suporte à vida, colônias e logística da Lite. O controle físico de uma nave por vários jogadores ao mesmo tempo pertence a T03. A transferência após a queda só testa um piloto por vez.
