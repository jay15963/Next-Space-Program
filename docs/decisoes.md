# Decisões e perguntas em aberto

As [42 regras](../specs/01-regras.md) são a referência do produto. Esta página esclarece ambiguidades que afetam a implementação. A coluna de proposta não cria um requisito.

## Respostas incorporadas

| Tema | Regra vigente |
|---|---|
| Mérito do contrato | R18. Quem conclui recebe o benefício, mesmo que outra pessoa tenha aceitado |
| Pesquisa | R17 e R27. Pilotar é livre. Construir exige a tecnologia da agência solicitante |
| Hangares | R26 e R27. O grupo pode escolher entre uma nave compartilhada nos dois edifícios e projetos individuais. Só o compartilhado transmite as edições. Conflitos preservam a edição aceita primeiro e avisam o outro jogador. |
| Pilotagem | R10. Após a primeira partida da dupla, um piloto por nave e espectadores passivos. O piloto pode mudar durante a missão |
| Voltar de uma pausa de emergência | R36. Qualquer jogador conectado pode retomar. F5/F9 continuam exclusivos do host |
| Entrada durante uso do FMRS | R35. Recusar, explicar e aguardar nova tentativa após aviso do host |

## D06 • Base definida

Por decisão do responsável pelo projeto, o Next Space Program usará o [LunaMultiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer). A versão 0.29.2 é a referência técnica inicial para P1. A escolha da base está encerrada. A revisão de implementação e a compatibilidade com Retooled ainda dependem dos testes [T01 e T14](../tests/aceitacao.md).

O repositório é público. A campanha, as informações de conexão e os saves dos jogadores continuam privados.

## Pendências para a etapa correspondente

| ID | Decisão pendente | O que testar ou propor |
|---|---|---|
| D01 | Quem paga um lançamento feito por outra agência? Como tratar adiantamentos, multas e conclusões automáticas ou simultâneas? | Separar custo, pagamento inicial e conclusão. Reproduzir objetivos por tempo. Não escolher o aceitante como beneficiário por conveniência. P4 |
| D02 | O que fazer com pedidos simultâneos de aceleração e redução? Qual é o efeito local de Esc? | Proposta de favorecer a menor taxa solicitada e reservar Esc ao menu local. Os alarmes de espectadores continuam válidos. P2 |
| D03 | Qual a área e a duração da proteção de saída? O que fazer com a mesma pista ocupada? | Medir ocupação, testar espera e pontos de saída distintos sem desativar colisões em voo. P5 |
| D04 | Como recuperar uma sessão quando o próprio host cai? | Avaliar espera local e retomada pelo último estado íntegro. Não assumir migração de servidor. P2 |
| D05 | FMRS pode repetir um estágio sem alterar a história compartilhada? | Pesquisa futura. A regra atual R35 continua valendo. P3 |

Registre decisões novas com [este modelo](modelos/decisao.md). Referencie as regras afetadas e preserve a razão de cada substituição.
