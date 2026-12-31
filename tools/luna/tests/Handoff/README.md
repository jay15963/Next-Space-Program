# Transferência de um estágio após interação física

Este modelo executável cobre T03 e T11. Está fora da compilação do cliente e do servidor. O [voo 119](../../../../tests/p2-transferencia.md) mostrou que as primeiras posições do convidado antecediam os impactos do jato já simulados no host.

```powershell
pwsh -NoProfile -File tools/luna/tests/Handoff/Test-Handoff.ps1
```

A simulação usa identificadores fictícios e intervalos de 20 ms. O cenário vertical reduzido reproduz o impulso medido de aproximadamente −26,264 kN·s num booster de 4,813 t. O calor e o conteúdo das peças são sintéticos.

## O que precisa ser preservado

1. O servidor associa cada comando à conexão autenticada e à nave em foco. As teclas simultâneas são combinadas. A responsabilidade pelo cálculo de física não confere exclusividade de comandos.
2. O dono anterior termina o passo pendente e relata o último estado pós-física com a interação encerrada. No exemplo, os impactos terminam no passo 234. A entrega usa o passo 235. Um novo piloto começa no 236.
3. O receptor reserva a entrega antes de instalar a imagem. O servidor exige confirmação da leitura de volta, vinculada à mesma tentativa e instância. Os efeitos incorporados no estado não são repetidos.
4. Durante a entrega, nenhum piloto avança o estágio até a confirmação. Atraso além do prazo experimental de 2,5 s, mudança de composição, falha de instalação ou perda da instância suspendem a troca para reconciliação. A devolução à sessão anterior usa outra geração de autoridade.

O coordenador é serializado em memória. Referências de objetos simulam conexão, mensagem e recibo. O ensaio cobre reentrada durante a aplicação, confirmações repetidas, 24 ordens de mensagens e devolução ao dono anterior. A presença de uma imagem válida não comprova instalação.

## Limites do ensaio

A implementação no jogo ainda precisa de intervalos disjuntos de tempo autorizado para cada piloto, sem esperar uma resposta da rede a cada quadro. O relógio do universo, alarmes e pausa continuam compartilhados. O ensaio não autoriza pausar só uma nave durante uma manobra.

Faltam a associação às sessões do servidor real, persistência da decisão antes da publicação, rejeição de dados antigos nos dois sentidos, confirmação de estado de todas as peças e módulos com tolerâncias medidas e verificação da interação com o motor. Se houver dano, a composição real deve ser reconciliada sem recriar peças perdidas. A prova de instalação depende do registro em memória e não cobre reinício do servidor.
