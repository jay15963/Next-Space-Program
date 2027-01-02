# Hangares e tempo da dupla • 0.1.2

## Ensaio T08 em dois PCs

Usem o mesmo [par de Sandbox](sandbox-dupla.md) com o servidor da versão. Separem uma partida para ensaio. Escolham **Hangar compartilhado** ao entrar em cada prédio. O projeto ativo é comum ao VAB e ao SPH. Quem usar **Novo** ou **Abrir** troca a nave para todos.

1. A entra no VAB, coloca uma cápsula e dois tanques e aguarda a revisão na barra **Compartilhado**. B entra no SPH. Confirmem nome, quantidade de peças, encaixes e revisão.
2. Cada jogador altera o combustível de um tanque diferente ao mesmo tempo. Conferir os dois valores nos dois PCs. Repetir acrescentando peças em encaixes diferentes. Confiram os cursores com nomes, a prévia translúcida de um conjunto em movimento e a preservação da câmera de cada jogador.
3. Disputar o mesmo encaixe com peças diferentes. Esperar que uma fique, que o segundo jogador veja o aviso e que ambos acabem na mesma revisão. Experimentar mover uma peça enquanto o outro edita e soltar a peça. Repetir com simetria e grupos de ação.
4. B sai. A renomeia a nave. B volta e deve encontrar o nome novo. Repetir com os dois no VAB e os dois no SPH. Conferir também **Novo**, **Abrir** e a troca da peça raiz.
5. Sair dos editores a 1×, usar F5 como anfitrião e esperar a confirmação. Voltar ao editor, alterar o projeto, sair e usar F9. Quando os dois voltarem, verificar a revisão, as peças, o combustível e o nome da versão do F5. Arquivos salvos manualmente em cada PC permanecem locais.
6. Escolher um piloto e conferir os assentos antes de lançar. Confirmar que o projeto continua disponível ao voltar. A reserva de pista ou plataforma é outro caso de T08 e continua em aberto.

## Modo individual

Saiam do prédio e entrem de novo. B escolhe **Hangar individual** e A entra no compartilhado. As peças, o cursor e o arquivo local de B não devem alterar a tela de A. B salva o próprio projeto antes de sair e volta pelo compartilhado. Confiram o projeto de A. O modo individual isola o trabalho de construção. Ao lançar, a nave passa a existir para todos.

## Tempo compartilhado

No centro espacial, rastreamento ou voo, abrir **NSP → Tempo de todos**. Na barra inferior do editor, usar os mesmos botões **−**, **1×** e **+**. O convidado deve conseguir acelerar quando estiver assistindo, sem conseguir pilotar. A deve conseguir interromper B em 1× e vice-versa. Repetir com um no editor e o outro em voo. Esperar o término das trocas de cena. Confirmar que o limite atmosférico de 4×, os alarmes e as pausas continuam valendo para todos. F5 e F9 permanecem exclusivos do anfitrião e exigem que ambos saiam do editor.

## Como o servidor resolve edições

O [cliente](../tools/luna/editor/WorkshopClient.cs) pede a revisão atual a cada entrada. A sala é por universo. Cada pacote identifica sessão, visita ao editor, sequência e revisão. O servidor aceita edições sobre a revisão vista pelo jogador e guarda a nova versão em `Universe/NSP-Workshop.bin`. Uma repetição do mesmo pacote não duplica peças. O projeto integra o checkpoint global.

A [mesclagem](../tools/luna/editor/CraftMerge.cs) usa o identificador de cada peça e compara o projeto de origem, o atual e a edição recebida. Mudanças compatíveis em peças diferentes ou em encaixes livres de um mesmo pai podem coexistir. Edições incompatíveis, raízes diferentes e referências inválidas preservam a versão já confirmada. Uma recusa requer refazer a edição. O formato limita cada projeto a 2 MiB de texto e 8.192 peças. A janela para conciliar versões antigas é de até 64 revisões, limitada também por memória.

O [adaptador](../tools/luna/editor/EditorAdapter.cs) usa o carregamento nativo em memória. Uma atualização remota pode redefinir a tripulação e limpa o histórico local de desfazer. Não há histórico de desfazer compartilhado. A seleção, a câmera e as cópias locais ficam em cada PC. Se houver falha, **Recarregar do servidor** abandona o que ainda não foi confirmado.

## Evidência local e limites

- [Test-WorkshopClient](../tools/luna/editor/Test-WorkshopClient.ps1) passou em 57 verificações com duas instâncias isoladas do cliente, servidor em memória e editor simulado. Inclui entrada tardia, alterações simultâneas, conflito, atraso, recuperação de atualização perdida, reentrada e troca de sessão.
- [Test-WorkshopPresence](../tools/luna/editor/Test-WorkshopPresence.ps1) passou em 22 verificações de renderização simulada e resolveu os quatro métodos de câmera do VAB e SPH nas duas versões do KSP.
- [Test-CraftMerge](../tools/luna/editor/Test-CraftMerge.ps1) passou em 125 verificações de edição e 259 do armazenamento e protocolo. [Test-EditorAdapter](../tools/luna/editor/Test-EditorAdapter.ps1) resolveu os três métodos do KSP, leu e serializou 43 projetos originais em cada instalação, 1.12.5 e Retooled.
- [Test-GlobalSession](../tools/luna/lan/Test-GlobalSession.ps1) executou o plugin compilado com dois participantes simulados. F5 guardou a revisão 5, a dupla chegou à 6 e F9 restaurou a 5 para os dois após reiniciar o processo.
- [Test-TimeMenu](../tools/luna/time/InputGuards/Test-TimeMenu.ps1) verificou a liberação de TIMEWARP nas duas versões. [Test-RepeatPlugin](../tools/luna/time/Test-RepeatPlugin.ps1) cobriu espectador, convidado, atmosfera, alarme, entrada e saída do editor.
- O teste de tela, fluidez de naves grandes, troca de prédios, tripulação e comunicação real entre dois computadores pelo Radmin ainda está pendente.
