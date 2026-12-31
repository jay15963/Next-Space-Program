# Volta do piloto durante a frenagem

T02, T03, T11 e T12. Duas cópias do KSP Retooled no mesmo computador, servidor local separado e usuários fictícios. As duas pontes simulam 30 a 50 ms por sentido e probabilidade de descarte de 1%. O atraso efetivo também inclui o tempo que o computador leva para atender o processo. A carga do PC pode afetar as duas cópias ao mesmo tempo. O roteiro usa controle automatizado de voo com peças originais e pouso propulsivo.

## Por que o primeiro voo falhou

No ensaio 80, B executou um comando de lançamento. A ativação no quadro 8413 ligou o motor. Outra ativação, 907,7 ms depois, no quadro 8556, disparou o desacoplador a 87,39 m de altitude. Não havia segundo comando do piloto. Houve explosões na réplica de C após a separação prematura. Não houve corte de rede na frenagem e o teste foi reprovado.

A validade do teclado era de 450 ms. A ponte B atrasou até 648 ms e o número de pilotos passou de dois a zero e voltou a dois. Os registros do voo 80 não têm a máscara da resposta. O teste isolado reproduziu o segundo acionamento com o mesmo intervalo de 907,7 ms, tanto por uma tecla antiga recebida com o relógio parado quanto por uma resposta recente com a tecla ainda mantida. O código anterior falhou em sete dos primeiros onze cenários.

Na volta do teclado, o cliente espera observar uma soltura antes de aceitar outra ação pontual. O servidor acompanha a expiração separadamente para cada jogador, inclusive com três participantes. Uma amostra antiga não rearma o estágio. O voo 84 usou a primeira revisão. Os ensaios seguintes mostraram que uma soltura já recebida no mesmo quadro podia se perder, inclusive nos freios e no SAS. A revisão posterior passou nos 30 casos do receptor e nas verificações da contribuição por jogador.

## Ensaio 84

| Evento | Observação |
| --- | --- |
| Lançamento e separação | Dois comandos, duas ativações, após 154,8 e 154,1 ms. Pedido de separação a 25.303,8 m. |
| Entrega | C assumiu 12 peças 3,58 s após a identificação do estágio de 5 peças em B. |
| Desacoplador | O dono desativou o módulo no fim do quadro. Foram 127 leituras em 0,8 s. O pacote do filho confirmou a desativação. Menu e via de estágio continuaram desativados em 294 leituras de C e 158 de C2. |
| Frenagem | Corte a 323,613 m do terreno, com velocidade vertical de −101,807 m/s e 103,379 kN. |
| Pausa | C parou em 0,840 s. B recebeu a pausa em 1,739 s. Foram 520 registros de B na mesma UT de 288,307594 s, durante 105,07 s entre a primeira e a última leitura. |
| Retorno | Corte total de 60,261 s. O processo anterior de C saiu após o timeout. C2 entrou com o mesmo nome e outra sessão. As duas travas voltaram para C2. B retomou após as duas confirmações. |
| Pouso | Contato a −0,823 m/s na vertical e 0,060 m/s na horizontal. O booster permaneceu em pé por 45 s de observação. B ficou em órbita de 78,330 × 83,332 km. |
| Gravação | Os arquivos do servidor conservaram 12 + 5 peças, ambos com estágio 1. |

A última amostra do servidor, de 60 ms antes do corte, estava a 329,741 m do terreno. A diferença de 6,128 m até a leitura do corte corresponde à descida nesse intervalo. Frente à trajetória interpolada no instante da amostra, o ponto recuperado diferiu cerca de 6,9 cm na vertical e 0,7 mm no plano horizontal. Essa medição não repete a geometria das naves ainda próximas no [caso dos 11,51 m](p2-posicao-futura.md).

Após a retomada o KSP precisou de 1,04 s de simulação para liberar a física. Duas leituras na mesma UT de 289,347594 s mostraram a transição para física ativa, sem movimento e sem força. No primeiro avanço de 20 ms, houve 102,955 kN, queda de 2,046 m e consumo de 0,074571 unidade de combustível líquido. A bateria caiu de 1.015 para 1.014,94684 durante o preparo após a liberação da pausa e voltou a 1.015 com o empuxo.

**A missão foi concluída, com reprovação na auditoria completa.** Durante a subida, os dois clientes fizeram ajustes bruscos no tempo universal de 3,549 s e 3,611 s. A maior divergência observada em pares a menos de 10 ms foi de 2,548 s. Há duas lacunas de 1,000 e 1,107 s na telemetria de C. Duas confirmações de controle tinham os mesmos seis reservatórios e a mesma sequência. O registro anterior não separava gravação e conferência. A diferença de energia entre a última amostra observada e o arquivo persistido foi de +0,073 em B e +0,119 em C2. Os instantes eram distintos.

A revisão seguinte registra separadamente a aplicação dos recursos e a confirmação. O servidor registra o saldo aceito por bateria na saída. A correção gradual de tempo preserva a física local a 1×. Em 29 testes simulados, defasagens como as do voo 84 convergiram para menos de 25 ms em até 20 s com plena capacidade de simulação. Atrasos prolongados ainda podem crescer se a física sustentar apenas 5/6 do ritmo solicitado ou menos.

## Ensaio 87

A repetição usou a revisão posterior do teclado, o ajuste de tempo gradual e os recibos por bateria. Não houve salto do relógio nem lacuna de um segundo na telemetria de subida. A maior lacuna foi de 0,2105 s. A condição de atraso superior a 3,5 s não reapareceu. A eficácia da correção nessa situação continua demonstrada apenas em simulação.

- O pedido de separação ocorreu a 25.303,2 m de altitude. C assumiu o booster em 3,79 s. Os 17 identificadores de voo foram conservados em duas naves. O desacoplador ficou inativo nas 294 leituras durante o controle original e nas 148 após a volta.
- A ponte de C interrompeu os dois sentidos por 60,216 s. No corte o piloto estava a 323,384 m do solo com 103,388 kN de empuxo. A simulação local congelou em 0,901 s. O aviso chegou a B após 1,901 s. Foram 501 registros na UT de 281,808290 s durante 101,13 s entre o primeiro e o último.
- O arquivo periódico ainda indicava altitude de 1.188,056 m. A sessão nova usou a amostra de emergência de 396,315 m de altitude, a 331,565 m do terreno. Essa leitura veio de 80 ms antes do corte. Na comparação com a trajetória interpolada no instante salvo, a diferença foi de 5,25 cm na vertical e 0,53 mm na horizontal. Na preparação do voo a posição vertical variou até 17,67 cm.
- Acompanhamos uma única gravação e duas conferências dos seis reservatórios. Na retomada, a transição para física ativa levou 1,04 s. O primeiro passo seguinte produziu 103,0065 kN e consumiu 0,074604 unidade de combustível líquido. Não houve novo acionamento do desacoplador.
- C2 tocou o solo a −0,822 m/s na vertical e 0,060 m/s na horizontal. O servidor conservou o pouso e a órbita de 78,789 × 83,334 km. Foram 42,88 s de estabilidade observada em solo.
- A diferença estimada entre os relógios no toque foi 2,8 ms por interpolação, com intervalo entre amostras de 207 ms. O maior desvio estimado durante a descida após a pausa foi 216 ms. Houve 292 comparações e 10 leituras sem par.

**A auditoria registrou a missão completa e reprovou a persistência de carga elétrica.** As saídas voluntárias tiveram recibos na mesma UT de 339,2882904 s. Os dados anteriores por bateria permitem estimar a idade relativa da gravação. Cada rotina de atualização do Luna tem seu próprio intervalo. O campo `lastUT` da nave não comprova a data da leitura elétrica.

| Nave | Carga aceita pelo servidor | Carga no arquivo | Diferença | Atraso estimado |
| --- | ---: | ---: | ---: | ---: |
| Estágio superior | 1.003,068605 | 1.003,178613 | +0,110008 | 2,20 s |
| Booster | 1.012,843001 | 1.012,940001 | +0,097000 | 1,94 s |

O combustível líquido gravado coincidiu com o valor dos recibos. Os arquivos de nave tinham cinco e doze peças, sem troca de estágio na reconexão. O universo parou após a saída dos dois pilotos. As cópias de laboratório foram restauradas em todas as rodadas.

## Ensaio 95

O objetivo foi conferir a saída voluntária do piloto logo após um resgate bem-sucedido. Foram usados dois processos do KSP Retooled e um servidor de laboratório na mesma máquina. Mantivemos o cliente do voo 87. Alteramos a ordem das gravações de naves no servidor e a confirmação dos saldos no plugin de tempo. O perfil é opcional e restrito ao laboratório.

- B iniciou o voo. A separação ocorreu a 25.363 m. C assumiu o veículo de 12 peças em cerca de 3,9 s. B manteve cinco peças e atingiu órbita de 78,906 × 83,334 km.
- C perdeu os dois sentidos da conexão por 60,21 s, a 324,136 m do terreno, com 103,371 kN e velocidade vertical de −101,892 m/s. A primeira observação de congelamento no convidado veio 0,76 s após a interrupção. A primeira pausa observada em B veio após 1,70 s. Houve 491 registros de B no mesmo tempo universal e cerca de 99 s até o comando de retomada.
- A amostra de emergência de 100 ms antes do corte apontava altitude de 399,127 m e distância de 334,391 m ao solo. A diferença vertical frente à trajetória interpolada no mesmo instante foi 5,30 cm. O arquivo periódico estava a 418,001 m de altitude. A reconexão recuperou os seis reservatórios uma vez e confirmou a mesma sequência duas vezes.
- O controle voltou à nova sessão do convidado. Ele pousou a −0,817 m/s na vertical e 0,060 m/s na horizontal. Houve 42,88 s de estabilidade observada. A diferença de relógios estimada no contato foi de 3,44 ms entre leituras espaçadas de 200 ms. Na descida o maior desvio estimado foi de 206 ms.

**A gravação foi aprovada. A confirmação da primeira queima ficou incompleta.** A física voltou após 1,04 s. A leitura de empuxo seguinte veio 60 ms depois, com 102,958 kN e consumo de 0,223699 unidade de combustível líquido. Faltaram leituras a 20 e 40 ms. O teste exige a primeira a 20 ms e compara a altitude com um passo de movimento. O resíduo de 1,97 cm calculado para a janela de três passos não permite comprovar a dinâmica no primeiro. O verificador preservou as duas reprovações e o código 1.

| Nave | Recibo de saída | Disco | Primeira sincronização após recarga |
| --- | ---: | ---: | ---: |
| Superior | 1.003,082117 | 1.003,082117 | 1.003,082117 |
| Booster | 1.012,845001 | 1.012,845001 | 1.012,845001 |

O [teste de leitura](../tools/luna/time/ExitChecks/Test-Readback.ps1) abriu uma cópia dos arquivos em outro processo, carregou as duas naves e pediu os dados como uma conexão sem IDs conhecidos. O leitor do Luna montou as primeiras mensagens de sincronização. Houve igualdade exata de quantidade e capacidade das quatro baterias antes de arredondar para a tabela, com os mesmos 17 identificadores de peças. No controle negativo do voo 87 as quatro diferenças foram detectadas no disco e na resposta. É uma verificação offline do protocolo. Ainda falta validar o reingresso de um cliente Unity após a saída dos dois jogadores e a retomada por um participante que já tenha cópia local.

### Como o servidor preservou os saldos

A [transformação do servidor](../tools/luna/lab/Add-OrderedWriters.ps1) verifica a versão da bancada e executa os dez escritores de naves em ordem de admissão. Usa a mesma trava para alterações, sincronização e backup. O [plugin](../tools/luna/time/ExitStore.cs) verifica a conexão, a sessão, a revisão, o foco, a idade da leitura e as instâncias da nave e das duas travas de controle e atualização. A espera pelo backup ocorre fora da trava do relógio. O envio de uma amostra de emergência não ativa a publicação de saída.

A [cópia de saída](../tools/luna/time/ExitImage.cs) só altera cargas em baterias existentes. Exige coincidência exata de todos os outros recursos suportados, capacidades e identificadores. Se a verificação falhar, preserva a versão existente e registra a recusa. A substituição em memória ocorre antes do backup normal. Uma falha de energia antes desse backup ainda pode perder dados. A guarda bloqueia a sessão encerrada e deixa livre uma futura acoplagem com a nave passiva. Uma sessão distinta com uma réplica antiga ainda exige controle de versão no protocolo. O custo do bloqueio com grande quantidade de naves não foi medido.

Para reproduzir, use uma cópia nova do servidor de laboratório com o hash de entrada verificado, Mono.Cecil 0.11.5 e o runtime de laboratório. Aplique a transformação antes de montar o plugin com a opção `-OrderedExit`. Os ensaios automatizados incluem os [escritores](../tools/luna/lab/Test-OrderedWriters.ps1), a [autorização](../tools/luna/time/Test-ExitStore.ps1) com e sem `-Ordered`, e a [comparação de inventário](../tools/luna/time/ExitChecks/Test-ExitImage.ps1). Não importar DLLs, imagens ou registros de voo para o repositório.

## Ensaio 98

**A auditoria de retorno e pouso passou.** O mesmo cliente e servidor do ensaio 95 receberam uma sonda de laboratório com leituras depois de cada integração física. A sonda registrou o instante da observação, a posição da peça de referência, o corpo rígido, os recursos e as propriedades de voo expostas pelo KSP. Usamos duas cópias locais do KSP Retooled em um computador. A rede continuou simulada.

| Etapa | Evidência |
| --- | --- |
| Separação | A 25,37 km de altitude. Piloto do booster definido em 3,94 s. O desacoplador ficou desativado nas 294 leituras de C e nas 149 de C2. |
| Corte de comunicação | A 324,262 m do terreno, descendo a 101,912 m/s, com empuxo de 103,369 kN. A ponte ficou isolada por 60,207 s. |
| Emergência | Congelamento local em 0,788 s e aviso no outro cliente em 1,793 s. Foram observados 492 registros de pausa do host. Decorreram 99,44 s até o pedido de retomada. |
| Recuperação | C2 voltou com outra sessão. O ponto de emergência veio de 60 ms antes do corte. A diferença de altitude em relação à trajetória interpolada no mesmo instante foi de 9,19 cm, com 220 ms entre as observações usadas. |
| Motor | O KSP liberou a física em 1,04 s. No avanço seguinte de 20 ms houve 103,0305 kN e consumo de 0,074624 de combustível líquido e 0,091207 de oxidante. |
| Pouso | Contato a −0,818 m/s na vertical e 0,062 m/s na horizontal. O foguete ficou em pé por 42,82 s de observação. O estágio superior permaneceu em órbita de 78,824 × 83,334 km. |
| Saída | Conjuntos exatos de 12 e 5 peças, quatro baterias com capacidade e quantidade iguais aos respectivos recibos nos arquivos e na primeira resposta offline após a recarga. |

### Por que a altitude parecia atrasada

O verificador anterior reprovou a primeira altitude do voo 98. Em um único quadro de renderização ocorreram três passos de física. No primeiro deles o campo de altitude continuava em 395,32461 m. A peça de referência e seu corpo rígido já tinham descido para 393,27651 m. A próxima atualização das propriedades de voo mostrou essa mesma altura e a velocidade vertical de −102,40576 m/s. Misturar as duas fases introduzia um erro aparente de 2,058 m.

O [verificador de movimento](../tools/luna/unpack-motion.mjs) exige os 15 passos de 20 ms, liga cada leitura à nave, ao piloto e à sessão e mantém o empuxo e o consumo em sua observação original. Confere as duas posições físicas e a publicação da altitude na leitura seguinte. O último passo exige uma observação renderizada no mesmo instante. São necessárias as mesmas quantidades de recursos e comandos nas duas fases de uma mesma data. Um trecho incompleto reprova sem recorrer à medida anterior.

No voo 98 houve 12 passos com confirmação renderizada, incluindo o último. O maior resíduo entre deslocamento e velocidade foi 0,0326 mm, abaixo do limite de 2 mm. O primeiro foi 0,0184 mm. Esses números medem a coerência interna da trajetória de C2. A diferença entre telas é outra medição.

O [verificador de relógios](../tools/luna/check-clock-pair.mjs) registrou duas esperas locais breves em B durante a subida. O pico interpolado observado foi de 1,44 s. A diferença na separação ficou abaixo de um passo de física, também pelos eventos do teclado. Houve intervalos excluídos por avanços acima da faixa nominal dos quadros. Faltou cobertura para afirmar que o pico observado foi o máximo absoluto. Os processos sofreram atrasos simultâneos inclusive fora dos horários de backup. A causa ainda precisa ser medida. Nenhum ajuste abrupto de tempo em voo apareceu no registro do KSP.

## Como conferir

Rode o [verificador](../tools/luna/check-return.mjs) com a pasta de rede arquivada de uma rodada. Os registros de clientes, voos e capturas permanecem fora do repositório.

```powershell
node --test tools/luna/tests/check-return.test.mjs tools/luna/tests/spent-audit.test.mjs
node tools/luna/check-return.mjs --round $network --through final
```

O código 1 indica falha ou evidência insuficiente. O código 2 indica missão observada com ressalva impeditiva. Para aprovação final, exija saída 0 com `complete` e `approved` verdadeiros. Os modos intermediários servem ao acompanhamento do voo. Resultados esperados nos arquivos preservados de 80, 84, 87, 95 e 98 são respectivamente 1, 1, 2, 1 e 0. As correções futuras devem ser ensaiadas em rodadas novas. Não ajustar arquivos arquivados para fazê-los passar.

Faltam a confirmação em jogo após outro ingresso e reinício do servidor, um ensaio em dois computadores e a integração posterior dos sistemas de campanha. Este voo não mede colônias, suporte à vida, rotas ou compatibilidade com o Homestead Lite.
