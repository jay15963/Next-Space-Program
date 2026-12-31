# P2 • Separação com perda de pacotes e efeitos dos motores

**T11 parcial · KSP Retooled, Luna 0.29.2 e dois clientes no mesmo PC.** O objetivo foi eliminar o salto do centro de massa em cada tela, conferir os efeitos de exaustão e repetir o [pouso propulsivo](p2-pouso.md). Nos voos de 30 de dezembro de 2026, a inicialização, os comandos e o voo foram automatizados em cópias descartáveis. A instalação do Homestead Lite ficou fora do ensaio.

## O que mudou

O KSP podia informar por um quadro o centro de massa do foguete inteiro para o estágio superior após a separação. A distância física entre os estágios já era de 7,94 m. No teste anterior, o host mostrava 3,05 m e corrigia a leitura no passo seguinte, 20 ms depois. Isso ocorria antes da primeira comparação possível com o convidado.

O cliente recalcula as propriedades físicas do estágio superior com as peças restantes. No emissor isso acontece no fim da separação, com autoridade de atualização. Na réplica ocorre após atribuir o identificador do novo estágio. A correção só atua em voo atmosférico com física ativa e relógio compartilhado. Não muda posição, velocidade ou impulso.

A chama usa uma mensagem de potência relativa por peça a cada 100 ms durante a queima e um zero no corte. O servidor valida a sessão, a sequência, a nave ativa e o piloto. O convidado usa a hora do servidor e o tempo local decorrido desde a última mensagem de relógio. Antes, uma diferença de aproximadamente 111 s entre relógios fazia o cliente descartar mensagens válidas. A exibição expira em até 550 ms sem renovação. O código controla o efeito visual do motor original sem acionar o motor remoto.

## Medição da separação

A cada quadro, a sonda registra a distância entre os centros lidos no jogo e calcula outra distância a partir da massa e do centro físico de cada peça. A comparação usa tempo universal do KSP. Para cada quadro de B, interpola A entre amostras vizinhas, sem extrapolação. O teste verifica também o maior passo entre quadros de cada tela desde a primeira divisão em 5 e 12 peças, inclusive antes de B conhecer a nova nave.

| Medida | Antes da correção do host | Voo 1 | Voo 2 |
|---|---:|---:|---:|
| Distância lida no primeiro quadro de A | 3,0496 m | 7,9422 m | 7,9422 m |
| Distância física nesse quadro | 7,9419 m | 7,9422 m | 7,9422 m |
| Maior passo de A no primeiro segundo | 4,8926 m | 0,0104 m | 0,0104 m |
| Maior passo de B no primeiro segundo | 0,4192 m | 0,4600 m | 0,4203 m |
| Diferença inicial entre telas no mesmo instante | 0,0148 m | 0,0090 m | 0,0218 m |
| Diferença máxima no primeiro segundo | 0,3595 m | 0,3184 m | 0,3889 m |
| Mediana nos 35 s após B assumir | 0,342 m | 0,030 m | 0,248 m |
| Percentil 95 nessa janela | 0,597 m | 0,083 m | 0,418 m |
| Máxima nessa janela | 0,800 m | 0,800 m | 0,892 m |

O primeiro segundo teve 170 e 169 quadros do host A, 161 e 164 do convidado B. A primeira amostra de B ficou 38,5 e 64,1 ms de tempo de jogo após a de A. Na janela posterior, a telemetria de distância é arredondada a decímetros antes de interpolar. Uma mediana de 3 cm não garante precisão centimétrica na posição absoluta das peças.

## Rede e resultado do voo

Programamos atraso de 30 a 50 ms e 1% de perda por sentido, com sequências independentes. A medição considera segundos inteiros entre o lançamento e o toque. A soma das médias de ida e volta indica o atraso adicional do simulador. O agendamento do computador pode aumentar esse valor.

| Medida | Voo 1 | Voo 2 |
|---|---:|---:|
| Datagramas descartados | 224 de 22.086 | 223 de 22.136 |
| Atraso médio de ida mais volta | 93,5 ms | 91,9 ms |
| Perdas entre separação e troca de piloto | 1 | 2 |
| Altitude na separação | 25.325 m | 25.325 m |
| Tempo de jogo entre a separação e o controle confirmado | 3,818 s | 3,864 s |
| Órbita do estágio superior | 78,46 × 83,33 km | 79,12 × 83,34 km |
| Velocidade vertical no toque | 0,489 m/s | 0,453 m/s |

Nos dois voos, A entrou em órbita e B pousou de pé, sem paraquedas, com as quatro pernas abertas. O servidor conservou as 17 peças originais, cinco no estágio superior e doze no booster. Os saldos finais de combustível líquido e oxidante conferiram com os respectivos pilotos. Não houve explosão. A aferição do tempo de controle usa os eventos UPPER e PILOT. O verificador de pouso usa amostras periódicas, que podem dar tempos e altitudes ligeiramente diferentes.

## O que apareceu no convidado

O convidado mostrou a chama do Swivel durante a subida e apagou o efeito no corte. Após a troca, o Terrier do estágio superior apareceu aceso para B. A telemetria também registrou o corte e o reacendimento desse motor. As réplicas permaneceram com empuxo zero. A intensidade pode ficar com o último valor depois do corte, por isso a verificação lê o estado ativo do efeito.

| Evento observado em B | Voo 1 | Voo 2 |
|---|---:|---:|
| Amostras com chama no Swivel de A | 489 | 490 |
| Amostras com chama no Terrier de A | 230 | 232 |
| Maior intervalo entre leituras dos motores remotos | 205 ms | 202 ms |

No primeiro voo, os dois processos tiveram lacunas de até 938 ms no fim da frenagem, quando os estágios já estavam distantes e descarregados um para o outro. As imagens e as leituras remotas durante o voo conjunto foram consistentes. O verificador de efeitos rejeitou a cobertura do voo completo. Repetimos o ensaio sem mudar a versão nem os limites da verificação. A segunda execução passou nos quatro verificadores, incluindo os 25,56 s de frenagem medidos no piloto B. Nenhum dos dois jogos registrou exceções nessas execuções.

## Como verificar uma repetição

Usar uma pasta descartável por voo, com o mesmo veículo de 17 peças do [ensaio anterior](p2-posicao.md). Iniciar o [simulador de rede](../tools/luna/guest-link.mjs) nessa pasta e conectar apenas B pela porta local 18801. O servidor escuta na porta local 8800, sem anúncio público. A conecta diretamente. O simulador mantém sequências independentes para as duas direções e grava totais e instantes das perdas. Criar `guest-link.stop` ao encerrar.

Rodar com A e B na mesma máquina. Conservar os registros privados com as linhas `LAYOUT`, `NEAR`, `EXHAUST`, `M` e eventos de voo. Depois do salvamento e do encerramento normal, executar na raiz do projeto, substituindo os caminhos pelos arquivos do laboratório.

```sh
node tools/luna/check-split-origin.mjs A.log B.log --verify
node tools/luna/check-range.mjs A.log B.log --verify
node tools/luna/check-powered-flight.mjs A.log B.log Universe/Vessels
node tools/luna/check-exhaust.mjs A.log B.log
```

O teste do primeiro segundo exige centro de massa a até 10 cm da posição física no primeiro quadro, passo menor que 3 m em cada tela, divergência inicial de até 1 m e máxima de até 2 m. A verificação dos motores usa o relógio monotônico comum dos processos e rejeita intervalos a partir de 650 ms. A frequência das leituras é de aproximadamente cinco por segundo. Os instantes das primeiras amostras com efeito não dão uma medida exata do atraso da rede.

## Limites

Em uma execução anterior à correção, houve perda de uma peça após uma interrupção de aproximadamente 1,2 s. A posição congelada de uma réplica durante a subida é compatível com uma colisão indevida. A causa exata da explosão permanece em aberto. A previsão agora cobre lacunas de até 1,5 s em altitude, com limite menor perto do solo. A suíte reproduz as idades dos pacotes em memória. Ainda é preciso repetir a interrupção no mesmo ponto do voo.

Validar em dois computadores, com rede real, troca perto do chão e reconexão depois do pouso. A reprodução visual cobre apenas Swivel e Terrier originais, a 1× e em naves carregadas. A frenagem do booster foi observada no piloto B. O booster já estava fora da simulação física de A nessa fase. Waterfall, outros motores e a campanha completa continuam fora desta validação.
