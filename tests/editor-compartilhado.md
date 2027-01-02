# Hangar compartilhado e tempo da dupla • 0.1.1

## Ensaio T08 em dois PCs

Usem o mesmo [par de Sandbox](sandbox-dupla.md) com o servidor da versão. Separem uma partida para ensaio. O projeto ativo é comum ao VAB e ao SPH. Quem usar **Novo** ou **Abrir** troca a nave para todos.

1. A entra no VAB, coloca uma cápsula e dois tanques e aguarda a revisão na barra **Hangar único**. B entra no SPH. Confirmem nome, quantidade de peças, encaixes e revisão.
2. Cada jogador altera o combustível de um tanque diferente ao mesmo tempo. Conferir os dois valores nos dois PCs. Repetir acrescentando peças em encaixes diferentes. A sincronização ocorre ao terminar a edição, sem transmitir o cursor ou a peça solta.
3. Disputar o mesmo encaixe com peças diferentes. Esperar que uma fique, que o segundo jogador veja o aviso e que ambos acabem na mesma revisão. Experimentar mover uma peça enquanto o outro edita e soltar a peça. Repetir com simetria e grupos de ação.
4. B sai. A renomeia a nave. B volta e deve encontrar o nome novo. Repetir com os dois no VAB e os dois no SPH. Conferir também **Novo**, **Abrir** e a troca da peça raiz.
5. Sair dos editores a 1×, usar F5 como anfitrião e esperar a confirmação. Voltar ao editor, alterar o projeto, sair e usar F9. Quando os dois voltarem, verificar a revisão, as peças, o combustível e o nome da versão do F5. Arquivos salvos manualmente em cada PC permanecem locais.
6. Escolher um piloto e conferir os assentos antes de lançar. Confirmar que o projeto continua disponível ao voltar. A reserva de pista ou plataforma é outro caso de T08 e continua em aberto.

## Tempo compartilhado

No centro espacial, rastreamento ou voo, abrir **NSP → Tempo de todos**. Na barra **Hangar único**, usar os mesmos botões **−**, **1×** e **+**. O convidado deve conseguir acelerar quando estiver assistindo, sem conseguir pilotar. A deve conseguir interromper B em 1× e vice-versa. Repetir com um no editor e o outro em voo. Esperar o término das trocas de cena. Confirmar que o limite atmosférico de 4×, os alarmes e as pausas continuam valendo para todos. F5 e F9 permanecem exclusivos do anfitrião e exigem que ambos saiam do editor.

## Como o servidor resolve edições

O [cliente](../tools/luna/editor/WorkshopClient.cs) pede a revisão atual a cada entrada. A sala é por universo. Cada pacote identifica sessão, visita ao editor, sequência e revisão. O servidor aceita edições sobre a revisão vista pelo jogador e guarda a nova versão em `Universe/NSP-Workshop.bin`. Uma repetição do mesmo pacote não duplica peças. O projeto integra o checkpoint global.

A [mesclagem](../tools/luna/editor/CraftMerge.cs) usa o identificador de cada peça e compara o projeto de origem, o atual e a edição recebida. Mudanças compatíveis em peças diferentes ou em encaixes livres de um mesmo pai podem coexistir. Edições incompatíveis, raízes diferentes e referências inválidas preservam a versão já confirmada. Uma recusa requer refazer a edição. O formato limita cada projeto a 2 MiB de texto e 8.192 peças. A janela para conciliar versões antigas é de até 64 revisões, limitada também por memória.

O [adaptador](../tools/luna/editor/EditorAdapter.cs) usa o carregamento nativo em memória. Uma atualização remota pode redefinir a tripulação e limpa o histórico local de desfazer. Não há histórico de desfazer compartilhado. A seleção, a câmera e as cópias locais ficam em cada PC. Se houver falha, **Recarregar do servidor** abandona o que ainda não foi confirmado.

## Evidência local e limites

- [Test-WorkshopClient](../tools/luna/editor/Test-WorkshopClient.ps1) passou em 47 verificações com duas instâncias isoladas do cliente, servidor em memória e editor simulado. Inclui entrada tardia, alterações simultâneas, conflito, atraso, recuperação de atualização perdida, reentrada e troca de sessão.
- [Test-CraftMerge](../tools/luna/editor/Test-CraftMerge.ps1) passou em 125 verificações de edição e 259 do armazenamento e protocolo. [Test-EditorAdapter](../tools/luna/editor/Test-EditorAdapter.ps1) resolveu os três métodos do KSP, leu e serializou 43 projetos originais em cada instalação, 1.12.5 e Retooled.
- [Test-GlobalSession](../tools/luna/lan/Test-GlobalSession.ps1) executou o plugin compilado com dois participantes simulados. F5 guardou a revisão 5, a dupla chegou à 6 e F9 restaurou a 5 para os dois após reiniciar o processo.
- [Test-TimeMenu](../tools/luna/time/InputGuards/Test-TimeMenu.ps1) verificou a liberação de TIMEWARP nas duas versões. [Test-RepeatPlugin](../tools/luna/time/Test-RepeatPlugin.ps1) cobriu espectador, convidado, atmosfera, alarme, entrada e saída do editor.
- O teste de tela, fluidez de naves grandes, troca de prédios, tripulação e comunicação real entre dois computadores pelo Radmin ainda está pendente.
