# Laboratório de acoplagem e recuperação

O [ensaio local](../../../tests/p1-recuperacao.md) trata um grupo de duas sondas sem tripulação e seis peças conhecidas. Use uma instalação descartável fora do repositório. A recuperação grava os arquivos de naves do grupo ao iniciar. Aplicar a uma campanha que tenha perdido ou construído peças poderia desfazer mudanças legítimas.

## Composição e recuperação de grupos de naves

O [registro experimental](FleetLedger.cs) aceita uma divisão de uma nave em duas ou a união de duas em uma. O host precisa informar a sessão, a geração, a operação e a revisão de cada entrada. A preparação só pode validar cópias em memória. O registro exige a mesma união de peças sem duplicação e só confirma depois de validar as duas saídas. Repetir a mesma operação devolve a revisão original. O resultado pode estar defasado em relação ao grupo atual.

Execute `pwsh -NoProfile -File tools/luna/lab/Test-FleetLedger.ps1` para testar composição, armazenamento e observação. O [armazenamento experimental](FleetStore.cs) guarda recibos por sessão e geração. Um único gravador publica por substituição atômica. A reabertura verifica a integridade e reproduz as operações. O cadastro aceita até 1.024 naves, 65.536 peças, 4.096 recibos e 8 MiB no total. A compactação do histórico continua pendente.

### T04.3 no servidor de laboratório

O gerador valida a sequência de instruções do Luna 0.29.2 e corrige o tamanho da resposta de sincronização. A fila passa a usar a quantidade de bytes UTF-8 do próprio pacote. O teste usa o método real com uma fila em memória e verifica nomes ASCII, acentuados e com um caractere fora do plano básico do Unicode.

Em uma cópia recém-gerada, crie o arquivo vazio `Universe/NSP-Fleet.shadow` antes de abrir o servidor para ativar a observação. Sem ele, o observador permanece desligado. Procure a linha de inicialização e conte as linhas de conclusão em `[NSP.Fleet]`. Um aviso de intenção sozinho não confirma que os conjuntos de peças correspondem. Confira separadamente as composições nos clientes e no servidor.

O observador lê mensagens antes do tratamento normal do Luna. A confirmação confere os IDs das peças, as portas, a ordem temporal e a composição completa. Há até 16 amostras por ID, 128 IDs, 256 eventos e 1.048.576 identificadores de peças no histórico agregado. A janela de correlação é de 10 s do jogo. Uma intenção sem resultado não reserva as naves. O observador é passivo e não atribui autoridade.

## Confirmação explícita no laboratório

Os testes chamam `CheckpointBridge.ImportFleet` para importar um grupo completo, sem sobrescrever o anterior. `ConfirmFleet` exige a composição planejada, a sessão, a geração, o identificador de operação, as revisões e a autorização de todas as entradas. Uma repetição autorizada da mesma operação pode consultar o recibo original mesmo após outra separação. Não reaplica o estado antigo. A autorização automática em voo e a recuperação conjunta do registro e dos arquivos de naves continuam pendentes.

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
3. Em um Sandbox descartável, use os IDs de uma nave completa ou de duas naves separadas. Para evitar transcrever os IDs, use [New-DockingScope.ps1](New-DockingScope.ps1) em cópias de arquivos `<GUID>.txt` do Luna. A partir da raiz do projeto, execute `pwsh -NoProfile -File tools/luna/lab/New-DockingScope.ps1 -Vessel $arquivoA -Partner $arquivoB -Output $pastaNova`. Para uma nave unida, omita `-Partner`. A pasta de destino deve ser nova e seu diretório pai deve existir. O script não instala nada. Use o mesmo `NSP-Parts.txt` gerado na raiz de cada cópia do cliente e em `Universe` no host. Escolha um grupo por universo de teste. O arquivo antigo de seis IDs continua válido.
4. Confirme a criação de `Universe/NSP-Checkpoint.bin` após a atualização completa. Preserve o cadastro durante a sessão. Com a telemetria do ensaio, execute `node tools/luna/check-parts.mjs $trace --scope $arquivoDeIds`. O parâmetro aceita grupos que não cabem na linha de comando. O instrumento que move as sondas fica fora do Git.

## O que o protótipo protege

O [receptor](../NspReceiver.cs) exige duas saídas complementares antes de confirmar uma separação. Ele preserva uma cópia do estado anterior para tentar desfazer uma falha de carregamento. A [ordenação](../NspFleet.cs) descarta duplicatas e mensagens antigas nas condições testadas. Não reutilize IDs aposentados nem reverta o tempo na mesma sessão.

No host, [CheckpointBridge](CheckpointBridge.cs) captura a tabela após a entrada de cada representação de nave, antes e depois da remoção e antes do backup periódico. O [arquivo do grupo](VesselCheckpoint.cs) tem verificação de integridade e é publicado por substituição depois de gravado. Uma operação incompleta não substitui a última composição íntegra. Ao reiniciar, os arquivos individuais são reconstruídos antes da leitura do Luna. Arquivos antigos do grupo saem da lista de naves com extensão `.retired`. O procedimento pode ser repetido após interrupção. Um arquivo de recuperação inválido deve interromper a restauração.

O protótipo protege um grupo de 2 a 65.536 IDs distintos em uma nave unida ou duas separadas, sem tripulação no receptor, a 1× em Sandbox. O limite é de 8 MiB por representação serializada no host. Para o teste completo sem jogo, use `pwsh -NoProfile -File tools/luna/Test-DockingBase.ps1`. Confira os [resultados e limites](../../../tests/rodada-03.md).
