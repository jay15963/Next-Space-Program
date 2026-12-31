# T11 e T12 • Duas quedas na mesma pausa

Rodada Triple49 em um computador. Três clientes KSP Retooled, servidor local Luna, pilotos de teste automatizados, sem campanha ou integração do Homestead Lite. A permaneceu no centro espacial. B lançou a sonda e pilotou o estágio superior. C assumiu o booster em voo. Cada convidado usou uma ponte independente de 40 ± 10 ms por sentido com perda de 1%. A média real do transporte ficou entre 46,1 e 46,9 ms por sentido.

## O que foi observado

| Evento | Evidência |
| --- | --- |
| Separação na atmosfera | B em subida a 25,37 km. Cinco peças no estágio superior e doze no booster |
| Queda | Corte de B por 107,81 s e de C por 39,62 s. As interrupções começaram com 0,810 s de intervalo. Ambos perderam a sessão |
| Emergência | Relógio congelado em 153,004258 s por 150,475 s reais. O segundo aviso manteve as duas perdas e invalidou a retomada anterior |
| Retorno | C voltou primeiro. A partida ficou pausada. B voltou em outro processo. Os dois receberam a amostra da própria nave, obtiveram controle e atualização e confirmaram prontidão. A retomou a partida a 1× |
| Voo | Primeira amostra de pilotagem livre a +1,020 s de tempo universal. Separação entre centros de 122,6603 m para B e 122,6413 m para C |
| Pouso | Contato a 0,820 m/s. A situação passou de voo para pouso 0,100 s depois. Repouso por mais 49,42 s. Órbita de 78,459 × 83,318 km naquele instante |
| Saída | Os dois convidados saíram normalmente e o host continuou a 1×. Sem jogadores, o relógio persistido parou em 370,906834 s. As duas naves, as 17 peças e os propelentes por peça foram conferidos |

A interface foi conferida em capturas. A sonda usou o caminho de comando do painel. O teste não incluiu cliques manuais. O cliente recompilado a partir do repositório deu o mesmo SHA-256 do usado em voo.

## Por que o teste ainda não está aprovado

1. A numeração de estágio do booster passou de 2 para 1 já na recarga. A indicação de ignição também diferiu entre os primeiros registros de pilotagem. O empuxo inicial foi zero. É preciso localizar as transições antes de corrigir o índice ou deduzir um acionamento indevido.
2. A leitura dos tanques conferiu na transferência, incluindo as baterias. No último arquivo do servidor, a carga estava 0,068 unidade acima da última observação de B e 0,052 acima da de C. Os arquivos eram 1,92 s e 1,02 s anteriores, respectivamente. Falta comparar no mesmo instante. Não ajustar saldos a partir dessa diferença.
3. A época orbital gravada de B era 149,919460 s e a leitura de combustível era de 150,939460 s. Em C eram 149,594790 e 151,514790 s. O alerta de cerca de 1 km comparava altitudes de instantes diferentes. Propagar as órbitas à pausa reproduziu as posições observadas com diferença inferior a 14 cm. Já a projeção sem empuxo a partir das posições no instante do combustível estima 146,5 m entre raízes em vez de 93,0 m na pausa. Essa diferença estimada merece uma nova captura em que posição, velocidade e recursos tenham o mesmo instante. O voo que cada cliente simulou isolado depois do corte não autoriza crédito de impulso ou débito adicional de combustível.

## Repetição

Use clientes e servidor compilados juntos conforme o [laboratório do relógio](../tools/luna/time/README.md). Nos [cenários T11 e T12](aceitacao.md), repetir também com o piloto ausente durante a frenagem e um terceiro assumindo a nave. Repetir em computadores separados antes de liberar uso entre amigos. Este roteiro não cobre FMRS, suporte à vida, rotas ou perda do próprio servidor.

### Auditoria offline

O [verificador](../tools/luna/check-triple.mjs) lê os registros de cinco processos e os arquivos das duas pontes, do servidor e das naves. Exige as versões específicas de cliente e sonda da rodada. Os registros brutos ficam no laboratório. No PowerShell, defina `$network` como a pasta da rodada com os metadados, as duas pastas de ponte e o servidor. As três instâncias de jogo e os registros dos clientes ficam dois níveis acima.

```powershell
node --test tools/luna/tests/check-triple.test.mjs
node tools/luna/check-triple.mjs --round $network --through final
node tools/luna/replay-triple.mjs $network
```

A primeira linha usa apenas dados sintéticos. A segunda retorna 1 para evidência ausente ou inválida e 2 para voo completo sem paridade de estágio ou carga final, como nesta rodada. A aprovação depende de `complete` e `approved` verdadeiros. A última linha altera cópias em memória de registros reais e verifica que o auditor rejeita vinte defeitos, entre eles uma sessão trocada, pouso falso, perda de peças e retomada antiga.
