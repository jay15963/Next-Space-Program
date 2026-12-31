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

## Como conferir

Rode o [verificador](../tools/luna/check-return.mjs) com a pasta de rede arquivada de uma rodada. Os registros de clientes, voos e capturas permanecem fora do repositório.

```powershell
node --test tools/luna/tests/check-return.test.mjs tools/luna/tests/spent-audit.test.mjs
node tools/luna/check-return.mjs --round $network --through final
```

O código 1 indica falha ou evidência insuficiente. O código 2 indica missão observada com ressalva impeditiva. Para aprovação final, exija saída 0 com `complete` e `approved` verdadeiros. Os modos intermediários servem ao acompanhamento do voo. Resultados esperados nos arquivos preservados de 80, 84 e 87 são respectivamente 1, 1 e 2. As correções futuras devem ser ensaiadas em rodadas novas. Não ajustar arquivos arquivados para fazê-los passar.

Faltam a confirmação após outro ingresso e reinício do servidor, um ensaio em dois computadores e a integração posterior dos sistemas de campanha. Este voo não mede colônias, suporte à vida, rotas ou compatibilidade com o Homestead Lite.
