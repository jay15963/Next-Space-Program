# T11 • Waterfall e falha de rede durante a separação

**Resultado parcial.** Os três voos chegaram à órbita e ao pouso sem explosão. Houve um salto na tela do convidado durante a recuperação de uma das interrupções. O Swivel teve falhas breves de exibição. A causa exata da perda de peça no [voo anterior](p2-rede.md) continua aberta.

## Como foi feito

Dois clientes KSP Retooled e o servidor Luna 0.29.2 rodaram no mesmo PC, a 1×, com a nave de 17 peças do [ensaio de pouso](p2-pouso.md). Foram usados Waterfall 0.11.0, Stock Waterfall Effects 0.8.0, B9PartSwitch e ModuleManager 4.4.0 em cópias descartáveis. Os ensaios usaram a escala desse laboratório. O Homestead Lite completo, o Radmin e a campanha ficaram fora do teste.

A ponte UDP do convidado acrescentou 40 ms por direção, com variação de 10 ms e perda aleatória configurada em 1%. O atraso médio observado na fila ficou próximo de 47 ms por direção nos dois voos novos. Cada ensaio teve uma interrupção bidirecional de 1,2 s que descartou inclusive os datagramas ainda na fila. O host manteve ligação direta com o servidor. A sessão do convidado permaneceu aberta. Uma queda com saída do servidor, pausa e nova autenticação exige outro ensaio.

| Medida | Controle 19 | Voo 20 | Voo 21 |
|---|---:|---:|---:|
| Cliente | anterior, 84bc5d7 | novo | novo |
| Início do corte desde a separação em A | 4,385 s | 4,453 s | 0,145 s |
| Pacotes descartados pelo corte | 127 | 142 | 141 |
| Maior diferença entre telas antes de B assumir | 0,349 m | 0,267 m | **4,833 m** |
| Maior passo entre quadros em B até assumir | 0,371 m | 0,231 m | **4,939 m** |
| Maior diferença entre telas nos 3 s após assumir | **5,801 m** | 0,799 m | 0,813 m |
| Periastro e apoastro em km | 78,59 × 83,33 | 78,39 × 83,33 | 78,40 × 83,33 |
| Velocidade vertical ao tocar o chão | −0,467 m/s | −0,497 m/s | −0,392 m/s |
| Peças salvas em órbita e em solo | 5 + 12 | 5 + 12 | 5 + 12 |

A e B representam host e convidado. A separação foi medida pelo primeiro evento `UPPER` em A, perto de 25,3 km. B pilotou o booster após a transferência de controle. O servidor preservou os identificadores e saldos finais de combustível. O booster pousou em pé sem paraquedas. Durante a frenagem os veículos já estavam longe demais para observar o efeito do outro piloto de perto.

## Posição e risco de colisão

O cliente usa a variação das velocidades de superfície para estimar aceleração acima de 1.000 m, limitada por velocidade, altura e tempo. Corrige também o erro da interpolação linear durante uma lacuna. Ignora atualizações ligeiramente anteriores ao alvo em voo no mesmo corpo e referencial. A previsão continua limitada a 1,5 s. Faltam testes na transição de 1.000 m e em lacunas maiores que o limite.

As medições comparam a distância entre os centros dos dois veículos no mesmo tempo universal, interpolando a leitura de A nos quadros de B. O salto mede a mudança dessa distância entre quadros consecutivos de uma única tela. O valor de 4,94 m em B ocorreu depois do primeiro segundo. O antigo salto de 4,89 m em A no instante da divisão não reapareceu. A teve passos de cerca de 1 cm no primeiro segundo dos três voos.

- **Voo 20.** O corte começou 0,517 s após B assumir e 0,269 s após a ignição do Terrier. O pico nos primeiros três segundos caiu de 5,80 para 0,80 m entre o controle e a versão nova. O medidor de menor frequência registrou 5,45 e 0,54 m nessas mesmas janelas. Foi uma comparação entre voos separados. A sequência de pacotes efetivamente entregue varia.
- **Voo 21.** O corte começou antes de B assumir. No retorno da conexão, B recebeu a posição nova do estágio superior antes da primeira atualização do booster nessa janela. Entre UT 132,726 e 132,846 s, a distância em B caiu até 3,522 m e voltou a 8,461 m em um quadro. A permanecia perto de 8,36 m. A ordem de atualização é uma hipótese para a discrepância. O ensaio não permite afirmar que houve contato físico. O verificador ampliado reprova esse voo, embora o teste do primeiro segundo e a medição após a troca passem.

## Efeitos dos motores

O cliente anterior só acionava os efeitos originais. Os dois motores foram convertidos para `ModuleEnginesFX` pelas configurações do Waterfall. Agora a réplica pode usar o controlador visual `throttle` de `swivelFX` e `terrierFX`, sem acionar outro motor. O controle local é preservado e a substituição visual expira em até 550 ms sem renovação. Não há dependência obrigatória da DLL do Waterfall.

A sonda consultou o controlador e a propriedade `_Brightness` de materiais ativos, além de registrar o empuxo e tirar capturas. A verificação estrita da subida começa 0,8 s após o comando de lançamento e termina 0,5 s antes do corte do Swivel.

| Observação no convidado | Controle 19 | Voo 20 | Voo 21 |
|---|---:|---:|---:|
| Amostras com brilho do Swivel | 0/468 | 451/452 | 425/429 |
| Swivel com brilho e controlador remoto ativo | 0/468 | 450/452 | 421/429 |
| Terrier em queima estável com conexão disponível | sem brilho | 166/166 | 174/174 |
| Leituras com empuxo na réplica dos motores de A | 0/1.431 | 0/1.400 | 0/1.363 |

Nos dois voos novos o Swivel falhou no critério de continuidade total. No voo 20 houve uma amostra escura e outra ainda iluminada com o controlador já liberado. A amostra escura coincidiu com uma lacuna na recepção de efeitos e uma janela de atraso de até 656 ms na ponte. O Terrier apagou durante o corte programado e voltou a aparecer na amostra de 0,283 s após o retorno do tráfego. No voo 21 o corte terminou antes da ignição do Terrier. O log dos dois clientes também registrou uma exceção de `UpdateHandler` ao consultar `tag_name` na inicialização desse voo. A conexão foi estabelecida depois.

## Repetição e critérios

Em uma pasta de ensaio nova, iniciar `node tools/luna/guest-link.mjs --outage` com o caminho do script resolvido a partir do projeto. Redirecionar a saída padrão para `link.jsonl`. A sonda local cria `guest-link.cut` uma só vez na pasta da ponte, 0,5 s após o marcador `PILOT` de 12 peças ou 0,12 s após a primeira observação das cinco peças em A. Encerrar com `guest-link.stop`. O instante registrado pela ponte prevalece sobre o solicitado.

Usar as trilhas da sonda local com relógio monotônico comum e eventos `WATER`, `NEAR`, `LAYOUT`, voo e controle. O script de voo e os arquivos do jogo permanecem no laboratório. Para conferir a partir da raiz do projeto, substituir os argumentos pelos arquivos da rodada.

```powershell
node tools/luna/check-split-origin.mjs A.log B.log --verify
node tools/luna/check-range.mjs A.log B.log --verify
node tools/luna/check-powered-flight.mjs A.log B.log Universe/Vessels
node tools/luna/check-waterfall.mjs A.log B.log link.jsonl
```

Com o marcador de piloto, o primeiro comando também exige cobertura contínua até três segundos após a troca, passo inferior a 3 m antes da troca, diferença de até 2 m antes e inferior a 5 m depois. O último comando testa brilho, corte, retomada, ausência de empuxo duplicado e liberação do controlador. O voo 20 reprova no último comando. O 21 reprova no primeiro e no último.

A próxima rodada deve reproduzir a recuperação das duas posições ainda como espectador, medir a ordem dos pacotes de cada estágio e investigar as interrupções do Swivel sem permitir chama presa. Repetir com dois PCs, perda prolongada e nova entrada após o pouso.
