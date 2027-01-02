# T04 • Queda do piloto durante a separação

**Resultado** — A duplicação de 12 peças foi reproduzida na base `d88fe45`. O servidor de laboratório e a variante Radmin corrigidos passaram no ensaio em memória. Não houve voo, rede, servidor escutando ou teste em um segundo computador.

## O que foi corrigido

O Luna costumava inserir e retransmitir cada descrição da nave separadamente. A descrição da filha pode chegar enquanto a principal ainda apresenta todas as peças. A atualização da principal é agendada pelo cliente cerca de meio segundo depois. Se o piloto sair antes dela, o estado incorreto pode chegar ao backup.

[SplitPublication.cs](../tools/luna/lab/SplitPublication.cs) intercepta os eventos de separação e os dados das naves antes da inserção e da retransmissão. O host mantém o último conjunto completo e guarda as mensagens pendentes por conexão. A confirmação exige o sinal de separação e um conjunto de naves com IDs de peças distintos que cubra exatamente o original. A confirmação troca a visão da frota sob a mesma trava da gravação. Somente depois envia o sinal e os dados aos demais clientes. A instalação não precisa de `NSP-Parts.txt` para essa proteção.

- **Queda antes da confirmação** — O servidor descarta as mensagens parciais da conexão. A nave continua inteira na última composição confirmada. O piloto pode precisar repetir a separação.
- **Queda depois da confirmação** — As duas naves continuam disponíveis. Uma nova conexão no mesmo endereço não reutiliza as mensagens da anterior.
- **Pacote antigo após recarga** — O servidor rejeita uma nave que tenta se apropriar de peças ainda presentes em outra. Uma descrição de acoplagem recebida antes do sinal correspondente aguarda a remoção da parceira pelo Luna.

O [gerador](../tools/luna/lab/New-LabHost.ps1) também sincroniza as gravações estruturais no host básico. O [perfil ordenado](../tools/luna/lab/Add-OrderedWriters.ps1) inclui a proteção dos outros oito gravadores. A versão dos clientes e o protocolo de rede permaneceram iguais.

## Evidência

| Ponto de medição | Resultado |
|---|---|
| Antes da correção, só a filha recebida | 29 registros, 17 IDs únicos, 12 repetidos. O checkpoint cadastrado permaneceu íntegro, mas a memória estava incorreta. |
| Reenvio do conjunto antigo após recarga durante o desenvolvimento | Falhou com 29 registros e 1.450 de combustível líquido. Após corrigir a conferência de propriedade, ficou em 17 e 850. |
| Separação interrompida, com cadastro | 17 IDs únicos na principal e nenhum na filha. Checkpoint inalterado. |
| Separação interrompida, sem cadastro | 17 IDs únicos, 850 de combustível e um tripulante. Nenhum aviso de separação parcial na fila do observador. |
| Separação concluída e piloto desconectado | Principal com 5 peças e 250 de combustível. Filha com 12 peças e 600. Um tripulante no total. |
| Nova acoplagem com mensagem antecipada | Uma nave com os mesmos 17 IDs, 850 de combustível e um tripulante. |

[HostHookTests.cs](../tools/luna/lab/HostHookTests.cs) chama o leitor de mensagens e a rotina de desconexão reais do Luna com conexões sem socket e um observador em memória. São quatro combinações por servidor, entre desacoplador e porta de acoplagem, com a principal ou a filha primeiro. O teste inclui conflito de uma peça, sinal repetido, troca de piloto, sincronização de entrada, backup em pasta descartável, recarga e reenvio de mensagem antiga.

### Como repetir

Siga a [montagem de teste do item 4](rodada-04.md#como-repetir). A opção `-CheckSplitWindow` no host básico e o [teste de Radmin](../tools/luna/lan/Test-RadminHost.ps1) devem terminar com sucesso e mostrar `parts=17 unique=17 duplicates=0` e os quatro casos com `LF=850`. Use pastas novas para cada execução.

### Limites

O ensaio usa combustível constante. Não mede consumo durante queima, atraso percebido pelo copiloto nem o efeito da retenção das mensagens sobre a física local. A proteção mantém o estado do servidor consistente quando o jogador se desconecta. Não repara saves antigos nem simula uma falha do disco ou interrupção do processo no meio da escrita de arquivos. As operações incompletas expiram na próxima atividade estrutural após 15 segundos ou na saída do piloto. O próximo ensaio é o [voo em duas máquinas](dois-pcs.md), sempre em Sandbox descartável.
