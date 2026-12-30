# Estado do projeto

**P1 • compatibilidade inicial demonstrada em um PC**

O [ensaio do Retooled](tests/p1-retooled.md) usou dois clientes 1.13.0.11134 e um 1.12.5.3190 no mesmo servidor local do Luna 0.29.2. Houve conexão, lançamento e reconexão em Sandbox com peças padrão. A campanha habitual não participou do ensaio.

| Área | Estado |
|---|---|
| Produto | [42 regras](specs/01-regras.md) e [decisões abertas](docs/decisoes.md) |
| Base | LunaMultiplayer 0.29.2, revisão definida em D06 |
| Implementação | [Adaptador e compilação](tools/luna/README.md). Servidor original. Sem launcher próprio |
| Evidência | T01 e T14 parciais. Sete testes isolados da condição de compatibilidade. T02, T03 e T04 ainda sem aceite |
| Alvo | Manter o Retooled em laboratório. A [Lite completa](docs/compatibilidade.md) segue sem validação multiplayer |

## Próximo passo

Repetir sem carga concorrente de disco e comparar com dois PCs. Medir tempo e acoplagem antes de combinar mods do Homestead. Investigar a resolução de XML, a normalização de DiscoveryInfo e a diferença entre correção local de relógio e atraso de rede. Ver [plano](docs/plano.md).

Não usar a instalação principal nem um save de campanha para essas provas. O adaptador não implementa o tempo compartilhado, os comandos simultâneos ou a restauração global do Next Space Program.
