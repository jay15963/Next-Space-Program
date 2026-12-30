# Estado do projeto

**Fase 0 • organização e especificações**

O grupo escolheu o LunaMultiplayer e autorizou a publicação deste repositório. O desenvolvimento do multiplayer ainda não começou. Se o usuário pedir a implementação, use o novo pedido para orientar a passagem de fase.

| Área | Estado e evidência |
|---|---|
| Regras de jogo | [42 decisões](specs/01-regras.md), com as cinco respostas complementares incorporadas |
| Engenharia | [Desenho proposto](specs/02-simulacao.md), com LunaMultiplayer como base definida em [D06](docs/decisoes.md) |
| Ambiente | [Inventário parcial](docs/compatibilidade.md). A Lite de uso diário tem Retooled 1.13.0.11134 |
| Qualidade | [Testes planejados](tests/aceitacao.md). Nenhum teste do multiplayer executado |
| Implementação | Sem código de mod, servidor ou launcher. A ferramenta de documentação é independente do jogo |

## Próxima ação quando o desenvolvimento começar

Executar P1 do [plano](docs/plano.md). Revisar os requisitos do LunaMultiplayer, documentar a menor prova viável em cópia isolada e registrar os limites do Retooled. Não baixar binários ou copiar a carreira por mera continuidade de contexto.

**Bloqueio técnico conhecido** — O Luna documenta incompatibilidade com Retooled. A distinção entre um teste em 1.12.5 e o alvo real 1.13 precisa aparecer em cada resultado.

**Questões por resolver** — Consulte [decisões](docs/decisoes.md) antes de definir cobrança de lançamentos, contratos automáticos ou reconexão do host.
