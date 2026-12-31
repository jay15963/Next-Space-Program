# P2 • Desacoplador na troca de piloto

Extensão local de [T11 e T12](aceitacao.md) pelo [roteiro de resgate](p2-resgate.md). B dispara a separação física, C assume o booster de 12 peças e perde o enlace durante a frenagem. A assume a nave pela central. B retoma o universo. A pilotagem é automatizada no laboratório. Não houve reconexão de C nestas rodadas. O caso de retorno do próprio piloto está registrado à parte.

## O que comprova a ação

O verificador procura uma única chamada a `ModuleDecouple.OnDecouple` em B, com a mesma peça no mesmo quadro, marca de uso ativada e opção de menu desativada na saída. Confere a passagem da peça da nave de 17 para a de 12, a permanência das outras cinco com B e a ausência de chamadas repetidas em C e A. A instrumentação lê o estado do menu no módulo. Não há clique nem inspeção visual de todos os menus.

Em C a primeira mudança de foco já deve apresentar a peça gasta. Em A a carga ainda empacotada pode preceder a inicialização do módulo. Exigir o menu indisponível a partir do carregamento confirmado e por toda a retomada. A presença de uma peça na configuração de estágios não implica uma ação repetida. Registrar `stagingEnabled` separadamente.

Os dois pacotes devem ter sido validados antes da aplicação única. A fila de cada nave mantém sua ordem. A iteração entre as duas filas pode ocorrer em qualquer direção. A ordem dos tempos de jogo é verificada pelo cliente. O registro dos recibos por si só não contém os horários.

## Resultados em um computador

| Rodada | Corte em frenagem | Velocidade vertical de contato | Resultado da observação |
| --- | ---: | ---: | --- |
| Relief58 | 323,417 m | 0,822 m/s | A validação feita depois da criação dos protótipos rejeitou os identificadores trocados pelo jogo. Opção de desacoplar ainda ativa em C. |
| Relief61 | 324,313 m | 0,817 m/s | Identificadores conferidos antes da transformação. Uma aplicação, opção desativada nas leituras de C e A. Amostragem incompleta. |
| Relief66 | 324,475 m | 0,818 m/s | A nave foi recebida duas vezes ainda na plataforma. O segundo carregamento trocou os 17 identificadores persistentes antes da separação. A verificação recusou o pacote do booster e o menu permaneceu ativo em C. |

Em Relief61 a pausa foi seguida de pouso e órbita registrados no servidor. Houve um intervalo de 1,3725 s entre leituras da nave e de 1,5734 s entre observações da peça antes da frenagem. Os limites são menos de 1 s e no máximo 1,5 s, respectivamente. As 570 leituras da nave nesse trecho mostraram o mesmo controle, zero empuxo e propelentes constantes. O intervalo sem leitura continua sem comprovação. Os três processos e as duas pontes apresentaram atrasos ao mesmo tempo. Não foi possível interpolar a data no toque com o limite de 500 ms. Houve 59 s de observação conjunta posterior sem salto explícito do relógio.

Em Relief66 o corte ocorreu com 103,362 kN. C travou localmente depois de 0,889 s e A observou a pausa após 1,932 s. A amostra de 60 ms antes do pedido estava a 330,612 m de altura. Os seis valores de recursos foram reconciliados antes da retomada. B pediu a liberação 24,303 s após a pausa observada. O primeiro empuxo observado, de 103,024 kN, ocorreu 1,080 s de jogo após a liberação. O estágio superior ficou em órbita de 78,842 × 83,334 km.

O desvio estimado de B em relação a A no contato foi +0,0015 s, com limites de −0,020 e +0,180 s. Houve um desvio estimado de −0,646 s aos 18,5 s após o toque. O arquivo final excedeu as últimas leituras em 0,043 e 0,063 unidades de carga elétrica em A e B. Os instantes são diferentes. Falta provar a conservação ao recarregar. Também permaneceu a mudança de índice de estágio de 2 para 1 durante a carga, sem segunda ação observada.

## Cadastro repetido antes do lançamento

O servidor pode enviar um segundo cadastro quando a nave já existe para B, mas C ainda não a incluiu na lista local. Em Relief66 o pedido de sincronização veio nessa janela. O segundo pacote tinha horário zero e não trazia motivo. O KSP reconstruiu os identificadores persistentes das 17 peças.

A partir do cliente 72, um registro temporário liga cada identificador original à instância real da peça em C. Ele confere o cadastro anterior, o novo pacote bruto e o resultado do carregamento. Na separação, exige o mesmo conjunto, os objetos carregados, a sessão e a posse válidas. O lote expira em 300 segundos e só é usado uma vez. Uma terceira substituição de toda a nave ou um vínculo incompleto pode impedir a correção. A prova é local ao cliente. A identidade do emissor não é autenticada por esse mecanismo.

O cliente mantém separadas a autorização da troca de piloto e a prova do estado do desacoplador. Uma falha na segunda não executa ação física. Só uma prova completa permite marcar a peça usada e desativar a entrada do menu. A mensagem de controle confirmado espera pelas permissões de controle e de atualização na mesma sessão. Atraso e disputa dessas duas permissões foram testados com simulações.

Em Relief71 o registro de uma função estática no evento de carga derrubou a sessão antes da decolagem. O KSP consulta o objeto do delegado. A versão 72 usa a mesma instância ao adicionar e remover a função. O teste `Test-LoadedInstance.ps1` confere a ligação no binário via Mono.Cecil e rejeitou a versão 71 no controle negativo.

Em Relief72 a sonda do convidado enviou um único pedido extra pela rotina normal do Luna durante a criação da nave. A segunda resposta chegou 201 ms depois da primeira. A atualização substituiu os 17 identificadores e a carga e a separação reconheceram as mesmas peças. O vínculo do desacoplador foi demonstrado antes da troca de piloto.

**Na separação** a 25,3 km sobre Kerbin, o convidado calculou posição e velocidade não finitas para o booster. O KSP atribuiu um sobrevoo de Moho e um escape no laboratório. O aviso de mudança de esfera de influência acionou a proteção do relógio a 1×. O cliente recusou a prova do desacoplador e a opção de menu permaneceu ativa. A primeira posição recebida do booster só aparece depois do estado inválido. Esse resultado reprova o cenário mesmo com pouso.

O corte da conexão ocorreu a 323,666 m e 103,382 kN. A pausa foi observada pelo host após 2,024 s e B pediu a retomada após 23,330 s de pausa observada. A compensação usou a amostra de 80 ms antes do corte, a 331,851 m. A recebeu os seis recursos e registrou empuxo de 103,181 kN a +1,06 s de jogo. A velocidade vertical de contato foi 0,823 m/s. O servidor guardou 12 peças em solo e cinco na órbita de 78,791 × 83,334 km. A diferença estimada de relógio no toque foi −0,007 s, com limites de −0,040 e +0,160 s. As 286 leituras comparáveis da janela não apresentaram lacuna acima de 500 ms. A paridade de estágio e carga elétrica continua pendente.

## Primeiro passo do booster na atmosfera

Em Relief77 repetimos o cadastro duplo e o perfil de atraso do 72. O segundo pacote chegou 201 ms depois do primeiro. O cliente vinculou as 17 peças da plataforma às instâncias carregadas. Não houve alteração no servidor, na regra de desaceleração por esfera de influência nem nos parâmetros de perda. As duas execuções usam o mesmo roteiro de teste, com temporização da simulação independente.

O Luna consultava a existência de uma posição na fila para pular a inicialização da órbita física. Em seguida, a mesma condição permitia propagar parâmetros orbitais ainda sem uma posição aplicada. No teste de controle com a implementação anterior, essa combinação forneceu uma posição não finita à verificação do corpo dominante. Em 72 o registro do KSP mostrou um vetor não finito e eventos de Moho. Não havia medição da fila no quadro correspondente daquele voo.

O cliente de 77 acompanha a réplica recém-separada em voo atmosférico. Até a aplicação de uma atualização válida, mantém o cálculo de posição e velocidade físicas e a verificação do corpo dominante pelo centro de massa. Verifica sessão, nave, piloto, raiz e instante de separação. Confere se é possível calcular a órbita a partir do par de vetores recebido antes de escrevê-lo. A opção de assumir a nave precisa de confirmação da primeira aplicação. Uma nave que nasceu em órbita continua pelo caminho anterior.

Em C a fila já tinha dados quando o cliente inicializou a órbita na hora de jogo 129,983032 s. O raio era 625.408,43 m e a velocidade orbital 409,25 m/s. No passo seguinte, 20 ms depois, a verificação ainda usou a posição física e então registrou a primeira aplicação, com origem em 129,875803 s. O cliente recebeu as duas partes da separação e marcou o desacoplador gasto uma única vez. O encerramento da observação de réplica ocorreu depois da troca de foco.

Não houve posição ou velocidade não finita nem progresso em Moho nos registros dos clientes. O primeiro dado aplicado veio de 60 ms de jogo depois da separação e precedeu a entrada do piloto em 3,40 s. O registro não identifica se o primeiro datagrama enfileirado forneceu essa atualização.

| Medida em Relief77 | Observação |
| --- | ---: |
| Corte em C | 324,255 m de altura, −101,911 m/s e 103,370 kN |
| Congelamento em C e observação da pausa em A | 0,841 e 1,999 s após o corte |
| Amostra reconciliada ao assumir | 60 ms anterior ao corte, 330,390 m |
| Intervalo até B pedir a retomada | 23,724 s |
| Primeiro empuxo registrado em A | 103,216 kN a +1,06 s de jogo |
| Contato | 0,817 m/s na vertical e 0,061 m/s na horizontal |
| Órbita de B | 78,818 × 83,334 km |
| Estado do desacoplador | 287 amostras em C e 47 em A sem reativação |
| Desvio de relógio no contato | estimativa de +0,0015 s, limites de −0,200 a +0,020 s |

O servidor preservou as 17 peças. A conferência da transferência de motor e desacoplador passou. Ainda há mudança do índice de estágio de 2 para 1 sem repetição da ação. O arquivo de A tinha 0,089 unidade de carga elétrica a mais que a última leitura de A. O de B tinha 0,098 a mais. A persistência desses saldos ainda precisa de comparação no mesmo instante. Por isso o auditor geral retorna 2. A perda de autoridade antes da primeira posição foi simulada separadamente.

### Troca de autoridade durante a inicialização

Os testes da revisão seguinte mudam a sessão, o piloto responsável ou o modo de espectador depois da criação do booster e antes de aplicar o primeiro pacote. Na versão do voo 77 cada variação voltou a fazer uma consulta adicional com posição inválida, embora a troca de piloto permanecesse bloqueada. A revisão mantém o uso da posição física no mesmo objeto remoto até a aplicação dos dados válidos. O controle continua bloqueado durante e depois dessa entrega se a prova de autorização perdeu validade. Em cada caso a simulação registrou uma transição legítima e nenhuma consulta inválida. As 58 verificações passaram. Essas três interrupções ainda não foram provocadas exatamente nessa janela em voo real.

Para reproduzir o teste de física, forneça as fontes locais do Luna e a saída da compilação experimental ao script. O modelo roda os métodos gerados e, como controle, os métodos anteriores do Luna. Não requer iniciar o jogo.

```powershell
pwsh -NoProfile -File tools/luna/Test-SplitOrbit.ps1 -LunaSource $luna -ClientBuild $build
node tools/luna/check-orbit-queue.mjs --round $network
```

Para o verificador específico da fila, 0 significa que o risco e a recuperação foram observados, 1 indica falha e 2 indica que não foi possível comprovar a fila no instante necessário. Ele aceitou a 77 e recusou a 72.

## Reprodução

Os registros de cada rodada ficam em `network/traces`, fora do repositório. Ao auditar uma rodada antiga sem esse diretório, os leitores usam a estrutura anterior. Se o arquivo de uma sonda faltar dentro de um arquivo de rodada existente, interromper a leitura. O sistema pode reutilizar o número de processo de outro teste.

```powershell
node --test tools/luna/tests/spent-audit.test.mjs tools/luna/tests/round-files.test.mjs
node tools/luna/check-relief.mjs --round $network --through final
node tools/luna/replay-relief.mjs $network
```

Para a rodada com o segundo pedido de sincronização, execute também `node tools/luna/check-registration.mjs --round $network`. O comando verifica o instante do pedido, a resposta, a substituição efetiva da nave, as correspondências por peça, os dois recebimentos e o estado do menu. Qualquer vetor de posição ou velocidade não finito e qualquer progresso em Moho invalidam este ensaio restrito a Kerbin. O verificador recusa a rodada 72 e mostra o que falhou em cada etapa.

O auditor geral devolve 1 se faltar a cobertura da nave, como em Relief61. O verificador da peça pode ser executado isoladamente para localizar a causa mesmo se uma etapa anterior falhar.

```js
import {readRound} from './tools/luna/check-relief.mjs'
import {auditSpent} from './tools/luna/spent-audit.mjs'
const {A,B,C} = readRound(process.argv[2]).clients
console.log(auditSpent({A:A.text(), B:B.text(), C:C.text(),
  logs:{A:A.log(), B:B.log(), C:C.log()}}))
```

Em 58 e 66 o auditor geral chegou ao fim e devolveu 2. A sequência de resgate e o estado salvo das naves foram observados, mas continuam as divergências descritas acima. Nenhuma dessas rodadas valida dois computadores, Radmin VPN, uma carreira ou o Homestead Lite.
