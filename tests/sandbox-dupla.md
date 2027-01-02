# Sandbox da dupla • revisão após a primeira partida

**Revisão jogável em teste** — use a mesma revisão de `dev/roadmap-nsp` nos dois PCs e no servidor. A primeira partida usou `78e8eb8`. A revisão seguinte usa [piloto único e espectadores](ajustes-dupla-01.md). O anfitrião colocou os itens 6 a 9 em espera até que a dupla considere a base jogável. A prioridade é registrar e corrigir falhas dos itens 1 a 5.

## Abrir no Windows

O anfitrião usa a pasta privada `NSP-Dupla-01/Anfitriao` do laboratório. O colega recebe apenas `NSP-Convidado-Ajustes-01.zip` em privado. Extrair o ZIP inteiro fora de qualquer instalação de jogo. A configuração contém o endereço da VPN. Não publique o ZIP, os arquivos da partida ou os registros de rede.

1. Entrar na mesma rede privada do Radmin VPN, só entre pessoas conhecidas. O servidor não exige senha. O endereço é fixado na montagem.
2. Na pasta de cada participante, usar PowerShell 7. O convidado pode preparar a cópia antes da partida com `./Jogar-NSP.ps1 -PrepareOnly`. O abridor procura o KSP na Steam. Se necessário, passar `-Source` com a pasta de uma instalação limpa de KSP 1.12.5 em português do Brasil ou do Retooled 1.13.0.11134.
3. A executa `./Jogar-NSP.ps1` primeiro. O console mantém o servidor aberto. Quando A chegar ao centro espacial, B executa o mesmo comando na pasta dele. Cada um decide sobre o aviso de dados do Luna. O destino salvo é **Next Space Program**. O servidor cria o universo Sandbox na primeira abertura. Não criar uma partida individual.
4. Verificar o relógio, comandos, pausa, saída e retorno em repouso seguindo o [ensaio inicial](dois-pcs.md). Só então testar [EVA](rodada-05.md), separação e acoplagem. F5 e F9 globais continuam indisponíveis. Parar se sumirem naves ou tripulantes, houver duplicação ou as telas divergirem.
5. Desconectar os dois e fechar o jogo. A encerra o servidor com Ctrl+C no console e aguarda a gravação. Conservar a pasta para a próxima partida.

## O que o pacote faz

O [preparador](../tools/luna/lan/New-SandboxGame.ps1) copia o jogo base e aplica o Retooled apenas na cópia. Quando necessário, obtém a ferramenta, o runtime local e o patch por versões e resumos fixados. Usa Squad, Retooled, Harmony e Luna NSP. Não leva o jogo, os DLCs, os saves nem o Homestead para o ZIP. Não usa o CKAN ou o atalho Steam.

O [abridor](../tools/luna/lan/Jogar-NSP.ps1) usa o perfil privado `Partida.json` ao lado de `Get-RadminProfile.ps1`. O perfil contém Player, Revision e Profile. O anfitrião inclui também HostFiles com os resumos das três DLLs de servidor. O modo `-Check` confere a instalação preparada e o adaptador. O modo `-Menu` omite a conexão automática do cliente. Na abertura normal o destino da VPN aparece na linha de comando do jogo e pode aparecer nos logs.

## Evidência e limite

O anfitrião criou uma instalação isolada a partir do KSP da Steam, aplicou o patch local verificado e iniciou o servidor com o plugin de relógio e o KSP nessa instalação. O Luna reconheceu o destino configurado e o KSP chegou ao menu. O aviso de resolução de `LmpClient.XmlSerializers` já observado em [P1](p1-retooled.md) reapareceu. O consentimento do Luna cabe a cada pessoa. O ensaio do ZIP verificou a extração, os arquivos de perfil do convidado em uma cópia parcial para teste e a recusa do perfil B no adaptador de A. A primeira partida aconteceu nos dois PCs. Para repetir, conservar o primeiro Sandbox separado e usar a mesma revisão nova nas duas máquinas. Ver o [roteiro da dupla](../docs/roadmap.md).
