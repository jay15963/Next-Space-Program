# Sandbox pelo Radmin VPN

**v0.1.2** — Para o [hangar compartilhado](../../../tests/editor-compartilhado.md), F5 e F9, use [o abridor da dupla](../../../tests/sandbox-dupla.md). Depois de gerar um par novo com `New-RadminSession.ps1`, execute `./tools/luna/lan/Export-Sandbox.ps1 -Lab $lab -Pair $rodada -Revision (git rev-parse --short=7 HEAD) -Source $kspLimpo` em PowerShell 7. O exportador prepara o cliente, o servidor, o perfil de compatibilidade e o ZIP privado. Para uma base Retooled isolada já preparada e nunca aberta, use `-PreparedBase` na estrutura `NSP-Sandbox-0.1.2/Anfitriao/Jogo` em lugar de `-Source`. A montagem manual abaixo serve ao diagnóstico do item 4 e não inclui o supervisor de restauração.

Este perfil é para **Sandbox descartável**. A validação com dois computadores está [pendente](../../../tests/rodada-04.md). Não reutilize saves, uma instalação habitual, uma pasta do CKAN ou um cliente do laboratório que já recebeu o aviso do Luna.

## Se já tem a pasta montada

1. O organizador guarda `Host` e `Base` no PC A. `PilotoA` é o cliente de A e `PilotoB` é o de B. Cada pacote de cliente contém o endereço privado do host. Mantenha os pacotes fora do Git. Não compartilhe o diretório do servidor, dados de usuários ou uma cópia do KSP.
2. Nos dois PCs, use cópias limpas equivalentes do **KSP Retooled 1.13.0.11134** e as mesmas expansões. Cada pessoa precisa do próprio jogo. Copie o conteúdo de `GameData` do respectivo pacote para `GameData` da cópia de teste. Confirme que `GameData\LunaMultiplayer` e `GameData\000_Harmony` ficaram diretamente nessa pasta, sem um segundo `GameData`. Se essas pastas já existirem, prepare uma cópia limpa. Não crie `lab.test`.
3. Com o jogo fechado, execute os comandos de comparação abaixo em PowerShell 7 a partir do repositório. A envia a B apenas o resumo de 64 caracteres. Se B receber erro, alinhem as instalações antes de entrar.
4. Ative o Radmin VPN nos dois computadores e entre na mesma rede privada só de pessoas conhecidas. O perfil exige um único adaptador Famatech Radmin VPN ativo com IPv4 exclusivo da faixa 26. Se o IP do host mudou, gere novos pacotes. Alterar a lista no jogo não muda o endereço fixado para a sessão.
5. A inicia o servidor manualmente pelo comando abaixo. Se houver bloqueio, verifique no Windows a permissão de entrada para o executável do host, UDP 8800, limitada ao adaptador Radmin e aos endereços dos participantes. Não abra o roteador. Estes scripts não mudam firewall, rotas ou VPN. O perfil não usa senha no Luna. Qualquer participante que alcance o serviço pode tentar entrar.
6. Cada pessoa inicia o próprio `KSP_x64.exe` com a pasta de trabalho na raiz de sua cópia. Cada uma decide se aceita o aviso de dados do Luna. A entra primeiro pelo servidor salvo **Next Space Program**, depois B entra pelo mesmo destino. O jogador que hospeda usa o IPv4 do próprio Radmin. A lista pública fica vazia por projeto.
7. Procure `[NSP] Relógio do host sincronizado` no log de cada cliente. Compare UT e warp no centro espacial. Siga o [roteiro entre PCs](../../../tests/dois-pcs.md). Se houver falha de conexão, divergência de peças ou de saldo, interrompa o ensaio e preserve a cópia local. O F9 automático exige o console de `Jogar-NSP.ps1` do item 6.

### Comparar as cópias

```powershell
# PC A
./tools/luna/lan/Get-RadminProfile.ps1 -Game (Read-Host 'Pasta de teste do KSP')
# PC B
./tools/luna/lan/Get-RadminProfile.ps1 -Game (Read-Host 'Pasta de teste do KSP') -Expected (Read-Host 'Resumo recebido de A')
```

O resumo cobre `Assembly-CSharp.dll`, `Physics.cfg` e arquivos `.dll` e `.cfg` de GameData, exceto os dados privados do Luna. Verifica a presença de Harmony e do cliente. Não cobre todas as configurações possíveis, como preferências individuais em `settings.cfg`. A conferência é manual e o protocolo ainda não exige esse resumo.

### Iniciar somente no PC A

```powershell
$lab = Read-Host 'Pasta do laboratório'
$rodada = Read-Host 'Pasta montada que contém Host, PilotoA e PilotoB'
Push-Location -LiteralPath (Join-Path $rodada 'Host')
try {
    & "$lab\kit\runtime\dotnet.exe" .\Server.dll
} finally {
    Pop-Location
}
```

A configuração criada tem limite de cinco jogadores. O servidor valida a interface novamente antes da escuta. O host não anuncia a partida, não configura UPnP e não oferece página web. O cliente aceita só o destino de `Data\nsp-host.txt` pela interface validada. Essas restrições se aplicam ao NSP e ao Luna modificado, sem controlar outros programas ou mods.

## Remontar em outro laboratório

Use Windows, Git, PowerShell 7.2 ou mais recente, Roslyn dos Build Tools 2022 e os [pré-requisitos do Luna](../README.md). No PC A, prepare uma pasta externa ao Git com os seguintes itens.

| Caminho sob `$lab` | Entrada |
|---|---|
| `Luna` | Checkout limpo de Luna 0.29.2, revisão `60a2ed5dbfdddc08536a98b999c781e3c12b0649` |
| `LunaMultiplayer-Client-Release.zip` | ZIP original do cliente 0.29.2, verificado por SHA-256 |
| `Server\LMPServer` | Distribuição original do servidor da mesma versão |
| `kit\runtime` | Runtime .NET 6.0.36 com `dotnet.exe` |
| `KSP-112\KSP_x64_Data\Managed` | Referências de compilação do KSP 1.12.5 |
| `KSP-113\KSP_x64_Data\Managed\Mono.Cecil.dll` | Mono.Cecil 0.11.5 para as duas etapas do host |

Com o Radmin ativo, use uma saída nova e local. A montagem não inicia processos do jogo nem aceita termos.

```powershell
$lab = Read-Host 'Pasta do laboratório'
./tools/luna/lan/New-RadminSession.ps1 -Lab $lab -Output "$lab\NSP-Radmin-04"
```

[New-RadminConfig.ps1](New-RadminConfig.ps1) cria entradas locais sem ler campanhas. [New-RadminHost.ps1](New-RadminHost.ps1) monta o servidor, a gravação ordenada e o relógio. [New-RadminClient.ps1](New-RadminClient.ps1) gera os dois perfis com nomes distintos e a mesma DLL. Para um participante adicional use o último script com `-LunaSource`, `-StockManaged`, `-ClientZip`, `-HostAddress`, `-PlayerName` e `-Output` próprios. O IP de destino é sempre o de A. Estes pacotes não incluem um universo preexistente, cadastro de frota nem integração com o Homestead Lite.
