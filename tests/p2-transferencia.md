# Posição dos estágios e transferência do booster

T03, T11 e T12. Dois clientes locais com KSP Retooled, peças originais, controle de voo automatizado, um servidor e duas pontes locais. Cada ponte simula 30 a 50 ms por sentido e 1% de perda aleatória. B leva o estágio superior à órbita. C assume o booster e C2 identifica o mesmo convidado em outro processo. A [interrupção durante a frenagem a 324 m](p2-retorno-dupla.md) é um ensaio separado.

## Como interpretar os números

Os [11,51 m do voo 31](p2-posicao-futura.md) são a maior variação da separação vertical em um quadro do convidado depois de 1 s. Essa distância inclui o movimento real. Dois passos de física em uma imagem podem dobrar a variação mesmo quando os pilotos concordam. Por isso medimos também a diferença entre os deslocamentos no mesmo intervalo de 20 ms e a distância entre cada réplica e a nave que seu piloto simula.

| Medição | Voo 105 | Voo 110 |
| --- | ---: | ---: |
| Corte depois de assumir | 0,902 s | 0,905 s |
| Duração do corte | 60,241 s | 60,188 s |
| Separação aproximada na pausa | 1.011 m | 547 m |
| Maior passo vertical bruto em C2 entre +1 e +1,25 s | 4,790 m em 40 ms | 3,964 m em 40 ms |
| Variação da separação vertical em B entre +1,04 e +1,06 s | 2,3341 m | 1,9576 m |
| Variação da separação vertical em C2 no mesmo intervalo | 4,4652 m | 1,8860 m |
| Diferença absoluta entre as variações | 2,1311 m | 0,0716 m |
| Diferença absoluta entre as variações das peças de referência | 2,2060 m | 0,0089 m |
| Pouso vertical | −0,819 m/s | −0,820 m/s |
| Órbita em km | 78,473 × 83,332 | 78,352 × 83,331 |

Os voos têm tempos de rede e separações iniciais diferentes. A medição é observacional. Em ambos, a réplica superior de C2 ainda carregava em +0,02 e +0,04 s. A cobertura de 0 a 15 s foi de 748 dos 750 instantes exigidos. O leitor de quadros também sinalizou a ausência em +0,04 s. Nenhum dos dois relatórios aprova a janela integral. Os quadros do intervalo de liberação da física foram medidos nas duas telas, sem preencher lacunas.

## De onde veio a diferença

No voo 105, em 20 ms, a peça de referência do booster avançou 5,577 m em C2 e 5,570 m em B. A do estágio superior avançou 10,117 m em C2 e 7,904 m em B. A posição prevista da réplica superior já estava a cerca de 3 cm do alvo. Quando a física voltou, a réplica somou aproximadamente um passo de movimento relativo. Entre os dois pilotos, 110 m/s por 20 ms correspondem a 2,2 m.

Na versão 109 do voo 110, a correção atua na posição inicial da réplica antes da integração. A posição publicada de destino permanece no instante do pacote projetado. A compensação não altera propulsão, velocidade, consumo nem colisões. Exige afastamento em altitude e distância de 500 a 1.400 m ao identificar o par. O ajuste diminui com o tempo e a distância, limitado a um passo e 10 m. O caminho de aproximação e o de pouso perto do solo ficam fora.

### Erro de posição em três dimensões

Cada célula traz o pico e o percentil 95 em metros. Os 698 instantes de +1,06 a +15 s estavam presentes nas duas rodadas, com as quatro naves já em física ativa. As medidas usam o mesmo tempo universal dentro de cada rodada.

| Ponto comparado com o respectivo piloto | Voo 105 | Voo 110 |
| --- | ---: | ---: |
| Centro físico do estágio superior | 7,908 / 7,545 | 0,793 / 0,097 |
| Centro físico do booster | 8,186 / 7,869 | 0,101 / 0,071 |
| Peça de referência do estágio superior | 7,923 / 7,560 | 0,778 / 0,080 |
| Peça de referência do booster | 8,186 / 7,869 | 0,431 / 0,261 |

O campo de centro de massa armazenado pelo KSP logo depois de integrar a física ainda apresenta defasagem. No voo 110 a diferença entre os deslocamentos desses campos foi de 5,741 m na passagem de +1,04 a +1,06 s. Durante a preparação da imagem, a separação vertical desses centros já concordava com a calculada a partir dos corpos rígidos dentro de 0,06 mm no trecho de +1,00 a +1,24 s. Mods que consultam o campo antes da atualização podem encontrar a diferença. A telemetria de quadros mede transformações no jogo, sem comparação de pixels.

Os dois desacopladores observados em C antes das quedas ficaram desativados. A ordem intermediária de mensagens que falhou no voo 99 continua coberta pelo teste isolado. A leitura após a saída voluntária confirmou as 17 peças e a quantidade de cada uma das quatro baterias nos arquivos e na primeira resposta do protocolo offline. A inicialização de outro cliente após reiniciar o servidor ainda precisa de ensaio.

## Voo 113 e a primeira posição do booster

Ao repetir com disparo 4,504 s após a tomada de controle, a nave superior perdeu o motor e o tanque cerca de 4,53 s **antes** do corte. A pausa foi registrada, e o ensaio foi encerrado com a nave danificada. A correção de retomada ainda não havia entrado em ação.

- No quadro anterior, os centros distavam 14,378 m. O host tinha cinco peças.
- O host recebeu a primeira posição com 1,3492 s de atraso, sem outra amostra de velocidade. A trava de controle já apontava para C e a de atualização estava vazia. A projeção linear de 459,14 m superestimou a altitude do booster em cerca de 9,14 m em relação à trajetória interpolada do convidado.
- A réplica chegou a 27.081,52 m e o estágio superior estava perto de 27.080,2 m. No mesmo passo o host passou a ter três peças. Os registros sustentam a hipótese de colisão, sem identificar diretamente que peças se tocaram.

A versão 116 registra a separação no cliente que controlava o conjunto. Durante a transferência espera pelas duas travas do mesmo piloto remoto e por dois instantes distintos com velocidades coerentes. A fila avança normalmente. Enquanto falta essa confirmação, o bloqueio ocorre antes da escrita da órbita e das peças. A confirmação observada no receptor não prova que o remetente gerou as duas amostras depois de receber o controle.

As proteções adicionais de troca de piloto vinculam as duas naves da pausa, descartam uma perda dupla ambígua sem confirmação de posição e tratam a chegada de uma amostra no instante exato. O teste abrange o caso de a réplica ainda estar descarregada nos dois primeiros passos. A revisão mantém a proibição de reutilizar o par após descarregamento posterior.

## Voo 117 com a proteção ativa

O perfil do teste foi repetido com a versão 116. Os relógios e a sequência de descartes variaram entre as execuções.

1. O cliente do host reteve 31 tentativas de posicionamento. O primeiro par aceito cobria 40 ms, com 1,253 s de atraso interpolado e as duas travas confirmadas. O motor e o tanque permaneceram na nave. O convidado confirmou o desacoplador gasto mesmo com a contagem intermediária de peças do estágio superior. Isso reproduziu a ordem de mensagens que falhou no voo 99.
2. Na aplicação do par, a distância vertical em B passou de 47,770 para 41,744 m em 20 ms. A diferença estimada em relação a C passou de +6,83 m para +0,08 m, interpolando a separação nas leituras vizinhas em C. Essa correção abrupta de **6,03 m** na primeira entrega ainda precisa de solução. A altura aceita em B ficou cerca de 33 cm abaixo da interpolada no piloto de C. Essa ocorrência antecede o corte.
3. A ponte interrompeu a comunicação nos dois sentidos por 60,187 s, 4,505 s após a posse, a 28.444 m do terreno. B observou o bloqueio cerca de 2,04 s depois. As 482 leituras de pausa ficaram em 139,641234 s de tempo universal ao longo de 105,40 s reais. C2 assumiu a mesma nave. Houve uma aplicação e duas confirmações dos seis reservatórios. O host solicitou a retomada depois de os dois clientes confirmarem o controle. Na pausa, as altitudes das naves diferiam em 1.184 m.
4. Entre +1,04 e +1,06 s faltou o quadro exato em ambos os clientes. O valor direto de 20 ms de tela fica indisponível. No registro de física das peças de referência houve 3,830 m em B e 3,827 m em C2 no mesmo passo, uma diferença de 3,3 mm.
5. Os dois clientes prepararam imagens para os instantes +1,04 e +1,10 s. A separação vertical passou de 1.376,1158 para 1.387,6302 m em B e de 1.376,1393 para 1.387,5822 m em C2. A diferença entre os movimentos de 11,5144 e 11,4429 m foi de **7,15 cm**. Esses 60 ms do jogo ocuparam um intervalo de 220,8 ms reais entre quadros em B. O maior passo bruto de C2 foi de 7,7222 m em 40 ms. A travada no host merece investigação mesmo com posições próximas.
6. Nos 698 passos comuns de +1,06 a +15 s, os picos de erro tridimensional dos centros físicos foram 0,364 m na nave superior e 0,413 m no booster. Os percentis 95 foram 0,155 e 0,063 m. As duas primeiras leituras do voo completo continuaram ausentes. No último passo, o ajuste já estava sendo reduzido pela distância acima de 6 km. A medição termina antes de avaliar toda a retirada da compensação.
7. O convidado freou a partir de 2.824 m e tocou o solo a −0,817 m/s na vertical e 0,062 m/s na horizontal, com as 12 peças do booster. B terminou com as cinco peças em órbita de 78,837 × 83,334 km.

A saída gravou todos os 17 identificadores e os valores exatos das quatro baterias. A leitura offline do primeiro pacote confirmou os mesmos valores e recusou o controle negativo do voo 87. Essa leitura não substitui uma nova entrada de um cliente KSP. Na última observação da primeira sessão do convidado, o índice do estágio ativo era 1 e o do protótipo local era 0. C2 confirmou 1 em ambos antes de retomar. Falta verificar o efeito dessa diferença em outro ingresso.

Antes do corte, no primeiro cliente de C, a separação vertical também aumentou de 8,4805 para 11,2430 m em 20 ms na chegada da informação de ignição do estágio superior. Esse salto de 2,76 m é distinto da variação de 6,03 m em B. A mudança de aceleração prevista é uma hipótese para testar. A diferença de trajetória já estava crescendo enquanto cada cliente simulava o voo local. Falta comparar as forças aplicadas às peças.

O teste isolado das primeiras posições inclui o instante inicial do voo 113, uma única posição, duplicação, posse parcial, proprietário alterado, espera expirada e pares com velocidade incompatível. O voo 117 confirma a execução da proteção no cliente. A sequência exata do 113 ainda não foi repetida em jogo. A correção abrupta durante a entrega, uma possível posição antiga ao fim da espera e o comportamento durante mudanças de aceleração continuam em aberto.

## Voo 119 e cliente 121

O cliente do voo 117 foi repetido com medição passiva em um PC e servidor local. O experimento observou forças enfileiradas, posição e velocidade antes e depois da física em 500 passos do host B e 464 passos do primeiro convidado C. Nenhuma linha da sonda foi descartada. O jogo usou os mesmos motores e a mesma sequência de lançamento. A latência efetiva variou entre os voos.

### Antes da queda

Na cópia de B, o jato do estágio superior atingiu o booster em 22 passos de 20 ms, entre 147,9334 e 148,3534 s do universo. B ainda tinha a responsabilidade de atualizar o booster. O impulso vertical calculado foi de −26,264 kN·s, equivalente a −5,457 m/s. Descontando gravidade e arrasto da mudança de velocidade dos corpos rígidos, sobraram −5,444 m/s. Em C não houve impacto registrado e o resíduo ficou em +0,004 m/s. A medição do empuxo vem da soma de forças solicitadas. A confirmação independente vem da mudança de velocidade, sujeita a erro de amostragem do arrasto.

A última posição do booster aplicada em C tinha horário de 147,3734 s. B recusou nove posicionamentos. Quando finalmente aceitou o primeiro par de C, os horários eram 147,7674 e 147,8274 s. Ambos antecediam a ignição e a confirmação das duas permissões em C. A distância vertical entre os estágios em B recuou de 15,8938 para 13,2393 m. O erro vertical de separação B menos C passou de +2,8130 a −0,1235 m. A comparação entre telas usa interpolação de C em passos vizinhos de até 20 ms. O recuo local é uma leitura direta.

As duas permissões e duas mensagens crescentes não provam que o novo piloto herdou o último estado físico. É preciso transferir o efeito já integrado pelo piloto anterior, incluindo movimento angular e calor, sem somar o impulso pela segunda vez. A proposta de uma fronteira de tempo confirmada ainda está em teste isolado.

Mais tarde a idade das posições ultrapassou o limite de previsão de 1,5 s. Em três passos a idade chegou a 1,506, 1,526 e 1,546 s. O erro 3D entre os vetores de separação atingiu 14,1845 m. Uma extensão experimental em reprodução offline reduziu o pico a 0,1135 m nesses três passos, com erro de até 1,24 m na posição absoluta da raiz. A contraprova com frenagem imprevista de 20 m/s² durante 1 s elevou o erro de cerca de 4,1 para 10 m. O cliente mantém o limite anterior.

### Pausa, retorno e persistência

O corte começou 4,5 s após a tomada do booster, em subida, a 28.396 m do solo. O isolamento durou 60,198 s. A primeira leitura de pausa veio 1,581 s depois do corte efetivo. B manteve 517 leituras de pausa em 155,722590 s. A sessão nova C2 confirmou os seis reservatórios. A primeira aplicação e as duas verificações seguintes produziram uma única alteração. B pediu a retomada cerca de 111 s após o início da pausa.

| Medida após a retomada | Resultado |
|---|---|
| Passo de +1,04 a +1,06 s nas raízes | B 3,182728 m e C2 3,192006 m. Diferença de 9,278 mm |
| Mesmo passo nos centros armazenados | B 3,1748 m e C2 8,3408 m. Diferença de 5,166 m |
| Distância 3D máxima entre centros físicos em 698 passos comuns | 0,163 m no estágio superior e 2,613 m no booster |
| Cobertura | 748 de 750 passos com ambas as naves carregadas. Faltou também um quadro de renderização de C2 em +0,04 s |
| Resultado em voo | Contato a −0,816 m/s, booster pousado com 12 peças e estágio superior em órbita de 78,323 × 83,330 km com cinco |
| Leitura após fechamento | 17 identificadores de peça e quatro baterias conferidos em disco e na primeira resposta do protocolo. O controle negativo do voo 87 foi rejeitado |

O pico de 2,613 m ocorreu em +14,94 s. O intervalo entre os horários de posição passou de 40 ms a zero no mesmo alvo de 169,90259 s e a projeção perdeu a aceleração. Falta medir se o conteúdo integral dos dois pacotes era idêntico. A falta dos primeiros passos e do quadro impede aprovar a janela completa. O [ensaio perto do solo](p2-retorno-dupla.md) continua separado desta repetição em subida.

### Alterações posteriores ao voo

O cliente 121 mantém a proteção após 15 s se uma posição já foi rejeitada. A observação sem atividade continua expirando. Se houver mudança de velocidade durante a troca, aguarda 1× e exige uma nova referência. Solicita 1× pelo relógio compartilhado uma vez por revisão de velocidade em uma troca remota pendente. Se o host recuperar a atualização do booster abandonado, só retira a posição recusada quando nave, raiz, fila e fluxo ainda são os mesmos. Posições integralmente repetidas em voo alto preservam o par anterior. Correções no mesmo instante continuam válidas.

Foram aprovadas 469 verificações da réplica, 518 testes em Node e as verificações de relógio, controles, separação, acoplagem simulada, painel e retomada. A recompilação de controle reproduziu o cliente anterior. Esses resultados ainda não demonstram que o cliente 121 corrigiu a trajetória no jogo.

## Rotação do planeta e transferência do estágio

Nos voos 123 e 127 o convidado perdeu a conexão na subida, cerca de 4,5 s depois de assumir o booster. Cada voo usou duas cópias locais. O convidado voltou por outro processo do jogo e a simulação só continuou com a confirmação dos pilotos e a ordem de retomada. São ensaios diferentes do corte durante a frenagem do [voo 98](p2-retorno-dupla.md).

| Medida | 123 | 127 |
| --- | ---: | ---: |
| Isolamento do convidado | 60,244 s | 60,201 s |
| Corte até pausa observada no host | 2,104 s | 1,819 s |
| Tempo em pausa no host | cerca de 103 s | cerca de 108 s |
| Impactos do jato no host / convidado | 21 / 0 | 28 / 0 |
| Maior diferença lateral entre as raízes do booster até +1,06 s | 502,943 m | 0,012 m |
| Maior distância entre as posições físicas da nave superior de +1,06 a +15 s | 8,630 m | 0,049 m |
| Mesma medida no booster | 0,027 m | 0,031 m |
| Velocidade vertical no toque | −0,821 m/s | −0,817 m/s |
| Periastro × apoastro | 78,799 × 83,334 km | 78,792 × 83,334 km |

No 123, a última posição antes da pausa e o instante congelado diferiam em 2,744 s. O deslocamento previsto pela rotação de Kerbin foi de 502,846 m. A correção de até 300 m recusou o caso. No host o booster mudou 503,259 m na horizontal entre os passos 22 e 23. A falta de pareamento também adiantou a nave superior em um passo de física na réplica. Ao descontar um passo de movimento relativo, o resíduo ficou abaixo de 5 cm.

O cliente 126 exige uma segunda nave independente para aceitar uma correção maior. Verifica se as duas órbitas ainda estão sem física ativa, se o sinal e o tempo estimado coincidem e se a distância restante é pequena. O limite é de 560 m, 0,0009 rad e 3 s. No 127 bastou o caminho original de 14,167 m, com resíduo de 0,14 mm. Esse voo não exercitou a faixa ampliada.

Os dois voos tinham 698 passos comuns na janela dinâmica e 749 dos 750 passos esperados desde o começo, sem cobertura completa dos quadros. A conferência após fechar o jogo aprovou as 17 peças e as quatro baterias nos dois ensaios. As sondas não observaram um pacote de posição integralmente duplicado. A verificação desse caso continua restrita aos testes de código.

### Quem recebe o impacto

No 123 o host ainda escrevia a física quando o jato atingiu o booster. No 127 os 28 impactos ocorreram depois da troca, somente na réplica do host. O primeiro instante observado com folga geométrica nas duas fases do passo ocorreu 1,433 s depois da troca. Mesmo com as duas naves intactas, o destino do impulso e do calor não ficou comprovado. A transferência com confirmação da leitura do estado físico tem 641 verificações em um [modelo isolado](../tools/luna/tests/Handoff/README.md). Falta integrar o protocolo ao jogo e testar colisão, tempo e autoridade sem duplicar efeitos.

### Estágio do booster

No 123 o jogo reorganizou o índice de estágio de 2 para 1 ao selecionar o booster. Uma mensagem ainda válida do escritor anterior devolveu o índice a 2 antes de o convidado receber o controle. Não houve ignição. O [cliente 129](../tools/luna/time/StageHandoff.cs) preserva o índice local já reorganizado somente se reconhecer a mesma separação, o mesmo escritor, o desacoplador gasto, o motor desligado e a configuração de dois estágios durante a troca. A janela é de até 2 s a 1×. O restante da atualização continua no caminho do Luna. A execução da classe de atualização gerada reproduziu a falha anterior e passou em 192 verificações com a proteção.

### Segunda pausa inesperada no voo 130

No cliente 129 a primeira troca preservou o estágio 1. O monitor confirmou a reorganização, mas o pacote concorrente com o índice 2 não chegou nessa rodada. O host registrou 28 impactos do jato na réplica após a troca. O convidado não registrou impacto. O auditor de geometria recusou a janela completa porque a pausa caiu antes do último passo e houve uma mudança de tempo de 0,660 s.

O teste limitou a cadência dos dois clientes entre a troca e o corte. Foram 29 esperas por cliente, sem gravar o tempo do jogo. O salto de relógio no host foi de 0,640 s, abaixo do alvo de 1,75 a 2,95 s. O corte ocorreu a 27.749 m do terreno, 4,502 s após a troca. O host entrou em pausa em 2,109 s. O isolamento durou 60,165 s. Na volta, a posição foi corrigida em 117,177 m, com resíduo de 1,16 mm, no caminho de pequena rotação. O convidado aplicou os seis registros de recursos uma vez e recebeu os dois controles.

Depois da retomada a ponte do convidado registrou até 1,816 s de espera. O relógio voltou a pausar com o convidado ainda conectado. A automação rejeitou a autorização anterior e exigiu outra sessão mesmo para quem permanecia no voo. O painel do jogo tem um caminho de confirmação em voo que a sonda ainda não exercita. A auditoria de retomada recusou o segundo incidente. O ensaio terminou em pausa, sem pouso nem órbita confirmados. O servidor também guardou o motor como habilitado, embora o convidado o visse desligado no corte. Isso não demonstra empuxo nem consumo adicional.

## Entrega depois do último impacto

No voo 132, o pedido de controle foi feito na primeira oportunidade. A sonda recusou a entrega porque exigia o nome do planeta num objeto da fila do Luna que conserva o índice do planeta e omite o nome. Não houve corte de rede. O host manteve a atualização durante os 500 passos de física e recebeu 21 impactos. A primeira folga geométrica positiva apareceu 0,30 s depois do último impacto, no fim do passo 248. O host registrou 16.611 exceções em `SpaceCenterBuildingCollider.OnMouseOver` na plataforma e no início do voo. A causa dessa falha de interface permanece aberta. O voo 136 não repetiu a exceção.

Na repetição, a sonda exigiu que as duas naves, o índice recebido e a referência ao corpo celeste identificassem o mesmo Kerbin. Um nome presente e divergente continua sendo recusado. O pedido do convidado foi imediato. A requisição de controle só seguiu para o Luna após duas medições do host com o mesmo instante para os dois veículos, distâncias crescentes, margem para um passo de cada veículo e conferência local dos volumes de colisão. A sonda não desliga colisão nem calor. Esse comportamento ainda está restrito ao ensaio.

| Etapa do voo 136 | Evidência |
| --- | --- |
| Pedido e confirmação | 2,620 s até liberar o pedido e mais 0,320 s de jogo até o piloto obter os dois controles |
| Geometria | 1.000 leituras válidas em dez segundos. Dois pares de posições com idade de 239 ms. A menor folga do host até a troca foi 25,81 m além do alcance do jato nos 31 passos conferidos |
| Impactos | 21 no host antes da prova, zero depois e zero no convidado |
| Diferença física na entrega | Pico interpolado de 0,896 m, até 0,114 m nos 1,5 s seguintes. Diferença de orientação de até 10,63° |
| Interrupção | A 28.811 m do terreno, 4,504 s após assumir. Isolamento de 60,194 s |
| Pausa | Primeira observação no host em 1,825 s. O mesmo instante em 507 observações durante cerca de 102 s |
| Retorno | Nova sessão. Seis recursos conferidos e aplicados uma vez. Deslocamento de 13,273 m corrigido antes da liberação, com resíduo de 0,14 mm |
| Liberação de +1,04 a +1,06 s | A separação vertical observada em Update mudou 4,024 m no host e 3,951 m no convidado. A diferença foi de 7,26 cm, ou 1,00 cm usando as raízes das peças |
| Janela comum de +1,06 a +15 s | 698 passos dinâmicos. Erro de até 5,14 cm na nave superior e 37,59 cm no booster. A diferença lateral inicial do booster atingiu 1,02 cm |
| Frenagem e pouso | Frenagem iniciada a 2.845 m com velocidade vertical de −307,09 m/s. Toque a −0,822 m/s e velocidade lateral de 0,059 m/s, sem paraquedas |
| Órbita e gravação | 80,072 × 83,339 km. Duas saídas, 17 peças e quatro baterias confirmadas em disco e no primeiro envio do servidor. O controle negativo do voo 87 foi rejeitado |

O voo 136 tem 748 de 750 passos com as duas naves carregadas. A nave superior ainda não estava disponível no convidado nos dois primeiros passos. Também faltou uma leitura do quadro a +0,04 s. Os dois verificadores gerais continuam reprovando essas lacunas. Aos 16 s, fora da janela padrão de 15 s, a diferença física do booster chegou a 2,557 m. O limite de velocidade da compensação começou a reduzir a correção antes de 6 km e o limite de idade ganhou importância depois. No passo 800, os 8 m aplicados deixaram parte do movimento relativo de 10,58 m sem compensação.

### Ignição e segunda pausa

No voo 130 a divergência de ignição já existia antes da primeira entrega. O host manteve o motor habilitado e potência zero. O primeiro convidado continuou com motor desabilitado mesmo depois de receber os controles. Ao voltar, leu o estado de ignição do host. O [observador de ignição](../tools/luna/time/EngineWitness.cs) compara o pacote, a imagem validada, o estado guardado e a peça local. A observação só funciona no laboratório e não habilita o motor.

O [painel](../tools/luna/time/PanelGuards/PanelTests.cs) confirmou em memória que uma segunda pausa no mesmo voo exige outro clique. O [servidor](../tools/luna/time/RecoveryHostTests.cs) antes rejeitava até uma prova nova se a sessão interrompida continuasse conectada. A correção exige que a prova esteja ligada à amostra entregue, à identidade da sessão e à nave ativa com ambas as travas. A perda de conexão antes da confirmação invalida o aviso anterior. Passaram 16 cenários de sessão, incluindo perda de controle, clique antigo, troca de foco e desconexão após a retomada. O voo 136 usou o servidor anterior. Ainda falta repetir a segunda pausa em jogo.

## Voo 142 • duas interrupções no mesmo lançamento

O teste usou o servidor com a correção de reconfirmação e o cliente com a compensação de um passo de física enquanto as duas naves continuam se afastando. A sonda aguardou duas posições fora do alcance do jato antes de pedir a primeira transferência. Houve 21 impactos de exaustão antes da entrega e nenhum depois. As colisões permaneceram ativas.

| Evento | Medição |
| --- | --- |
| Perda após a entrega | Aos 4,506 s de pilotagem, a 28.832 m do terreno, em subida de 262,52 m/s, sem empuxo. Isolamento de 60,203 s |
| Primeira pausa | Host parou após 1,859 s. 583 observações no mesmo instante do universo. As primeiras 17 precederam a confirmação da queda pelo transporte. O servidor mudou o aviso ao perder a sessão |
| Primeira retomada | Novo processo do convidado. Somente o aviso atualizado foi confirmado. Seis recursos conferidos. Ajuste de meridiano de 15,19 m com resíduo de 0,18 mm |
| Segunda perda | Aos 17 s após retomar, o booster ainda subia a 95,42 m/s, a 32.085 m do terreno. A ponte do convidado descartou 115 pacotes de ida e 146 de volta em 2,615 s, sem encerrar a nova sessão |
| Segunda pausa | Host parou após 1,968 s. Relógio fixo em 158,8334083 s durante 166 leituras do host e 161 do convidado. Estágio superior a plena potência e booster sem empuxo. O convidado confirmou a nave novamente. Nova confirmação dos dois lados e comando explícito do host |
| Segunda retomada | Mesma revisão e instante do universo nos dois clientes, com 23 ms entre observações no PC. O host ficou parado 33,425 s. O convidado continuou no processo reconectado |
| Resultado | Frenagem iniciada a 2.839 m e −306,95 m/s. Pouso propulsivo a −0,822 m/s, lateral de 0,060 m/s, com 12 peças. Estágio superior em órbita de 80,059 × 83,339 km com cinco peças. 17 peças e quatro baterias conferidas no disco e na primeira resposta de sincronização. O controle antigo foi rejeitado |

### O que mudou na posição

A [medição até 16 s](../tools/luna/check-phase.mjs) tem 799 dos 800 passos após a primeira liberação. Falta a primeira leitura conjunta. Entre +14,20 e +16,00 s há 91 de 91 passos. O pico tridimensional do booster visto pelo host caiu de 2,557 m no voo 136 para 0,0214 m. O pico da nave superior vista pelo convidado caiu de 2,398 m para 0,0516 m. A confirmação do host que fecha essa janela só é aceita uma vez, com a mesma sessão, os dois identificadores e tempo coerente. O validador de uma pausa continua reprovando o registro integral com duas interrupções.

Na segunda pausa, as réplicas já carregadas ficaram com alturas antigas. A do estágio superior ficou cerca de 753 m abaixo da leitura do piloto. A do booster ficou cerca de 34 m acima. A +0,22 s da segunda liberação, para a mesma hora do jogo arredondada ao milissegundo, as diferenças em Update eram +11,5 m e −12,0 m, respectivamente. Isso é compatível com um passo relativo de 20 ms a cerca de 596 m/s. As leituras espaçadas de Update não medem o salto em uma imagem. A segunda pausa requer uma nova associação com as duas naves já em física, prova da origem dos dados e registro por passo e por quadro. Não reutilizar a autorização do primeiro incidente.

O observador de ignição confirmou motor armado no pacote, na versão validada e na memória do mod, mas desarmado na peça do primeiro convidado. A troca de foco mudou a revisão antes de receber as duas travas. Um estado com mais de seis segundos não basta para mudar a ignição. O ensaio não forçou o motor. A frenagem ocorreu depois da reconexão, já com o estado armado.

## Voo 153 • transferência interrompida pelo inventário

A nova mensagem opcional do [servidor](../tools/luna/time/RecoveryHost.cs) identifica as duas naves imediatamente antes da retomada. Requer as mesmas sessões, identidades e travas de controle e de atualização, um único incidente com recuperação pelo próprio piloto e confirmações recentes. Não altera o pacote normal do relógio. Nunca autoriza assumir o controle. Cada cliente confere o instante pausado, a sequência, a revisão, os objetos em física e a trajetória dos dois veículos antes de compensar um passo da réplica. Se essa confirmação faltar, a retomada normal continua. A [regressão do servidor](../tools/luna/time/RecoveryHostTests.cs) cobre 33 casos do aviso. O [teste de posição](../tools/luna/time/SurfaceGuards/SurfaceTests.cs) contém 5.487 verificações ao todo.

Nesta rodada a transferência do booster parou antes do primeiro corte. As telas se afastaram até cerca de 1,93 s durante a subida, e a defasagem caiu para cerca de 6 ms aos 50 s. Os clientes e as pontes sofreram esperas simultâneas. Não foi possível atribuí-las a um processo específico.

O inventário periódico do Luna coincidiu com o desacoplamento. A imagem do booster chegou com horário 127,60 s. Outra cópia chegou 49 ms depois, com tempo zero, sem motivo de envio e sem recarga forçada. Ambas tinham 12 peças e foram classificadas como estrutura inalterada. A conferência de contagem e a confirmação de separação do estágio superior chegaram com horários 127,98 e 128,06 s. A proteção descartou o evento por ordem incompatível, e a sonda recusou a entrega. O teste foi encerrado sem simular a queda de conexão.

O [tratamento do inventário](../tools/luna/time/SpentDecoupler.cs) admite uma única cópia sem horário do booster após a imagem original. Exige a mesma estrutura, os identificadores de origem, os estados do motor e do desacoplador e o contexto de autoridade. A cópia não substitui a confirmação original nem estende o prazo. A verificação em memória reproduz a sequência. Para confirmar especificamente essa correção em voo, o registro precisa mostrar a segunda imagem sem horário.

## Voo 156 • separar a defasagem da pausa do movimento pós-física

Duas instâncias Retooled na mesma máquina, dois processos sucessivos do convidado, um servidor local. Latência simulada de 30 a 50 ms por sentido e perda programada de 1%. A sonda esperou duas posições fora do jato antes de pedir a troca de nave. Nos 29 passos de conferência, separação mínima de 24,262 m na troca de controle. Os 21 impactos do jato precederam a troca. O convidado assumiu a cerca de 28 km do solo. Esta rodada não recebeu a cópia extra de inventário.

O corte durou 60,196 s. Começou 4,506 s após a transferência, a 28.788 m do solo, em subida a 263,970 m/s, com o motor sem empuxo. O host congelou em 1,824 s. O convidado voltou em outro processo e recebeu uma aplicação dos seis recursos. A janela da primeira retomada registrou 798 de 800 passos em comum. Faltaram os dois iniciais. Nos 91 passos de +14,2 a +16 s os picos físicos foram 0,0215 m no booster e 0,0514 m no estágio superior. O verificador da janela completa continua sinalizando a falta de amostras e a segunda retomada.

Aos +17 s de jogo houve um novo corte de 2,621 s, a 32.146 m de altitude e 97,202 m/s de subida. A sessão sobreviveu. Houve nova pausa, renovação da confirmação e liberação explícita após 20,62 s. Os dois clientes retomaram no mesmo instante do jogo com diferença de 5,2 ms no relógio local. O booster iniciou a frenagem a 2.845 m do solo, tocou a −0,822 m/s com as 12 peças e permaneceu pousado. O host colocou as cinco peças superiores em órbita de 79,172 × 83,336 km. A [auditoria dos dois cortes](../tools/luna/check-repeat.mjs) passou. A releitura confirmou 17 identificadores e quatro baterias em disco e na primeira resposta. O controle com baterias antigas foi recusado.

A sonda mediu os centros físicos das quatro representações em 150 passos consecutivos de 20 ms após a segunda pausa. Cada comparação usa a nave do piloto como referência, no mesmo instante do jogo. O erro na pausa e a variação do vetor de erro até a primeira imagem são grandezas distintas do erro depois da integração.

| Réplica | Erro 3D em pausa | Variação do erro na primeira imagem | Erro no passo 1 | P95 após a física | Pico após a física |
| --- | ---: | ---: | ---: | ---: | ---: |
| Booster no host | 41,486 m | 53,038 m | 11,741 m | 13,095 m | 13,163 m |
| Estágio superior no convidado | 709,930 m | 721,646 m | 11,718 m | 12,928 m | 12,996 m |

O alvo gravado já estava perto do resultado do piloto. A integração seguinte avançou a réplica mais um passo relativo. Em paralelo, a posição exibida durante a pausa continuou antiga. As duas telas passaram do aviso 1086 para a retomada 1088 em quadros consecutivos. Não havia registro do envio do aviso auxiliar. A hipótese de que o quadro 1087 foi recebido e substituído antes do painel é reproduzível em memória, sem comprovação do envio naquela execução.

O [cliente](../tools/luna/time/ClockClient.cs) passou a conservar o último quadro pausado para a primeira mensagem ativa. Se o painel ainda exibe a mensagem imediatamente anterior, a [verificação](../tools/luna/time/Wire.cs) exige a referência recebida, sessão, revisão, aviso, instante, alertas, amostra, nave, piloto e prontidão correspondentes. O aviso da rede continua exigindo a sequência exata e só vale uma vez. A prova de combustível continua vinculada ao quadro realmente aplicado pelo painel. O servidor registra a etapa de envio e os clientes registram a recepção e o consumo. As verificações em memória incluem 31 casos de entrega agrupada, 5.583 verificações de posição e 1.498 de inventário.

## Voo 159 • entrega da cópia extra e ativação da compensação

Repetição em duas instâncias locais com o mesmo perfil de rede e os mesmos dois cortes. A decolagem aguardou a estabilização a 1×. A diferença de relógio estimada pelas últimas amostras na liberação foi 2,9 ms. A sonda solicitou uma sincronização de inventário na primeira entrega do booster. O cliente registrou a imagem inicial, a cópia de horário zero 199 ms depois, a confirmação do estágio superior e uma única aplicação do desacoplamento. A rotina periódica também estava ativa. A resposta não carrega um identificador que permita atribuí-la ao pedido da sonda. A sequência que bloqueou o voo 153 foi reproduzida e aceita.

A sonda esperou 2,740 s para liberar a troca, com 37 amostras de geometria e distância mínima de 24,289 m na conferência. Os 21 impactos do jato precederam o controle. Na primeira entrega a ignição ainda estava ativa na origem e desativada na peça local. A mudança de revisão impediu o uso do registro antigo. O teste não forçou a ignição.

O primeiro corte ocorreu 4,504 s depois de assumir, em subida a 262,741 m/s e 28.822 m do solo. O host entrou em pausa após 1,853 s. Foram 60,246 s de isolamento e 128,05 s de pausa no host. O convidado retornou em novo processo, reconciliou os seis recursos uma vez e recuperou o motor armado. A correção de rotação de 11,666 m teve resíduo de 0,00019 m. Na primeira retomada houve dados comuns em 799 dos 800 passos. O primeiro ficou incompleto. Nos 91 passos finais da primeira janela de 16 s os picos de erro foram 0,0215 m no booster e 0,0516 m no estágio superior.

O segundo corte durou 2,607 s e começou aos +17 s, a 32.152 m de altitude e 95,910 m/s de subida. A segunda pausa durou 21,19 s no host. Após novas confirmações, os dois clientes retomaram no mesmo instante do jogo, separados por 15,8 ms de tempo local. O servidor enviou o aviso no quadro 1368 e os dois clientes o aceitaram antes da retomada 1369. Ambos já exibiam o 1368. O caminho com painel atrasado em um quadro foi testado em memória. Não se repetiu em voo desta vez.

| Réplica | Erro 3D em pausa | Variação do erro na primeira imagem | Erro no passo 1 | P95 após a física | Pico após a física |
| --- | ---: | ---: | ---: | ---: | ---: |
| Booster no host | 24,639 m | 24,482 m | 0,162 m | 0,021 m | 0,162 m |
| Estágio superior no convidado | 619,692 m | 620,637 m | 0,946 m | 0,146 m | 0,946 m |

Os 150 passos consecutivos por lado tiveram alinhamento e escrita. Os picos após a física coincidiram com os picos nos quadros apresentados. Não houve deslocamento em quadros sucessivos com o mesmo tempo de jogo após a primeira integração. O pior passo dos dois lados foi o primeiro. O critério experimental de pico de 1 m e P95 de 0,25 m passou para a trajetória posterior. A transição da imagem congelada falhou. A fila já contém posições do instante pausado quando a física retorna. Uma atualização anterior à liberação exige autenticar a posição de cada piloto e proteger as naves contra mudanças de controle ou colisão. A confirmação atual não concede essa permissão.

Do segundo ao último passo, o maior erro foi de 0,155 m no host e 0,491 m no convidado. O próximo ajuste usa a velocidade de duas amostras idênticas do instante da pausa unicamente para calcular a posição prevista no primeiro passo. Não altera a velocidade de nenhuma nave. A proteção exige um passo de tempo desde a pausa, a mesma sessão, fluxo de posições e controle, os dois veículos em subida e divergência limitada. A aplicação continuada dessa mudança piorou as 149 medições seguintes na projeção linear do estágio superior. O [teste de posição](../tools/luna/time/SurfaceGuards/SurfaceTests.cs) passou em 5.823 verificações com os 32 cenários adicionais. Este ajuste ainda não estava no voo 159.

Frenagem a 2.845,5 m do solo, descida a 307,06 m/s e contato vertical a −0,822 m/s. A nave pousada conservou 12 peças. As cinco restantes ficaram em órbita de 79,177 × 83,336 km. A gravação de ambos os pilotos usou o mesmo instante do jogo. O [teste de releitura](../tools/luna/time/ExitChecks/Test-Readback.ps1) conferiu as duas saídas, 17 peças e quatro baterias no disco e na primeira resposta de sincronização. O controle com recursos desatualizados foi rejeitado.

## Voo 162 • recarga da nave durante o desacoplamento

O convidado não chegou a assumir o booster. Antes da separação, os clientes registraram o mesmo número de mensagem do relógio com 4,8 ms de diferença local. O convidado estava cerca de 0,96 s atrás no jogo. A resposta à tecla de estágio levou 150 ms no host e 743 ms no convidado. Isso mede o caminho completo da aplicação. Não permite identificar uma perda de pacote específica.

O servidor registrou 17 peças divididas em cinco e 12. No convidado, chegou primeiro a redução periódica do estágio superior. A imagem do booster veio 99 ms depois, com o mesmo horário de jogo. Cerca de 517 ms após o primeiro recebimento, o Luna recarregou o estágio superior com cinco peças e, 35 ms depois, carregou o booster de forma independente. Durante a recarga houve uma correção do relógio de +2,267579 s. Faltou o registro da separação nas 17 peças originais. O controle continuou com o host. Os 22 impactos do jato registrados no host foram posteriores à falha. As duas cópias foram encerradas antes de qualquer corte. A rodada não mede a retomada.

A ordem exata de entrada do evento de separação na fila do cliente não foi registrada. O Luna usa filas diferentes para processar os eventos e as imagens completas. Uma atualização que substitui a nave de 17 peças pela de cinco pode retirar o desacoplador antes de o evento usá-lo. A [proteção de carregamento](../tools/luna/time/SplitSeat.cs) mantém temporariamente a imagem reduzida na fila original. Exige a nave ativa compartilhada, o mesmo controlador remoto nas duas travas, voo a 1×, relógio recente e um subconjunto estrito das peças que ainda inclua a raiz. O limite é 250 ms de tempo real e menos de um segundo de idade no jogo. A espera termina se a estrutura mudar, a autorização deixar de valer ou o prazo expirar. Só o evento real pode comprovar a separação.

Os [testes de fila](../tools/luna/tests/QueueOrderTests.cs) simulam as duas ordens de chegada, ambas as imagens com o mesmo horário e a confirmação do estágio superior meio segundo depois. Conferem a divisão em cinco e 12 peças, uma aplicação, o prazo e a recusa de posse sem prova.

## Voo 164 • encerrado na primeira pausa

O convidado assumiu o booster com as duas travas e 12 peças. A ignição na primeira entrega continuou divergente. A conexão foi interrompida 4,504 s depois, em subida a 28.976 m do solo. A pausa no host veio após 1,877 s e a sessão do convidado expirou. A execução foi encerrada nesse ponto para limitar o consumo de recursos. Não houve reconexão nem pouso nesta rodada. O log não indica que a espera pela redução do pai tenha sido necessária. A ordem do voo 162 permanece comprovada em memória. O ajuste de velocidade do primeiro passo ainda requer confirmação em voo. Houve exceções em SpaceCenterBuildingCollider.OnMouseOver no host que precisam de triagem. As duas cópias do laboratório foram restauradas.

## Como conferir

Nos voos 156 e 159, o [verificador da segunda retomada](../tools/luna/check-release.mjs) aceita os dois arquivos Z com as 83 colunas da sonda do laboratório. Requer o cliente do estágio superior primeiro, o convidado que recuperou o booster depois, 150 passos consecutivos, leitura antes da física, recebimento de posição, escrita, leitura depois da física e ligação a cada quadro exibido. A janela começa no último estado congelado medido. Não cobre toda a interrupção, nem comprova sozinha que o aviso chegou. Conferir separadamente o envio no servidor, a recepção, a validação e a ativação nos dois clientes.

O comando retorna 0 quando passam os dois critérios, 1 quando há falha ou resultado parcial e 2 quando a evidência é inconclusiva. O resultado geral dos voos 156 e 159 é 1. Só o 159 passou no critério dos passos. Os testes sintéticos não dependem do jogo.

Com os arquivos de texto arquivados de B e da segunda sessão C2, use os [passos de física](../tools/luna/check-near.mjs), os [quadros](../tools/luna/check-update.mjs) e a [diferença entre as posições físicas](../tools/luna/check-phase.mjs). Os registros, identificadores e capturas dos voos ficam fora do Git.

```powershell
node --test tools/luna/tests/check-update.test.mjs tools/luna/tests/check-phase.test.mjs
node tools/luna/check-near.mjs $B110 $C2_110
node tools/luna/check-update.mjs $B110 $C2_110
node tools/luna/check-phase.mjs $B105 $C2_105 $B110 $C2_110
node tools/luna/check-phase.mjs --through-16 $B159 $C2_159
node tools/luna/check-repeat.mjs --round $network159
node tools/luna/check-release.mjs $Z_B159 $Z_C2_159
node --test tools/luna/tests/check-release.test.mjs
pwsh -NoProfile -File tools/luna/time/SurfaceGuards/Test-Surface.ps1
```

Nos voos 105 e 110 os dois primeiros verificadores de registros retornam 1. Os campos de cobertura informam o motivo. O comparador físico pode retornar 0 se a janela dinâmica estiver integralmente coberta. O campo `wholeFlight` preserva a reprovação da janela maior.

### Pendências para validar a base

- Repetir a primeira entrega com atraso próximo de 1,35 s, troca de aceleração, entrada de um terceiro piloto e falta de uma segunda posição até o fim da janela de proteção de 15 s. Verificar a continuidade da trajetória em vez de confiar só no intervalo e nas velocidades.
- Investigar as esperas simultâneas nos clientes e nas pontes. A sonda de escrita mediu esperas superiores a 500 ms em ambos os clientes, com zero linhas descartadas nos voos 105 e 110. A origem ainda não foi isolada.
- Repetir em dois computadores com trajetórias, cortes e taxas de quadros diferentes. Estes voos não validam Radmin VPN real, integração de campanha ou uso com o Homestead Lite.
