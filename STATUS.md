# Estado do projeto

**Fase 0 • organização e especificações**

O último pedido autoriza estruturar o projeto. O desenvolvimento do multiplayer ainda não começou. Se o usuário pedir a implementação, use o novo pedido para orientar a passagem de fase.

| Área | Estado e evidência |
|---|---|
| Regras de jogo | [42 decisões](specs/01-regras.md), com as cinco respostas complementares incorporadas |
| Engenharia | [Desenho proposto](specs/02-simulacao.md), sem fork selecionado |
| Ambiente | [Inventário parcial](docs/compatibilidade.md). A Lite de uso diário tem Retooled 1.13.0.11134 |
| Qualidade | [Testes planejados](tests/aceitacao.md). Nenhum teste do multiplayer executado |
| Implementação | Sem código de mod, servidor ou launcher. A ferramenta de documentação é independente do jogo |

## Próxima ação quando o desenvolvimento começar

Executar P1 do [plano](docs/plano.md). Comparar fontes e requisitos dos candidatos, documentar a menor prova viável em cópia isolada e registrar os limites do Retooled. Não baixar binários ou copiar a carreira por mera continuidade de contexto.

**Bloqueio técnico conhecido** — O Luna documenta incompatibilidade com Retooled. Escolher uma base exige evidência comparável. A distinção entre um teste em 1.12.5 e o alvo real 1.13 precisa aparecer em cada resultado.

**Questões por resolver** — Consulte [decisões](docs/decisoes.md) antes de definir cobrança de lançamentos, contratos automáticos ou reconexão do host.
