# Estado do projeto

**P1 • cliente experimental e acoplagem em laboratório local**

O [primeiro ensaio](tests/p1-retooled.md) validou entrada, lançamento e reconexão com dois clientes Retooled e um KSP 1.12.5. No [ensaio de acoplagem](tests/p1-acoplagem.md), duas instâncias Retooled completaram três uniões em Sandbox. O arquivo salvo voltou com as seis peças e as portas acopladas após reiniciar o servidor.

| Área | Estado |
|---|---|
| Produto | [42 regras](specs/01-regras.md) e [decisões abertas](docs/decisoes.md) |
| Base | LunaMultiplayer 0.29.2, revisão definida em D06 |
| Implementação | [Cliente experimental](tools/luna/README.md), correção de portas opcional. Sem launcher próprio |
| Evidência | T01 e T14 parciais. T02 medido somente em 1×. T04 falha durante as transições no observador. T03 sem aceite |
| Alvo | Manter Retooled em laboratório. A [Lite completa](docs/compatibilidade.md) segue sem validação multiplayer |

## Próximo passo

Garantir que o observador sempre veja as mesmas seis peças, inclusive durante a separação e a união. Proteger a gravação no servidor contra interrupções entre a remoção da nave menor e o backup da principal. Repetir em dois PCs. Tratar a diferença de relógio na entrada em voo antes de implementar os alarmes globais. Ver [plano](docs/plano.md).

A campanha e a instalação de uso diário ficam fora dos ensaios. A versão atual ainda não implementa tempo compartilhado, comandos simultâneos nem restauração global.
