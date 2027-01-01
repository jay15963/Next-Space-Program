# Laboratório de acoplagem e recuperação

O [ensaio local](../../../tests/p1-recuperacao.md) trata um grupo de duas sondas sem tripulação e seis peças conhecidas. Use uma instalação descartável fora do repositório. A recuperação grava os arquivos de naves do grupo ao iniciar. Aplicar a uma campanha que tenha perdido ou construído peças poderia desfazer mudanças legítimas.

## Composição e recuperação de grupos de naves

O [registro experimental](FleetLedger.cs) aceita uma divisão de uma nave em duas ou a união de duas em uma. O host precisa informar a sessão, a geração, a operação e a revisão de cada entrada. A preparação só pode validar cópias em memória. O registro exige a mesma união de peças sem duplicação e só confirma depois de validar as duas saídas. Repetir a mesma operação devolve a revisão original. O resultado pode estar defasado em relação ao grupo atual.

Execute `pwsh -NoProfile -File tools/luna/lab/Test-FleetLedger.ps1` para testar grupos independentes, 3+3 e 5+12 peças, reordenação, repetição concorrente e falhas na segunda saída. O [armazenamento experimental](FleetStore.cs) guarda os recibos por sessão e geração num arquivo independente. Ao reabrir, confere a integridade e reproduz cada operação desde a composição inicial. Um único gravador confirma por substituição atômica em disco local. Uma falha de gravação exige reabrir o arquivo e repetir a mesma operação. Os testes simulam interrupção de processo, não perda de energia. Há limites de 8 MiB, 1.024 naves, 65.536 peças e 4.096 recibos. Ainda falta compactar o histórico. Este núcleo ainda não substitui o cadastro em disco de seis peças, não altera o Luna e não trata tripulação ou estoque.

### T04.3 no servidor de laboratório

O gerador valida a sequência de instruções do Luna 0.29.2 e corrige o tamanho da resposta de sincronização. A fila passa a usar a quantidade de bytes UTF-8 do próprio pacote. O teste usa o método real com uma fila em memória e verifica nomes ASCII, acentuados e com um caractere fora do plano básico do Unicode.

Em uma cópia recém-gerada, crie o arquivo vazio `Universe/NSP-Fleet.shadow` antes de abrir o servidor para ativar a observação. Sem ele, o observador permanece desligado. Procure a linha de inicialização e conte as linhas de conclusão em `[NSP.Fleet]`. Um aviso de intenção sozinho não confirma que os conjuntos de peças correspondem. Confira separadamente as composições nos clientes e no servidor.

O observador lê mensagens antes do tratamento normal do Luna. Ele mantém em memória as peças de cada conjunto e as revisões das operações que conseguiu correlacionar. Atende apenas às naves de teste de 3, 5, 6, 12 e 17 peças. Conserva até 16 amostras por ID, até 128 IDs e 256 eventos, com uma janela de 10 s de tempo do jogo para observar os resultados. As chaves valem nessa execução. O observador não valida permissões, não decide conflitos de pilotagem e não grava ou restaura naves. A confirmação das duas saídas no receptor, a geração após F9 e o protocolo persistente continuam pendentes.

## Confirmação explícita no laboratório

Os testes de T04.4 chamam `CheckpointBridge.ImportFleet` para importar a composição de seis peças do checkpoint em um cadastro novo, sem sobrescrever o anterior. `ConfirmFleet` compara a composição planejada, o checkpoint e o armazenamento do Luna. A chamada exige sessão, geração, operação estável, revisões e autorização de todas as entradas. O ensaio cobre 3+3, união, separação, repetição imediata e recarga. Uma repetição antiga após a composição mudar ainda pode retornar zero antes da consulta ao recibo. Os testes invocam a ponte explicitamente. A integração ao voo e a recuperação conjunta do cadastro e dos arquivos de naves continuam abertas.

## Testes sem o jogo

Use PowerShell 7 na raiz do projeto. A primeira verificação usa classes C# e arquivos sintéticos. A segunda exercita os métodos reais do servidor sem iniciar a rede. Cada pasta de saída deve ser nova.

```powershell
pwsh -NoProfile -File tools/luna/Test-Observer.ps1
$hostParams = @{
    Source = "$lab\Server\LMPServer"
    Output = "$lab\teste-metodos\LMPServer"
    Config = "$lab\config-local"
    Checkpoint = "$PWD\tools\luna\lab\VesselCheckpoint.cs"
    Runtime = "$lab\kit\runtime"
    Cecil = "$lab\KSP-112\KSP_x64_Data\Managed\Mono.Cecil.dll"
}
./tools/luna/lab/Test-LabHost.ps1 @hostParams
```

Defina `$lab` para a pasta de laboratório antes do exemplo. São necessários os [prérequisitos do cliente](../README.md), a distribuição de servidor 0.29.2 já extraída, o runtime .NET 6.0.36, o Mono.Cecil da cópia padrão e a configuração local. O instalador confere o SHA-256 de `Server.dll`. A pasta de configuração deve conter os XML de Connection, MasterServer, Debug, Website e General com sufixo `Settings.xml`. O instalador verifica a escuta em loopback na porta 8800, o mestre local na porta 18880, UPnP, registro público e site desligados.

## Preparar uma nova rodada

1. Compile o cliente com `./tools/luna/Build-Client.ps1 @params -ObserverPrototype -SharedTimePrototype -LoopbackLab` usando os [parâmetros de compilação](../README.md) e uma nova pasta. `-LoopbackLab` retira o temporizador NTP do cliente. As cópias no mesmo PC usam o relógio do sistema. A proteção de atualização do cliente também exige `-SharedTimePrototype` e o arquivo `lab.test` na raiz da cópia. Configure o mestre local e use nomes de teste. Os parâmetros de compilação não fornecem consentimento nem isolam a rede de outros mods.
2. Para o host, mude `$hostParams.Output` para uma pasta nova e execute `./tools/luna/lab/New-LabHost.ps1 @hostParams`. O instalador copia dependências, insere as chamadas de recuperação e desativa nessa cópia o temporizador NTP, as consultas de versão, o anúncio e a sondagem de NAT. Em voos anteriores ao 49, o cliente ainda incluía o temporizador e o servidor ainda agendava a consulta de versão. Os registros desses voos não permitem confirmar se as consultas tiveram resposta. Não inicia o host. A saída do teste de métodos contém dados sintéticos e não deve ser usada para jogar.
3. No Sandbox local do Luna, com as sondas ainda juntas, obtenha os seis `flightID` iniciais. Escreva o mesmo arquivo `NSP-Parts.txt` na raiz de cada cópia de KSP e em `Universe` no host. Uma linha com seis inteiros positivos separados por pontos, por exemplo `11.12.13.14.15.16`. Use os valores reais de cada ensaio. O receptor lê o grupo ao receber dados e o mantém até o fim da sessão. Nunca reutilize essa seleção em outro universo.
4. Confirme a criação de `Universe/NSP-Checkpoint.bin` após uma atualização completa. Mantenha o grupo constante. Registre a composição no fim dos quadros em cada cliente e use o [verificador](../check-parts.mjs) com a mesma referência. Ausência de telemetria não é aprovação. O instrumento que move as sondas fica fora do repositório.

## O que o protótipo protege

O [receptor](../NspReceiver.cs) adia o efeito da remoção por acoplagem até receber a composição completa. As duas metades devem respeitar os IDs do grupo, sem interseção. A [ordenação](../NspFleet.cs) descarta repetições e metades antigas nas condições do ensaio. O caminho experimental não oferece suporte a tempo reverso ou à reutilização de IDs da mesma sessão.

No host, [CheckpointBridge](CheckpointBridge.cs) captura a tabela após a entrada de cada representação de nave, antes e depois da remoção e antes do backup periódico. O [arquivo do grupo](VesselCheckpoint.cs) tem verificação de integridade e é publicado por substituição depois de gravado. Uma operação incompleta não substitui a última composição íntegra. Ao reiniciar, os arquivos individuais são reconstruídos antes da leitura do Luna. Arquivos antigos do grupo saem da lista de naves com extensão `.retired`. O procedimento pode ser repetido após interrupção. Um arquivo de recuperação inválido deve interromper a restauração.

O protótipo pressupõe uma única máquina de referência, uma sessão a 1× e dois conjuntos de três peças. Os testes não dão garantia de transação sobre uma carreira inteira.
