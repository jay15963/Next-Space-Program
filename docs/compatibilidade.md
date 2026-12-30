# Compatibilidade e fontes

**Inventário parcial de 30/12/2026.** O log da Lite de uso diário registra KSP 1.13.0.11134 no Windows x64. Pastas e arquivos locais indicam Homestead, Kerbalism, JNSQ, FMRS, Alarm Warp Guard, Procedural Parts, TweakScale, Strategia, Contract Configurator, ZTheme e SSPX Redux. A lista é descritiva e não serve como manifesto reproduzível. A campanha atual e seu save não são dados de teste.

## Base escolhida e referências históricas

O [LunaMultiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer) é a base do projeto por decisão [D06](decisoes.md). A referência inicial para comparar versões do jogo é a [revisão 60a2ed5 da versão 0.29.2](https://github.com/LunaMultiplayer/LunaMultiplayer/commit/60a2ed5dbfdddc08536a98b999c781e3c12b0649), sob [licença MIT](https://github.com/LunaMultiplayer/LunaMultiplayer/blob/0.29.2/LICENSE). Conjunction e DarkMultiPlayer ficam no histórico de pesquisa.

| Base | Evidência disponível | Riscos e limites |
|---|---|---|
| [LunaMultiplayer 0.29.2](https://github.com/LunaMultiplayer/LunaMultiplayer/releases/tag/0.29.2) | Publicação para KSP 1.12 com correções de acoplagem, contratos e troca de SOI. [Wiki de compatibilidade](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Mod-support) | Retooled é declarado incompatível. Verificar APIs ausentes, controle de nave, progressão por agência, Procedural Parts, suporte de vida e estáticos do Kerbal Konstructs |
| [Conjunction v0.13.1-b](https://github.com/spaceody/Conjunction/releases/tag/v0.13.1-b) | [Projeto](https://github.com/spaceody/Conjunction) para 1.12.5 com progressão por nação, launcher e referência física comum nas proximidades | O autor alerta sobre acoplagem, formação e transferência de controle. Avanço temporal independente diverge de R05 |
| [DarkMultiPlayer](https://github.com/godarklight/DarkMultiPlayer) | Mod com carreira e modos de controle da aceleração | Avaliar se o mecanismo de controle permite qualquer jogador reduzir a taxa sem assumir privilégios. Confirmar aderência ao restante da Lite |

As três bases apareciam com licença MIT na consulta à API do GitHub. Conferir o arquivo de licença e os avisos da revisão escolhida e de cada dependência antes de reutilizar qualquer código. O [protótipo P1](../tests/p1-retooled.md) compila o Luna a partir de uma cópia externa. A Lite completa ainda não foi testada.

## Matriz mínima de investigação

| Camada | Controle | Repetir no alvo | Resultado |
|---|---|---|---|
| Jogo e conexão | KSP 1.12.5 isolado | Retooled 1.13.0.11134 isolado | Entrada, voo e reconexão em um PC. Pendentes dois PCs e perfil da Lite |
| Tempo e física | T02, T03 e T04 com peças básicas | JNSQ, alarmes, peças procedurais e TweakScale | Pendente |
| Economia e logística | T06, T07 e T09 com estado sintético | Configuração Lite de ciência, contratos, colônias, suporte de vida e patches | Pendente |
| Recuperação | F5/F9 e separação básica | [FMRS](https://github.com/linuxgurugamer/FMRS) e [Alarm Warp Guard](https://github.com/genyk1p/AlarmWarpGuard) | Pendente |
| Instalações | KSC padrão | Avaliar [Kerbin Renewal para JNSQ](https://spacedock.info/mod/3680/Kerbin%20Renewal%3A%20JNSQ%20launch%20sites), estáticos, terreno e plataformas | Pendente |

Nenhuma expansão de KSC está escolhida. Registrar mod, versão e configurações por ensaio. Mudar uma camada por vez. Disponibilidade de peças no editor e inicialização até o menu não comprovam sincronização.
