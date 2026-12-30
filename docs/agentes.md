# Como trabalhar com agentes

O repositório é a memória compartilhada. Um agente novo precisa conseguir explicar o estado atual com base no [guia da raiz](../AGENTS.md), no [estado](../STATUS.md), nas [regras](../specs/01-regras.md) e nos diffs locais. Um resumo de conversa é apenas contexto complementar.

## Abrir uma tarefa

Use o [modelo de tarefa](modelos/tarefa.md). Se a tarefa for pequena, basta anotar as respostas na conversa. Escolha um resultado observável por vez. Vincule o caso normal e o caso de falha aos IDs existentes. Registre quem pode editar cada arquivo. Só distribua trabalho quando houver autorização na sessão.

| Função quando necessária | Entrega esperada |
|---|---|
| Coordenação | Delimita escopo, arquivos, dependências e condições de aceite. Integra após revisar |
| Pesquisa | Relata comportamento da versão exata, origem, limitações e o menor teste capaz de refutar a hipótese |
| Implementação | Entrega alteração isolada e caso de regressão. Não amplia o escopo de outra frente por iniciativa própria |
| Revisão | Tenta quebrar os invariantes. Indica impacto, evidência, reprodução e pendências |
| Ensaio | Registra observações dos clientes e do host. Nunca transforma um plano ou resultado parcial em teste aprovado |

As funções podem ser exercidas em sequência por uma pessoa. Não representam agentes já ativos. Se duas tarefas precisarem editar o mesmo contrato, definir primeiro a interface em conjunto e serializar as alterações. Para ramos independentes, usar diretórios de trabalho separados ou arquivos sem sobreposição. Um coordenador revisa a integração final.

## Skills deste repositório

Disponíveis em `.agents/skills` ao abrir o projeto no Codex com suporte a skills locais. Se não forem descobertas, consulte o arquivo correspondente diretamente.

- [`$nsp-planejar`](../.agents/skills/nsp-planejar/SKILL.md) — transformar uma mudança de regra em escopo, exemplos de aceitação e limites de edição.
- [`$nsp-revisar-sincronia`](../.agents/skills/nsp-revisar-sincronia/SKILL.md) — revisar entradas, acoplagem, relógio e efeitos duplicados.
- [`$nsp-ensaio`](../.agents/skills/nsp-ensaio/SKILL.md) — preparar uma sessão reproduzível e avaliar o alcance da evidência coletada.

**Pesquisa externa** — No [catálogo da OpenAI](https://github.com/openai/skills/tree/main/skills/.curated), `gh-fix-ci` e `gh-address-comments` são úteis quando houver verificações remotas ou feedback de PR. O projeto [dotnet/skills](https://github.com/dotnet/skills/tree/main/plugins/dotnet-test) oferece `test-authoring`, `test-evidence` e `test-review` para a fase C#. Verifique a adequação ao runtime do LunaMultiplayer quando houver solução compilável. Essas skills externas não foram instaladas. O diretório local segue a [convenção de skills do Codex](https://developers.openai.com/codex/skills/).

## Revisão e continuidade

- Registre o estado inicial do teste, a observação e o estado final. Dados reais de rede e de jogadores ficam locais.
- Só marque concluído o escopo efetivamente verificado. Para documentação, rode o verificador. Para código, inclua a reprodução antes/depois ou explique qual passo está bloqueado.
- Se o trabalho passar a outra sessão, entregue [uma passagem curta](modelos/passagem.md). Ao retomar, confira o Git. Havendo divergência entre o relato e o estado real, investigue antes de editar.
- Ao revisar uma decisão com o usuário, registre a mudança no lugar certo. Evite manter listas concorrentes de requisitos em cada skill.
