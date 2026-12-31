# Duas quedas na frenagem e nova entrada no centro espacial

T04, T11 e T12 continuam parciais. Estes voos usaram dois clientes KSP Retooled no mesmo computador, um servidor de laboratório e uma ponte UDP local. A ponte aplica 40 ± 10 ms por sentido, perda de 1% e cortes totais só no tráfego de B. A segue em órbita. O booster tem um motor Swivel, quatro pernas e nenhum paraquedas. A retomada é um comando explícito. Cada nova entrada de B inicia outro processo com a mesma identidade fictícia.

## Voo 36 reprova apesar do pouso

A ponte cortou a conexão a 300,593 m do solo, com descida de 98,012 m/s e 103,918 kN de empuxo. A amostra 945 recebida 60 ms antes tinha altura de 306,494 m, acelerador a 60,99%, 98,860737 de combustível líquido, 120,829753 de oxidante e 1.015 de eletricidade. A pausa ocorreu em UT 279,688115. O servidor preservou a amostra durante os cortes de 47,04 s e 141,40 s.

O primeiro cliente permaneceu congelado após o tempo limite. B2 assumiu as duas travas e perdeu a conexão ainda na pausa. A saída do Luna retirou o painel e restaurou a escala local para 1×. B2 avançou 19,60 s de jogo sem autorização, perdeu sete peças e ficou com cinco. A continuou parada. B3 retomou as 12 peças da amostra original e pousou a 0,818 m/s. Após a saída voluntária, B4 encontrou as 12 peças no solo e as cinco em órbita. O teste exige também que a cópia órfã permaneça congelada. As duas falhas esperadas são o avanço e a explosão de B2.

A correção transfere a pausa de emergência para o bloqueio local **antes** de descartar o painel. Reiniciar o transporte na mesma cena não libera a física. A trava exige uma atualização válida do relógio ou é removida ao abandonar a cena. O teste isolado de ciclo de vida reproduziu a falha no código anterior e passou com a correção.

## Voo 37 em altitude

Após 46,34 s de corte e duas mensagens com velocidade zerada, o pouso ocorreu a 0,820 m/s e o periastro ficou em 78,409 km. A posição do centro da réplica coincidiu com a calculada pelas peças na janela de 0,80 a 1,24 s. As verificações de retomada, órbita, pouso e continuidade passaram. O erro máximo de altitude em 15 s chegou a 7,40 m em A e 7,34 m em B. É uma medida diferente do passo vertical entre imagens.

Na decolagem, a sonda registrou 867 chamadas protegidas e 272 dinâmicas. Ao voltar, foram 235 protegidas e 85 dinâmicas. Nenhum aviso de escrita de velocidade em corpo cinemático. Nas peças ainda ligadas à órbita, com corpo cinemático e sem servo, atualizamos a velocidade da peça sem enviá-la ao corpo rígido. Os outros casos mantêm a rotina original.

Entre +1,00 e +1,04 s, a separação vertical aumentou 3,7411 m em B e 2,6327 m em A. O valor antigo era 11,51 m. A diferença atual de 1,1084 m coincidiu com a volta da simulação física. Houve dois passos físicos na mesma imagem. Nas raízes das naves a diferença foi 1,1668 m, com 1,1818 m integrados no primeiro passo dinâmico. O resíduo foi de −0,015 m. Essa correlação ainda precisa de um teste controlado.

## Voo 38 preserva a pausa e revela um aviso falso

O primeiro corte durou 46,73 s. O booster descia a 97,72 m/s a 298,858 m do terreno com 103,959 kN de empuxo. O segundo durou 49,76 s, depois da tomada de controle por B2 e antes da autorização de retomada. O mesmo incidente permaneceu em UT 278,482358. B e B2 ficaram parados por 20,03 e 22,55 s após o encerramento das sessões. Nenhum dos dois explodiu. B2 e B3 receberam a amostra 953 com os mesmos 98,793182 de combustível líquido, 120,747185 de oxidante e 1.015 de carga.

B3 voltou a pilotar após 1,00 s de tempo de jogo. A altitude mudou 0,18 m até esse momento. A primeira leitura de empuxo com a física ativa foi de 102,08 kN. O pouso ocorreu a 0,820 m/s. A manteve a órbita de 79,045 × 83,336 km. A saída voluntária de B3 não pausou o host. B4 recuperou as 17 peças. Os tanques e as baterias do booster coincidiram com o disco na precisão registrada. As baterias da nave que ficou em voo continuaram consumindo entre a medição e a última gravação.

O observador reconheceu uma única separação de 17 peças em 5 e 12, revisão 1. O teste completo reprovou porque A indicou a ausência de B3 em uma amostra durante a carga da cena de voo. As duas travas permaneceram com B3. O relógio permaneceu pausado. A indicação normal voltou 0,94 s depois. O teste estrito de empuxo inicial também reprovou.

Outro erro apareceu na posição vista por A. Durante quatro amostras após o primeiro aviso de pouso, a distância caiu a 40,4 m apesar de A estar a 83 km de altitude. O mesmo padrão apareceu nos nove voos anteriores. Não houve registro de mudança real da órbita de A.

## Voo 39 com presença e posição remota corrigidas

O indicador de retorno agora aceita atividade recente da conexão autenticada durante o carregamento do voo. O servidor exige uma confirmação inicial do relógio. A tolerância termina ao receber uma mensagem de voo da nave, após 2 s sem tráfego ou após 8 s sem relógio. Ela não aumenta os prazos de pilotagem, nem autoriza aceleração.

O cliente passa a ajustar o modo orbital da réplica descarregada junto com as mensagens de posição que indicam solo ou água. Preserva os demais campos das atualizações de estado mais lentas. O [verificador de distância](../tools/luna/check-far.mjs) rejeitou as quatro leituras impossíveis do voo 38. Com a correção, 26 amostras e 883 imagens no voo 39 cobriram o pouso. A distância mínima observada foi 183,12 km. O maior desvio da distância calculada pelas coordenadas foi 2,45 m. O modo orbital estava coerente em todas as imagens da janela verificada.

O primeiro corte ocorreu a 300,146 m do solo, em descida a 97,937 m/s com 103,935 kN de empuxo. A última amostra confirmada estava 120 ms atrás, a 311,997 m. Os cortes duraram 47,06 e 52,71 s. A pausa em UT 278,264976 reteve a amostra 946 e as duas tomadas de controle restauraram os mesmos recursos. As sessões desconectadas ficaram congeladas. O pouso ocorreu a 0,817 m/s e o periastro foi de 78,079 km.

A sonda de laboratório tentou reduzir a espera inicial apenas se as proteções do jogo já tivessem sido liberadas. A condição não se cumpriu. O gestor orbital iniciou em +0,50 s e a trava continuou até +1,02 s. A nave ficou sem física por 51 passos. A variação de altitude até a liberação da física foi de 0,177 m. O motor enfileirou 103,388 kN e consumiu 0,074931 de combustível no primeiro passo livre, em +1,04 s. Não houve antecipação. O teste de redução e o de empuxo imediato continuam reprovados. Nenhum atalho da sonda entrou no cliente.

O [verificador de duas quedas](../tools/luna/check-repeat-return.mjs) com `--shadow` passou. A presença em A alternou ausente, presente, ausente, presente. A quarta entrada em outra sessão encontrou o booster com 12 peças, 64,999909 de combustível, 79,444295 de oxidante e 1.013,984000 de carga. Os dois tanques e as duas baterias coincidiram com o disco a nove casas. A nave de cinco peças estava em órbita. O teste não cobre duas pessoas distintas perdendo o controle ao mesmo tempo.

## Voo 40 e o passo da réplica em altitude

A queda durou 47,44 s. A manteve o relógio parado por 90,95 s. B retornou com a mesma carga elétrica de A e pousou a 0,816 m/s. A ficou em órbita de 78,103 × 83,332 km. O erro máximo de altitude medido em 15 s foi 7,18 m em A e 7,16 m em B. O verificador de posição no pouso passou nas 897 imagens da janela sem leituras impossíveis. O binário recompilado após a integração coincidiu com o ensaiado.

O controle é o voo 37. O convidado perdeu o link após assumir o booster e voltou em outro processo. Ambos os voos enviaram duas mensagens de velocidade zero após a retomada. A alteração aproxima a posição da réplica do passo físico que ela passará a integrar depois de carregada. A correção usa velocidade relativa, cresce gradualmente e se limita a 1,5 m ou 1% da separação, o menor dos dois. Requer os dois estágios subindo e se afastando, acima de 1 km do solo, a mais de 100 m e menos de 1.500 m entre si. A sonda observou 26 aplicações, com pico de 1,183 m. Não alteramos o piloto nem as velocidades.

| Medida em metros | Voo 37 | Voo 40 |
| --- | ---: | ---: |
| Maior passo vertical de B até +1,25 s | 3,7411 | 2,6562 |
| Diferença vertical entre os deslocamentos no retorno da física, em módulo | 1,1084 | 0,0754 |
| Pico de diferença na janela tardia em até 80 ms | 1,1149 | 0,2411 |
| Pico de diferença na janela anterior em até 80 ms | 1,5573 | 1,2967 |

O passo vertical bruto inclui o movimento esperado. A comparação direta da transição usa 40 ms no voo 37 e 20 ms no voo 40. Para levar a cadência em conta, comparamos também tempos do jogo em uma grade comum, com interpolação dentro do intervalo amostrado. O verificador de duas janelas aprovou a melhora. Não significa que as posições tenham ficado a 7,5 cm durante todo o voo.

Ainda há uma discrepância lateral. Entre +0,56 e +0,58 s, A deixou de projetar a posição congelada e passou a usar velocidades válidas. O componente perpendicular ao eixo vertical, calculado a partir da distância e da separação vertical, passou de 6,52 para 44,54 m. Na mesma janela, B já media cerca de 44,52 m. O voo 37 também exibe o fenômeno. É preciso medir as coordenadas no referencial de cada cliente antes de decidir como corrigir.

## Quando caem dois pilotos diferentes

Na versão anterior, a segunda desconexão podia substituir os dados da primeira nave. Depois de seis segundos também podia faltar a amostra da segunda. Para reproduzir, mantenha A conectado, dê a B e C o controle de naves distintas, envie os saldos e a frenagem e desconecte B. Desconecte C durante a pausa, inclusive depois de ultrapassada a janela de seis segundos.

O servidor verifica a idade e a origem dos dados na entrada da pausa. Reserva uma cópia por nave com controle confirmado. A autorização de atualizar uma nave, sozinha, não libera seus dados. Se a nave trocar de piloto, o servidor conserva a amostra original e muda o aviso ao confirmar uma perda diferente. Um clique referente ao aviso anterior deve falhar. O fim da pausa ou a saída do último participante limpa essas cópias.

Os 24 casos adicionais em [MultiLossTests.cs](../tools/luna/time/MultiLossTests.cs) passaram com substitutos das conexões do Luna, incluindo troca de piloto e confirmação de controle posterior à autorização parcial. O plugin compilou com o servidor de laboratório. Essa prova cobre o armazenamento em memória. O painel e a entrega ao cliente ainda tratam uma única perda por vez. Ainda falta verificar a recuperação das duas naves no jogo com três clientes.

## Como conferir

- `tools/luna/time/Test-Orphan.ps1` executa a transição de pausa com substitutos do jogo. Rode `Test-RepeatPlugin.ps1` em outro processo do PowerShell para isolar os tipos de teste.
- Na sonda de voo de laboratório, inclua [Kin.inc](../tools/luna/lab/Kin.inc) em `NspRiskProbe`, chame `KinSetup(h)` na preparação do Harmony e `KinUpdate()` no início do Update. O trecho depende das funções da sonda de voo. Não faz parte do cliente. [Test-KinProbe.ps1](../tools/luna/lab/Test-KinProbe.ps1) testa seus contadores em memória. Use `node tools/luna/check-kin.mjs --start B playerB` e `node tools/luna/check-kin.mjs B2 playerB2 A` na rodada em altitude. A sonda conta entradas em `ResumeVelocity`. Os avisos do Unity são verificados no log do jogo.
- Use [guest-link.mjs](../tools/luna/guest-link.mjs) com `--disconnect --repeat` e os marcadores de corte, restauração e nova entrada. Aguarde o tempo limite e observe a sessão antiga por pelo menos quatro segundos em cada queda. No centro espacial de B4, registre FLEET e TANKS.
- Inclua [Far.inc](../tools/luna/lab/Far.inc) depois de `Near(list,ut)` no método de métricas da sonda. Execute `node tools/luna/check-far.mjs --frames A` para conferir as distâncias vistas pelo estágio em órbita entre 1,5 s antes e 3,5 s depois de identificar o pouso. O desvio geográfico usa a posição da superfície e admite a distância local do centro de massa mais 150 m. O relatório traz o valor medido.
- O [comparador de duas janelas](../tools/luna/check-step.mjs) usa `node tools/luna/check-step.mjs A37 B37 A40 B40`. Use os arquivos do convidado **após** a reconexão. No piloto da rodada experimental, inclua [Step.inc](../tools/luna/lab/Step.inc) e chame `StepSetup(h)` junto de `KinSetup(h)`. A comparação exige uma correção não nula medida na nave remota. O limite experimental do pico tardio foi fixado antes do voo em 0,35 m e no máximo metade do controle. O pico anterior só pode aumentar 0,12 m.
- Após fechar a rodada, execute `node tools/luna/check-repeat-return.mjs --describe --shadow pasta A B B2 B3 B4 playerA playerB playerB2 playerB3 playerB4` com os cinco registros de telemetria e os cinco logs de jogo na ordem indicada. Remova `--shadow` no voo 36, anterior ao observador. Ele exige uma única separação no [host de laboratório](../tools/luna/lab/README.md). A verificação da posição na espera é padrão. Acrescente `--strict-start` para exigir também empuxo inicial imediato.
- Confira a separação e o pouso com `node tools/luna/check-powered-flight.mjs A B pasta/LMPServer/Universe/Vessels B3`. Registros brutos, universos, bibliotecas e imagens permanecem fora do repositório.
