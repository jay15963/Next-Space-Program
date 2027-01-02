# Ensaio da dupla • Sandbox 0.1.2

A 0.1.1 foi testada por duas pessoas. Os resultados da 0.1.2 abaixo são de laboratório. Usem [o novo par completo](sandbox-dupla.md), um universo separado e uma nave com duas portas compatíveis. Preservem os arquivos antigos para comparação. Os dados da partida anterior ficaram fora do repositório.

## O que conferir nos dois PCs

| Item | Ação | Resultado esperado |
| --- | --- | --- |
| 1 | Retirar uma peça já encaixada, sem soltar ou apagar | A representação sólida desaparece na outra tela enquanto durar a prévia. Cancelar deve restaurá-la. |
| 2 | Cada um escolhe um ângulo e um zoom. Alterar a nave no outro PC | O enquadramento local deve se manter nas edições seguintes, tanto no VAB quanto no SPH. |
| 3 | Abrir primeiro o compartilhado e depois o individual | Uma construção individual não altera a nave compartilhada. Salvar antes de sair e voltar ao edifício para trocar de modo. |
| 4 | Arrastar um tanque com motor e peças filhas, girar e reencaixar | A pessoa que observa vê o conjunto translúcido em movimento. O encaixe final aparece uma vez. |
| 5 | Mover o cursor pela nave e pelas ferramentas | A outra pessoa vê um marcador com o nome. O marcador deve desaparecer quando o colega sair. |
| 6 | A cria dois nós para passar pela esfera de influência de uma lua. B abre o mapa enquanto A varia o horário e o vetor. A libera a nave e B assume | Conferir a sequência, o horário e o vetor de cada nó, a trajetória prevista e a transição de SOI nos dois mapas. B deve poder editar após assumir. Fazer F5, editar e carregar F9. |
| 7 | B observa A. Separar um estágio e depois desacoplar duas naves em órbita | O foco inicial permanece na nave pilotada. Usar os atalhos configurados de nave anterior e próxima, inclusive com o estágio livre. Verificar que o espectador não comanda a nave ocupada. |
| 8 | A sai em EVA, B assume o Kerbal, embarca no outro veículo e aguarda a sincronização | Deve haver um único ocupante, sem traje flutuando ou entrada EVA no rastreamento. Trocar de foco e recarregar. Verificar também embarque pelo mesmo jogador. |
| 9 | Cada piloto seleciona com o botão direito a porta do outro. Anotar a quantidade de peças. Aproximar as faces lentamente e alinhadas, a 1× | Os alvos locais são independentes. Conferir o início da atração, a captura, o total de peças e o foco do espectador. Se houver recuo, preservar os registros dos dois clientes e do servidor antes de reabrir. |

Durante a prévia o cliente envia a posição do cursor e até oito raízes de simetria, cerca de 15 vezes por segundo. Uma prévia sem atualização expira em 1,1 s. A montagem confirmada só muda ao terminar a edição. A reconstrução nativa pode limpar o histórico de desfazer e redefinir a escolha de assentos. Conferir a tripulação antes do lançamento.

## Evidência e limites

- Na sessão anterior o cliente recarregou a nave observada durante a separação. O código só aguardava o evento físico quando o veículo estava em voo atmosférico. O mesmo cuidado agora abrange as situações orbital, suborbital e de escape. A recuperação do foco vale por até 1,5 s e exige a mesma nave e o mesmo piloto. A troca manual por tecla ou pelo menu tem prioridade.
- O Luna remove o plano de manobras da cópia de rede da nave. O novo canal guarda até 64 nós por veículo. A cada edição confirmada, o KSP do observador recalcula as projeções usando sua órbita local e o limite do solver. O registro inclui o alvo celeste do plano. A porta escolhida como alvo de navegação continua local. A precisão de encontros distantes precisa de comparação real.
- A confirmação de embarque podia ocorrer com a cena temporariamente indisponível durante a troca de foco. No último universo da 0.1.1, o Kerbal continuava registrado em EVA e o módulo de destino estava vazio. Os testes simulam essa transição, a mudança de piloto e a chegada tardia de uma cópia do traje. O patch não migra nem edita os saves antigos.
- O filtro de comandos das peças barrava a seleção da porta remota. As duas ações locais de selecionar e desmarcar o alvo foram liberadas. A referência ao alvo também podia falhar na remoção de destroços. O ponto da exceção no cliente anterior corresponde ao acesso ao identificador de uma nave inexistente. O controle de força do RCS aguarda o corpo físico da peça.
- A última imagem da nave principal com 29 peças e uma porta chegou às 01h40min53s. Às 01h47min11s a nova imagem tinha 28 peças e nenhuma porta. A causa da perda e a ordem em relação ao recuo permanecem desconhecidas. O servidor não registrou uma acoplagem concluída. Para uma dupla de portas já em aquisição mútua em órbita, o cliente permite até 2,5 s de contato físico sem reposicionar a réplica a cada atualização. A proteção exige erro de posição de até 30 cm, relógio recente e dois pilotos. Os ímãs e as colisões continuam sendo do KSP. Os registros locais usam a marca `NSP docking`.

## Testes repetíveis

- [Editor](editor-compartilhado.md) com 57 verificações de colaboração e 22 de visualização simulada. Os quatro callbacks de câmera foram encontrados nas duas versões do KSP.
- [Manobras](../tools/luna/maneuver/Test-Maneuvers.ps1) com 28 verificações e [sessão global](../tools/luna/lan/Test-GlobalSession.ps1) com dois clientes simulados e o plugin do servidor compilado. A edição do observador foi recusada. Após a troca de piloto a edição foi aceita. F9 restaurou o nó e o projeto da equipe.
- [Controles](../tools/luna/time/InputGuards/Test-Input.ps1), [ordem de separação](../tools/luna/Test-Split.ps1) e [foco, alvos, RCS e contato](../tools/luna/time/FocusGuards/Test-FlightFocus.ps1). Os 70 casos desta última suíte exercitam decisões do cliente com objetos simulados. Não medem a força ou a posição real em dois computadores.
- [Servidor e tripulação](../tools/luna/lan/Test-RadminHost.ps1), [composição das naves](../tools/luna/Test-DockingBase.ps1) e regressões Node. Falta o ensaio visual e físico com a dupla pelo Radmin.
