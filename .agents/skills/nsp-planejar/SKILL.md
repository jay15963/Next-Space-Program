---
name: nsp-planejar
description: Planejar mudanças nas regras ou no escopo de Next Space Program antes de editar especificações ou código. Use quando uma escolha do grupo afetar mais de um sistema.
---

# Planejar uma mudança

Leia [regras](../../../specs/01-regras.md), [decisões](../../../docs/decisoes.md) e [cenários](../../../tests/aceitacao.md). Reconstrua o pedido mais recente sem presumir que a memória do chat está disponível.

1. Expresse a mudança por ator, ação, recurso, consequência e exceção. Separe autorização de pilotar, capacidade de fabricar, pagador, executor da etapa e beneficiário final. Não deduza uma da outra.
2. Mapeie cada efeito a R e T. Registre o que continua igual. Em particular, transferência de ciência não concede tecnologia e acesso a um estaleiro não transfere pesquisa.
3. Compare uma sessão solo, duas agências e reconexão após F9. Se a regra exigir uma decisão ainda ausente, registre um contraexemplo mínimo e preserve o restante do escopo.
4. Para planejamento, devolva a menor tarefa testável usando o [modelo](../../../docs/modelos/tarefa.md). Para mudança documental pedida, atualize os dois lados da matriz e execute `node tools/check-docs.mjs` a partir da raiz. Não inicie o protótipo ao receber apenas uma decisão de design.
