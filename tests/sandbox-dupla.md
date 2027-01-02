# Sandbox da dupla • v0.1.0

A primeira versão jogável reúne os itens 1 a 6 e as correções de QA na `main`. Começar um universo separado para a minicampanha. Preservar as pastas anteriores para consulta. Não misturar versões de cliente e servidor.

## Abrir

1. A usa `NSP-Sandbox-0.1.0/Anfitriao`. B extrai o pacote privado `NSP-Convidado-0.1.0.zip` em uma pasta local nova. O pacote contém o endereço privado do anfitrião. Não enviar o servidor, o jogo, endereços ou logs ao GitHub.
2. B pode executar `./Jogar-NSP.ps1 -PrepareOnly` pelo PowerShell 7 nessa pasta. O [preparador](../tools/luna/lan/New-SandboxGame.ps1) usa o KSP da Steam. Se necessário, passar `-Source` com o KSP limpo 1.12.5 em português ou o Retooled 1.13.0.11134. O pacote usa Luna NSP e Harmony sem expansões nem Homestead.
3. Encerrar o Sandbox anterior após a saída dos jogadores. Entrar na mesma rede Radmin privada, só com conhecidos. A executa `./Jogar-NSP.ps1` na pasta nova, deixa o console aberto e espera o centro espacial. B abre o mesmo script de sua pasta sem parâmetros. Cada pessoa decide sobre o aviso de dados do Luna. Se necessário, escolher **Next Space Program** na lista do Luna.
4. Conferir revisão e perfil nos dois PCs. O [abridor](../tools/luna/lan/Jogar-NSP.ps1) valida as DLLs e o destino. O console do anfitrião cuida do reinício pelo F9. Para encerrar, desconectar os dois, fechar o KSP e usar Ctrl+C no console do servidor. Conservar a pasta para continuar a mesma partida.

## Minicampanha sugerida

| Etapa | Ensaio |
| --- | --- |
| Centro espacial | Fazer um [F5 e F9 de prova](rodada-06.md) antes do primeiro lançamento. Conferir o retorno ao mesmo horário. |
| Construção | Ambos no VAB, ambos no SPH e depois um em cada. Salvar e reabrir veículos distintos. Combinar quem usa cada pista ou plataforma. |
| Lançamento | A pilota e B usa **Assistir**. Comparar chama, RCS, relógio e combustível. Inverter os papéis após liberar a nave. |
| Órbita | Salvar a 1×, anotar peças, tanques, tripulação e órbita. Fazer [acoplagem e separação](ajustes-dupla-01.md), testar a troca de nave após 3 e 10 segundos. |
| Retorno | Fazer [EVA e transferência](rodada-05.md), ativar F9 e conferir as duas naves pelo rastreamento. Se houver perda ou duplicação, interromper e preservar as cópias privadas. |

## Construção simultânea

O código atual permite que cada PC edite seu próprio projeto no mesmo edifício ou em edifícios diferentes. O [teste T08](aceitacao.md) continua pendente em dois PCs. O Luna oferece troca de cópias pela biblioteca. Usar nomes distintos e evitar baixar um projeto com o nome de um arquivo local. A edição em conjunto da mesma nave exigiria sincronizar encaixes, peças, simetria e desfazer/refazer. A proteção de saída do Luna não reserva uma pista ou plataforma. Prefiram locais diferentes ou aguardem a liberação do mesmo local.

Para montar outro par a partir do código, consulte o [guia Radmin](../tools/luna/lan/README.md).
