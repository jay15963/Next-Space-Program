# Item 3 • Acoplagem com quantidades diferentes de peças

**Estado** — implementado no protótipo de laboratório e testado sem abrir o KSP. Cenário [T04](aceitacao.md), regras R12, R14 e R39. A validação física em voo continua aberta.

## O problema

A referência original cobria seis peças, unidas ou divididas em três de cada lado. Duas naves de uma peça falhavam na leitura do cadastro do host. Um grupo 4+2 também tinha seis peças, mas o filtro de cada nave o rejeitava. Já o observador passivo reconhecia somente cinco tamanhos. O novo critério exige o conjunto exato de identificadores. A soma dos tamanhos sozinha permitiria trocar uma peça por outra.

O escopo continua explícito. Cada cadastro protege uma nave unida ou um par separado, com **2 a 65.536 identificadores** no total e até **8 MiB por representação de nave** no servidor. Uma nave detalhada pode atingir o limite em bytes antes do limite de peças. Não há exigência de partes iguais nem de que a separação posterior ocorra na junta original.

## Evidência

O teste dos [métodos do host](../tools/luna/lab/HostHookTests.cs) usou o leitor de mensagens real do Luna 0.29.2 em memória. O processo de servidor e a rede ficaram desligados. As entradas eram sintéticas. A autorização da operação foi dada pelo teste.

| Naves iniciais | Após acoplar | Após separar | Após reabrir o armazenamento |
|---|---:|---|---|
| 1 + 1 | 2 | 1 + 1 | Composição exata |
| 4 + 2 | 6 | 5 + 1 | Composição exata |
| 5 + 12 | 17 | 14 + 3 | Composição exata |
| 127 + 1.031 | 1.158 | 23 + 1.135 | Composição exata |

- O teste comparou a representação completa após a recarga, incluindo um campo de tripulação fictícia, uma bateria e uma nave alheia ao par. Isso testa persistência de dados. Não testa troca de assento ou EVA.
- O recebimento de apenas uma das duas saídas preservou o último arquivo íntegro. Repetir uma confirmação antiga autorizada devolveu a revisão original sem regravar a composição atual. Trocar os identificadores do pedido ou retirar uma autorização impediu a confirmação.
- A recuperação foi interrompida após escrever a primeira saída e repetida em pasta temporária. Foram verificados grupos até 65.535 + 1 com representações mínimas, inclusive a recusa de um grupo de 65.537 peças.
- Com cópias dos arquivos das naves de 5 e 12 peças do voo 159, o gerador produziu 17 IDs. A restauração preservou os dois arquivos byte a byte. Nenhum voo novo foi executado.
- [Testes do receptor](../tools/luna/tests/ReceiverTests.cs) simularam falha ao carregar a segunda nave e ao remover a nave absorvida. Foram verificados composição, combustível, foco, nova tentativa e proteção de uma nave externa. Os dublês não reproduzem todos os efeitos colaterais do Unity.
- O cliente com acoplagem, observador, relógio compartilhado e configuração local foi compilado com as referências reais do controle KSP 1.12.5. O código do Luna permaneceu limpo.

## Como repetir

Em um clone do NSP com PowerShell 7, execute da raiz

```powershell
pwsh -NoProfile -File tools/luna/Test-DockingBase.ps1
```

Para testar a comparação de listas grandes, use Node.js 20 ou superior

```powershell
node --test tools/luna/tests/check-parts.test.mjs
```

O [guia do host](../tools/luna/lab/README.md) descreve as dependências e a configuração de Test-LabHost. O [mapa do código](../docs/codigo-luna.md) explica a geração do cliente.

## O que QA ainda deve medir

Usar duas sondas sem tripulação de tamanhos diferentes e o mesmo cadastro nas cópias descartáveis. Variar a nave dominante, desacoplar em outra porta, trocar o piloto e repetir com atraso, pacote duplicado e reconexão. Comparar IDs, combustível, carga, orientação e velocidade no mesmo instante de simulação. Repetir com o observador em voo e no centro espacial. Interromper se houver duplicação ou perda. Ainda faltam validação no Unity, dois PCs e autorização automática das manobras pelo registro persistente. O observador passivo não concede permissão. As chamadas reais de captura e restauração do checkpoint são independentes dessa confirmação experimental.
