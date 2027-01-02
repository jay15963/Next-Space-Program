# Como vamos jogar

Estas são as decisões do grupo. Os IDs mantêm a numeração do briefing. As cinco respostas posteriores estão incorporadas em R10, R17/R27, R18, R35 e R36. Em caso de alteração, preserve os IDs e atualize os [cenários](../tests/aceitacao.md). [Pontos abertos](../docs/decisoes.md) têm tratamento separado.

## Sessão e relógio

| ID | Tema | Regra | Testes |
|---|---|---|---|
| R01 | Grupo | Campanha privada para 3 a 5 amigos. O host também pode jogar sozinho ou em dupla. | T01 |
| R02 | Agências | Agências independentes podem colaborar em qualquer voo. Acesso físico não transfere a progressão. | T06 |
| R03 | Hospedagem | O host joga e mantém o servidor no próprio PC. Usar inicialmente uma LAN pelo Radmin VPN, sem depender de publicação em um navegador de servidores. | T01 |
| R04 | Entrada e saída | Entrar e sair durante a partida, inclusive durante voos. Bloquear a entrada durante recuperação ativa pelo FMRS, conforme R35. | T01, T11 |
| R05 | Aceleração | Qualquer um altera o Time Warp sem votação. Todos seguem um único relógio. Alarmes de qualquer jogador interrompem a aceleração para todos. Reduções do jogo, inclusive em mudança de SOI, valem para todos. | T02 |
| R06 | Missões simultâneas | Um jogador não avança meses sozinho. O grupo combina o momento de acelerar e qualquer participante pode retornar a 1×. | T02 |
| R07 | Sem jogadores | Um universo vazio fica pausado. O tempo de calendário fora da sessão não vira progresso na campanha. | T01 |
| R08 | Menu e pausa | A velocidade 1× deixa a simulação ativa. A pausa real de emergência é obrigatória em R36. O comportamento normal do Esc é uma proposta em D02. | T02, T12 |

## Voo compartilhado

| ID | Tema | Regra | Testes |
|---|---|---|---|
| R09 | Pilotagem | Qualquer jogador pode assumir uma nave pronta que esteja livre e continuar a missão de qualquer agência. | T03, T06 |
| R10 | Piloto único | Só o piloto com controle da nave pode comandar o voo, estágios e peças. Os demais observam, com câmera e alvos próprios. O plano de manobras acompanha a nave nas trocas de piloto e fica visível aos espectadores. O relógio e os alarmes continuam comuns. | T03 |
| R11 | Funções | O grupo combina quem assume quando o piloto liberar o controle. Cada jogador pode pilotar uma nave diferente ao mesmo tempo. | T03 |
| R12 | Acoplagem | Acoplar ou desacoplar livremente. O conjunto e os veículos separados permanecem acessíveis a todos. | T04 |
| R13 | Atividade extraveicular | Kerbals de vários jogadores podem realizar EVA, construir e reparar juntos. | T05 |
| R14 | Colisão | Manter colisões físicas entre jogadores. A proteção provisória na saída da plataforma fica limitada ao caso R28. | T04, T08 |

## Carreira

| ID | Tema | Regra | Testes |
|---|---|---|---|
| R15 | Fundos | Um caixa compartilhado por agência. Acesso à infraestrutura não unifica saldos. | T06 |
| R16 | Ciência | Pontos compartilhados pelos membros da agência. Quando um jogador ganha ciência, o crédito fica na agência dele. | T06, T07 |
| R17 | Tecnologia | Pesquisa por agência. Usar, pilotar ou acoplar uma nave pronta nunca libera peças. A agência que constrói precisa ter pesquisado todas elas. | T06 |
| R18 | Contratos | Qualquer jogador pode aceitar e todos podem ajudar. Somente o jogador que conclui recebe os benefícios, uma única vez. Fundos e ciência entram na agência dele. Aceitar ou ajudar não gera uma segunda recompensa. | T07 |
| R19 | Missões | Manter os contratos da Lite. Sem pacotes de contratos exclusivos do multiplayer. | T07 |
| R20 | Strategia | Estratégias decididas conjuntamente pelos integrantes de cada agência. | T07 |

## Indústria e lançamento

| ID | Tema | Regra | Testes |
|---|---|---|---|
| R21 | Colônias | Qualquer participante administra qualquer colônia, independentemente do fundador. | T09 |
| R22 | Rotas | O host executa as entregas automáticas enquanto a simulação roda, mesmo após a saída voluntária do criador. | T09 |
| R23 | Estaleiros | Todos podem encomendar construções. Aplicar a tecnologia da agência solicitante e os requisitos industriais da Lite, inclusive em colônia alheia. | T06, T09 |
| R24 | Transferências | Permitir transferências explícitas de dinheiro e ciência entre agências. Não transferir desbloqueios. | T06 |
| R25 | Infraestrutura | Uso gratuito das instalações e do abastecimento. O estoque diminui conforme o consumo. | T09 |
| R26 | Editores | Ao entrar no VAB ou SPH, escolher compartilhado ou individual. No compartilhado, ambos os prédios exibem o mesmo projeto, os cursores e a prévia do conjunto em movimento. Cada câmera é local. | T08 |
| R27 | Projetos | O servidor guarda o projeto compartilhado. Nesse modo, Novo e Abrir substituem o projeto de todos. No modo individual, cada jogador edita e salva seu próprio projeto. O lançamento entra no universo comum. Na futura carreira, validar a tecnologia da agência solicitante antes de construir. | T06, T08 |
| R28 | Lançamentos | Expandir plataformas, pistas e locais de pouso de boosters. Priorizar saídas simultâneas de locais distintos e testar proteção temporária restrita à saída. D03 cobre o caso de ocupação simultânea. | T08 |
| R29 | Centro espacial | Todas as agências começam no mesmo KSC e compartilham as instalações. | T08 |

## Tripulação, recuperação e falhas

| ID | Tema | Regra | Testes |
|---|---|---|---|
| R30 | Kerbalism | O host processa suporte de vida uma vez por intervalo para cada tripulação. Observar a mesma nave em dois PCs não multiplica o consumo. | T09 |
| R31 | Saída voluntária | A missão continua e os Kerbals permanecem sujeitos a consumo e morte. Outros jogadores podem assumir. Distinguir queda inesperada, tratada por R36. | T09, T12 |
| R32 | Tripulação | Os integrantes da agência compartilham astronautas. Qualquer amigo pode continuar o voo de outra agência com a tripulação a bordo. | T05 |
| R33 | Reversão de voo | Permitir somente enquanto for possível desfazer o voo sem apagar interações ou mudanças persistentes de terceiros. Após acoplagem ou transferência, usar restauração global do host. | T10 |
| R34 | F5 e F9 | Só o host salva e restaura globalmente. F5 registra o universo inteiro. F9 retorna todos ao último F5 válido, inclusive dados de mods e agências. Perde-se o progresso posterior para todos. | T10 |
| R35 | FMRS | Host sozinho usa FMRS. Durante uma recuperação ativa, recusar a entrada e explicar o motivo. Quando terminar, o host avisa o amigo, que tenta de novo manualmente. Com duas ou mais pessoas, ocultar e bloquear a reversão pelo FMRS. Um pousa o booster ao vivo enquanto o outro continua. | T11 |
| R36 | Queda inesperada | Pausar todos, inclusive queimas ativas. Exibir aviso grande com motivo, espera, risco de perder a manobra e recomendação de assumir a nave. Qualquer jogador conectado pode retomar após o aviso. A queda do próprio servidor exige recuperação distinta. | T12 |

## Experiência e distribuição

| ID | Tema | Regra | Testes |
|---|---|---|---|
| R37 | Interface | Lista de jogadores, localização orbital, distâncias, manobras compartilhadas, painel da agência, avisos de lançamento, pouso e acidente, modo espectador. | T13 |
| R38 | Visual | Usar o tema escuro integrado ao ZTheme. | T13 |
| R39 | Prioridade | Estabilidade, desempenho e integridade do save vêm primeiro. Acoplagem e sincronização são critérios de liberação. | T04, T10, T14 |
| R40 | Launcher | Next Space Program é o nome do projeto e do inicializador. Conferir jogo, versões de mods e configurações relevantes antes de conectar. | T01 |
| R41 | Escopo | Projetado para o Homestead Lite do grupo. Repositório público e campanha privada entre amigos. | T01 |
| R42 | Base | Usar o LunaMultiplayer como base e adaptar os sistemas necessários. Verificar a compatibilidade da Lite em instalações isoladas. | T14 |

## Exemplos de aceitação

- Ana aceita um contrato e lança a sonda. Beto, de outra agência, transmite o último resultado que conclui o contrato. A recompensa é creditada uma vez à agência de Beto. A cobrança do lançamento é uma questão separada.
- Beto tem um motor avançado. Ana pode pilotar o foguete dele e consultar o projeto. Enquanto a agência dela não pesquisar o motor, não pode fabricar outra unidade, mesmo pelo estaleiro de Beto.
- Se o host estiver recuperando um estágio, mostrar “O host está recuperando um estágio com FMRS. Aguarde o aviso dele e tente entrar de novo.” Não conectar automaticamente ao fim da recuperação.
- Na queda de um convidado, mostrar “Partida pausada. Perdemos a conexão com um jogador. Se a queima continuar sem piloto, a missão pode ser perdida.” Oferecer “Aguardar”, “Assumir nave” e “Retomar mesmo assim”.
