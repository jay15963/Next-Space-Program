# T11 • Recuperação solo com o FMRS

> Este relatório registra a primeira prova, com a rede simulada. Consulte o [voo com o Luna conectado e a correção do inventário](fmrs-conectado.md) para os resultados posteriores.

Implementação experimental de [R35](../specs/01-regras.md) para o Sandbox em `dev/fases-7-9`. As partidas da dupla continuam na [versão estável 0.1.2](sandbox-dupla.md). Não usar um save da dupla para validar esta versão.

## Como recuperar um estágio

1. Em uma instalação descartável da branch, ao [exportar o Sandbox](../tools/luna/lan/Export-Sandbox.ps1), indique `-FmrsSource` com o caminho do GameData local que contém FMRSContinued 1.2.9.6, RecoveryController, ToolbarControl, ClickThroughBlocker e ModuleManager 4.4.0. O convidado usa sua própria cópia com `Jogar-NSP.ps1 -PrepareOnly -FmrsSource <GameData>`. O ZIP exclui esses mods. Sem a opção, o perfil segue sem FMRS.
2. PilotoA deve estar sozinho. Arme o FMRS antes de separar um booster controlável e sem tripulação. Desligue a recuperação automática. O servidor precisa ter confirmado a separação física nessa sessão. Uma desacoplagem de portas de atracação não vale.
3. Estacione a nave principal em órbita acima da atmosfera. Corte o acelerador, deixe o tempo em 1× e espere passar o horário previsto do pouso, com margem para estabilizar. O servidor recusa um pouso posterior ao presente preservado, com tolerância de um segundo.
4. Selecione o estágio. Aguarde a autorização e clique de novo no mesmo estágio em até 10 segundos. A nave principal e a data ficam preservadas. Só a cena local do FMRS volta ao instante da separação.
5. Pouse em terra sem perder peças. Espere o estágio parar e selecione a nave principal no FMRS. Aguarde a confirmação antes de chamar o convidado. Ele tenta entrar manualmente.

A recuperação registra o booster **pousado**. Não credita fundos nem recupera peças no centro espacial. A sessão fica exclusiva durante o voo local, com F5/F9 bloqueados. Se o estágio for destruído, houver uma recusa ou faltar a confirmação, não use o save local como substituto do universo. Encerre o cliente de teste e confira o servidor antes de reconectar. Ainda falta um cancelamento confortável no jogo. Uma desconexão encerra a reserva e invalida mensagens atrasadas da sessão anterior.

## Como a nave principal fica protegida

- O [cliente](../tools/luna/fmrs/client/SoloWorld.cs) clona o presente antes da troca de cena e bloqueia o tráfego normal do voo histórico. Confere a nave, as peças e a ausência de tripulação no booster. Só o resultado do pouso atravessa a troca de cena. Não aplica o universo nem os créditos acumulados pelo FMRS.
- No primeiro voo, o KSP gerou novos identificadores persistentes ao montar a cópia enquanto a cena antiga ainda existia. O teste detectou diferença entre a imagem da separação e a nave local recarregada. O cliente agora preserva os IDs de cada cópia após comparar a identidade da nave, a ordem, os identificadores de voo e os nomes das peças. O servidor continua recusando identidades divergentes.
- O [servidor](../tools/luna/fmrs/LandingHost.cs) retém o horário, exige posse da nave principal e uma separação registrada, e rejeita alterações comuns de voo durante a repetição. A [validação](../tools/luna/fmrs/landing/LandingProof.cs) confere peças, parentesco, corpo celeste, inventário, quantidades e capacidades. Só admite reposição de eletricidade e ar de admissão. A mensagem tem limite de 1 MiB. A troca do arquivo do estágio ocorre antes da publicação em memória. Repetir uma confirmação idêntica não cria outro estágio.

## Ensaio de voo

Retooled 1.13, build 11134, com FMRSContinued 1.2.9.6. Em uma cópia local e descartável, o [piloto de teste](../tools/luna/fmrs/flight/Pilot.cs) comandou o foguete pela física do jogo. A [sonda](../tools/luna/fmrs/flight/FlightProbe.cs) acionou as chamadas reais do FMRS com permissão simulada. O cliente Luna não estava conectado nesse voo.

Na segunda execução o foguete se separou a 25.302,8 m. A nave principal atingiu órbita, aguardou o horário de referência e ficou preservada. O FMRS carregou o estágio localmente em UT 119,66 s. A frenagem começou a 2.848,9 m com velocidade vertical de −307,25 m/s. O booster pousou sem paraquedas em UT 279,72 s, com −0,818 m/s na vertical e 0,060 m/s na horizontal. Manteve as 12 peças, quatro pernas e 64,964327 unidades de combustível líquido. Ficou parado por mais de dez segundos antes do retorno.

| Medição da nave principal | Antes da repetição | Depois de voltar |
|---|---:|---:|
| Instante de preservação e primeiro retorno, em segundos de universo | 330,02 | 330,06 |
| Peças | 5 | 5 |
| Combustível líquido | 18,508945 | 18,508945 |
| Oxidante | 22,622035 | 22,622035 |
| Periastro | 78.499,60 m | 78.499,70 m |
| Apoastro | 83.333,95 m | 83.333,95 m |

A órbita foi medida outra vez após três segundos de estabilidade. Os identificadores da nave principal e do booster, incluindo os IDs de voo e persistentes das 17 peças, coincidiram nas imagens comparadas. A cena passou de nove para dez veículos porque o booster já não estava no presente. A sonda encontrou exatamente um exemplar pousado.

Após o sinal final de retorno, ao encerrar a cópia diretamente em voo, houve exceções em `KnowledgeBase.OnMapFocusChange` e `FMRS_Core.detach_handlers` durante a destruição da cena. A sonda sem Luna não inclui a proteção [MapExit](../tools/luna/time/MapExit.cs) do cliente completo. Verificar as duas ocorrências no teste conectado.

Para reproduzir, compile [as duas sondas](../tools/luna/fmrs/flight/Build-FlightProbe.ps1) com as referências Managed do KSP 1.12.5 e o Harmony do laboratório. Use somente uma cópia nova e sem cliente de rede. As DLLs de teste vão no GameData dessa cópia. O ensaio exige a nave privada `NSP-Ascend.craft` de 17 peças na raiz, os marcadores vazios `t11-arm.flag` e `t11-disposable.flag` e a ausência de save `T11Solo` e sinais de voos anteriores. O marcador `t11-quit.flag` encerra a cópia. Os arquivos do jogo, da nave, dos mods e da telemetria ficam fora do Git.

## Verificação separada do servidor

O [teste de publicação](../tools/luna/fmrs/landing/Test-StageHost.ps1) aceita `-ServerPath`, `-Runtime` e `-FlightDir` apontando para as capturas do voo. Ele usa o plugin compilado, o armazenamento do Luna e um cliente simulado. Injeta o registro da separação já confirmada. Compara o estágio inicial, o nó destinado ao envio e a cópia recarregada, além da identidade da nave principal antes e depois. O modo alternativo `-RecordedVessels` usa arquivos do voo 159 e uma separação sintética.

Com as capturas do segundo voo, passaram 43 verificações de queda e reconexão, 94 de publicação e 18 de recarga em novo processo. A queda bloqueou a entrega atrasada. O universo vazio ficou parado. A recusa de escrita forçada não publicou o estágio nem removeu sua marca de exclusão. Ao tentar outra vez, o horário do servidor permaneceu em UT 330,19257 s até a liberação. O envio repetido não criou uma segunda nave. Na recarga havia uma nave em órbita e um booster pousado. O servidor usou as duas naves da prova e um relógio próprio inicializado a partir da captura, sem importar os asteroides do jogo.

O [teste do cliente](../tools/luna/fmrs/probe/Test-FmrsClient.ps1) cobriu seis processos incluindo desconexão, recusa e exceções. Passaram as 42 verificações de [integridade](../tools/luna/fmrs/landing/Test-LandingProof.ps1), as 20 de [Harmony](../tools/luna/fmrs/client/Test-FmrsHooks.ps1) e as regressões de admissão, sessão, F5/F9 e perfil. O preparo opcional dos mods foi conferido em duas pastas sintéticas, sem distribuir pacotes.

**Pendente** • Executar o voo com o cliente conectado ao servidor desde o lançamento. Verificar se a separação real gera o registro de recuperação, se o convidado recebe a recusa durante o pouso e se, após liberação e reinício, vê uma nave em órbita e um único booster pousado. Repetir em dois PCs com Radmin. Esta rodada não certifica o uso em carreira ou no Homestead Lite.

## Inventário de carga e do Kerbal

O [teste T05](../tools/luna/crew/inventory-check/Test-Inventory.ps1) usa o servidor do Luna, mensagens sintéticas e dois registros separados. O porão começa com duas luminárias e a mochila vazia. Depois de transferir uma, desconectar e ler as duas fichas, o esperado é uma em cada lugar. O observador recebeu os mesmos valores que ficaram no disco.

| Mensagens recebidas | Porão | Mochila | Total |
|---|---:|---:|---:|
| Transferência completa | 1 | 1 | 2 |
| Só a mochila foi atualizada | 2 | 1 | 3 |
| Só o porão foi atualizado | 1 | 0 | 1 |
| Ficha pessoal antiga repetida | 1 | 0 | 1 |
| Porão anterior com horário mais antigo | 1 | 1 | 2 |
| Porão anterior repetido com o mesmo horário | 2 | 1 | 3 |

A versão 0.1.2 e a experimental tiveram os mesmos quatro casos de divergência. São casos dirigidos, sem estimativa de frequência em jogo. A proteção de carga no retorno do FMRS não corrige uma transferência comum entre porão e mochila. Usar `-RequireConservation` para tornar perda ou duplicação uma falha do teste. A próxima correção precisa gravar as duas pontas da transferência juntas e descartar repetições.
