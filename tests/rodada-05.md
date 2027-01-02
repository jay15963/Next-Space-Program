# Item 5 • EVA e transferência de tripulação

O [T05](aceitacao.md) passou em laboratório no servidor básico e no perfil Radmin. O cliente foi compilado nas duas variantes. Os testes executam os métodos do servidor e simulam os eventos do cliente. A validação em voo com dois computadores continua aberta.

## Como funciona para os pilotos

- **Duas naves separadas** — Saia pela escotilha, chegue à outra nave em EVA e embarque em uma cabine com vaga. Para voltar à nave de origem, faça o mesmo trajeto.
- **Módulos da mesma nave, inclusive após acoplar** — Use a transferência de tripulante do KSP. A mudança dos assentos segue em uma atualização.
- **Se alguém cair durante a travessia** — O servidor mantém a última situação confirmada. Ao voltar, confira onde o Kerbal ficou antes de repetir a ação. Se a saída estava pela metade, ele ainda estará na cabine. Se o embarque estava pela metade, ainda estará em EVA.

## O que mudou

O [cliente](../tools/luna/crew/CrewClient.cs) confere o tripulante e as peças de origem e destino. Na saída aguarda o traje ficar pronto. No embarque evita que o evento de destruição do traje apague o Kerbal antes de confirmar o assento. O [gerador](../tools/luna/crew/CrewSource.ps1) também faz o cliente copiar o inventário ao atualizar a ficha de um astronauta já conhecido.

O [servidor](../tools/luna/crew/CrewPublication.cs) compara os ocupantes de cada peça e reúne as duas mensagens da mesma conexão, nome e direção. Aceita ambas as ordens de chegada. Enquanto falta uma metade, o servidor mantém a composição anterior, inclusive para um observador que acaba de entrar. Ao desconectar, descarta o que ficou pendente para aquela conexão. A janela de associação é de até cinco segundos de tempo de jogo. As metades expiram após 15 segundos reais e são descartadas na próxima tentativa de associação. Uma mudança concorrente da nave pode invalidar a tentativa.

O [registro de recuperação](../tools/luna/crew/CrewJournal.cs) conserva as descrições das naves envolvidas em `NSP-Crew.pending` até terminar a gravação. O servidor conclui a operação pendente durante a carga e guarda os horários em `NSP-Crew.times` para recusar descrições antigas. A restauração global do item 6 terá que incluir esses arquivos e trocar a geração da sessão.

## Evidências reproduzíveis

Na base `f6deece`, o primeiro pacote de saída da cabine deixou dois dos três Kerbals na frota. Durante o desenvolvimento, uma atualização antiga de assento também conseguiu desfazer uma transferência após recarga. Os dois cenários agora passam.

| Ensaio | Resultado |
|---|---|
| Duas saídas de naves diferentes, em ordens opostas | Dois Kerbals em EVA e o terceiro a bordo. Três nomes únicos, inclusive entre as mensagens. |
| Queda na saída e no embarque | Reconectar no mesmo endereço e entregar só a metade restante manteve a posição anterior. |
| Embarque cruzado e retorno | Cada piloto entrou na nave do outro. Um deles saiu pela segunda vez e voltou à mesma nave. |
| Troca de piloto e de cabine | O piloto seguinte transferiu a tripulante da peça 201 para a 202. Uma tentativa com o controle de outro piloto, um nome duplicado e um lançamento com a mesma pessoa foram recusados. |
| Peças e estoque | Uma luminária instalada, estoque de duas para uma e painel reparado por outro piloto. O reenvio manteve a alteração única. |
| Interrupção de escrita | O ensaio deixou o registro pendente e retirou um arquivo de EVA da projeção de teste. A primeira recarga o recuperou e a segunda preservou o resultado. |
| Cliente com eventos simulados | Troca de foco, espera pelo traje, falha e repetição de embarque, inventário, reparo, pausa, espectador e troca de sessão. |

[Cadastro das naves e filas de transmissão](../tools/luna/crew/CrewHostTests.cs) e [eventos do cliente](../tools/luna/crew/CrewClientTests.cs) são exercitados por [Invoke-CrewTests.ps1](../tools/luna/crew/Invoke-CrewTests.ps1). Para repetir, use os comandos de [montagem do item 4](rodada-04.md#como-repetir) com destinos novos. [Test-LabHost.ps1](../tools/luna/lab/Test-LabHost.ps1) e [Test-RadminHost.ps1](../tools/luna/lan/Test-RadminHost.ps1) devem mostrar seis linhas `PASS T05` cada. A rodada também passou nos quatro cenários de separação por perfil, nos testes de saída, relógio e acoplagem e em 662 testes Node.

## Validação pendente no jogo

1. No [ensaio de dois PCs](dois-pcs.md), com versões idênticas e um Sandbox descartável, posicionar duas naves próximas e paradas. Ter cabines livres, duas unidades da mesma peça e um painel avariado que possa ser reparado.
2. Levar dois Kerbals para fora. Comparar as duas telas, as fichas pessoais e a ocupação das cabines. Instalar uma unidade e reparar o painel. Conferir o saldo dos kits e o que cada jogador enxerga.
3. Embarcar nas naves trocadas. Acoplar, transferir uma pessoa entre módulos, trocar de piloto e reconectar. Repetir interrompendo a conexão do convidado na saída e no embarque. Interromper o ensaio se alguém sumir ou duplicar.
4. Registrar o resultado de cada PC. O teste em memória verifica as descrições enviadas pelo KSP com estoque e reparo sintéticos. Ele não demonstra que a física, a interface, a ficha individual do Luna e os kits de reparo permanecem sincronizados no jogo. As mensagens de ficha pessoal seguem o canal próprio do Luna. A confirmação conjunta cobre os registros de naves. O teste de agências distintas depende do item 8.
