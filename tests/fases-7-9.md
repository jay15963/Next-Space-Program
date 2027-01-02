# Desenvolvimento após o Sandbox 0.1.2

O [padrão para jogar](sandbox-dupla.md) da dupla segue em `v0.1.2`. A branch `dev/fases-7-9` tem exportação separada, identificada como `0.2.0-dev`. Não foi gerado um pacote experimental para substituir a versão da dupla. A rodada usou processos descartáveis, sem iniciar o jogo ou abrir uma sessão na VPN.

> Este registro descreve a primeira rodada. O [ensaio de recuperação solo](fmrs-solo.md) documenta a implementação posterior, o voo e os limites atuais.

## Item 7 • FMRS e admissão

No FMRSContinued 1.2.9.6 o salto leva a uma carga de jogo por `FlightDriver.StartAndFocusVessel`. Restaurar esse jogo diretamente pode regredir a nave principal, a tripulação e a economia. A reserva de sessão e o isolamento do universo são operações distintas.

- O servidor exige o host autenticado, sozinho, em 1×, sem pausa, participante entrando ou F5/F9 em andamento. A reserva expira em 12 segundos. Uma recuperação confirmada continua exclusiva até a liberação ou a desconexão do proprietário. A reserva sozinha não altera o universo.
- Se o convidado chegar primeiro, a validação de entrada impede a reserva. Se a recuperação vencer a disputa, o Luna recusa antes de aceitar o convidado, sem anunciar o ingresso. Depois de o host liberar a sessão, o amigo tenta entrar manualmente.
- Em rede, o cliente experimental protege botões, atalhos, chamadas de salto, troca de cena e retorno. O teste controlado de ida e volta usa uma implementação simulada de `IFmrsFork`. Nesta primeira rodada o cliente ainda bloqueava o salto. O perfil estável continua sem o FMRS.

### Evidência de T11

| Teste | Resultado |
|---|---|
| [Admissão no Luna](../tools/luna/fmrs/admission/Test-FmrsAdmission.ps1) | Mensagens serializadas passaram pelo leitor do Luna 0.29.2. Recusa, motivo, nome inválido, tentativa duplicada e nova conexão manual conferidos. |
| [Cliente de recuperação](../tools/luna/fmrs/probe/Test-FmrsClient.ps1) | Cinco processos com estado de voo simulado. Inclui pedido atrasado, perda de posse, ausência de isolamento, exceção na entrada ou retorno e desconexão. |
| [Proteções Harmony](../tools/luna/fmrs/client/Test-FmrsHooks.ps1) | 20 verificações com Harmony real e objetos de KSP e FMRS simulados. Conferidas separadamente 41 assinaturas na montagem instalada. A instalação dos interceptadores no Unity ainda exige teste no jogo. |
| [Sessão do plugin](../tools/luna/lan/Test-GlobalSession.ps1) | Reserva concorrente, expiração, recusa antes do registro, liberação, nova tentativa manual e bloqueio de F5/F9 durante recuperação em dois perfis. |

O próximo ensaio deve usar uma instalação descartável que separe os arquivos do plugin e do save. Conservar a data e a nave principal antes de aplicar o resultado de um único estágio. Conferir peças, recursos, tripulação e créditos uma vez. Interromper a operação se o retorno apontar para outra nave ou outra geração.

## Item 8 • Agências e economia

A [suíte de carreira](../tools/luna/career/README.md) passou em 80 verificações de domínio. Inclui 24 repetições simultâneas da mesma transferência, saldos separados, permissões de construção, pesquisa, estratégia, contrato aceito por um jogador e pago ao executor, falha de escrita e arquivo corrompido. O painel real passou com uma interface simulada. O relógio, o host e o cliente experimental compilaram.

O teste de sessão executou o plugin do servidor em quatro processos, dois por perfil, com clientes simulados. No Sandbox, o F5 e o F9 mantiveram o modo sem economia. Com a carreira de teste, cada conta recebeu os seguintes valores em fundos e ciência.

| Momento | Agência A | Agência B |
|---|---:|---:|
| Inicial | 500 e 50 | 0 e 0 |
| A envia a B e o host salva | 375 e 40 | 125 e 10 |
| B devolve parte após o F5 | 475 e 45 | 25 e 5 |
| Após F9 e repetição do pedido original | 375 e 40 | 125 e 10 |

O teste descartou um pedido da geração anterior e recusou um débito de revisão antiga. A [suíte de gravação](../tools/luna/lab/Test-GlobalSlots.ps1) passou em 55 verificações. O perfil Radmin passou em 49 verificações de servidor e 3.205 de relógio e destino. O painel ainda requer validação no KSC. A vinculação de contratos, produção, Strategia e ciência aos eventos do jogo está pendente.

## Item 9 • Compatibilidade do Lite

O [inventário de metadados](../tools/luna/compat/README.md) encontrou 174 bibliotecas idênticas no diretório Managed de cada instalação e 171 montagens no GameData da Lite contra 12 no Sandbox. Das quatro com o mesmo nome nos dois GameData, só `System.Runtime.CompilerServices.Unsafe` tinha conteúdos diferentes. A Lite usa a versão declarada 4.0.6.0, o Sandbox usa 4.0.4.1 e o motor inclui 6.0.0.0. Verificar qual é carregada em uma cópia isolada. As nove referências a oito nomes ausentes podem envolver adaptadores opcionais. Nenhuma DLL foi substituída.

A análise de referências de FMRS, Strategia e Homestead mostra caminhos que podem mexer em saldos e contratos. Antes da integração, medir lançamentos, recuperações e pagamentos com os mods em execução e conferir se um mesmo efeito é contabilizado uma única vez.
