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
