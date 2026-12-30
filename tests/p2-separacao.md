# T11 · Um piloto em órbita e outro no booster

## Condições

Em 30 de dezembro de 2026, dois clientes Retooled do laboratório rodaram no mesmo PC com um servidor local do Luna 0.29.2, na base de desenvolvimento `511f933` com as alterações desta rodada. Foram dois pilotos automatizados em sandbox, com peças padrão e sem tripulantes. Os comandos de teste acionaram a função do botão do menu diretamente. O FMRS e a instalação completa da Lite ficaram fora do teste.

O objetivo foi validar a parte de voo ao vivo de R35, com evidência complementar para T03 e T04. O teste exige que as onze peças mantenham os identificadores de voo nos dois processos e no servidor, sem repetição. Antes da separação, ambos devem compartilhar a nave. Depois, cada participante deve ter controle e atualização de seu próprio veículo, com aceleradores independentes. A órbita deve ficar acima da atmosfera de Kerbin. O booster deve pousar sem destruir peças e sem proteção de invulnerabilidade. Os tempos são segundos de jogo desde a origem do universo de teste. As leituras dos dois jogos são amostras independentes.

## Reprodução

1. Em uma cópia descartável, montar um estágio superior com núcleo de comando, bateria, tanque FL-T400 e motor Terrier. Abaixo, instalar um desacoplador, bateria, segundo núcleo, tanque FL-T200 com 9 de combustível líquido e 11 de oxidante, motor Spark e dois paraquedas radiais. O núcleo de cima é a raiz.
2. A partir da plataforma, preparar uma trajetória suborbital de subida a cerca de 93 km, com velocidade vertical de 545 m/s em Kerbin padrão. Orientar o conjunto para leste, um grau acima da horizontal. Essa preparação usa a API de órbita e rotação do jogo antes da separação. Não houve alteração direta de órbita ou de posição após a separação.
3. B escolhe **Pilotar junto** na nave de A. Armar o motor do estágio inferior com aceleração zero. Separar pelo comando de estágio. B escolhe **Assumir estágio** no menu **NSP · Tripulação**, mantendo a nave principal com A.
4. A liga o Terrier e queima até atingir periastro de 85 km. B permanece em descida balística e aciona os dois paraquedas abaixo de 11,5 km do solo e de 237 m/s, com abertura completa regulada para 450 m. Usar aceleração física de até 4× durante a descida.
5. Conferir nave ativa, estado, controles, velocidade, altitude, identificadores de peças e combustível em ambos os clientes e nas duas naves salvas pelo host. Abrir o mapa e encerrar o jogo para verificar a interface.

## Falhas encontradas e correções

- **Rodada 1** — O cliente B carregou a cópia de sete peças antes de receber o evento de separação. Terminou com dois boosters de mesmo identificador. O receptor agora mantém o pacote na fila enquanto todas as peças da nova nave ainda pertencem à nave observada. Um evento repetido não pode atribuir o identificador do filho ao pai.
- **Rodada 2** — A cópia duplicada desapareceu. B assumiu assim que a separação ocorreu, o desacoplador explodiu e restaram seis peças. O botão passou a exigir ao menos 1,5 s em tempo de jogo e 2 m entre os centros das peças dos dois veículos. É uma margem experimental para essa configuração, sem desativar colisões.
- **Rodada 3** — O piloto B recebeu o estágio separado, com os controles físicos ativos. As onze peças foram preservadas durante a transição de duas naves próximas para dois voos fora do alcance visual.

## Medições da rodada 3

| Evento | Tempo | Observação |
|---|---|---|
| Separação na tela de A | 23,289 | Quatro peças na nave e sete no booster |
| Separação na tela de B | 23,350 | Mesmos identificadores nos dois veículos |
| Pedido de controle de B | 24,870 | Um pedido normal de controle ao Luna |
| Posse de B confirmada | 25,050 | Primeiro registro com controle e atualização de B, acelerador zerado |
| Queima do estágio superior | 34,509 | A com 60 kN e B com zero |
| Corte do Terrier | 107,429 | Periastro de 85.052 m e apoastro de 206.293 m |
| Paraquedas de B | 271,630 | 11.431,5 m do terreno e 236,9 m/s |
| Dois paraquedas abertos | 406,230 | 354,8 m do terreno e descida a 2,73 m/s |
| Última leitura antes do contato | 536,910 | Descida a 2,68 m/s |
| Pouso | 537,090 | B no solo, sete peças |
| Repouso | 541,570 | Booster de lado a 0 m/s, nave de A em órbita |

B recebeu o controle e a responsabilidade de atualizar o estágio até 1,76 s após a separação medida em A. O retorno a 1× começou a 46,6 m do solo. Durante a descida, o integrador físico estava ativo e a tolerância a impacto da peça raiz era finita. A nave principal terminou com 61,95416 de combustível líquido e 75,72174 de oxidante. O booster manteve 9 e 11, respectivamente. A descida usou paraquedas, sem queima de pouso.

As mudanças de composição registradas pelos dois processos preservaram o conjunto inicial de onze identificadores de voo. O servidor atualizou o estado em disco depois dos clientes. Após o encerramento, conferimos novamente os arquivos. Os dois veículos continuavam salvos como `ORBITING` e `LANDED`, com os mesmos identificadores e saldos. Não foi testada uma nova conexão a esse universo.

## Tela do mapa

Na versão anterior, `KnowledgeBase.OnMapFocusChange` tentava ativar o painel planetário já destruído. Ao encerrar a aplicação, o cliente remove o ouvinte daquela instância. A primeira correção revelou mais duas referências inválidas ao fechar com o mapa aberto. A versão final evita recriar a dica da escotilha ausente e restaurar a distância de uma câmera destruída. As duas verificações só entram em vigor durante o encerramento.

Os quatro encerramentos das rodadas 2 e 3, incluindo saída com o mapa aberto e em voo, registraram a remoção do ouvinte e nenhuma exceção. Na segunda rodada foram executadas também as duas proteções adicionais. Os dois jogos e o servidor foram fechados ao fim do teste.

## Limites

O voo simultâneo passou uma vez de ponta a ponta após duas tentativas interrompidas. T11 continua parcial. Faltam o bloqueio do FMRS em dupla, o ingresso durante uma recuperação solo, pilotos humanos em PCs distintos, latência e perda de pacotes, foguetes maiores e o conjunto completo de mods. A separação na atmosfera e o pouso propulsivo foram testados depois no [voo desde a plataforma](p2-pouso.md). Para repetir os testes em memória, execute `pwsh -NoProfile -File tools/luna/Test-Split.ps1`. Veja o [guia de pilotagem](../tools/luna/time/README.md).
