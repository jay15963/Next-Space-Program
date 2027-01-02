# Cenários de aceitação

Todos os cenários abaixo são planos. A execução precisa de um registro com ambiente e resultado. A [matriz de decisões](../specs/01-regras.md) contém as ligações inversas. A, B e C representam jogadores de teste, sem dados reais de amigos.

## T01 • Conexão e versão

Cobre R01, R03, R04, R07, R40, R41.

Criar uma partida de teste com dois perfis iguais. Tentar entrar com uma configuração de física divergente. Sair, fechar e reabrir o host.

**Aceite** — Os perfis iguais entram na mesma data. A diferença é identificada antes de entrar. O tempo offline não é contabilizado. Repetir com 3 a 5 quando disponível.

## T02 • Tempo e alarmes

Cobre R05, R06, R08.

B agenda alarme. A acelera. Depois repetir com troca de SOI, comando manual de 1×, Esc e dois alarmes no mesmo intervalo.

**Aceite** — Todos veem a mesma data lógica do evento. O primeiro limite reduz o warp global. A simulação em 1× continua. Nenhum alarme acionado é perdido ou aplicado duas vezes.

## T03 • Um piloto por nave

Cobre R09, R10, R11.

A pilota e B acompanha. B tenta acionar o motor, o RCS, um estágio e uma ação de peça. A pulsa o RCS, acelera e corta. A libera o controle, B assume e os dois repetem com os papéis trocados. Reenviar pacotes antigos durante a troca.

**Aceite** — Só o piloto altera o voo e as peças. O observador controla a câmera, vê a chama e os pulsos corretos e não gera consumo adicional. Após a troca não há comandos residuais, recuo de posição ou jatos presos. O novo piloto recebe o plano de manobras. O observador vê a criação e edição dos nós com projeções no mapa. Ambos mantêm acesso ao relógio.

## T04 • Acoplagem repetida

Cobre R12, R14, R39.

Seguir o [ensaio de voo da dupla](dupla-012.md). Dois jogadores selecionam a porta do outro como alvo, aproximam veículos, encostam, acoplam, trocam controle e desacoplam. Conferir o foco do espectador e os atalhos de alternância de nave. Repetir com atraso, pacote antigo e reconexão.

**Aceite** — A mesma composição em ambos os PCs. Duas naves viram uma e voltam a duas. Preservar IDs de peças, tripulantes e quantidades após consumos. Nenhum impulso inexplicado ou nave fantasma.

## T05 • Tripulação e EVA

Cobre R13, R32.

Consulte o [ensaio de tripulação e os passos para validação em voo](rodada-05.md).

Testar também embarque após troca de piloto do EVA. Dois Kerbals em EVA juntos, instalar uma peça, reparar outra, retornar e transferir um tripulante. Um amigo de outra agência assume a nave.

**Aceite** — Um ocupante por assento, um registro por Kerbal e uma unidade a menos da peça usada em estoque. Todos observam a mesma montagem.

## T06 • Agências e tecnologia

Cobre R02, R09, R15, R16, R17, R23, R24, R27.

A compartilha projeto cuja peça B não pesquisou. B pilota o original e tenta produzir cópia no KSC e no estaleiro de A. Transferir dinheiro e ciência, repetir a mensagem, pesquisar e tentar de novo.

**Aceite** — B pode pilotar. Ambas as fabricações ficam bloqueadas até a pesquisa, sem débito. Depois é possível fabricar com recursos suficientes. A transferência ocorre uma vez, com soma dos saldos conservada.

## T07 • Contrato colaborativo

Cobre R16, R18, R19, R20.

Com agências distintas, A aceita, B conclui a etapa final. Repetir a confirmação e reconectar. Conferir estratégias individuais por agência.

**Aceite** — Um único crédito no valor esperado para B, sem duplicação para A. Estratégias permanecem separadas. Testar contrato da Lite com conclusão atribuível. Para finalização automática, consultar D01.

## T08 • Editores e plataformas

Cobre R14, R26, R27, R28, R29.

Executar o [ensaio de edição simultânea](editor-compartilhado.md) com ambos no VAB, ambos no SPH e um em cada. Confirmar que o segundo a entrar no compartilhado vê a nave atual e que o modo individual não a altera. Testar cursores e câmera, repetir uma edição em encaixes livres e disputar o mesmo encaixe. Sair, voltar e conferir o projeto após F5 e F9 fora do editor. Conferir a recusa do F5 e F9 durante a edição. Realizar saídas simultâneas em locais distintos. Tentar a mesma plataforma e reencontrar as naves após a saída.

**Aceite** — Um único projeto ativo, sem peças duplicadas ou edições compatíveis perdidas. Conflitos geram aviso e os dois veem a mesma revisão. Instalações coincidem nos dois PCs. Fora da área de saída as colisões funcionam. Registrar política pendente para plataforma ocupada.

## T09 • Simulação persistente

Cobre R21, R22, R23, R25, R30, R31.

Criar rota, consumir combustível, encomendar no estaleiro e medir suporte de vida com dois observadores. Criador sai voluntariamente. Comparar com período idêntico de uma sessão solo.

**Aceite** — Um débito de estoque e uma entrega por operação. Consumo equivalente no mesmo intervalo. Sem taxa de acesso. Tripulantes seguem expostos a riscos.

## T10 • F5, F9 e reversão

Cobre R33, R34, R39.

No [perfil Sandbox](rodada-06.md), conferir a pausa do relógio até a reconexão e o retorno das naves e da tripulação. Host salva antes do voo. Convidado tenta F5/F9. Testar reversão antes e depois de acoplar. Alterar saldo, ciência, combustível, rotas, alarmes e tripulação. Restaurar e reenviar evento da sessão antiga.

**Aceite** — Só o host salva e restaura. Reversão isolada permitida apenas antes da interação. Após F9 o estado canônico equivale ao F5 em todos os PCs, sem reaplicar o evento tardio. Simular também snapshot incompleto em cópia descartável.

## T11 • FMRS e separação

Cobre R04, R35.

Host inicia recuperação solo. B tenta entrar, recebe aviso, aguarda contato do host e tenta de novo. Em dupla, separar e pilotar os dois veículos ao vivo.

**Aceite** — Primeira tentativa recusada sem ingresso parcial. Nova tentativa manual aceita após fim seguro. Em dupla, nenhuma ação de retorno FMRS disponível por interface ou atalho. Ambos os veículos permanecem controláveis.

## T12 • Perda de conexão

Cobre R08, R31, R36.

Em queima ativa, simular queda de um convidado. Um terceiro jogador assume e retoma. Repetir aguardando reconexão e comparar com saída voluntária.

**Aceite** — Durante a pausa, tempo, queima, propulsor, vida e rotas ficam congelados. Aviso com risco visível. Qualquer jogador ainda conectado consegue retomar. Reconexão não duplica piloto ou comando.

## T13 • Interface

Cobre R37, R38.

Conectar três participantes, planejar manobra, observar um voo e conferir os avisos de lançamento, pouso e acidente.

**Aceite** — Conferir cada recurso de R37, legibilidade no tema escuro, distâncias com unidades e espectador sem geração acidental de comandos.

## T14 • Viabilidade do LunaMultiplayer

Cobre R39, R42.

Executar a mesma revisão do Luna em instalações isoladas de KSP 1.12.5 e Retooled 1.13, depois repetir com o conjunto relevante da Lite.

**Aceite** — Registrar desempenho, impedimentos e perdas por ambiente. O sucesso no controle não comprova suporte ao Retooled. Ambiente sem execução permanece inconclusivo.

Para a primeira sessão integrada, siga o [roteiro de dois PCs](dois-pcs.md).
