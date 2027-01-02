# T05 • Carga e mochila

O servidor preserva a última transferência completa entre uma cabine e a mochila de um tripulante. No EVA, o inventário do traje representa a mesma mochila. Uma transferência exige o registro pessoal e as descrições da carga e do traje. O servidor só publica após conferir o piloto, a origem, as quantidades por peça e variante, e a correspondência entre traje e mochila. Uma movimentação entre slots do mesmo compartimento com o mesmo estoque total continua pelo caminho normal.

Os dados pendentes pertencem à conexão original, expiram em cinco segundos e impedem o F5 enquanto estão em trânsito. A desconexão descarta as partes incompletas. Uma volta explícita ao estoque anterior pode cancelar um movimento pendente. O registro de recuperação inclui os dois arquivos de nave quando há EVA e a ficha do Kerbal. O servidor conclui uma gravação interrompida durante a próxima carga do universo.

## Ensaio offline

Usar a montagem de teste do perfil Radmin. O script copia somente DLLs e manifestos para uma pasta nova. Nenhum jogo ou servidor de rede é iniciado.

~~~powershell
./tools/luna/crew/inventory-check/Test-Inventory.ps1 -ServerPath $servidor -Runtime $runtime -Output $pastaDeTeste -Extended -RequireConservation
~~~

Sem `-Extended`, são os seis casos originais com duas luminárias. Os casos adicionais incluem ordem invertida, cancelamento, conexão reaproveitada, todas as seis ordens de chegada da transferência externa, três cortes em EVA, primeira mochila ao lançar, recuperação de escrita e nova tentativa após uma divergência. O ensaio compara a memória, as mensagens a um observador, os arquivos e a sincronização de um jogador recém-chegado. Os corpos das fichas e os eventos são sintéticos.

## Limites a conferir no jogo

- O agrupamento usa o mesmo piloto e variações complementares dentro de uma janela curta. O Luna não envia um identificador comum nem um recibo visual desta operação. Transferências simultâneas de itens idênticos e mudanças de piloto próximas da movimentação precisam de ensaio em duas máquinas. Se a operação ficar incompleta, a interface de quem iniciou o movimento pode continuar exibindo a edição local até receber uma nova sincronização.
- O teste confere quantidade e variante. Não mede degradação, combustível e ciência armazenados dentro da peça, nem mudanças de estado sem alteração da quantidade.
- O caminho específico da construção e do reparo da nave continua separado. Consumo de kit na mochila, instalação de uma experiência de superfície e descarte de uma peça podem reduzir o inventário sem criar crédito em outro contêiner. Essas operações ainda precisam de identificação própria. A falta da contrapartida pode conservar o saldo pessoal anterior após reconexão. Antes de usar uma campanha, conferir o saldo de kits, a peça instalada, os itens descartados e os resultados científicos nos dois clientes e após recarga.
- A primeira atribuição do tripulante inicial do Luna, cuja ficha padrão não contém inventário, aceita a carga inicial do voo. A sincronização de ações anteriores ao primeiro envio da ficha, de duas mochilas ou de dois contêineres distintos ainda requer teste próprio.
