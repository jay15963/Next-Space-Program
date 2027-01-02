# Primeiro ensaio com duas máquinas

Objetivo • observar um voo em conjunto e conseguir desfazê-lo com segurança. Execute somente quando houver um protótipo e duas pessoas ou instâncias disponíveis. Duas instâncias na mesma máquina são uma simulação local e precisam ser identificadas como tal.

Para testar agora, use a [cópia isolada da dupla](sandbox-dupla.md) com o item 5. A sequência que exige restauração global permanece para depois desta rodada.

## Primeiro ensaio disponível no item 4

Siga o [guia do Radmin](../tools/luna/lan/README.md) e leia as [limitações](rodada-04.md). Rode esta sequência curta antes do plano completo.

1. A e B comparam os perfis. Em uma cópia descartável, introduzir um arquivo de configuração de teste diferente em B e confirmar que o verificador recusa o resumo de A. Voltar à cópia idêntica.
2. A abre um universo novo e B entra. Registrar o indicador de sincronização e comparar UT por 60 s em 1×. Anotar atraso e diferença máxima. Parar diante de divergência crescente ou falta de relógio.
3. Em uma nave parada, testar a câmera e o bloqueio de comandos do espectador, liberar a nave e transferir o comando. Comparar os tanques antes e depois. Verificar a interrupção do warp pelo alarme de B.
4. Com a nave em repouso, B sai e retorna. Depois ambos saem. Conferir se a data do universo se mantém enquanto a sessão está vazia e se a retomada preserva as naves. Somente depois de passar em repouso, testar T04 em uma cópia descartável.
5. Repetir a separação com o convidado saindo antes e depois de o servidor receber as duas naves. Conferir os [dois resultados previstos](t04-queda-separacao.md) após reingresso. Comparar IDs de peças, tripulação e combustível descontando o consumo real. Medir atraso entre acionar o estágio e o outro PC assumir o booster.

A sequência completa abaixo é um plano futuro. F5 e F9 globais dependem do item 6.

## Preparar

- Usar instâncias descartáveis, campanha nova e cópia de segurança fora das pastas ativas. Nunca selecionar a carreira habitual.
- A hospeda. B conecta. Anotar versões do LunaMultiplayer, jogo e perfil de mods, revisão de código e configuração física. Identificar máquinas só como A e B.
- Registrar antes do voo a data universal, taxa, partes, tripulação, recursos, contratos, saldos e eventos pendentes. Preparar estação-alvo, lançador com estágio controlável e alarme de B.
- Registrar o custo de um voo solo de referência e a variação natural da simulação. Definir tolerâncias de posição, rotação e velocidade antes da execução. Não arredondar diferenças de identidade, contagem ou créditos.

## Sequência

| Passo | Ação | O que observar nas duas telas |
|---|---|---|
| 1 | A usa F5. B tenta F9 | Snapshot válido e nenhuma mudança pelo convidado |
| 2 | A pilota, B observa, depois invertem | T03 inclui jatos de RCS, motor, estágios e menu de peças |
| 3 | Separar. B pousa o booster e A segue à órbita | Dois veículos, duas trajetórias e um único débito de propulsor por motor |
| 4 | A acelera com alarme de B | Hora do corte, fator aplicado e diferença entre PCs |
| 5 | Acoplar, separar e acoplar novamente | T04, sem saltos ou objetos órfãos |
| 6 | A usa F9 após os dois confirmarem a comparação | Todos regressam ao passo 1. Verificar que mensagens anteriores não reaparecem |
| 7 | Repetir voo curto e interromper apenas o convidado durante a queima | T12, congelamento e aviso. Verificar retomada por terceiro em sessão maior |

## Critério de interrupção

Se ocorrer perda de nave, tripulação duplicada, divergência de saldo ou falha de restauração, preserve evidência local, pare a sequência e volte à cópia descartável. Não reutilize uma campanha divergente na rodada seguinte.

Use o [modelo de resultado](../docs/modelos/ensaio.md). Registre cada falha isoladamente. Um relato de sucesso exige registro de ambos os lados. Para afirmar suporte de 3 a 5 jogadores, repetir na faixa-alvo.
