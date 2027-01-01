# Itens 1 e 2 • Órbita e saída durante a queima

Testes locais em 01/01/2027, sem abrir o jogo, iniciar servidor ou conectar participantes. Os registros de voo já existiam. Foi usada a revisão de Luna 0.29.2 indicada no [preparo do cliente](../tools/luna/README.md). A implementação experimental da saída usa o host com escritores ordenados.

## 1. Primeira posição após separação

Antes, o compilador gerava CS0117 porque o posicionador gerado chamava `SurfaceReplica.DeferFirstPosition` e o dublê de [OrbitModel.cs](../tools/luna/tests/OrbitModel.cs) ainda não expunha esse método. O dublê agora permite controlar a decisão. O [novo caso](../tools/luna/tests/OrbitChecks.cs) retém uma posição, confirma a continuidade das verificações físicas de SOI sem previsão prematura e libera a mesma posição uma vez. Remover a chamada numa cópia temporária fez o teste falhar. O código de voo permaneceu igual.

Foram 64 asserções aprovadas com o cliente gerado do Build156. O controle original reproduziu uma verificação inválida, como esperado. A implementação real da política de retenção passou em 5.823 verificações de superfície.

Para repetir, use PowerShell 7. Aponte `$luna` para o código limpo do Luna e `$client` para uma cópia dos fontes gerados pelo build com relógio compartilhado. Inclua VesselPositioner.cs, VesselDecouple.cs, OrbitDriver_UpdateOrbit.cs e OrbitDriver_TrackRigidbody.cs. A pasta deve permitir a criação de um subdiretório temporário.

```powershell
pwsh -NoProfile -File tools/luna/Test-SplitOrbit.ps1 -LunaSource $luna -ClientBuild $client
pwsh -NoProfile -File tools/luna/time/SurfaceGuards/Test-Surface.ps1
```

## 2. Inventário de saída voluntária

Nos três casos, o log de saída indicou menos combustível líquido do que a última nave disponível em disco. A regra anterior aceitava mudanças somente em ElectricCharge. A diferença basta para reproduzir uma recusa. O log antigo registrava apenas o tipo da exceção. Não é possível identificar a linha exata que falhou no processo histórico.

| Voo | Combustível líquido em disco | Última leitura do piloto | Resultado com a correção |
|---|---:|---:|---|
| 132 | 125,478015 | 124,105389 | 39 verificações aprovadas |
| 153 | 83,565037 | 83,405430 | 39 verificações aprovadas |
| 162 | 79,542924 | 76,542299 | 39 verificações aprovadas |

O [host](../tools/luna/time/ExitStore.cs) conserva a amostra anterior do piloto sob as mesmas travas e a mesma instância da nave. [ExitImage](../tools/luna/time/ExitImage.cs) aceita um consumo conjunto de LiquidFuel e Oxidizer por peça na mistura padrão de 0,9 para 1,1, corroborado pela amostra anterior de até dois segundos reais e de simulação. As duas quantidades precisam cair em relação ao cadastro. Uma amostra final isolada não autoriza alterar propelentes. Um aumento, uma mistura diferente, uma divergência de identidade, capacidade ou inventário preserva a versão anterior. A carga das baterias pode subir ou cair dentro da capacidade. A cópia persistida usa os valores do pacote, sem calcular quanto combustível o motor deveria ter queimado.

O [ensaio](../tools/luna/time/ExitChecks/ExitImageTests.cs) usa os valores arquivados de combustível líquido, baterias, capacidades e tanques. O oxidante consta da telemetria anterior, sem o último pacote integral. O teste usa primeiro a leitura observada e depois simula o intervalo final com a proporção do motor. A revisão, a liberação e a mensagem anterior são reconstruídas para o teste. O método de backup real do Luna gravou na pasta descartável, o teste esvaziou a coleção em memória e o método de carga reabriu a nave com os mesmos valores. Os arquivos dos voos permaneceram intactos.

Regressões adicionais passaram com 238 asserções no voo 159, 40 verificações de saída sem ordenação e 54 com ordenação. A transformação dos escritores passou em 43 verificações de código intermediário e 161 asserções no modelo. A leitura de referência do voo 98 manteve as 17 peças e as quatro baterias no disco e na primeira sincronização. O controle antigo do voo 87 detectou as quatro baterias desatualizadas.

```powershell
pwsh -NoProfile -File tools/luna/time/Test-ExitStore.ps1
pwsh -NoProfile -File tools/luna/time/Test-ExitStore.ps1 -Ordered
pwsh -NoProfile -File tools/luna/time/ExitChecks/Test-ExitImage.ps1 -Archive $network -Runtime $runtime -WithClock -BurnExit
```

Os dois primeiros testes rodam sem o jogo. O último exige um arquivo de ensaio local confiável no formato das rodadas 132, 153 ou 162 e o runtime .NET 6.0.36 de laboratório. Use a pasta network como `$network`. Omitir `-BurnExit` mantém o cenário anterior com duas saídas. A compilação inclui o plugin, sem instalação em uma instância de jogo.

## Limites que QA deve verificar

- Obter uma saída voluntária em voo com os novos registros de combustível e oxidante, testar a próxima entrada e comparar nave, servidor e observador. Testar a ordem de entrega ao observador quando o host rejeita a imagem.
- A troca em memória continua dependendo do backup normal do Luna para chegar ao disco. Queda de energia antes do backup e desconexão involuntária não são saídas voluntárias.
- A regra de mistura cobre o consumo dos testes com tanque combinado. Abastecimento, transferência, misturas de mods e outras instalações precisam de verificação própria. Uma recusa conservadora não confirma a gravação do saldo mais recente.
- Ainda falta validação entre computadores diferentes. Consulte o [roteiro da dupla](../docs/roadmap.md).
