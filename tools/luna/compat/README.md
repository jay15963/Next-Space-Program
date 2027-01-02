# Pré-integração do Homestead Lite

O inventário lê os metadados PE e calcula SHA-256 nas DLLs de GameData e KSP_x64_Data/Managed. O PowerShell 7.2 ou superior já inclui o leitor necessário. Nenhuma DLL dos jogos é executada. O script devolve um objeto em memória ou JSON na saída padrão com `-AsJson`.

~~~powershell
$lite = Read-Host 'Pasta do jogo Lite'
$sandbox = Read-Host 'Pasta do jogo Sandbox'
$r = ./tools/luna/compat/Get-LiteInventory.ps1 -Lite $lite -Sandbox $sandbox
$r.DuplicateNames | Where-Object BetweenProfiles
$r.ManagedDifferences
$r.ManagedOverlap
$r.DependenciesToReview | Where-Object Kind -eq NameAbsent
$r.CampaignAndRecovery
~~~

`BetweenProfiles` separa nomes comuns aos dois GameData das repetições internas, como variantes do Retooled. O inventário usa o nome de montagem declarado no arquivo. As referências diretas de cada plugin são comparadas por nome e versão com as DLLs do próprio perfil.

`Hooks` lista referências de metadados a métodos selecionados de fundos, ciência, reputação, estratégia, contratos e gravação. Antes de habilitar a carreira, rastrear os caminhos de pagamento de uma recuperação, a conclusão de um contrato e a gravação durante uma volta do FMRS. Confirmar que cada efeito acontece uma vez e que o F9 restaura o mesmo estado para todos.

Uma referência ausente pode pertencer a um adaptador opcional. As versões declaradas não determinam qual DLL o carregador escolhe. O inventário não resolve carregamento dinâmico, configurações do ModuleManager, redirecionamentos do Retooled nem chamadas por reflexão. Evite excluir ou substituir arquivos com base apenas no relatório. A próxima etapa requer uma cópia isolada do jogo.
