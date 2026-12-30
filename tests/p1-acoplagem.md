# P1 • Relógio e acoplagem no Retooled

**T02 e T04 continuam em aberto.** O protótipo corrigiu a gravação das portas no ensaio local. Por alguns instantes, o observador ainda recebeu conjuntos de peças incompletos ou repetidos. Não usar uma campanha real.

## Ambiente e método

- Luna 0.29.2 do [primeiro ensaio](p1-retooled.md), dois clientes Retooled 1.13.0.11134 no mesmo Windows, servidor em loopback e Sandbox separado por rodada. Sem campanha, Homestead, Steam, VPN ou outro computador.
- Duas sondas de três peças cada, com núcleo OCTO, bateria e Clamp-O-Tron. Conjunto inicial de 420 EC. Sem tripulação, propulsão ou geração de energia. As portas começaram empilhadas em `PreAttached`. O ensaio que as carregou em `Ready` foi descartado antes de testar a manobra.
- O piloto abriu o voo, usou a função de órbita do jogo a 120 km sobre Kerbin e separou as metades. O instrumento ajustou posição, orientação e velocidade para um vão de 0,85 m e fechamento a 0,09 m/s. A captura usou a física do jogo. Houve assistência de posicionamento, por isso o ensaio não valida rendezvous livre nem ausência de impulsos espúrios.
- O segundo cliente começou no centro espacial, passou ao voo na mesma nave, saiu e reconectou. Um piloto enviou os comandos. Após a saída dos dois e a gravação, o servidor reiniciou no mesmo universo e um cliente voltou ao voo.
- O ensaio usou identificadores sintéticos e consultas externas de horário desativadas no cliente e, a partir da segunda rodada, também no servidor. No controle inicial o início do universo ficou 110 s à frente da hora do PC e a primeira entrada exibiu tempo negativo. A diferença de fontes de horário é uma hipótese. Não houve leitura direta do desvio NTP. Com a mesma fonte local, o tempo inicial foi positivo. O build normal mantém as opções de rede do Luna.

## Antes e depois

| Rodada | Evidência |
|---|---|
| Sem correção | O piloto via `Docked`. Dois salvamentos após a segunda união ainda tinham `Acquire`. Depois de reconectar, o observador mostrou `Docked (same vessel)` e, em outra captura com ambos em voo, ocorreu uma `NullReferenceException` em `Part.AddForceAtPosition` na máquina de estados da porta. |
| Envio estabilizado | O arquivo do servidor e o cliente que voltou ao voo mostraram o par `Docked (docker)` e `Docked (dockee)`. Na separação, o observador manteve uma porta em `Docked` mesmo com mais de 10 m de distância. |
| Envio e recepção corrigidos | Três capturas, duas desacoplagens após a primeira captura e uma separação inicial. As duas portas voltaram a `Ready` nos dois clientes, inclusive após reconectar. As três uniões gravaram os seis `flightID` e os dois papéis corretos. Nenhuma linha `[EXC]` nos quatro registros do KSP da rodada. Persistiram o aviso de resolução de `LmpClient.XmlSerializers` e as normalizações de DiscoveryInfo. |

O último arquivo antes do reinício continha 413,121 EC e o cliente leu 413,121 EC no centro espacial. As 73 amostras após reiniciar preservaram os seis IDs. A carga do piloto caiu de 420 para 412,981 EC sem aumentos entre amostras. A observação de recursos em instantes diferentes não prova igualdade exata por quadro. O relógio do universo avançou durante a ausência dos clientes. O requisito de pausa continua aberto.

## Falha de composição durante a transição

O [verificador](../tools/luna/check-parts.mjs) compara cada amostra com os seis IDs de voo iniciais. Os registros de naves foram tomados a cada 0,4 s aproximadamente. As janelas abaixo medem da primeira amostra incorreta à primeira correta seguinte. A duração exata entre quadros é desconhecida.

| Visão | Amostras divergentes / total | Observação |
|---|---:|---|
| Piloto | 0 / 424 | Mesmos seis IDs, divididos em dois grupos de três ou juntos |
| Observador antes de reconectar | 1 / 213 | No centro espacial, nove peças contadas na separação inicial. Voltou a seis em 0,417 s |
| Observador após reconectar | 3 / 131 | Em voo, duas amostras com nove na separação, recuperação em 0,827 s. Uma com três na união, recuperação em 0,407 s |
| Retorno após reinício do host | 0 / 73 | Seis peças em uma nave |

Os registros incluem mudanças locais de `persistentId` durante recargas. A estabilidade de `flightID` ao fim da manobra não garante a de `persistentId`. Uma contagem temporária de nove no receptor pode inflar a soma aparente de recursos. O KSP não registrou esse excesso no piloto. A sonda só escreve amostras quando há pelo menos uma nave selecionada, portanto uma ausência total requer evento explícito no próximo instrumento.

## Relógio

O cronômetro do Mono tinha uma origem diferente em cada processo. Os números abaixo usam `QueryPerformanceCounter / QueryPerformanceFrequency` no mesmo PC. O [comparador](../tools/luna/clock-pair.mjs) mede a diferença absoluta da hora do jogo no mesmo instante, a 1× e no mesmo subespaço. Só interpola o segundo cliente em trechos contínuos da mesma cena com intervalo de até 0,7 s. A e B podem estar em cenas distintas. Valores em ms. O corte de 250 ms é uma referência de diagnóstico local.

| Janela da coleta em segundos | Pares | Mediana | P95 | Máximo | Acima de 250 ms |
|---|---:|---:|---:|---:|---:|
| Centro espacial, controle 11461–11491 | 289 | 36,9 | 49,2 | 55,5 | 0 |
| Entrada em voo, versão final 12021–12032 | 99 | 84,0 | 738,0 | 915,6 | 31 |
| Dois em voo, separação e nova captura 12054–12102 | 464 | 6,2 | 45,1 | 58,2 | 0 |
| Dois em voo após reconectar 12146–12173 | 261 | 34,6 | 51,1 | 55,3 | 0 |

O maior intervalo de coleta durante a entrada em voo foi 0,743 s. Durante as duas janelas de manobra ficou abaixo de 0,108 s. Essas diferenças não medem latência da rede. O salto anterior de 38 s coincidiu com uma lacuna de quadros. Nenhum teste de alarmes, warp coletivo ou troca de SOI foi feito.

## Próxima prova

1. Tratar no receptor a nave anterior e as novas como uma única mudança de composição. Repetir com atraso, inversão de ordem e mensagem repetida. Exigir zero amostras inválidas, inclusive em voo com troca de piloto.
2. Tornar a gravação recuperável. Na versão atual, `HandleVesselCouple` remove a nave menor antes da próxima gravação periódica da principal. Observamos em disco apenas a principal com três peças, depois seis após o backup. O servidor não possui diário para recuperar essa operação. Um reinício após salvar não cobre uma queda nesse intervalo. Testar interrupção somente em universos descartáveis, exigindo duas naves de três peças ou uma de seis.
3. Repetir com tripulação, dois PCs, controle compartilhado e os [cenários de aceitação](aceitacao.md) antes de avançar para o perfil da Lite.
