# T11 · Posição dos dois estágios na troca de piloto

## Cenário

Em 30 de dezembro de 2026, repetimos o [voo da plataforma até a órbita e o pouso](p2-pouso.md) no Retooled com o Luna 0.29.2. Usamos a mesma configuração de 17 peças, pilotos automáticos a 1× e um universo descartável por lançamento. O primeiro piloto comandou a nave superior. O segundo entrou na plataforma como copiloto e depois assumiu o booster. Os dois clientes e o servidor rodaram no mesmo computador, sem o FMRS, a Lite completa ou a rede externa.

## Causas e mudanças

O Luna guarda atualizações para suavizar o movimento. Mesmo na rede local, a margem mínima é de 250 ms. Durante a subida, o piloto calculava a própria nave na data corrente do jogo e via o outro veículo numa posição passada. Com velocidade vertical de aproximadamente 340 m/s e 0,28 s de atraso, cada réplica podia ficar cerca de 95 m abaixo da posição corrente. Como cada jogador via um veículo diferente atrasado, a discrepância de distância podia chegar a quase 190 m.

1. O [ajuste de posição](../tools/luna/time/SurfaceReplica.cs) projeta as coordenadas interpoladas da réplica até o instante local usando a velocidade superficial enviada no referencial do corpo. Calcula a posição de novo a cada passo, sem acumular o deslocamento anterior. A idade vem do tempo de jogo das duas amostras e do peso da interpolação. A fila de mensagens, a física do piloto, os comandos e os pacotes não mudam.
2. A primeira correção parava de projetar na troca de câmera, enquanto a fila ainda aplicava coordenadas antigas. Ambas as telas concordavam depois da troca, mas a distância passou de cerca de 8 m para 106 m antes da partida do Terrier. Trocar o critério de foco pela confirmação de controle ou atualização foi insuficiente. O segundo teste repetiu o salto e foi interrompido após os veículos saírem do alcance de carregamento mútuo.
3. A troca pode enviar uma ordem de 1×, mesmo com o jogo já nessa velocidade. O indicador geral de aceleração do relógio também fica ativo durante a espera pela confirmação. O ajuste de posição passou a verificar pausa, taxa confirmada, taxa atual e taxa solicitada. O restante do relógio continua inalterado.
4. A projeção vale para réplicas em voo atmosférico carregadas, com física ativa, mesmo corpo e tempo compartilhado a 1×. O [cálculo da antecipação](../tools/luna/time/SurfaceLead.cs) limita o deslocamento a meio segundo e a metade da folga além de três metros do terreno. A réplica mantém a elevação do terreno estimada na última amostra ao atualizar a altura. Há proteções para pouso, contato com água, transição de corpo, pausa, aceleração do tempo e intervalos inválidos.

## Como comparar as leituras

Usamos a distância entre os centros de massa em cada cliente. A [comparação](../tools/luna/check-range.mjs) escolhe os instantes de A e interpola a distância de B entre as duas amostras que cercam aquele mesmo tempo universal. Ela ignora intervalos maiores que 0,45 s e evita misturar veículos ou estados de carregamento diferentes. Calcula o valor absoluto da diferença em metros. O percentil 95 usa o posto mais próximo por excesso.

- **Antes da troca** vai da separação até a confirmação do piloto B.
- **Primeiros 3 s** começam com a confirmação do controle de B.
- **0,5 a 3 s** isola a fase logo após a troca para comparar com o atraso que persistia na versão original.
- **Primeiros 35 s** consideram apenas amostras com as duas naves carregadas nos dois clientes.
- **Fora de alcance** abrange as amostras com a outra nave descarregada, até 60 s após a confirmação.
- **Maior salto por tela** mede a maior variação de distância entre amostras consecutivas do próprio cliente, de 1 s antes a 0,45 s depois da confirmação. Nesta trajetória o acelerador ainda estava zerado e os dois estágios tinham velocidades quase iguais. Esta medida inclui o movimento real do foguete e não é um indicador universal de erro.

O teste não usa uma terceira simulação como referência física. A concordância entre telas e a continuidade do movimento são verificações complementares. A resolução das distâncias registradas é 0,1 m, com cerca de 0,2 s entre amostras. Um evento mais curto pode passar despercebido.

Para esta trajetória a 1×, o modo `--verify` exige pelo menos dez pares nos primeiros 3 s e 120 nos primeiros 35 s, diferença máxima inferior a 5 m nos primeiros 3 s, percentil 95 inferior a 5 m nos primeiros 35 s e salto inferior a 3 m em cada tela na fase sem empuxo. Definimos esses critérios de regressão antes do primeiro voo da revisão final. Eles distinguem as duas falhas anteriores, sem certificar precisão de acoplagem. O modo de inspeção sem essa opção apenas exibe as medidas.

## Resultado de posição

Diferenças absolutas em metros, arredondadas. A versão original é a terceira tentativa do primeiro ensaio de pouso, preservada em `6f77e7f`. Todos os testes usaram o mesmo arquivo de veículo.

| Versão | Máximo nos primeiros 3 s | Mediana nos primeiros 35 s | Percentil 95 em 35 s | Maior salto em A | Maior salto em B |
|---|---:|---:|---:|---:|---:|
| Original | 188,46 | 199,51 | 225,49 | 136,4 | 0,6 |
| Projeção da posição | 0,80 | 0,43 | 0,74 | 97,4 | 98,0 |
| Projeção até a confirmação de controle | 0,80 | 0,19 | 0,27 | 95,9 | 96,6 |
| Revisão final, primeiro voo | 0,80 | 0,11 | 0,25 | 0,5 | 0,0 |
| Revisão final, último voo | 0,80 | 0,10 | 0,17 | 0,5 | 0,0 |

No primeiro voo da revisão final, 182 pares nos primeiros 35 s tiveram diferença máxima de 0,80 m. Na janela de 0,5 a 3 s, a mediana caiu de 187,69 m para menos de 0,1 m. Após o descarregamento mútuo, a mediana foi de 0,42 m em 66 pares. A observação anterior de 176 m era uma comparação direta de duas amostras separadas por 38 ms. A tabela usa as mesmas janelas e o mesmo método em todas as rodadas.

No primeiro voo da revisão final, não registramos o pedido pendente de 1× no momento da troca. Executamos a rotina real das duas últimas versões em memória com objetos simulados. Para uma confirmação pendente de 1×, velocidade de 340 m/s e atraso de 0,28 s, o deslocamento aplicado foi 0 m antes e 95,2 m depois. O teste isolado também excluiu piloto local, pausa, taxa solicitada de 2×, taxa confirmada de 4×, veículo empacotado, pouso e mudança de corpo. Essa reprodução cobre o caso pendente sem atribuir a ele, por si só, toda a diferença de comportamento em voo.

## Repetições do voo completo

No primeiro voo com o ajuste final, A entrou em órbita com periastro de 80,29 km e apoastro de 83,34 km. B pousou de pé sem paraquedas. A última amostra no ar indicava 1,34 m/s e o evento de contato registrou 0,66 m/s na vertical. A comparação de posição passou. Na janela entre 2 e 10 s depois do toque, a velocidade do booster chegou a 0,11 m/s. O verificador de pouso exige menos de 0,10 m/s e reprovou o repouso.

Na repetição, reduzimos a velocidade desejada nos últimos metros e acionamos o SAS no contato. Durante a preparação na plataforma, o leitor de comandos do piloto automático encontrou um arquivo de ação ocupado. Ele leu o comando 13 ms depois. Os dois verificadores rejeitaram o registro bruto. A inspeção separada das 174 medições pareadas dos primeiros 35 s mostrou 0,36 m de mediana e 0,80 m de máximo. O contato ocorreu a 0,43 m/s na vertical e a maior velocidade registrada na janela de repouso foi de 0,05 m/s. Excluímos esta rodada da tabela e da contagem de aprovações.

Para a repetição seguinte, permitimos até quatro novas tentativas ao acessar um arquivo de comando temporariamente ocupado. Esse tratamento e os ajustes do pouso pertencem ao piloto de laboratório. O código do multiplayer e os critérios dos verificadores permaneceram idênticos nos três voos.

No último lançamento, o piloto automático solicitou 1× no primeiro passo de atualização do booster durante a transferência. O cliente de B registrou a solicitação pendente com alvo de 1×. Em UT 128,816 s, a réplica do booster recebeu 93,58 m de antecipação para uma idade de 0,2723 s. Com a versão anterior essa espera pela confirmação bloqueava o ajuste. A separação ocorreu em UT 125,224 s a 25.317 m, ainda na atmosfera. B assumiu o booster em UT 128,896 s, 3,672 s depois.

Nos primeiros 35 s após B assumir, com as duas naves carregadas, a maior diferença foi de 0,80 m em 182 pares. A mediana foi de 0,10 m. Em 67 pares após o descarregamento mútuo, a mediana foi de 0,08 m e a maior diferença de 0,22 m.

**Diferença residual antes de B assumir.** No primeiro par após o desacoplamento, A mediu 8,0 m em UT 125,324 s. B mediu 3,0 m em UT 125,296 s e 8,0 m em UT 125,496 s. A interpolação produz 3,7 m e a diferença naquele instante é de 4,3 m. No segundo par, em UT 125,504 s, a diferença ficou abaixo de 0,1 m. O registro de criação do segundo veículo em B coincide com a leitura de 3,0 m. A primeira aplicação registrada pelo ajuste de posição do booster veio 40 ms depois, em UT 125,336 s. Essa primeira amostra está fora da janela de aprovação da troca de piloto e merece investigação na criação da réplica. Os dados não medem a duração exata do desvio.

### Órbita, pouso e persistência no último voo

| Evento | UT em segundos | Registro |
|---|---:|---|
| Corte em órbita | 232,744 | Periastro de 79,16 km e apoastro de 83,34 km |
| Abertura das quatro pernas | 255,256 | 4.247 m de folga do solo |
| Início da frenagem | 259,636 | 2.849 m de folga e descida a 307,33 m/s |
| Contato com o solo | 285,256 | 0,42 m/s na vertical, sem paraquedas |

A última amostra em voo registrou 0,84 m/s. Nas 41 amostras de 2 a 10 s após o toque, B permaneceu pousado, com motor sem empuxo e velocidade máxima de 0,01 m/s. Os dois verificadores aceitaram os arquivos brutos. O servidor conservou os 17 identificadores de peças, com cinco na nave em órbita e doze no booster. Os totais de combustível líquido e oxidante coincidiram com a última leitura dos pilotos dentro da tolerância de 0,00002 unidade. A comparação por tanque na separação também passou.

## Reprodução

As verificações de telemetria leem os registros locais dos dois pilotos descritos no [ensaio de pouso](p2-pouso.md). O evento `PILOT` marca a confirmação no booster e `UPPER` marca a divisão em A. O tempo de posse usa esses eventos, enquanto o verificador de voo também reporta a estimativa por amostragem. Os arquivos de jogo e os registros brutos ficam fora do repositório.

```powershell
node tools/luna/check-range.mjs $logA $logB --verify
node tools/luna/check-powered-flight.mjs $logA $logB $pastaDeVeiculos
node --test tools/luna/tests/check-range.test.mjs
pwsh -NoProfile -File tools/luna/time/Test-Clock.ps1
```

Os testes sintéticos exercitam amostragens desencontradas, erro persistente, salto simultâneo, ausência de amostras, tempo inválido, proximidade do solo e o teto de projeção. T11 continua parcial. Faltam medições entre PCs, perda de pacotes, pilotos humanos, integração com a Lite completa e os testes do FMRS. Voo de precisão e acoplagem precisam de ensaios próprios.
