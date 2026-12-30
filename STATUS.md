# Estado do projeto

**P1 • composição estável no cenário local de seis peças**

O [primeiro ensaio](tests/p1-retooled.md) validou conexão, lançamento e reconexão. O [controle de acoplagem](tests/p1-acoplagem.md) revelou contagens erradas durante manobras. Na [nova rodada de recuperação](tests/p1-recuperacao.md), os 69.229 quadros dos clientes mantiveram o conjunto esperado. O servidor recompôs a nave depois de uma interrupção deliberada. Foram duas instâncias no mesmo computador com sondas sem tripulação.

| Área | Estado |
|---|---|
| Produto | [42 regras](specs/01-regras.md) e [decisões abertas](docs/decisoes.md) |
| Base | LunaMultiplayer 0.29.2, revisão definida em D06 |
| Implementação | [Cliente](tools/luna/README.md) e [recuperação experimental](tools/luna/lab/README.md) opcionais. Sem launcher próprio |
| Evidência | T01 e T14 parciais. T02 medido a 1×. T04 parcial, sem troca de piloto ou dois PCs. T03 sem aceite |
| Alvo | O Retooled segue em laboratório. A [Lite completa](docs/compatibilidade.md) continua sem validação multiplayer |

## Próximo passo

Priorizar R07 e T01. O relógio avançou sem clientes durante a interrupção do servidor. Verificar a pausa com universo vazio e distinguir o último instante salvo do horário real na retomada. Para T04, substituir o cadastro de seis peças por grupos dinâmicos com uma versão por operação confirmada no host. Testar falhas durante o carregamento do segundo veículo, troca de piloto, atraso de rede e tripulação. Ver [plano](docs/plano.md).

A campanha e a instalação de uso diário ficam fora dos ensaios. A versão atual ainda não implementa tempo compartilhado, comandos simultâneos nem restauração global.
