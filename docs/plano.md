# Plano por etapas

A primeira entrega jogável terá como meta o voo de dois jogadores. Só avançar uma alegação de compatibilidade até onde houver teste. A ordem abaixo é uma proposta técnica.

| Etapa | Entrega | Evidência para seguir |
|---|---|---|
| P0 • Preparação | Regras, riscos, cenários e rotinas de agentes | Verificador documental passa e dúvidas permanecem identificadas |
| P1 • Viabilidade | Verificação do LunaMultiplayer em ambiente de controle e no alvo Retooled | Origem e licença registradas, dois clientes conectados ou bloqueio reproduzível por versão do jogo, T01 e T14 |
| P2 • Relógio e entradas | Um relógio, pausa por queda, um piloto por nave e espectadores | T02, T03 e T12, com efeitos medidos em ambos os lados |
| P3 • Voo vertical | Separação, booster, encontro, acoplagem, restauração | T04, T05, T10, T11 e [voo em dois PCs](../tests/dois-pcs.md) |
| P4 • Agências | Caixa, ciência, pesquisa, contratos e estratégias | T06 e T07, inclusive tentativas repetidas |
| P5 • Lite | Kerbalism, produção, colônias, rotas, estaleiros e KSC | T08 e T09 com o perfil de mods identificado |
| P6 • Grupo | Launcher, interface, operação e regressão com mais amigos | T01 a T14 na versão candidata com registros de 3 a 5 jogadores |

## Tarefa de P1 e evidências

O [primeiro ensaio](../tests/p1-retooled.md) comprovou viabilidade inicial. Repetir em dois PCs e completar o passo 3 antes de considerar a etapa concluída.

**Objetivo** — identificar o que precisa mudar para o LunaMultiplayer funcionar com a Lite e o Retooled.

1. Conferir a [revisão de referência do Luna](compatibilidade.md), sua licença e os requisitos de compilação.
2. Em instalações separadas, reproduzir a menor sessão possível e distinguir incompatibilidade do jogo de interferência de mods. Rodar a versão de controle apenas se disponível e autorizada.
3. Observar comando conjunto, separação e acoplagem em dois clientes. Registrar as divergências mesmo se o menu e a conexão funcionarem.
4. Preencher [registro de decisão](modelos/decisao.md) com dados comparáveis. Manter como inconclusivo o ambiente não testado.

**Limite da tarefa** — registrar a viabilidade e os bloqueios da integração do Luna. Mudança da instalação principal, migração de campanha e distribuição ficam fora dessa comparação.
