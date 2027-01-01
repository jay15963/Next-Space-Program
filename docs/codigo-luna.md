# Onde o NSP altera o Luna

O código próprio do Next Space Program fica em [tools/luna](../tools/luna/README.md). O projeto mantém o [Luna 0.29.2](https://github.com/LunaMultiplayer/LunaMultiplayer/tree/60a2ed5dbfdddc08536a98b999c781e3c12b0649) em uma pasta separada, na revisão `60a2ed5`. O compilador confere a versão e exige que os fontes originais permaneçam limpos. As mudanças entram nas cópias geradas para o laboratório.

| Área | Onde editar no NSP | Como entra no jogo |
|---|---|---|
| Portas de acoplagem | [NspDocking.cs](../tools/luna/NspDocking.cs) e [DockSource.ps1](../tools/luna/DockSource.ps1) | O cliente espera as portas estabilizarem e trata o desacoplamento. |
| Grupos de peças | [NspFleet.cs](../tools/luna/NspFleet.cs), [NspReceiver.cs](../tools/luna/NspReceiver.cs) e [ObserverSource.ps1](../tools/luna/ObserverSource.ps1) | O script acrescenta chamadas nos manipuladores do Luna. O receptor reúne as saídas e confere os IDs antes de confirmar. |
| Tempo, controles e recursos | [time](../tools/luna/time/README.md) e [ClockSource.ps1](../tools/luna/time/ClockSource.ps1) | Parte é compilada com o cliente. O [plugin do host](../tools/luna/time/Build-ClockHost.ps1) é gerado separadamente. |
| EVA e tripulação | [CrewClient.cs](../tools/luna/crew/CrewClient.cs), [CrewSource.ps1](../tools/luna/crew/CrewSource.ps1), [CrewPublication.cs](../tools/luna/crew/CrewPublication.cs) e [CrewJournal.cs](../tools/luna/crew/CrewJournal.cs) | O cliente com relógio compartilhado captura a troca de assento. O servidor reúne cabine e EVA antes de retransmitir. Confira o [ensaio T05](../tests/rodada-05.md). |
| Salvamento no host | [CheckpointBridge.cs](../tools/luna/lab/CheckpointBridge.cs) e [VesselCheckpoint.cs](../tools/luna/lab/VesselCheckpoint.cs) | [New-LabHost.ps1](../tools/luna/lab/New-LabHost.ps1) usa Mono.Cecil para inserir chamadas em uma cópia de Server.dll e gera Nsp.Checkpoint.dll. |
| Observação e recibos | [FleetShadow.cs](../tools/luna/lab/FleetShadow.cs), [FleetLedger.cs](../tools/luna/lab/FleetLedger.cs) e [FleetStore.cs](../tools/luna/lab/FleetStore.cs) | O observador correlaciona mensagens sem alterar a partida. A confirmação persistente das manobras ainda exige chamada explícita do host de teste. |

O [perfil Radmin](../tools/luna/lan/README.md) combina a transformação do cliente em [RadminSource.ps1](../tools/luna/lan/RadminSource.ps1) com os vínculos do servidor em [HostProfile.ps1](../tools/luna/lan/HostProfile.ps1). [LanClock.cs](../tools/luna/lan/LanClock.cs) mede o tempo do servidor. [FleetSync.cs](../tools/luna/lan/FleetSync.cs) filtra a resposta com as naves que faltam ao cliente.

A [publicação da separação](../tools/luna/lab/SplitPublication.cs) roda no servidor antes de o Luna inserir ou retransmitir as metades. O [teste de queda do piloto](../tests/t04-queda-separacao.md) cobre os dois perfis.

## Como conferir a versão de desenvolvimento

Se você já está trabalhando na branch de QA, pode comparar as mudanças sem modificar seu trabalho. Em um clone com as referências remotas disponíveis, use

```powershell
git fetch origin
git log --oneline origin/main..origin/dev/roadmap-nsp
git diff --stat origin/main...origin/dev/roadmap-nsp -- tools/luna
```

Para testar a revisão de desenvolvimento fora da sua pasta de QA, escolha uma pasta irmã que ainda não exista. Estes comandos criam uma cópia de trabalho separada, com o commit fixado e sem merge.

```powershell
git worktree add --detach ../NSP-revisao origin/dev/roadmap-nsp
pwsh -NoProfile -File ../NSP-revisao/tools/luna/Test-DockingBase.ps1
```

Execute esses passos somente quando a revisão desejada estiver disponível na origem. Se o responsável entregou um pacote Git local, use a referência importada desse pacote em lugar de `origin/dev/roadmap-nsp`. Confira o hash antes de testar.

## Como conferir a compilação

O [guia do cliente](../tools/luna/README.md) mostra as dependências e como preencher `$params`. A partir da raiz da revisão a testar, indique uma saída nova e use

```powershell
./tools/luna/Build-Client.ps1 @params -ObserverPrototype -SharedTimePrototype -LoopbackLab
Get-Content (Join-Path $params.Output 'build.rsp') | Select-String 'NspFleet.cs|NspReceiver.cs|NspDocking.cs'
Select-String -Path (Join-Path $params.Output 'VesselProtoSystem.cs') -Pattern 'NspReceiver.Accept'
```

A saída inclui os fontes do Luna adaptados para a compilação, a lista de fontes em `build.rsp` e `LmpClient.dll`. Os fontes próprios continuam no checkout do NSP. O [guia do servidor](../tools/luna/lab/README.md) explica como construir a cópia do host. Cada participante precisa de suas próprias dependências. Não há instalação automática, binários de terceiros, saves nem cópias do KSP no Git.

Para a revisão de acoplagem, consulte os [testes do item 3](../tests/rodada-03.md). Os resultados de QA devem indicar o hash testado e a ordem de integração [combinada pela dupla](roadmap.md).
