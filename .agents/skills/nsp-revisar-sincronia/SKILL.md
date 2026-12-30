---
name: nsp-revisar-sincronia
description: Auditar diffs e propostas do Next Space Program quando envolverem tempo compartilhado, entradas, acoplagem, recompensas, FMRS ou restauração.
---

# Revisar sincronização

Consulte [simulação](../../../specs/02-simulacao.md) e [aceitação](../../../tests/aceitacao.md). Escolha apenas os riscos pertinentes ao diff. Se só existir uma proposta, rotule a análise como revisão de desenho.

- Identifique quem confirma o evento, qual é sua identidade, o que muda e o que precisa se conservar. Descreva os estados vistos pelo host e pelo convidado.
- Para entradas, inverta a ordem de chegada e solte uma tecla por vez. Compare com a referência em um teclado. Para acoplagem, envie mentalmente uma atualização anterior após o novo conjunto existir.
- Para economia e rotas, repita uma confirmação antes e depois de F9. Confira o saldo de cada agência, o estoque e a geração. Para pausa, examine combustível, oxigênio, motores e ações enfileiradas.
- Para FMRS, intercale início de recuperação e segunda conexão nos dois sentidos. Procure entrada parcial e ações ocultas ainda acessíveis.
- Entregue primeiro perdas de save ou duplicações, depois divergências de comando e interface. Para cada achado, inclua arquivo, regra, sequência reproduzível, resultado esperado e evidência disponível. Uma hipótese exige teste e não deve ser descrita como falha observada.
