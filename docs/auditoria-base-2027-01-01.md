# Next Space Program — auditoria da base multiplayer

**1º de janeiro de 2027 · P2 em andamento, com protótipos de P3.** Escopo limitado à leitura do projeto, testes sem jogo e revisão de evidências. Nenhum cliente, servidor, conexão externa ou campanha foi iniciado. Os voos abaixo são históricos, com pilotos automatizados em um único PC.

## Decisão técnica

Manter o Luna 0.29.2 como ponto de partida. Já oferece transporte, armazenamento e controle de veículos, e os experimentos locais comprovaram que é possível compartilhar comandos e recuperar um voo. O NSP ainda precisa decidir no host quais mudanças de composição e de campanha são válidas e aplicá-las uma única vez. Não usaria esta versão numa carreira de jogadores.

Manter Retooled 1.13.0.11134 no laboratório e KSP 1.12.5 como controle. A adaptação em [Build-Client.ps1](../tools/luna/Build-Client.ps1) altera o teste de versão e injeta fontes na cópia compilada. O host modifica uma versão específica do servidor em [New-LabHost.ps1](../tools/luna/lab/New-LabHost.ps1). Uma atualização do Luna ou do jogo exige repetir a comparação. Os registros atuais não isolam o Retooled como causa dos problemas de persistência. Ver [P1](../tests/p1-retooled.md).

## Progresso por evidência

Estimativa minha, com peso igual por [cenário de aceitação](../tests/aceitacao.md). Mede cobertura demonstrada. Não mede horas despendidas, custo restante ou chance de um voo dar certo.

- **0** — sem demonstração funcional da regra específica do NSP.
- **1** — componente isolado ou parte secundária do cenário demonstrada.
- **2** — comportamento central demonstrado em jogo local com limitações relevantes.
- **3** — critérios funcionais locais completos, com regressão reproduzível e sem falha crítica pendente no cenário.
- **4** — aceitação na topologia e perfil previstos, incluindo computadores distintos e grupo quando exigido.

| Cenário | Pontos de 4 | Melhor evidência e limite |
|---|---:|---|
| T01 Conexão | 2 | Três instâncias locais. Faltam conferência completa do perfil e conexão em máquinas distintas. |
| T02 Tempo | 2 | [Pausa do universo, warp e alarmes](../tests/p2-tempo.md) demonstrados. Faltam limites concorrentes de atmosfera e SOI em rede real. |
| T03 Comandos | 2 | [Teclas simultâneas](../tests/p2-tripulacao.md) e [menus](../tests/p2-pecas.md) selecionados. Faltam teclados físicos, demais ações e simetria. |
| T04 Acoplagem | 2 | [Três acoplagens e recuperação](../tests/p1-recuperacao.md) no cenário fixo. A confirmação nova do host só foi exercitada por testes. |
| T05 EVA | 0 | Falta demonstrar assento, estoque e tripulante únicos após EVA e reconexão. |
| T06 Agências | 0 | Sem prova de separação da tecnologia, fundos e ciência por agência. |
| T07 Contratos | 0 | Falta o crédito único ao executor, inclusive após repetição. |
| T10 F5/F9 | 0 | Restauração parcial de naves não cobre o universo, a campanha e ações antigas após F9. |
| T11 FMRS | 1 | Separação e pouso demonstrados. Faltam FMRS solo e bloqueios de entrada e de reversão em grupo. |
| T12 Desconexão | 2 | [Queda, retorno e pouso](../tests/p2-retorno-dupla.md). Há recusas de gravação e limitações de motor e posição. |
| T14 Luna | 2 | Viabilidade nos testes locais. Falta medir a combinação de versões com a Lite. |
| T08 Editores e KSC | 0 | Faltam edição simultânea, projetos e ocupação de plataforma. |
| T09 Persistência da Lite | 0 | Faltam rotas, suporte de vida, estoque e produção sob pausa e restauração. |
| T13 Interface | 1 | Aviso de emergência e espectador parciais. Faltam interface completa, tema e teste em grupo. |

**Base antes da Lite, P1 a P4** — 13 de 44 pontos em 11 cenários, ou **30%** arredondados. **Projeto completo** — 14 de 56 em 14 cenários, ou **25%**. P0 é preparação. O [plano](plano.md) exige regressão em grupo em P6. Nenhum cenário tem aceite em dois PCs. Não há estimativa de prazo confiável.

## Principais riscos e reproduções

1. **Estado da nave ao sair, R31/R36.** Os registros locais do host nas rodadas 132, 153 e 162 contêm `exit declined` com `InvalidDataException`. [ExitStore.cs](../tools/luna/time/ExitStore.cs) registra só o tipo da exceção. Isso prova rejeição da atualização, sem demonstrar corrupção do save ou a causa exata. Reproduzir com a última composição aceita e o inventário de saída, identificar a validação específica e comprovar que uma falha preserva integralmente o estado anterior. Os testes sintéticos aprovados não explicam essas três ocorrências.

2. **Acoplagem e recibos, R12.** [CheckpointBridge.cs](../tools/luna/lab/CheckpointBridge.cs) compara a composição atual antes de consultar o registro. Apenas [HostHookTests.cs](../tools/luna/lab/HostHookTests.cs) invoca ImportFleet e ConfirmFleet. No teste, acoplar retorna revisão 1 e repetir imediatamente devolve 1. Separar retorna 2. Reenviar o primeiro pedido agora devolve 0, comportamento explicitamente esperado pelo teste atual. O [desenho técnico](../specs/02-simulacao.md) pede o recibo original. Distinguir consulta histórica de reaplicação física. A composição final deve permanecer na revisão 2. Rejeitar a reutilização do mesmo identificador com conteúdo diferente. Verificar interrupção entre gravação de naves e recibo.

3. **Limites do protótipo.** [VesselCheckpoint.cs](../tools/luna/lab/VesselCheckpoint.cs) exige seis identificadores. [NspReceiver.cs](../tools/luna/NspReceiver.cs) limita o receptor especial a Sandbox e grupos de três ou seis peças. O leitor do Luna também passou com 5+12, o que não amplia o escopo do checkpoint. [LandingRecovery.cs](../tools/luna/time/LandingRecovery.cs) exige exatamente um motor para a recuperação assistida. Generalizar com testes de criação, destruição, retirada, tripulação, recursos e troca de piloto.

4. **Dois computadores.** O laboratório exige o endereço local do próprio PC e desativa a atualização externa do relógio nesse perfil. Isolei as comparações de idade de [ClockClient.cs](../tools/luna/time/ClockClient.cs) e [FlightKeys.cs](../tools/luna/time/FlightKeys.cs). Com 500 ms ambas aceitam. A 501, 600 e 1.999 ms o relógio aceita e o teclado recusa. A 2.000 ms ambas recusam. Isso demonstra limites distintos. A ocorrência em rede e seu impacto real ainda precisam de medição. Simular atraso e diferença de relógio separadamente, mantendo proteção contra comandos antigos. O primeiro ensaio LAN exige perfil específico, autorização e [dois PCs](../tests/dois-pcs.md).

5. **Precisão e apresentação.** Em [T12](../tests/p2-transferencia.md), os deslocamentos de 11,5144 m e 11,4429 m diferiram em 7,15 cm. Já no voo 159 a réplica congelada tinha 619,692 m de erro no convidado, mesmo com variação física máxima de 0,946 m na janela medida. São métricas diferentes. No voo 98 o corte ocorreu a 324,262 m por 60,207 s, o host avisou em 1,793 s e o pouso foi a 0,818 m/s de velocidade vertical. O voo 162 perdeu a troca de controle e o 164 terminou antes da reconexão, com ignição divergente na entrega. O sucesso anterior não encerra o caso. Os testes de [Waterfall](../tests/p2-waterfall.md) não cobrem todos os motores.

## Verificações executadas agora

| Teste local sem KSP e sem servidor em execução | Resultado |
|---|---|
| Node, 38 arquivos de teste | 661 passaram, nenhum ignorado |
| Test-FleetLedger | 14 cenários aprovados |
| Test-LabHost | 7 verificações dos métodos reais de armazenamento em cópia temporária aprovadas |
| Test-Docking | 6 verificações aprovadas |
| Test-Clock | Aprovado, incluindo comandos, retomada, tanques e efeitos simulados |
| Test-Surface | 5.823 verificações internas aprovadas |
| Test-ExitStore | 33 verificações comuns e 46 com escrita ordenada aprovadas |
| Test-SplitOrbit | **Falha de compilação CS0117** com fontes geradas do Build156 copiadas para a área temporária. Falta DeferFirstPosition no dublê em [OrbitModel.cs](../tools/luna/tests/OrbitModel.cs). A [implementação real](../tools/luna/time/SurfaceReplica.cs) possui o método. A regressão orbital ficou sem resposta. |
| Verificador de documentação | 42 regras, 14 cenários, 52 vínculos e 3 skills |

Esta seleção não cobre todos os scripts do repositório. As contagens têm unidades diferentes e não devem ser somadas como se fossem voos.

## Estado local encontrado

NSP em `dev/luna-retooled-p1`, revisão `1fdefc4`. Luna em `60a2ed5`, limpo. No NSP havia dez arquivos modificados, sem preparação para commit, e um `CLAUDE.md` não rastreado. Os dez eram STATUS.md, tests/p2-transferencia.md e oito em tools/luna/lab — CheckpointBridge.cs, FleetStore.cs, FleetStoreTests.cs, HostHookTests.cs, New-LabHost.ps1, Test-FleetLedger.ps1, Test-LabHost.ps1 e VesselCheckpoint.cs. Preservados. Este relatório é adicional.

## Sequência de desenvolvimento proposta

1. **Restabelecer o teste de órbita.** Adequar o dublê ao contrato real e testar os caminhos que adiam e que liberam a primeira posição. Exigir compilação, execução e controle comparativo com o Luna original. Consolidar o resultado dos scripts em um comando. Preservar no repositório os roteiros reproduzíveis de voo, sem binários, credenciais ou saves.
2. **Fechar as falhas de gravação.** Reproduzir os três descartes, testar queda durante a gravação, consolidar recibos e validar repetição tardia após reinício. Bloquear o avanço se ocorrer perda de peças, duplicação ou débito indevido.
3. **Conectar o host ao voo.** Validar cada entrada da acoplagem, aplicar as saídas juntas e conservar passageiros e recursos. Incluir mudanças de piloto e motores múltiplos. Só então testar em voo.
4. **Validar a dupla.** Combinar comandos, alarme, limite atmosférico, separação, perda de rede e acoplagem numa sessão planejada, com medidas nos mesmos instantes. Tratar a queda do host separadamente. Seguir [decisões pendentes](decisoes.md) para D02 e D04.
5. **Fechar P3 e P4.** EVA, regras de FMRS, F5/F9 do host com descarte de mensagens da geração anterior. Depois, agências, ciência, contratos e transferências. Para D01, separar pagador, executor e beneficiário. Integrar a Lite somente depois de passar essas verificações.

**Economia de cota.** Sessões manuais por entrega, testes locais primeiro, logs filtrados, até três tentativas por estratégia. Uma repetição em jogo exige hipótese nova e critério de saída. Parar ao atingir o objetivo da etapa e registrar o resultado. Nenhuma execução automática foi agendada.
