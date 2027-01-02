# Roteiro da dupla

Consulte também o [plano de fases](plano.md), as [regras do jogo](../specs/01-regras.md) e os [critérios de aceitação](../tests/aceitacao.md). A tabela ordena as entregas técnicas. Os números T continuam identificando os cenários oficiais.

**Marco v0.1.2** — A dupla escolheu esta versão como padrão para jogar. A tag `v0.1.2` identifica a revisão `f69431d`. A [rodada da dupla](../tests/dupla-012.md) registra escopo e validações pendentes. A branch de desenvolvimento para os itens 7 a 9 é `dev/fases-7-9`. A escolha da versão de jogo permanece independente do progresso dessa branch.

**Marco v0.1.0** — A `main` reúne os itens 1 a 6 e o [trabalho de QA](../tests/qa/rodada-01.md). A [minicampanha em Sandbox](../tests/sandbox-dupla.md) abre a fase de lapidação. A dupla prioriza falhas de voo e persistência antes dos itens 7 a 9. Para novas alterações, atualizar as duas branches de trabalho a partir desta `main`.

| Ordem | Entrega | Estado |
|---|---|---|
| 1 | Corrigir o teste de órbita | [Corrigido em teste isolado](../tests/rodada-01-02.md). Reter e liberar a posição estão cobertos. |
| 2 | Corrigir as recusas de gravação das naves | [Correção verificada sem jogo](../tests/rodada-01-02.md) para as três saídas estudadas. Falta saída real em queima, novo ingresso e conferência no cliente. |
| 3 | Generalizar a acoplagem para naves de qualquer tamanho | [Implementado no laboratório](../tests/rodada-03.md). Quantidades variáveis, proteção de um par registrado e validação em voo pendente. |
| 4 | Habilitar a partida entre computadores diferentes | [Perfil Radmin montado e verificado sem rede](../tests/rodada-04.md). T01, T02, T03, T12 e T14 pendentes em dois PCs. [T04 sem duplicação na simulação de queda](../tests/t04-queda-separacao.md). |
| 5 | EVA e troca de tripulação | [T05 implementado e testado em laboratório](../tests/rodada-05.md). Falta conferir em dois PCs. [Carga e mochila](../tests/fmrs-solo.md#inventário-de-carga-e-do-kerbal) podem divergir após entrega parcial ou repetida. |
| 6 | F5 e F9 globais | [T10 implementado para o Sandbox](../tests/rodada-06.md). Somente o host inicia. Repetir em dois PCs. |
| 7 | Regras do FMRS | [T11 em laboratório](../tests/fmrs-solo.md). Pouso em voo solo e validação do estágio no servidor em ensaios separados. Falta repetir com o cliente conectado e conferir a entrada do convidado. |
| 8 | Agências, economia, ciência e contratos | [T06 e T07 em laboratório](../tools/luna/career/README.md). Transferências e F5/F9 no plugin, regras econômicas em simulação. Faltam eventos do jogo e validação no KSC. |
| 9 | Integrar o Homestead Lite | [Inventário em leitura](../tools/luna/compat/README.md). T08 e T09 em jogo aguardam a validação da base. |

## Como as branches se encontram

- `main` contém a base comum. A partir desta entrega, as duas equipes propõem mudanças por pull request para `main`.
- `dev/roadmap-nsp` entregou os itens 1 a 6 e a rodada 0.1.2. `dev/fases-7-9` parte da base integrada, com a primeira área reservada para o FMRS e a admissão de jogadores em T11.
- `qa/regressoes-nsp` reproduz bugs, amplia a cobertura e corrige defeitos específicos. Começar pelos itens 1 e 2 com testes próprios em `tools/luna/tests/qa/` e registros em `tests/qa/`. A IA de QA pode usar o [prompt de início](prompt-qa.txt).
- Cada pessoa trabalha no seu clone. No começo de uma rodada, conferir a branch, o estado local, o commit de origem e as mudanças de `origin/main`. Não substituir trabalho local para atualizar. Se não houver commits próprios pendentes, atualizar por avanço direto com `git merge --ff-only origin/main`.
- Antes de tocar em área compartilhada, combinar entre os responsáveis o cenário, os arquivos, o responsável e a ordem dos merges. Registrar o acordo no PR ou repassar o texto entre os dois. Sem canal disponível, limitar-se aos arquivos exclusivos e entregar a proposta. Uma IA não acompanha a conversa da outra.
- Se QA encontrar um defeito no módulo em desenvolvimento, preparar primeiro um teste isolado que o reproduza e avisar a outra frente. Após a divisão ficar definida, um único responsável altera cada arquivo. Para risco de duplicação ou perda de estado, interromper a integração afetada até corrigir e repetir o teste.
- Antes de integrar, trazer a versão mais recente da main para a branch de trabalho, revisar o diff e repetir os testes afetados. Anotar os dois hashes e quem revisou. Fazer merge depois do acordo dos dois responsáveis e da autorização para publicar. Se a outra mudança entrar antes, atualizar e testar de novo. Preservar as branches e não forçar o histórico.

## Primeira verificação em um clone novo

Na raiz, com Node.js 20 ou superior e PowerShell 7, executar os comandos separadamente. Esses testes podem começar sem instalar KSP.

```powershell
node tools/check-docs.mjs
node --test tools/luna/tests/*.test.mjs
pwsh -NoProfile -File tools/luna/time/SurfaceGuards/Test-Surface.ps1
pwsh -NoProfile -File tools/luna/time/Test-ExitStore.ps1
pwsh -NoProfile -File tools/luna/time/Test-ExitStore.ps1 -Ordered
pwsh -NoProfile -File tools/luna/lab/Test-FleetLedger.ps1
```

Se a versão do Node não expandir o curinga, fornecer a lista de arquivos obtida com `Get-ChildItem`. Para testes com dependências, ver [preparo do cliente](../tools/luna/README.md), [laboratório do host](../tools/luna/lab/README.md) e [rodada de regressão](../tests/rodada-01-02.md). O clone traz código e testes. Cada participante prepara suas próprias dependências e cópias descartáveis.

## Passagem curta

Enviar o hash inicial e o final, item e cenário, arquivos reservados ou alterados, passos para reproduzir, resultado esperado e observado, teste que falhava antes, resultado após a correção, limitações e ordem de integração proposta. Usar o [modelo de PR](../.github/pull_request_template.md). Sempre indicar quando um teste só usou simulação ou processos no mesmo PC.
