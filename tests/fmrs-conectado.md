# T11 • Voo com o Luna conectado e T05 • Carga

Rodada da branch `dev/fases-7-9`. A [versão de jogo da dupla](sandbox-dupla.md) continua sendo a 0.1.2. Todos os processos desta rodada usaram cópias descartáveis no mesmo computador. A rede ficou restrita a loopback, sem anúncio público. Nenhuma conexão pela VPN.

## Recuperação do booster

O [ensaio anterior](fmrs-solo.md) avaliou separadamente o jogo e o servidor. Aqui, o cliente real do Luna 0.29.2 no Retooled 1.13.0, build 11134, se conectou como PilotoA antes do lançamento. A [sonda](../tools/luna/fmrs/flight/ConnectedProbe.cs) leu o estado do cliente e acionou os comandos de seleção, confirmação e retorno do FMRSContinued 1.2.9.6. As permissões e a gravação passaram pelo servidor da branch. O [piloto](../tools/luna/fmrs/flight/Pilot.cs) usou os comandos de voo e a física do KSP.

| Evento | Evidência |
|---|---|
| Lançamento | O piloto aguardou a sessão em Sandbox, o relógio e o controle da nave. |
| Separação | 25.305 m de altitude. O servidor registrou 5 peças na principal e 12 no estágio. A cópia de 17 peças saiu da frota. |
| Órbita | 78.062,67 × 83.332,15 m. O Luna retirou da simulação o booster distante antes da recuperação. |
| Seleção e confirmação | O servidor conferiu a separação original e o piloto. A cena local voltou a UT 124,295 s. O relógio do servidor permaneceu em UT 331,496 s durante o voo local. |
| Entrada durante a recuperação | O [visitante](../tools/luna/fmrs/visitor/Visitor.cs) PilotoB usou o protocolo Luna por UDP e recebeu a recusa do FMRS antes da autenticação. Só um jogador permaneceu no servidor. |
| Pouso | A frenagem começou a 2.850,9 m com velocidade vertical de −307,46 m/s. Contato a −0,821 m/s na vertical e 0,060 m/s na horizontal. O booster ficou estável por dez segundos com todas as 12 peças. |
| Retorno | A nave principal ficou preservada em UT 331,435 s e voltou ao foco em UT 331,475 s. O servidor confirmou o estágio. A órbita medida após três segundos foi de 78.062,77 × 83.332,14 m. |
| Segunda entrada | PilotoB entrou em UT 340,425 s e recebeu uma nave em órbita, um booster pousado e 17 IDs únicos. Desconexão voluntária confirmada. |
| Reinício | Depois do encerramento e backup, uma cópia do universo foi carregada no servidor com a correção final de inventário. O relógio permaneceu em UT 356,666 s sem jogadores. Ao entrar novamente, PilotoB confirmou a mesma frota, os mesmos IDs e os mesmos dois propelentes. |

| Nave | Peças | Combustível líquido | Oxidante |
|---|---:|---:|---:|
| Principal em órbita | 5 | 18,540867 | 22,661050 |
| Booster pousado | 12 | 65,045220 | 79,499674 |

A tolerância foi de 0,001 unidade por propelente e nave. A leitura recebida pelo visitante nas duas entradas bem-sucedidas e os arquivos do servidor passaram na comparação com o voo. O cliente conectado encerrou sem as exceções de mapa ou FMRS do ensaio anterior. O teste da recusa usou um visitante que declarou versão 1.12.5 no protocolo. As entradas após o pouso e o reinício usaram 1.13.0. A recusa recebida foi especificamente a de recuperação do FMRS.

O visitante é um cliente de teste sem Unity. O ensaio verifica o que o servidor entregou pela rede. A experiência visual do convidado e o comportamento com latência do Radmin ainda exigem dois jogos.

## Como repetir em laboratório

1. Usar [New-LoopbackLab.ps1](../tools/luna/fmrs/flight/New-LoopbackLab.ps1) com fontes e dependências locais, um perfil Sandbox limpo com escuta local, referências Managed do 1.12.5 e uma saída nova. O script monta a dupla com a mesma lógica de jogo do perfil Radmin, trocando apenas a seleção de rede por loopback em fontes temporárias. Ele não instala, inicia nem distribui o jogo.
2. Preparar uma cópia limpa do Retooled com Harmony e o cliente do Luna. Usar [Copy-FmrsLab.ps1](../tools/luna/lan/Copy-FmrsLab.ps1) para as dependências locais. Instalar a DLL do cliente indicada pelo montador e as duas DLLs da sonda conectada. Não incluir a sonda de permissão simulada. Usar o perfil de teste PilotoA, com consentimento local e destino de loopback na porta 8800.
3. Na raiz descartável, usar a nave de teste privada `NSP-Ascend.craft` e os três marcadores `t11-disposable.flag`, `t11-arm.flag` e `t11-connected.flag`. Iniciar o servidor, confirmar que só escuta em loopback e iniciar o KSP com `-lmp lmp://127.0.0.1`. Preservar cada ensaio em uma pasta própria.
4. Compilar [New-Visitor.ps1](../tools/luna/fmrs/visitor/New-Visitor.ps1). Durante o voo isolado de 12 peças, executar o visitante uma vez em modo `refused`. Após `t11-accepted.flag`, usar `returned` seguido do diretório da sonda. O visitante exige correspondência com os IDs das capturas e verifica duplicação na frota.
5. Conferir o backup com [Test-ConnectedResult.ps1](../tools/luna/fmrs/flight/Test-ConnectedResult.ps1) indicando `-FlightDir` e `-Vessels`. O critério exige a mesma nave, os mesmos IDs das peças, 17 peças distintas e variação máxima de 0,001 por propelente entre as imagens equivalentes. Encerrar a cópia por `t11-quit.flag` e o servidor após a saída. Conferir o visitante em modo `reloaded` numa cópia reiniciada do universo, sem o piloto.

## Carga e inventário

O [protocolo de inventário](../tools/luna/crew/inventory-check/README.md) passou a reunir as variações complementares do mesmo piloto. O servidor confere tipo e variante das peças e rejeita mensagens incompatíveis ou antigas. Uma transferência em EVA inclui a cópia do traje e a mochila, contadas como um único estoque. O servidor publica a alteração completa e mantém um registro para terminar uma gravação interrompida.

O [teste de inventário](../tools/luna/crew/inventory-check/Test-Inventory.ps1) passou em 21 cenários com `-Extended -RequireConservation`. A reprodução das duas luminárias da rodada anterior teve os seguintes resultados.

| Entrega | Porão | Mochila | Total gravado |
|---|---:|---:|---:|
| Completa | 1 | 1 | 2 |
| Só a mochila antes da queda | 2 | 0 | 2 |
| Só o porão antes da queda | 2 | 0 | 2 |
| Repetição da ficha pessoal antiga | 1 | 1 | 2 |
| Porão anterior com horário mais antigo | 1 | 1 | 2 |
| Porão anterior com o mesmo horário | 1 | 1 | 2 |

Também foram exercitados os seis ordenamentos em EVA, interrupções, envio inverso, cancelamento, reconexão, carga inicial, correção após incompatibilidade e recuperação de escrita interrompida. São testes do servidor com mensagens sintéticas. A nave do voo FMRS não tinha tripulação. Ainda faltam o teste de interface em dois jogos e a distinção dos consumos sem destino, como usar kits, descartar itens ou instalar ciência de superfície. Nesses casos, ao reconectar, o servidor pode conservar o saldo antigo. Transferências simultâneas de itens idênticos ainda precisam de validação.
