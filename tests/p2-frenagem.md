# Retomada do voo e desconexão durante a frenagem

P2, T11 e T12 em um PC. Dois processos locais do KSP Retooled com pilotos automatizados, uma nave de teste sem Kerbals e com 17 peças, efeitos Waterfall e um servidor descartável. A ponte do convidado adicionou 40 ms por sentido com variação de 10 ms e perda de 1%. Cada corte longo bloqueou completamente o tráfego nos dois sentidos. As medidas de parede incluem o agendamento de todos esses processos. A prova em dois computadores continua pendente.

## O salto do convidado

O deslocamento vertical entre os estágios no [voo 31](p2-retorno.md) chegou a 11,5126 m em 0,04 s. O centro de massa informado para o estágio superior ficou 7,4511 m atrás do centro calculado a partir dos corpos físicos das peças. No mesmo intervalo, a distância espacial entre os centros físicos mudou 4,0125 m. A primeira correção, no voo 32, consultou os corpos físicos logo após mover a réplica. A posição ainda estava desatualizada. O maior desvio de centro foi 7,3941 m e o passo vertical chegou a 9,838 m.

No voo 34, o cliente atualizou a posição armazenada do centro de massa depois do passo de física e antes da leitura do quadro. A correção só acompanha uma réplica remota movida enquanto aguardava a física, em voo acima de 1 km e nos primeiros 1,5 s da retomada em 1×. Não desloca as peças. O teste enviou velocidade zero em duas amostras aos 40 e 60 ms. O host recebeu as duas. A injeção ocorre somente na sonda do laboratório.

| Medida no voo 34 | Resultado |
| --- | --- |
| Interrupção após o convidado assumir | 0,914 s depois da troca, por 61,791 s |
| Pausa no host | 1,699 s após o corte, 109,262 s observados |
| Maior passo vertical no primeiro segundo | 2,1617 m no host e 2,0112 m no convidado |
| Maior passo vertical do convidado entre 0,80 e 1,25 s | 2,7193 m em 0,04 s |
| Diferença entre a distância exibida e a física nesses 59 quadros | 0,0000 m na precisão do registro |
| Maior diferença entre os deslocamentos verticais dos jogadores | 1,1309 m de 1,04 a 1,06 s |
| Maior erro de altitude observado em 15 s | 7,14 m no host e 6,84 m no convidado |
| Órbita, contato e estabilidade | 79,09 × 83,34 km, −0,823 m/s e 30,6 s pousado |

Os testes de retorno, continuidade, centro de massa e voo propulsivo passaram. O movimento entre quadros inclui a separação física dos estágios. Ainda há diferença entre os clientes. Os valores medem este voo e não garantem um limite em outra rede.

## Queda durante a frenagem

No voo 33 o motor já produzia 99,60 kN quando a rede caiu. O radar marcava 508,266 m e a velocidade vertical era −128,238 m/s. A estava em órbita de 79,09 × 83,34 km. A ligação ficou cortada por 62,65 s. O relógio de A ficou imóvel por 111,97 s observados, incluindo a reconexão e a confirmação manual. O convidado isolado parou localmente cerca de 1 s após o corte. A sessão antiga foi encerrada e um novo processo entrou com a mesma identidade.

A cópia periódica do servidor tinha altitude de 2.173,27 m. Projetar a órbita balística dessa cópia até a pausa daria altitude negativa. A amostra da frenagem recebida 0,040 s antes do corte informava radar de 513,402 m, acelerador de 58,06%, 105,535929 de combustível líquido e 128,988321 de oxidante. Os dois clientes usaram a mesma amostra. O voo local após a última confirmação foi descartado. B retomou com as duas permissões e os seis reservatórios conferidos.

A primeira versão restaurou o acelerador, mas o KSP ainda calculou a trajetória como uma queda livre enquanto preparava a física. B perdeu mais de 133 m antes de poder pilotar. O controlador de teste compensou com potência máxima. O contato ocorreu a −0,823 m/s e a nave ficou pousada por 24,60 s observados, com as quatro pernas abertas e o motor sem força. O servidor preservou os 17 identificadores originais nas duas naves. O índice local do estágio passou de 2 para 1 ao abrir a cena nova. Não vimos nova separação.

## Novo ensaio mais perto do solo

No voo 35, uma nova versão manteve a posição e a velocidade no referencial da superfície enquanto o KSP preparava a física. O limite é 1,5 s e só vale para a nave ativa, carregada, com as duas permissões e a sessão atual do piloto. A amostra continua identificando a conexão antiga. Não se reaplicam os tanques a cada quadro. O relógio compartilhado volta a avançar normalmente, e a proteção termina quando a nave entra na física. Não há consumo fictício nem desativação da proteção de colisões.

| Etapa | Medição |
| --- | --- |
| Corte | 299,766 m pelo radar, descida de 97,873 m/s e empuxo de 103,937 kN |
| Rede | 61,473 s de corte, 1.638 pacotes bloqueados na ida e 178 na volta |
| Pausa do host | 111,485 s observados, sem avanço da hora ou gasto de propelente do estágio superior |
| Última amostra recebida | 40 ms antes do corte, 303,688 m pelo radar, 61,038% de acelerador |
| Seis reservatórios conferidos | 98,749556 de combustível líquido, 120,693865 de oxidante e 1.015 de carga |
| Momento em que a física voltou | Após 1,00 s de jogo, altitude 0,178 m acima da última amostra |
| Movimento durante a preparação | Cerca de 2 mm entre as posições horizontais registradas e diferença de velocidade de até 0,001 m/s na precisão da telemetria |
| Primeira leitura com física | 103,641 kN, 0,06 s depois de assumir e 1,06 s após a retomada |
| Resultado | −0,823 m/s de velocidade vertical no contato, 21,62 s em repouso e órbita de 79,06 × 83,34 km |

O verificador de voo e os modos de missão e de preservação da posição passaram. O critério de empuxo imediato falhou nos voos 33 e 35. Ainda existe uma espera de cerca de um segundo sem empuxo enquanto a física carrega. A correção evita a queda livre nessa espera. A altitude no instante de assumir foi medida diretamente no voo 35. No voo 33, a perda estimada de 139,06 m vem da interpolação entre duas leituras. O intervalo entre elas delimita uma perda de 133,59 a 158,19 m. Os dois cortes ocorreram em alturas e velocidades diferentes.

O primeiro pareamento de telemetria recusou duas linhas separadas por 135 ms de tempo real. A sonda captura uma única hora do jogo para ambas. O verificador agora exige uma leitura de estado com a mesma hora, dentro da precisão da impressão, na ordem correta e antes da próxima amostra. Uma leitura duplicada ou fora de ordem reprova. A comparação horizontal começa na primeira posição precisa após a retomada. O pacote registrado pelo servidor não imprime as coordenadas para aferir o erro horizontal absoluto.

## Segunda queda ainda em pausa

O servidor agora conserva o mesmo incidente na volta do mesmo jogador à mesma pausa, sem controle observado de outra nave. O receptor rejeita pacotes antigos ou voluntários que substituiriam uma entrega de emergência válida. Os testes cobrem uma segunda perda com e sem controle da nave, uma saída antiga no mesmo endereço, a perda de outro piloto e a invalidação do botão antigo. O teste de eventos usa o código do plugin com transporte e permissões simulados. Ainda falta repetir a queda dupla dentro do jogo. A compilação dessa alteração é posterior ao voo 35.

Execute em processos separados de PowerShell 7.

```powershell
pwsh -NoProfile -File tools/luna/time/Test-Clock.ps1
pwsh -NoProfile -File tools/luna/time/Test-RepeatPlugin.ps1
node --test tools/luna/tests/*.test.mjs
```

## Avisos pendentes

A primeira sessão de B no voo 35 registrou 867 avisos de atribuição de velocidade a corpos cinemáticos. A sessão de retorno e o host não registraram esse aviso. Não houve exceções nem explosões nos três registros. No voo 34 a mudança de deslocamento de 1,13 m coincidiu com a ativação da física. Antes dela, as distâncias entre as raízes de B estavam a cerca de 2 cm das leituras de A de 20 ms antes. Depois, a diferença na mesma hora do jogo caiu para cerca de 13 cm. Isso sugere uma diferença de um passo de física. Não há prova de que os avisos causem o deslocamento. Medir as velocidades e o estado cinemático durante a atualização do Luna antes de alterar o caminho compartilhado com acoplagens.

## Como reproduzir

Seguir a preparação do [teste de retorno](p2-retorno.md), com cliente e servidor da mesma revisão. Manter a ponte local e um único processo de jogo por piloto. Usar a nave do [ensaio de pouso](p2-pouso.md) e marcar o corte na sonda com a hora universal, identificador completo, empuxo, altura do radar, velocidade vertical e saldos dos dois propelentes.

1. Para o salto, ativar a falha de velocidade no início da sessão de retorno. Registrar em cada quadro as linhas `NEAR` dos dois clientes. Comparar o centro de massa do KSP, os centros físicos ponderados pela massa das peças e as raízes. A janela de 0,80 a 1,25 s precisa cobrir a transição sem lacunas maiores que 100 ms. A tolerância local do centro é 0,25 m. Não misturar deslocamento entre quadros com divergência entre computadores.
2. Para a queda em frenagem, desativar a injeção. Só cortar com o estágio superior já em órbita, o booster descendo, pernas abertas e empuxo positivo. Guardar o arquivo das 12 peças do servidor como `booster-paused.txt` na pasta do ensaio durante a pausa. Reiniciar apenas o convidado, retomar pelo painel e não religar o motor pela sonda. Registrar `PILOT` com altitude e ignição, `M` com estado da física e ambas com posição em graus com oito casas. Manter as capturas e dados brutos fora do repositório.
3. Após o toque, esperar pelo menos dez segundos e a gravação do servidor. Conferir os três registros de jogador, a telemetria das três sessões e a saída final da ponte. A verificação básica cobre o resultado da missão. `--strict-start` exige empuxo imediato desde o primeiro avanço do relógio. `--hold-phase` admite a preparação normal do KSP e exige conservação durante a espera, erro vertical e deslocamento lateral menores que 5 m, variação de velocidade inferior a 0,5 m/s, controle em até 1,5 s e empuxo na primeira medição com física. Os limites são critérios de laboratório.

```text
node tools/luna/check-com.mjs --strict A.log B-retorno.log
node tools/luna/check-replica.mjs --zero-speed A.log B-retorno.log
node tools/luna/check-braking-return.mjs --describe --hold-phase rodada A.log B.log B-retorno.log A-player.log B-player.log B-retorno-player.log
node tools/luna/check-braking-return.mjs --describe --strict-start rodada A.log B.log B-retorno.log A-player.log B-player.log B-retorno-player.log
```

## Limites

O estado de frenagem é opcional e acompanha o pacote dos tanques. Ele se aplica a uma descida com um único motor stock do tipo suportado, ligado e com empuxo abaixo de 5 km do terreno. Só o piloto com as duas permissões recebe de volta o acelerador. Encerrar a sessão não restaura potência. A amostra mantém orientação e velocidade de superfície. A velocidade angular é registrada, mas ainda não é reaplicada. Não houve prova com veículo girando, vários motores, tripulantes, desligamento do servidor durante a pausa ou dois PCs. O teste não mede a compatibilidade com o Homestead.
