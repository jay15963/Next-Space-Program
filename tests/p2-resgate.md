# T12 • Resgate por um terceiro piloto em frenagem

Dois ensaios de voo em um computador com três processos do KSP Retooled, nomes de teste e um servidor local do Luna. Os pilotos foram automatizados. Sem FMRS, Waterfall ou campanha. As pontes independentes dos convidados adicionaram 40 ± 10 ms por sentido e tinham perda alvo de 1%. A mudança entre as rodadas foi na instrumentação da nave. O cliente multiplayer e o servidor tiveram os mesmos hashes nas duas.

## Roteiro

A fica no centro espacial. B e C compartilham a sonda de 17 peças no lançamento. B continua com a nave superior de cinco peças. C assume o booster de doze, sem paraquedas. A ponte de C corta o tráfego nos dois sentidos durante a frenagem entre 300 e 325 m de altitude radar. A e B permanecem conectados. C continua isolado até encerrar.

Aguarde a queda efetiva de C, a pausa compartilhada, o aviso com dados de frenagem e a liberação do controle. Guarde uma cópia do arquivo do booster em disco. Use **Assumir nave** no centro espacial. Só prossiga após a reconciliação dos seis recursos e a confirmação dos dois vínculos de controle e atualização. B, em órbita, pede a retomada. A conclui o pouso. Encerre B e depois A, confira que o relógio parou e que as duas naves persistiram.

A sonda aciona os comandos do painel e confere os dois pilotos por arquivos locais que expiram em 850 ms. Essa barreira faz parte do teste. No jogo, qualquer participante presente ainda pode assumir o risco de retomar sem piloto confirmado. A espera pelo retorno dos pilotos foi testada em [outra rodada](p2-duas-naves.md).

## Medições

| Medida | Relief52 | Relief56 |
| --- | ---: | ---: |
| Altitude radar no pedido de corte | 324,417 m | 323,527 m |
| Empuxo no corte | 103,366 kN | 103,383 kN |
| Tempo de parede até o congelamento de C | 1,012 s | 0,962 s |
| Tempo de parede até A observar a pausa | 1,796 s | 2,083 s |
| Tempo entre a primeira pausa observada e o pedido de retomada | 45,552 s | 33,763 s |
| Idade da amostra confirmada em relação ao pedido | 80 ms | 40 ms |
| Tempo de jogo até a primeira leitura livre | 1,040 s | 1,060 s |
| Tempo de jogo até o primeiro empuxo observado | 1,080 s | 1,060 s |
| Velocidade vertical no contato | 0,818 m/s | 0,823 m/s |
| Repouso observado | 54,28 s | 69,19 s |
| Periastro e apoastro no pouso | 78,821 × 83,334 km | 78,801 × 83,334 km |

A altitude radar no corte difere da amostra autorizada. Em Relief52 o host recuperou a condição a 332,611 m, com velocidade de 103,25 m/s e acelerador a 60,59%. A posição variou 0,177 m até o primeiro passo livre. O primeiro empuxo observado foi de 102,99 kN, 40 ms depois da volta da física e 3,93 m abaixo da altitude recuperada. Não há garantia de empuxo instantâneo ou de sucesso com qualquer perfil de descida.

## Estágios e recursos

Em Relief52 os três registros de eventos do KSP falharam ao instalar um observador com função estática. O código de evento exige um objeto associado. As observações periódicas indicaram mudança de 2 para 1 no booster, mas não identificaram o autor da escrita. A correção foi vincular o evento à instância da sonda e observar separadamente as chamadas do gerenciador de estágios.

Em Relief56 os três monitores confirmaram o evento e os 13 pontos de observação. No lançamento, o quadro da ignição registrou a entrada em `ActivateNextStage`, o evento 2 e a chamada de ativação do motor. A separação produziu o evento 1. Em cada voo, C teve 640 leituras sem empuxo e sem consumo de propelentes entre a aquisição e a frenagem, cobrindo 130 s. A ordem de frenagem de C veio antes da ativação do motor.

- A réplica do booster em C mantinha o desacoplador como disponível. O arquivo do servidor e o booster em A continham o mesmo desacoplador como gasto. A própria chamada `OnDecouple` ainda não tinha um observador direto. A presença ou ausência de um registro de `Decouple` da classe base não basta para verificar todas as ações.
- No carregamento em A, o motor e o desacoplador passaram de índices 2 e 1 para 0 e −1. No quadro 47614, ainda em pausa, `SetCurrentStage` entrou com índice 2 e saiu com 1. A chamada seguinte de `DeleteEmptyStages` manteve 1. O estado serializado acompanhou a mudança no quadro 47627. Não houve evento de ativação de estágio no booster. Sobrescrever o número à força esconderia a divergência entre os estados das peças.
- Em Relief56 o motor estava armado sem empuxo na pausa e o acelerador voltou ao valor confirmado, com diferença de uma unidade na sexta casa decimal dos registros. No fim da espera da física a posição estava 0,177 m acima da altitude recuperada. A primeira leitura livre mostrou 103,28 kN e altitude 1,86 m abaixo da recuperada. O início do empuxo entre duas leituras não tem resolução maior que a amostragem.
- As duas rodadas preservaram os 17 identificadores e as quantidades de combustível líquido e oxidante por tanque no disco. A última carga salva menos a última observada foi de +0,049 para A e −0,006 para B no primeiro voo, +0,137 e +0,079 no segundo. O Luna escreve a data dos dados gerais e os recursos em rotinas diferentes. Não há evidência de duplicação em voo nem prova de igualdade na recarga.

## Relógio depois da retomada

A comparação usa o contador monotônico do computador compartilhado. Para cada registro de A, o auditor interpola a hora de B entre duas observações consecutivas a 1× separadas por até 500 ms, da mesma sessão, sem incidente ou troca na contagem de participantes. Mostra também os limites sem interpolação. Não usar a mesma conta entre computadores com origens de tempo diferentes.

No toque, B estava aproximadamente 0,004 s à frente no primeiro ensaio, com limites de −0,060 e +0,140 s. No segundo, B estava 1,113 s à frente, com limites de +0,980 e +1,220 s. A maior diferença estimada na descida do segundo resgate foi 1,346 s. Nos 25 s seguintes ao toque chegou a 1,867 s. Houve 17 amostras de A sem um intervalo comparável de B na segunda rodada. A pausa manteve uma data comum. A continuidade a 1× requer investigação.

## Reprodução da auditoria

Com o mesmo formato de diretórios do [voo com duas perdas](p2-duas-naves.md), defina `$network` como a pasta da rodada. Guarde a cópia do booster durante a pausa em `booster-paused.txt`. Os arquivos crus permanecem no laboratório.

```powershell
node --test tools/luna/tests/check-relief.test.mjs
node tools/luna/stages.mjs --round $network --full
node tools/luna/check-relief.mjs --round $network --through final
node tools/luna/replay-relief.mjs $network
```

O voo pode terminar com sucesso e a auditoria retornar 2 por divergência de estágio, de carga, do estado das peças ou por instrumentação inválida. As duas rodadas terminaram com esse código. A saída 1 indica falha de análise ou evidência insuficiente. O último comando testa recusas com alterações em memória. T12 segue parcial, inclusive pela falta de testes em dois computadores, da medição de suporte à vida e de rotas durante a pausa.
