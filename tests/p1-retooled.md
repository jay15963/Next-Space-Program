# P1 • Luna 0.29.2 no KSP Retooled

**30/12/2026 · Decisão técnica provisória — manter o Retooled no laboratório.** O bloqueio inicial é contornável no código do cliente para 1.13.0.11134. O alvo continua experimental. A evidência cobre conexão e trânsito de uma nave entre três processos locais. A compatibilidade da Lite completa, o co-controle e a acoplagem continuam em aberto.

## Por que o cliente original falhou

O [limite do Luna](https://github.com/LunaMultiplayer/LunaMultiplayer/blob/0.29.2/LmpGlobal/KSPCompatible.cs) aceita 1.12.0 a 1.12.9. Em [MainSystem](https://github.com/LunaMultiplayer/LunaMultiplayer/blob/0.29.2/LmpClient/MainSystem.cs), o método Awake retorna antes de inicializar os eventos se a versão for recusada. O método Start ainda tenta montar os sistemas. O log mostrou falhas em seus construtores ao registrar eventos. O menu principal do KSP chegou a abrir mesmo com o Luna inoperante.

A [wiki de suporte do Luna](https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Mod-support) registra incompatibilidade com Retooled. O [histórico do Retooled](https://github.com/KSP1Retooled/retooled/issues/35) descreve o problema com WriteNode. Inspecionamos as bibliotecas locais e encontramos as três APIs privadas de que o [serializador](https://github.com/LunaMultiplayer/LunaMultiplayer/blob/0.29.2/LmpClient/Extensions/ConfigNodeSerializer.cs) depende.

- Método de instância `WriteNode(StreamWriter)`.
- Método estático `PreFormatConfig(string[])`.
- Sobrecarga estática `RecurseFormat(List<string[]>)`.

O [adaptador](../tools/luna/NspRetooled.cs) mantém a faixa original intacta e acrescenta uma única combinação de versão e build. O cliente lê e escreve um nó aninhado pelo caminho normal e pelo caminho com buffer reutilizável. Um erro ou retorno incoerente reprova a verificação. O servidor recebe a versão verdadeira. No conjunto testado não foi preciso editar o jogo, o servidor ou substituir métodos de serialização.

## Ambiente

- Um PC Windows x64. Servidor oficial 0.29.2 com runtime .NET 6.0.36 isolado e escuta somente no loopback. Anúncio público, site e UPnP desabilitados. Controle de mods desabilitado para separar o teste do protocolo da validação de perfil. Não reutilizar essa configuração para um servidor exposto.
- Um cliente KSP 1.12.5.3190 e dois Retooled 1.13.0.11134. Cópias físicas com conteúdo padrão, expansões, Harmony e Luna. Os arquivos principais do Retooled vieram de uma instalação paralela de mesma versão. Nenhuma campanha habitual foi usada.
- Cenário Sandbox descartável. Sem JNSQ, Kerbalism, colônias, mods de peças, Radmin ou instalações da Lite. O cliente de voo recebeu um instrumento local, de uso único, que chamou o lançamento pelo jogo e ativou o primeiro estágio.
- Build de laboratório com identificador sintético, verificação de atualização do início desativada e sem ajuste NTP no cliente. Mesma máquina e relógio do sistema. O builder versionado gera uma variante limpa sem essas alterações de ensaio. A comparação das instruções de 13 métodos em NspRetooled, CompatibilityChecker e ConfigNodeSerializer mostrou igualdade entre as duas variantes. Somente a variante de laboratório foi testada online em loopback.

## Resultados de T01 e T14

| Execução | Inicialização do Luna | Conexão e KSC | Evidência |
|---|---|---|---|
| Retooled com ZIP original | Falhou | Sem conexão | 61 falhas de criação de sistemas, nenhuma tentativa registrada de aplicar ajustes a módulos de peças |
| 1.12.5 de controle com cliente recompilado | Concluída pela faixa original | Sim | Mesma lista de 302 tentativas de ajuste observada nas cópias corrigidas |
| Retooled A com adaptador | Concluída | Sim | Recebeu a nave e mais tarde reconectou com o veículo em voo |
| Retooled B com adaptador | Concluída | Sim, entrou também em voo | Lançamento da GDLV3 de 27 peças sem tripulantes |

1. O servidor registrou os três clientes simultaneamente e confirmou o mesmo subespaço inicial. Isso não implementa o requisito de tempo unificado do NSP.
2. Os observadores A e controle receberam o mesmo identificador de nave e uma representação serializada com 27 peças em PRELAUNCH. O log do piloto mostrou FLYING após o primeiro estágio e ultrapassou 59 km de altitude. A gravação do servidor registrou FLYING, 27 peças e altitudes crescentes em amostras sucessivas.
3. A saiu e voltou durante a subida. O servidor voltou a três jogadores. A recebeu a mesma nave em FLYING com 27 peças. Os observadores ficaram no KSC, sem simular fisicamente cada peça. Comparação de posição por quadro e aproximação de duas naves não foram realizadas.
4. Nenhuma linha de exceção do KSP nas execuções conectadas analisadas. Houve uma ocorrência por inicialização Retooled de resolução de `LmpClient.XmlSerializers` seguida de redirecionamento para `System.Xml`. O log também registrou normalização de dois valores infinitos de DiscoveryInfo pelo próprio Luna. Verificar impacto em persistência e em outros tipos de veículo antes de considerar resolvido.
5. O Luna corrigiu o relógio em até 38,109 s no observador Retooled e 37,628 s no controle durante a preparação concorrente de outra instância. Na passagem do cliente B para voo houve ajuste de 3,606 s. A reconexão de A não registrou ajustes até o encerramento. Isso não estabelece causa nem garante estabilidade. A diferença é o tamanho do ajuste local do Luna, não uma medição direta de divergência entre os PCs.
6. Servidor e três clientes encerrados. Perfis temporários voltaram a exigir consentimento. Logs brutos, jogo, DLLs e estado do servidor ficam fora do Git.

## Próxima comparação

Repetir sem cópias de arquivos concorrentes, em dois computadores e com relógios medidos. Validar T02 e T04 primeiro em KSP padrão e depois no mesmo perfil de mods, adicionando uma camada por vez. Registrar posição relativa, composição e recursos antes e depois de cada contato e restauração. O lançador ainda não valida perfil e o teste de entrada com versões diferentes não deve se tornar política de produção.

**Quando reconsiderar 1.12.5** — se houver perda de estado reproduzível exclusiva do Retooled, falha de acoplagem ou diferença de tempo que persista somente nele sob carga comparável, isolar a API responsável. Se a correção exigir manter um segundo simulador ou alterar instalações reais, preferir 1.12.5 na edição multiplayer. Por enquanto, não existe evidência para descartar o Retooled.

[Compilação e verificação](../tools/luna/README.md) · [Cenários](aceitacao.md) · [Plano](../docs/plano.md)
