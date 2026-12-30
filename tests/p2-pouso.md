# T11 · Da plataforma ao pouso propulsivo

## Objetivo e ambiente

Repetição da parte de voo ao vivo de R35 em 30 de dezembro de 2026. Dois clientes KSP Retooled em um PC, dois pilotos de teste automatizados e um servidor Luna 0.29.2 isolado na interface local. Mesma versão de pilotagem do [ensaio anterior](p2-separacao.md), base `cc543ab`. Cada tentativa começou em um universo sandbox novo. A instalação de uso diário, o FMRS e a Lite completa ficaram fora. O teste do botão usa a função do menu diretamente.

O foguete saiu da plataforma do KSC com os dois pilotos no mesmo veículo. A simulação do jogo integrou as forças a 1×. Os pilotos enviaram comandos de estágio, orientação, acelerador, pernas e ativação de motor. Nenhuma injeção de órbita, rotação, velocidade ou combustível. Sem tripulantes ou paraquedas. Os ajustes de orientação e queima descritos aqui são do piloto de ensaio, sem assistência de pouso adicionada ao mod.

## Veículo e sequência

- Nave superior com cinco peças. Um núcleo de 1,25 m, uma bateria Z-1k, uma roda de reação avançada, um FL-T400 e um Terrier.
- Booster com doze peças. Desacoplador de 1,25 m, outro núcleo e bateria, duas rodas de reação avançadas, dois FL-T800, um Swivel e quatro pernas LT-2.
- Tanques cheios no início. A comanda a subida, corta o Swivel e separa ainda em ascensão. B escolhe **Assumir estágio**. Só dá comandos de voo ao booster após obter os dois bloqueios do Luna, de controle e atualização.
- A completa a subida com o Terrier e gira para leste. B permanece no mesmo universo, desce sobre terra, abre as pernas e religa o Swivel. O alvo do pouso é terreno livre a oeste do KSC. Não foi exigido retorno ao ponto exato da decolagem.

## Tentativas

1. **Reserva insuficiente.** O corte com apoastro previsto de 84 km deixou 11,39 de combustível líquido no booster. A separação a 46.558 m e a troca funcionaram. Encerramos a tentativa após confirmar o acionamento do Terrier.
2. **Órbita baixa e frenagem prematura.** Recolhemos as pernas na subida e antecipamos o corte para um apoastro previsto de 34,5 km. Separação a 25.324 m, com 139,15 de combustível líquido no booster. A encerrou a queima com periastro de 57.781 m. B religou o Swivel, mas a leitura auxiliar de distância até a superfície retornou zero em voo. O controle de descida ficou em cerca de 1 m/s a quase 600 m do solo. Encerramos a rodada.
3. **Nova orientação.** A usou a velocidade vertical, o tempo restante de queima e a diferença de altura para ajustar o ângulo até a circularização. B usou a altitude de radar descontando a distância vertical até as pernas. Um pequeno desvio para oeste durante a subida afastou a descida dos edifícios.

## Medições da terceira tentativa

Tempos em segundos do universo comum. Altitudes relativas ao nível do mar, exceto onde se indica o terreno.

| Evento | Tempo | Observação |
|---|---:|---|
| Comando de lançamento | 15,892 | Ambos no foguete com 17 peças e 900 unidades de combustível líquido |
| Corte do Swivel | 110,492 | 18.622 m, apoastro previsto de 34.519 m |
| Separação em A | 125,352 | 25.331 m, abaixo do limite atmosférico de 70.000 m |
| Separação em B | 125,414 | Mesma divisão em cinco e doze peças |
| Pedido de B | 128,934 | Pelo comando **Assumir estágio** |
| Controle e atualização de B | 129,034 | Motor desligado, 137,05751 de combustível líquido e 167,51470 de oxidante |
| Primeira queima do Terrier | 129,552 | 26.822 m, A sobe e B segue por inércia |
| Corte vertical | 164,532 | 45.939 m |
| Queima de inserção | 166,672 | 47.623 m |
| Corte em órbita | 232,872 | Periastro de 78.738 m e apoastro de 83.334 m |
| Abertura das pernas | 255,214 | 4.246 m do terreno |
| Comando de frenagem | 259,614 | 2.843 m do terreno, descida a 307,01 m/s |
| Última amostra no ar | 283,954 | 1,33 m/s, 40,91 kN, quatro pernas estendidas |
| Primeiro contato detectado | 284,074 | Velocidade de 0,71 m/s, componente vertical de −0,703 m/s |
| Primeiro registro como pousado | 284,134 | 0,28 m/s, empuxo zerado |
| Repouso | 309,394 | 0,00 m/s, inclinação de 90° em relação ao horizonte |

B obteve o controle 3,682 s após a separação registrada em A. A entrada em órbita antecedeu o contato em 51,202 s. A posição de repouso ficou cerca de 2,2 km a oeste da plataforma. O ensaio mediu um voo completo bem-sucedido em três tentativas.

As cinco peças em órbita e as doze no solo preservaram os dezessete identificadores originais, inclusive ao sair do alcance de carregamento mútuo. A chegou com 18,50895 de combustível líquido e 22,62203 de oxidante. B chegou com 66,72723 e 81,55547. Os dois clientes viram o voo em órbita e o pouso. Os arquivos gravados no servidor mantiveram os dois veículos e os saldos após o encerramento.

Os tempos da tabela usam os eventos registrados quando ocorreram. O verificador também calcula tempos e alturas a partir das amostras periódicas, espaçadas em cerca de 0,2 s. Por exemplo, o primeiro registro periódico após a separação indica 25.368,8 m e o primeiro com empuxo de frenagem indica 2.794,5 m do terreno.

## Pendência de posição

Os dois pilotos não viram a mesma distância entre as naves logo após a troca. Em 129,292 s, A calculou 185,2 m. Em 129,254 s, B calculou 9,2 m. Mesmo considerando os 38 ms entre amostras, a diferença merece investigação. Mais tarde, ainda com as duas naves carregadas, um par de amostras a 38 ms de intervalo deu 12.746,0 m e 12.487,4 m. Essas leituras vêm das posições locais das duas naves em cada cliente. Não há uma terceira medida independente que permita atribuir o erro a apenas um piloto.

Repetir com registros de emissão e aplicação das atualizações de posição em torno da troca de controle, comparando os vetores em uma mesma data do universo. Não usar este resultado para aprovar voo de precisão lado a lado ou acoplagem.

## Como conferir

O [verificador de voo](../tools/luna/check-powered-flight.mjs) lê os dois registros de telemetria do piloto experimental e o diretório de veículos de um universo isolado. Ele exige os marcadores `M` e `LAYOUT` do ensaio, os dois pilotos fictícios e a configuração de 17 peças. Os logs comuns do KSP não contêm esses campos. Os arquivos do laboratório permanecem locais. Há [dados sintéticos](../tools/luna/tests/check-powered-flight.test.mjs) para repetir a validação do verificador sem abrir o jogo.

```powershell
node --test tools/luna/tests/check-powered-flight.test.mjs
node tools/luna/check-powered-flight.mjs $logA $logB $pastaDeVeiculos
```

A conferência rejeita mudanças no conjunto de peças observado em qualquer transição, compara combustível líquido por tanque na separação e considera uma tolerância de 0,00002 unidade nos totais de propelente devido ao arredondamento dos registros. Verifica a autoridade e a física do booster, a última velocidade registrada no ar abaixo de 3 m/s, atitude acima de 85°, repouso após o toque e uma órbita de periastro acima de 70 km no momento da chegada. No servidor, compara os identificadores e totais finais e recalcula o periastro usando o raio de 600 km de Kerbin padrão.

T11 segue parcial. Faltam o bloqueio e o ingresso durante uso do FMRS, dois computadores, pilotos humanos, latência e perda de pacotes, a Lite completa e uma reconexão aos veículos salvos.
