# P2 • Retorno ao booster em voo

T11 e T12, com dois clientes Retooled, um servidor Luna e dois pilotos automatizados no mesmo computador. O host conduziu o estágio superior, o convidado assumiu o booster e a ponte descartou todo o tráfego do convidado nas duas direções cerca de 0,9 s após a confirmação do controle. Fora do corte, a ponte sorteou 30 a 50 ms e 1% de perda por direção. Os tempos de entrega reais dependem do sistema operacional. O foguete de laboratório usa Kerbin de 70 km de atmosfera, 17 peças, quatro pernas e nenhum paraquedas. A instalação de uso diário ficou fora dos voos.

### Voo 24 • Falha reproduzida

O corte durou 139,92 s. O servidor preservou as duas naves, pausou em UT 135,805004 e retomou nessa mesma UT após o retorno do convidado. O pouso propulsivo e a órbita foram possíveis no servidor. No cliente isolado, a réplica do estágio superior esgotou a previsão de movimento de 1,5 s. O booster continuou subindo a cerca de 315 m/s e perdeu dois tanques em uma colisão local 1,60 s depois do corte. O verificador de retorno reprova esse voo mesmo com a missão concluída.

### Proteção do voo isolado

Em voo atmosférico a 1× com mais de um participante e física local ativa, um piloto que fica um segundo sem o relógio do servidor congela a simulação local e bloqueia os comandos. A interface e o transporte continuam ativos. O espectador não aciona essa proteção. Um aviso distingue a espera local da confirmação de emergência. Se a conexão expira, o piloto pode sair para o menu. A proteção termina quando o cliente recebe o relógio novamente, passa à pausa oficial ou deixa o voo. A pausa do servidor continua exigindo uma decisão explícita para retomar.

### Voo 25 • Falha na volta

O corte começou 0,92 s depois de B assumir e durou 67,87 s. O cliente isolado registrou escala zero pela primeira vez após 1,16 s. As 254 leituras congeladas mantiveram a UT 135,4283 até o encerramento, sem explosão. Em A a pausa oficial ocorreu na UT 135,997523. O convidado abriu outra sessão, recebeu o mesmo aviso, readquiriu as permissões de controle e atualização e encontrou as doze peças com 137,057507 de combustível e 167,514696 de oxidante.

Durante a entrada de B em voo, o Luna forçou uma recarga em A. A distância medida entre os centros mudou de 196,56 m para 112.209 m com o relógio parado. No primeiro passo da retomada em B, o KSP registrou impacto com o terreno e destruiu o booster. A altitude salva de 27.447 m não bastou para confirmar a posição na cena. Faltou a leitura física no instante da falha para distinguir um erro de órbita de um erro de posicionamento da raiz.

### Entrada em voo com a partida pausada

A recuperação da nave do incidente usa a hora da pausa ao trocar de cena. O cliente evita o reenvio forçado de uma cópia provisória ao entrar em voo. A proteção local também suspende os envios de posição. Antes de devolver a física a uma nave ainda empacotada, o cliente verifica o raio orbital na hora da pausa, chama a rotina de posicionamento do KSP se a altitude prevista for coerente e reinicia uma única vez a janela padrão de inicialização. O KSP conta quadros de tela durante a pausa. A mudança não desativa colisões ou a verificação de terreno.

### Voo 26 • Diagnóstico da trajetória

Com o reenvio provisório bloqueado, o host manteve o booster em posição. A cópia do servidor indicou UT 136,916624 e altitude da raiz de 27.460,491 m. A órbita colocava o centro de massa em 27.454,361 m no host. No convidado, a raiz ainda marcava 27.460,464 m, mas a altitude orbital era **−88.664,170 m** já no centro espacial e continuou assim após assumir a nave. Encerramos o teste durante a pausa.

O semieixo, a excentricidade e a época da órbita coincidiam. A anomalia média na época mudou de 2,76807466 para 1,44780265 rad. A diferença dividida pelo movimento médio equivale a 125,562 s. Na primeira leitura no centro espacial, o cliente ainda não tinha recebido o índice local de subespaço. Durante esse intervalo o Luna podia interpretar a diferença entre o tempo corrido do servidor e a UT congelada como uma defasagem orbital. A correção trata o subespaço zero como a mesma linha do tempo desde a ativação do relógio compartilhado. A entrada em voo fica bloqueada quando a altitude salva é positiva e a órbita coloca a nave sob a superfície de referência.

### Voo 27 • Retorno e pouso completos

O convidado entrou de novo após um corte bidirecional de 65,16 s, iniciado 0,91 s depois da troca de piloto. A primeira leitura local congelada apareceu em 1,12 s e a do painel do host em 1,75 s. A pausa do servidor durou pelo menos 115,49 s de tempo real em UT 135,864400. Foram 595 leituras de A com a física parada, empuxo indicado de 59,72 kN, 176,26518020 de combustível e 1.013,297506 de carga elétrica. A indicação representa o último estado do motor. Não houve avanço da queima durante a pausa.

Houve uma lacuna de 1,123 s na coleta periódica de B, que o primeiro verificador reprovou. O registro por quadro cobre o intervalo do quadro 24.726 ao 24.743, com a mesma UT e geometria. O encerramento do transporte levou 1,040 s entre dois quadros consecutivos. O verificador passou a aceitar um intervalo longo somente com evidência complementar de todos os quadros do Unity, incluindo a posição relativa e a hora congelada. Testes negativos cobrem lacunas reais, relógio em movimento e mudança de geometria.

Os dois clientes calcularam 27.432,106 m de altitude orbital e 355,325 m/s antes de retomar. O convidado recuperou as mesmas doze peças, com 137,057507 de combustível e 167,514696 de oxidante. As duas permissões voltaram a B antes do pedido explícito de retomada. A órbita final de A foi de 79.032 × 83.336 m. B tocou o solo a 0,818 m/s de velocidade vertical e ficou em pé por 25,6 s até o encerramento. Os dois verificadores passaram, incluindo os identificadores das 17 peças e os saldos finais de propelentes.

A exibição da nave remota apresentou outra falha. Na visão de B a altitude de A ficou em 28.165 m de UT 137,364 até 147,764. A réplica apareceu abaixo do booster enquanto a nave real continuava subindo. A fila do Luna recebe posições mesmo com a simulação parada e consome uma por passo da física. A versão seguinte reúne os registros consecutivos da mesma nave, corpo e estado de pouso na UT da pausa. Preserva o último registro desse instante e mantém as amostras de instantes distintos em ordem.

### Voo 28 • Posições recebidas durante a pausa

O convidado assumiu a 1× em UT 133,290. O corte começou 0,913 s depois, a 26.999,7 m de altitude. Durou 65,45 s. O primeiro registro local congelado veio após 1,119 s e o do host após 1,746 s. O tempo oficial parou em UT 135,784657 por pelo menos 115,17 s reais. O cliente desconectado parou antes, em UT 135,1698, e não tinha como receber a hora oficial durante o corte. O servidor ficou com um participante e devolveu o controle a uma sessão nova. O cliente antigo permaneceu parado por 49,13 s registrados até o encerramento. Os quadros 22.316 a 22.331 cobrem a lacuna de 1,111 s no encerramento do transporte.

- As 593 leituras do host durante a pausa registraram combustível, carga elétrica e indicação de empuxo constantes. A reconexão não retomou o tempo.
- Na troca, A e B calcularam 27.456,388 m de altitude orbital e 354,986 m/s. O combustível, o oxidante e as quantidades em cada tanque foram preservados. Os clientes exibiam 1.013,33631 e 1.013,35266 unidades de carga elétrica no booster. A diferença de 0,01635 motivou o teste de baterias dos voos seguintes.
- B agrupou três lotes de 21, 76 e 514 posições repetidas. O estágio superior permaneceu acima do booster nas leituras de proximidade do convidado após retomar.

A comparação considera os 15 segundos de jogo após a retomada. Para cada altitude remota disponível em metros inteiros, o verificador interpola a altitude do piloto entre duas leituras com distância inferior a 0,45 s na mesma UT. Cada valor da tabela é uma diferença absoluta em metros.

| Observador | Voo | Pares | Mediana | Máxima | Última acima de 20 m |
|---|---|---:|---:|---:|---:|
| Convidado | 27 | 74 | 2.568,81 | 4.575,92 | 14,80 s |
| Convidado | 28 | 75 | 4,10 | 102,66 | 0,90 s |
| Host | 27 | 77 | 4,16 | 385,45 | 0,58 s |
| Host | 28 | 76 | 4,38 | 558,40 | 0,66 s |

O congelamento de 10,4 s da réplica de A não se repetiu. O pico do host piorou no primeiro segundo desse voo. Essas diferenças medem a altura exibida para uma nave remota. O resultado do pouso e da órbita é verificado pelos veículos sob controle de cada piloto e pelas gravações do servidor.

O host atingiu órbita de 78.720 × 83.334 m. O convidado iniciou a frenagem a 2.841 m com 307 m/s de descida e tocou o solo a 0,824 m/s na vertical. A última leitura aérea registrou velocidade total de 0,86 m/s. O booster permaneceu em pé nas quatro pernas, sem paraquedas, com 89,2° de inclinação acima do horizonte. O primeiro exame do disco, cerca de 12 s após o pouso, ainda encontrou a situação anterior. Depois da gravação periódica do servidor, os dois veículos constavam como `ORBITING` e `LANDED`. O verificador confirmou as 17 peças e os saldos de combustível e oxidante nas duas naves.

### Voos 29 e 30 • Primeiros quadros após a retomada

No voo 28, o Luna interpolou entre duas posições separadas por 1,695 s. O intervalo excedia o limite de 1,5 s da previsão e fez o host exibir uma posição antiga do booster. No outro cliente a nave remota ainda estava carregada sem física no primeiro segundo. O verificador de altitude também aceitava um registro anterior à pausa, porque a UT local podia ter passado um pouco do instante congelado. A comparação agora exige tempo real posterior ao comando e UT posterior à pausa. Ao reaplicar o filtro ao host do voo 28, restam 75 pares, mediana de 4,33 m e o mesmo máximo de 558,40 m.

Na retomada, uma nova posição da réplica em voo inicia outra interpolação quando cruza a UT da pausa. Enquanto o primeiro pacote não chega, o observador usa a posição congelada da nave do incidente. A projeção de uma réplica ainda sem física só é permitida por até 1,5 s, acima de 1 km do terreno, em voo atmosférico a 1×. As naves pilotadas localmente ficam fora dessa projeção.

No voo 29 o corte começou 0,91 s após o controle e durou 60,77 s. A proteção local atuou em 0,94 s e o host confirmou a pausa em 1,79 s. O tempo permaneceu parado por pelo menos 107,32 s. O convidado pousou a 0,818 m/s na vertical e o host atingiu 78.127 × 83.332 m. A gravação preservou as 17 peças e os propelentes. O teste de continuidade reprovou o voo. Na primeira mensagem após o retorno, a posição do booster avançava e a velocidade de superfície ainda era zero. No quadro seguinte ao fim desse intervalo, a separação vertical mudou 136,25 m.

Para o voo 30, o observador guarda a velocidade local de superfície da réplica no instante congelado. Se ela era superior a 20 m/s e uma mensagem nos primeiros 150 ms de UT informa exatamente zero, a previsão usa a referência congelada enquanto essa amostra participa da interpolação, respeitando o horizonte máximo. O pacote recebido e a física do piloto permanecem intactos.

No voo 30 a interrupção começou 0,914 s após a troca e durou 63,70 s. O convidado parou localmente em 0,85 s e o primeiro registro da pausa no host chegou em 1,73 s. A UT 136,186420 ficou congelada por pelo menos 111,21 s em 573 leituras do host. O convidado retomou a mesma nave em uma nova sessão. Os dois calcularam uma altitude orbital de 27.447,170 m e velocidade de 355,139 m/s antes de retomar. A carga nas 246 leituras de A e nas 28 de B com a nave carregada foi de 1.013,054096058. A velocidade de superfície registrada no host ao retomar foi de 313,39 m/s. A primeira amostra nova do convidado já informou 313,04 m/s. Esse voo confirmou a transição com velocidade válida.

O host alcançou uma órbita de 79.046 × 83.336 m. O booster iniciou a frenagem a 2.831,8 m do terreno e tocou o solo a 0,820 m/s na vertical. Os verificadores de reconexão, continuidade e voo confirmaram o retorno, a preservação das 17 peças, o pouso e os saldos dos dois propelentes.

### Voo 31 • Reprodução deliberada da falha

A versão do cliente foi a mesma do voo 30. O corte começou 0,905 s depois da troca de controle e durou 63,31 s. O convidado parou localmente em 0,75 s. O primeiro aviso no host apareceu após 1,98 s. Foram 581 leituras em pausa por pelo menos 112,74 s reais. Os dois clientes confirmaram a mesma altitude orbital de 27.456,062 m, velocidade orbital de 353,129 m/s e controle do booster pelo convidado antes de retomar. O inventário mostrou 1.013,084587519 unidades de carga elétrica nas 250 leituras do host e 32 do convidado com a nave carregada.

A sonda do laboratório substituiu por zero a velocidade de superfície nos pacotes enviados 40 e 80 ms depois de retomar, originalmente de 310,801 e 310,445 m/s. O host recebeu os dois e registrou cinco atualizações com velocidade zero. A projeção partiu da posição da pausa com 311,16 m/s de velocidade de superfície. A maior diferença entre a posição projetada e a posição bruta do pacote foi 146,53 m. Esse valor é o avanço aplicado à mensagem atrasada. O erro máximo de altitude medido no host foi de 7,25 m.

O host atingiu órbita de 79.026 × 83.336 m. O convidado iniciou a frenagem a aproximadamente 2,8 km do terreno e tocou o solo a 0,820 m/s na vertical. O booster permaneceu em pé por 21,6 s até o fim do ensaio, sem paraquedas. Foram preservadas as 17 peças e os saldos de propelentes no servidor. O cliente do convidado registrou o efeito do Terrier com o empuxo físico local zerado durante a subida do outro estágio.

### Medição por quadro

A separação vertical é a projeção da diferença de posições dos estágios no eixo vertical do estágio superior. Sua variação entre quadros inclui o movimento real de afastamento. Ela é diferente do erro de altitude, que compara a réplica e a leitura do piloto na mesma UT. O verificador usa o relógio monotônico deste PC para delimitar a retomada e o tempo do jogo para medir os intervalos. Ele exige quadros consecutivos, as duas naves na ordem esperada e amostras até pelo menos 1,20 s. Para este foguete a 1× em altitude, escolhemos um limite de 15 m de variação em um quadro até 1,25 s e carga elétrica igual nos dois clientes ao final da pausa. O limite serve para detectar regressões deste ensaio. Ainda pode haver movimento perceptível abaixo dele.

| Voo | Maior passo em A até 1 s | Em B até 1 s | Em B de 1 a 1,25 s | Maior erro de altitude em A / B em 15 s | Resultado de continuidade |
|---|---:|---:|---:|---:|---|
| 28, referência | 490,78 m | 41,24 m | 112,82 m | 558,40 / 102,66 m | Reprovado |
| 29, primeira correção | 136,25 m | 5,30 m | 9,86 m | 137,60 / 6,90 m | Reprovado |
| 30, velocidade válida | 1,80 m | 5,38 m | 9,83 m | 6,84 / 6,94 m | Aprovado |
| 31, velocidade zero forçada | 2,57 m | 4,19 m | 11,51 m | 7,25 / 7,20 m | Aprovado |

No voo 31 a maior variação no convidado ocorreu a 1,04 s, num intervalo de 40 ms. O teste de continuidade passou, mas o deslocamento ainda merece revisão na transição para a física local. As medianas de erro de altitude foram 4,01 m no host e 3,76 m no convidado, em 76 e 75 pares. No voo 30 foram 3,87 e 4,03 m com as mesmas contagens.

### Combustível e baterias

O inventário passou a incluir cada bateria de ElectricCharge junto com os propelentes. O servidor conserva a última amostra aceita de quem tinha o controle. Durante a pausa, o host pode estar pilotando outro estágio e o convidado pode ter carregado o booster sem iniciar sua física. Ambos aplicam a amostra à nave do incidente depois de validar as peças, os recursos e as capacidades em memória e na cópia persistente. Uma falha de validação impede o lote inteiro. O controle voluntário guarda o instante da última aquisição por nave. Um teste reproduziu uma entrega repetida que restaurava 945 unidades depois de um consumo até 910 quando o jogador mudava o foco. A correção preservou 910 e permitiu outra entrega legítima.

No voo 29 os dois lados confirmaram a mesma amostra de seis recursos. A carga foi de 1.013,063008021 em 238 leituras do host e 28 do convidado com a nave carregada. A sessão isolada havia chegado a 1.012,914092 ao parar. Essa diferença de cerca de 0,149 unidade pertence ao trecho sem confirmação do servidor. O acerto usa o último valor confirmado sem estimar o consumo durante a desconexão. Uma interrupção com o motor do booster em potência ainda precisa de teste próprio.

### Limites

A entrada foi feita reiniciando o cliente de teste com o mesmo nome, sem restaurar um save ou alterar a composição da nave. A automação utilizou os caminhos de ação do painel após a confirmação do servidor. Não houve reconexão automática no mesmo processo. O atualizador do Luna registrou uma exceção ao procurar o campo `tag_name` durante a inicialização. Ela ocorreu antes de entrar no servidor e não impediu os voos.

Ainda faltam dois computadores no Radmin, a Lite completa, tripulação, suporte à vida, rotas, perda da conexão perto do solo, queda durante a queima do próprio booster, falhas simultâneas e interrupção de apenas um canal. A proteção local foi testada em 1× em voo atmosférico. Uma interrupção menor que o limite de emergência do servidor pode ativar somente a proteção local. Medir a retomada nesse caso e conferir o efeito do atraso na entrega das posições após o relógio voltar.

### Como repetir

Usar uma pasta de trabalho nova para a ponte e manter a instância normal do jogo fora do teste. Usar a mesma nave e os mesmos controles automatizados do [ensaio propulsivo](p2-pouso.md). Executar a ponte com o caminho absoluto do script e redirecionar a saída para o arquivo de eventos. A sonda de laboratório registra um marcador de corte após o primeiro controle das doze peças e cria `guest-link.cut` no diretório da ponte. Preservar os registros das duas sessões de B em arquivos separados.

1. Aguardar a pausa de A com o motor em potência, o fim da conexão por tempo esgotado e a liberação dos bloqueios de B. Conferir se B também deixou de avançar localmente.
2. Fechar apenas o convidado desconectado, esperar pelo menos 20 s de corte e criar `guest-link.restore`. Reiniciar B com o mesmo nome e uma porta de origem nova. A ponte rejeita a porta antiga.
3. Conferir o identificador do incidente, a hora, o combustível e o número de peças. Usar **Assumir nave** e aguardar a confirmação de controle e atualização. Só então pedir **Retomar em 1×**. Registrar o instante de frenagem, o toque e pelo menos dez segundos de repouso. Preservar os arquivos das naves no servidor.
4. Encerrar a ponte com `guest-link.stop`. Rodar os verificadores com os arquivos completos. O segundo lê as duas sessões do convidado em ordem e confere todas as mudanças na composição das naves, inclusive durante o isolamento.

```text
node tools/luna/guest-link.mjs --disconnect
node tools/luna/check-emergency-return.mjs host-out.log link.jsonl A.log B-antes.log B-volta.log B-antes-player.log
node tools/luna/check-powered-flight.mjs A.log B-antes.log Universe/Vessels B-volta.log
node tools/luna/check-replica.mjs --strict A.log B-volta.log
```

O modo `--strict` exige continuidade e carga estável. O modo `--zero-speed` inclui essas verificações e também exige o registro de uma mensagem de velocidade zero no convidado e da mesma amostra projetada no host. Para repetir a falha, instrumentar apenas a sonda descartável do convidado. Ao solicitar a retomada, registrar a UT da pausa e o identificador do booster. Na saída de `CreateMessageFromVessel`, para esse identificador e intervalo de 0 a 80 ms após a pausa, registrar a velocidade original e zerar apenas o vetor de velocidade da mensagem. Registrar os eventos `ZERO SAMPLE` e, no observador, os campos `target`, `heldVel`, `vel` e `lead` de `RX`. O código do cliente não contém essa simulação.

Os registros usam o contador monotônico do mesmo PC. A sonda de voo, as capturas e os arquivos do jogo ficam no laboratório. Os testes sintéticos dos verificadores estão no repositório.
