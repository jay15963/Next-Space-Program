# Item 6 • F5 e F9 globais no Sandbox

**R34, T10** — PilotoA no endereço local do anfitrião pode iniciar F5 e F9. A autoridade é verificada pelo servidor na sessão autenticada. Cada cliente confirma automaticamente se consegue participar. O convidado não precisa votar.

## Como usar

- Saia dos editores, aguarde o fim de qualquer acoplagem, EVA ou transição e volte a 1×. Aperte **F5** uma vez e espere a confirmação do servidor. Se alguém estiver no editor ou a composição estiver em transição, tente novamente depois.
- Segure **F9 por dois segundos** para descartar o progresso de todos depois do último F5 confirmado. Solte antes para cancelar. A restauração também pode ser solicitada durante uma pausa de emergência com os clientes restantes prontos.
- Deixe o console do anfitrião aberto. Os clientes passam pelo menu e tentam reconectar ao destino fixado. Se a reconexão automática expirar, use o servidor salvo no Luna. A primeira conexão aguarda as demais com o relógio parado. Se alguém não voltar em 90 segundos, o anfitrião pode retomar. Voltem às naves pelo rastreamento.
- Não use F9 como única garantia de recuperação. Verifiquem um F5 e F9 de prova no início do Sandbox. Não há garantia de retomar a mesma câmera nem um comando contínuo do motor numa manobra em andamento.

## O que é restaurado

O [cliente](../tools/luna/lan/QuickClient.cs) publica a nave pilotada antes de confirmar o preparo do F5. O [servidor](../tools/luna/time/QuickHost.cs) confirma os participantes, verifica a frota e grava o universo persistido pelo Luna, incluindo relógio, naves, recursos, tripulação e cenários publicados. O [armazenamento](../tools/luna/lab/GlobalSlots.cs) valida o perfil, o manifesto e o conteúdo antes da publicação e da restauração. As versões anteriores e a cópia pré-F9 ficam em `Host/NspSaves` e consomem espaço. Não há limpeza automática.

O servidor reinicia em outro processo. O [carregador](../tools/luna/lab/GlobalBoot.cs) aplica o ponto antes de o Luna abrir o universo. Os clientes recebem novas sessões. Projetos e preferências locais, alterações ainda não recebidas e dados exclusivos de um cliente não entram nessa garantia. A fidelidade de alarmes individuais, naves em voo atmosférico e manobras em andamento ainda requer teste real. Agências, FMRS, colônias e mods de carreira ficam fora deste Sandbox.

## Evidência

- [Armazenamento](../tools/luna/lab/Test-GlobalSlots.ps1) em .NET 6. Foram 56 verificações com corrupção, interrupção, repetição, troca de perfil e junção de diretório.
- [Duas sessões](../tools/luna/lan/Test-GlobalSession.ps1) com o plugin compilado e clientes simulados. Inclui negação por identidade e origem, recusa de um participante, ausência de F5, duplicata, troca de processo, arquivo posterior, tripulação, horário, mensagem antiga e retorno do segundo participante.
- UDP em loopback com o servidor Luna real do laboratório, uma nave e dois clientes sintéticos. O convidado recebeu a recusa de F5. Ambos confirmaram a gravação e receberam a ordem de restauração. O servidor terminou com código 59 e o pedido de retorno gravado. Esse ensaio terminou no encerramento do primeiro processo. A inicialização seguinte foi conferida no teste de duas sessões.
- [Painel](../tools/luna/time/PanelGuards/Test-Panel.ps1) com espera de F9 sem nave perdida, bloqueio de entrada e liberação. Testes de interface simulados e do supervisor em console separado não substituem uma partida com dois PCs.
- [QA da dupla](qa/rodada-01.md). Cenários de saída, posição, relógio, duplicação e repasse ao observador.

O primeiro ensaio em dois PCs com esta versão permanece pendente. As validações do item 6 não encerram o escopo de R33 nem as integrações futuras de R34.
