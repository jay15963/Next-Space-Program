# T11 • Waterfall e falha de rede durante a separação

**Resultado da nova rodada.** O [voo 23](#correções-da-posição-e-do-swivel) passou nas verificações de separação, distância, Waterfall e pouso no mesmo PC. O salto no convidado caiu de 4,94 para 0,46 m. O voo 22 reproduziu uma segunda falha e motivou o ajuste de tempo do booster.

**Rodada original.** Os três voos chegaram à órbita e ao pouso sem explosão. Houve um salto na tela do convidado durante a recuperação de uma das interrupções. O Swivel teve falhas breves de exibição. A causa exata da perda de peça no [voo anterior](p2-rede.md) continua aberta.

## Como foi feito

Dois clientes KSP Retooled e o servidor Luna 0.29.2 rodaram no mesmo PC, a 1×, com a nave de 17 peças do [ensaio de pouso](p2-pouso.md). Foram usados Waterfall 0.11.0, Stock Waterfall Effects 0.8.0, B9PartSwitch e ModuleManager 4.4.0 em cópias descartáveis. Os ensaios usaram a escala desse laboratório. O Homestead Lite completo, o Radmin e a campanha ficaram fora do teste.

A ponte UDP do convidado acrescentou 40 ms por direção, com variação de 10 ms e perda aleatória configurada em 1%. O atraso médio observado na fila ficou próximo de 47 ms por direção nos dois voos novos. Cada ensaio teve uma interrupção bidirecional de 1,2 s que descartou inclusive os datagramas ainda na fila. O host manteve ligação direta com o servidor. A sessão do convidado permaneceu aberta. Uma queda com saída do servidor, pausa e nova autenticação exige outro ensaio.

| Medida | Controle 19 | Voo 20 | Voo 21 |
|---|---:|---:|---:|
| Cliente | anterior, 84bc5d7 | novo | novo |
| Início do corte desde a separação em A | 4,385 s | 4,453 s | 0,145 s |
| Pacotes descartados pelo corte | 127 | 142 | 141 |
| Maior diferença entre telas antes de B assumir | 0,349 m | 0,267 m | **4,833 m** |
| Maior passo entre quadros em B até assumir | 0,371 m | 0,231 m | **4,939 m** |
| Maior diferença entre telas nos 3 s após assumir | **5,801 m** | 0,799 m | 0,813 m |
| Periastro e apoastro em km | 78,59 × 83,33 | 78,39 × 83,33 | 78,40 × 83,33 |
| Velocidade vertical ao tocar o chão | −0,467 m/s | −0,497 m/s | −0,392 m/s |
| Peças salvas em órbita e em solo | 5 + 12 | 5 + 12 | 5 + 12 |

A e B representam host e convidado. A separação foi medida pelo primeiro evento `UPPER` em A, perto de 25,3 km. B pilotou o booster após a transferência de controle. O servidor preservou os identificadores e saldos finais de combustível. O booster pousou em pé sem paraquedas. Durante a frenagem os veículos já estavam longe demais para observar o efeito do outro piloto de perto.

## Posição e risco de colisão

O cliente usa a variação das velocidades de superfície para estimar aceleração acima de 1.000 m, limitada por velocidade, altura e tempo. Corrige também o erro da interpolação linear durante uma lacuna. Ignora atualizações ligeiramente anteriores ao alvo em voo no mesmo corpo e referencial. A previsão continua limitada a 1,5 s. Faltam testes na transição de 1.000 m e em lacunas maiores que o limite.

As medições comparam a distância entre os centros dos dois veículos no mesmo tempo universal, interpolando a leitura de A nos quadros de B. O salto mede a mudança dessa distância entre quadros consecutivos de uma única tela. O valor de 4,94 m em B ocorreu depois do primeiro segundo. O antigo salto de 4,89 m em A no instante da divisão não reapareceu. A teve passos de cerca de 1 cm no primeiro segundo dos três voos.

- **Voo 20.** O corte começou 0,517 s após B assumir e 0,269 s após a ignição do Terrier. O pico nos primeiros três segundos caiu de 5,80 para 0,80 m entre o controle e a versão nova. O medidor de menor frequência registrou 5,45 e 0,54 m nessas mesmas janelas. Foi uma comparação entre voos separados. A sequência de pacotes efetivamente entregue varia.
- **Voo 21.** O corte começou antes de B assumir. No retorno da conexão, B recebeu a posição nova do estágio superior antes da primeira atualização do booster nessa janela. Entre UT 132,726 e 132,846 s, a distância em B caiu até 3,522 m e voltou a 8,461 m em um quadro. A permanecia perto de 8,36 m. A ordem de atualização é uma hipótese para a discrepância. O ensaio não permite afirmar que houve contato físico. O verificador ampliado reprova esse voo, embora o teste do primeiro segundo e a medição após a troca passem.

## Efeitos dos motores

O cliente anterior só acionava os efeitos originais. Os dois motores foram convertidos para `ModuleEnginesFX` pelas configurações do Waterfall. Agora a réplica pode usar o controlador visual `throttle` de `swivelFX` e `terrierFX`, sem acionar outro motor. O controle local é preservado e a substituição visual expira em até 550 ms sem renovação. Não há dependência obrigatória da DLL do Waterfall.

A sonda consultou o controlador e a propriedade `_Brightness` de materiais ativos, além de registrar o empuxo e tirar capturas. A verificação estrita da subida começa 0,8 s após o comando de lançamento e termina 0,5 s antes do corte do Swivel.

| Observação no convidado | Controle 19 | Voo 20 | Voo 21 |
|---|---:|---:|---:|
| Amostras com brilho do Swivel | 0/468 | 451/452 | 425/429 |
| Swivel com brilho e controlador remoto ativo | 0/468 | 450/452 | 421/429 |
| Terrier em queima estável com conexão disponível | sem brilho | 166/166 | 174/174 |
| Leituras com empuxo na réplica dos motores de A | 0/1.431 | 0/1.400 | 0/1.363 |

Nos dois voos novos o Swivel falhou no critério de continuidade total. No voo 20 houve uma amostra escura e outra ainda iluminada com o controlador já liberado. A amostra escura coincidiu com uma lacuna na recepção de efeitos e uma janela de atraso de até 656 ms na ponte. O Terrier apagou durante o corte programado e voltou a aparecer na amostra de 0,283 s após o retorno do tráfego. No voo 21 o corte terminou antes da ignição do Terrier. O log dos dois clientes também registrou uma exceção de `UpdateHandler` ao consultar `tag_name` na inicialização desse voo. A conexão foi estabelecida depois.

## Repetição e critérios

Em uma pasta de ensaio nova, iniciar `node tools/luna/guest-link.mjs --outage` com o caminho do script resolvido a partir do projeto. Redirecionar a saída padrão para `link.jsonl`. A sonda local cria `guest-link.cut` uma só vez na pasta da ponte, 0,5 s após o marcador `PILOT` de 12 peças ou 0,12 s após a primeira observação das cinco peças em A. Encerrar com `guest-link.stop`. O instante registrado pela ponte prevalece sobre o solicitado.

Usar as trilhas da sonda local com relógio monotônico comum e eventos `WATER`, `NEAR`, `LAYOUT`, voo e controle. O script de voo e os arquivos do jogo permanecem no laboratório. Para conferir a partir da raiz do projeto, substituir os argumentos pelos arquivos da rodada.

```powershell
node tools/luna/check-split-origin.mjs A.log B.log --verify
node tools/luna/check-range.mjs A.log B.log --verify
node tools/luna/check-powered-flight.mjs A.log B.log Universe/Vessels
node tools/luna/check-waterfall.mjs A.log B.log link.jsonl
```

Com o marcador de piloto, o primeiro comando também exige cobertura contínua até três segundos após a troca, passo inferior a 3 m antes da troca, diferença de até 2 m antes e inferior a 5 m depois. O último comando testa brilho, corte, retomada, ausência de empuxo duplicado e liberação do controlador. O voo 20 reprova no último comando. O 21 reprova no primeiro e no último.

## Correções da posição e do Swivel

O ensaio seguinte usou a mesma nave e o mesmo perfil de rede em duas cópias descartáveis. O corte bidirecional começou quando A já registrava o estágio superior e B ainda era espectador. O relógio da simulação continuou em 1×.

| Medida em B | Voo 21 anterior | Voo 22 intermediário | Voo 23 final |
|---|---:|---:|---:|
| Início do corte após a divisão | 145 ms | 135 ms | 132 ms |
| Datagramas bloqueados em 1,2 s | 141 | 100 | 131 |
| Maior passo entre quadros antes de B assumir | 4,939 m | 6,391 m | 0,455 m |
| Maior diferença entre telas antes da troca | 4,833 m | 6,283 m | 0,502 m |
| Maior diferença entre telas nos 3 s seguintes | 0,813 m | 0,561 m | 0,773 m |
| Swivel com controlador ativo e brilho | 421/429 | 478/478 | 479/479 |
| Terrier em queima estável | 174/174 | 160/160 | 175/175 |
| Contato vertical | −0,392 m/s | −0,451 m/s | −0,433 m/s |

**Voo 22.** A primeira correção adiou a leitura da fila do estágio que recebeu dados sozinho após a interrupção, mantendo a projeção normal durante a espera. A chegada de ambas as mensagens ainda permitia aplicar um alvo 38 ms adiantado. A 367 m/s, o erro longitudinal possível era de quase 14 m. Em UT 133,0089 a componente vertical entre os dois centros inverteu o sinal. O teste reprovou, embora a missão tenha terminado com pouso e órbita. O verificador agora identifica essa inversão de ordem, inclusive quando o módulo da distância muda pouco.

**Voo 23.** A nova espera verifica também o tempo universal do primeiro alvo do booster. A regra vale para o espectador em voo, por até 180 ms, enquanto há margem para projetar a posição em altitude. Ela termina quando as duas filas estão prontas e o alvo já pode ser aplicado, ou se a janela segura acabar. O relógio, as colisões e os comandos locais continuam ativos. Nesta execução, B esperou dois passos de 20 ms. Os dois registros de posição foram aplicados em UT 130,6853. A distância mudou de 7,8465 para 8,3019 m. O alvo do booster já tinha 61 ms nesse momento. A condição de 38 ms no futuro foi reproduzida nos testes em memória. O último voo validou o pareamento com perda de rede, sem repetir exatamente o adiantamento do voo 22.

**Chama do Swivel.** Para uma exibição remota Waterfall já acesa e válida, o cliente pode manter o último valor positivo por até 950 ms, limitado pela idade da amostra. Uma ativação nova ainda tem limite de 550 ms. Um zero válido, pausa ou mudança de piloto libera o efeito. A tolerância extra pode prolongar a chama se o comando de corte também se perder.

No voo 23, durante a subida, a sonda de B descartou seis atualizações visuais positivas seguidas. A lacuna medida foi de 702 ms. As três leituras internas durante a lacuna tinham brilho e empuxo zero. A última ocorreu aos 508 ms, e a captura solicitada aos 626 ms mostrou a chama acesa. O verificador registra a cobertura após 550 ms separadamente da imagem. A falha injetada foi exclusiva da sonda, sem alterar o envio dos comandos de voo. Nas 1.463 leituras em B dos motores sob controle de A, o empuxo local foi zero.

O voo 23 terminou em órbita de 79,04 × 83,34 km e com o booster de pé sobre as quatro pernas. O verificador de voo confirmou os 17 identificadores de peças e os saldos de propelentes nos dois veículos salvos. A interrupção breve manteve a sessão ativa. O voo 22 apresentou a exceção de consulta de versão do Luna mencionada acima. O voo 23 terminou sem essa exceção.

Ainda faltam dois computadores, Radmin, o perfil completo do Homestead Lite e queda longa com nova entrada no servidor. A regressão automatizada deve continuar cobrindo os dois sentidos de chegada dos pacotes e o vencimento da espera.
