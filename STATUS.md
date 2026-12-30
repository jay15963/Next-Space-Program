# Estado do projeto

**P2 • relógio e pausa de emergência em laboratório**

O [ensaio de tempo](tests/p2-tempo.md) confirmou a pausa do universo vazio e a retomada sem contar o tempo offline. O [ensaio de emergência](tests/p2-emergencia.md) adicionou uma reprodução sem o Luna, a correção do escape lento em três clientes e a pausa com troca de piloto. O servidor limita o grupo a 4× quando alguém está em voo atmosférico. A prioridade da redução simultânea e o menu local seguem a proposta D02.

O [primeiro ensaio](tests/p1-retooled.md) validou conexão, lançamento e reconexão. O [controle de acoplagem](tests/p1-acoplagem.md) revelou contagens erradas durante manobras. Na [nova rodada de recuperação](tests/p1-recuperacao.md), os 69.229 quadros dos clientes mantiveram o conjunto esperado. O servidor recompôs a nave depois de uma interrupção deliberada. Foram duas instâncias no mesmo computador com sondas sem tripulação.

| Área | Estado |
|---|---|
| Produto | [42 regras](specs/01-regras.md) e [decisões abertas](docs/decisoes.md) |
| Base | LunaMultiplayer 0.29.2, revisão definida em D06 |
| Implementação | [Cliente](tools/luna/README.md) e [recuperação experimental](tools/luna/lab/README.md) opcionais. Sem launcher próprio |
| Evidência | T01 e T14 parciais. T02 e T12 parciais em um PC. T04 parcial, sem troca de piloto ou dois PCs. T03 sem aceite |
| Alvo | O Retooled segue em laboratório. A [Lite completa](docs/compatibilidade.md) continua sem validação multiplayer |

## Próximo passo

Repetir T02 e T12 em dois PCs com latência, alarmes ativos, retorno real à SOI e consumo de vida e logística do Homestead. Medir a perda de atualizações de recursos em quedas com naves maiores. Validar quedas simultâneas de dois pilotos. Prosseguir com o teclado coletivo de T03 no [plano](docs/plano.md).

Para T04, substituir o cadastro de seis peças por grupos dinâmicos com uma versão por operação confirmada no host. Testar falhas durante o carregamento do segundo veículo, troca de piloto, atraso de rede e tripulação.

A campanha e a instalação de uso diário ficam fora dos ensaios. Comandos simultâneos de voo e restauração global ainda não estão implementados.
