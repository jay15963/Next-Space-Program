# P1 • Composição da nave e recuperação do servidor

**O cenário local das seis peças passou nas duas verificações. T04 continua aberto.** O piloto e o observador mantiveram os mesmos seis identificadores de voo durante as manobras. Depois de interromper o processo do servidor no intervalo vulnerável, o jogo voltou com a nave inteira e as duas portas acopladas.

## O defeito reproduzido

No [controle anterior](p1-acoplagem.md), o observador aplicou a nova sonda antes de atualizar a nave da qual ela se separou. Ao acoplar, o comando de remoção chegou antes da nave completa. Quatro das 344 amostras das duas sessões do observador tinham peças repetidas ou ausentes. O mesmo problema de ordem na gravação deixou um único arquivo de três peças em disco até o próximo backup.

O [protótipo opcional](../tools/luna/lab/README.md) espera uma composição de seis ou duas metades complementares de três. No host, uma gravação íntegra do grupo pode reconstruir os arquivos individuais na próxima inicialização. As duas mudanças usam exatamente os seis IDs cadastrados no laboratório.

## Ensaio local

- Luna 0.29.2, duas cópias Retooled 1.13.0.11134 no mesmo Windows, relógio local, servidor em loopback. Sandbox descartável sem a Lite. Mesmo par de sondas sem tripulação, a 120 km sobre Kerbin, com posicionamento assistido e aproximação de 0,09 m/s. Uma pessoa simulada envia comandos. A outra acompanha o voo.
- Um conjunto inicial de seis peças, uma separação da pilha e três acoplagens. Entre elas ocorreram duas desacoplagens. Na primeira manobra o observador ficou no centro espacial. Na segunda acompanhou a nave em voo. Na terceira voltou a ela após desconectar e reconectar.
- O instrumento passou de uma leitura a cada 0,4 s para uma por `LateUpdate` elegível em centro espacial ou voo. Verificamos a contagem por nave e a união dos `flightID` contra os IDs iniciais. A referência é fixa. Um estado final bom não apaga uma amostra incorreta.

| Sessão | Quadros registrados | Composição observada | Divergências |
|---|---:|---|---:|
| Piloto | 35.903 | 6 → 3+3 → 6 → 3+3 → 6 → 3+3 → 6 | 0 |
| Observador antes da reconexão | 17.568 | 6 → 3+3 → 6 → 3+3 → 6 | 0 |
| Observador após reconectar | 12.339 | 6 → 3+3 → 6 | 0 |
| Retorno após queda do host | 3.419 | 6 | 0 |

São 69.229 amostras dos clientes. Cada processo tem seus próprios quadros. A medição não cobre instruções intermediárias na mesma chamada, todos os eventos de outros mods ou períodos sem quadros. A maior lacuna da coleta foi 1,417 s, incluindo mudanças de cena.

**Atraso de exibição.** Na primeira separação o observador exibiu a nova composição 0,710 s depois do piloto. Na terceira acoplagem essa diferença foi 0,242 s. São tempos entre primeiras observações na mesma base monotônica do Windows. O atraso de exibição é distinto da diferença de relógio do jogo. Na janela 15178–15222 s da coleta a 1× após reconectar, o comparador obteve 425 pares, mediana de 6,94 ms, P95 de 35,04 ms e máximo de 47,63 ms.

**Recursos.** A carga total do piloto não subiu entre amostras. O observador teve correções positivas de até 0,048 EC. Não validamos conservação exata de recursos por operação, tripulação ou estabilidade de `persistentId`.

## Interrupção deliberada do processo

1. Confirmamos em disco duas sondas de três peças e um arquivo de recuperação com dois registros.
2. Aguardamos a terceira captura em voo. Os dois clientes já viam as portas acopladas e o arquivo de recuperação já guardava a nave de seis peças. O Luna havia apagado a segunda nave e ainda tinha a primeira com três peças e 206,824 EC.
3. Interrompemos somente o processo do servidor descartável, antes do próximo backup periódico. Preservamos uma cópia do estado interrompido e reiniciamos o mesmo universo.
4. O servidor reconstruiu o arquivo de 24.419 bytes. O conteúdo coincidiu byte por byte com o registro de recuperação. No centro espacial, o cliente leu 412,963 EC. Em voo, as duas portas estavam em `Docked` com os seis IDs e vão zero.
5. Repetimos a restauração de uma segunda imagem parcial capturada na primeira união. O instalador final também captura depois da remoção em memória, cobrindo em teste de integração a chegada da união antes da remoção. Com ele, o servidor recuperou os 24.397 bytes dessa imagem e 418,137 EC. Essa repetição foi somente do servidor.

O arquivo de recuperação representa o último estado íntegro registrado. Pode estar defasado em relação ao instante da queda. Durante o ensaio, o relógio do universo avançou sem clientes. O teste não cobre corte de energia, perda do disco ou uma transação conjunta com a economia, a tripulação e os cenários de carreira.

## Pendências

- Houve três exceções de interface no encerramento de clientes, em `KnowledgeBase` e `CrewHatchController`. Não apareceram durante as manobras. Persistiu o aviso de resolução de `LmpClient.XmlSerializers`.
- No receptor a aplicação ocorre na mesma atualização da Unity, mas ainda não há reversão integral se o carregamento da segunda metade falhar. A ordenação usa a hora do jogo e os IDs da sessão. O servidor ainda pode receber uma imagem antiga completa. Antes de F9 ou de múltiplos pilotos é necessário versionar as operações no host e rejeitar versões obsoletas.
- A pausa de universo vazio (R07), a troca de piloto, a simulação de rede adversa entre PCs, a construção em voo e os [demais critérios T04](aceitacao.md) permanecem pendentes. A instalação habitual continua fora dos testes.
