# Next Space Program

Projeto público de multiplayer para uma campanha privada de carreira para 3 a 5 amigos no **Homestead Lite**. Uma pessoa hospeda e joga pelo Radmin VPN. O grupo divide naves e infraestrutura, com caixa, ciência e tecnologia por agência.

**Versão padrão da dupla • Sandbox v0.1.2 • revisão `f69431d`**

Para jogar, use o [abridor estável](tools/luna/lan/Play-Stable.ps1) com a cópia privada da 0.1.2. O código das próximas fases fica na branch `dev/fases-7-9`. O marco identifica a versão escolhida pela dupla para jogar. A comparação em voo dos últimos ajustes ainda está pendente.

O VAB e o SPH oferecem [edição individual ou compartilhada](tests/editor-compartilhado.md). O plano de manobras acompanha a nave. O relógio está disponível aos dois jogadores, inclusive ao espectador. A [validação da nova versão em dois PCs](tests/dupla-012.md) segue pendente.

[Guia da dupla](tests/sandbox-dupla.md) · [F5 e F9 globais](tests/rodada-06.md) · [Resultados do QA](tests/qa/rodada-01.md)

O marco 0.1.0 reuniu desenvolvimento e QA na `main`. Usem o mesmo cliente nos dois PCs e o abridor desta versão no anfitrião. O alvo é o KSP Retooled 1.13.0.11134 com Luna NSP e Harmony. Cada nave tem um piloto e pode ter espectadores. A integração do Homestead Lite permanece para outra fase.

A dupla já voou, acoplou e separou naves no Radmin. A [revisão após o primeiro voo](tests/ajustes-dupla-01.md) muda o controle, os efeitos dos propulsores e a posição das réplicas. O item 6 chegou ao Sandbox. Os itens 7 a 9 seguem em desenvolvimento separado.

**[Onde está o código e como o NSP modifica o Luna](docs/codigo-luna.md)**

O [item 5](tests/rodada-05.md) permite sair em EVA, embarcar em outra nave e transferir tripulantes entre cabines acopladas. Os testes passaram com mensagens em memória e eventos simulados. Ainda falta conferir o resultado nas duas telas durante um voo.

O [item 4](tests/rodada-04.md) prepara o primeiro ensaio pelo Radmin VPN. Consulte o [guia para montar e comparar os dois PCs](tools/luna/lan/README.md). Falta repetir o voo com os ajustes nos dois PCs. A [proteção contra duplicação durante a separação](tests/t04-queda-separacao.md) passou nos testes em memória dos dois perfis.

O [item 3](tests/rodada-03.md) generalizou a acoplagem no laboratório. Para testar essa revisão com PowerShell 7, execute `pwsh -NoProfile -File tools/luna/Test-DockingBase.ps1` na raiz do projeto. Confira o [roteiro da dupla](docs/roadmap.md), o [estado do projeto](STATUS.md) e o [prompt de QA](docs/prompt-qa.txt).

O [primeiro ensaio](tests/p1-retooled.md) demonstrou conexão, lançamento e reconexão com três instâncias locais. As divergências do [primeiro teste de acoplagem](tests/p1-acoplagem.md) deixaram de aparecer no [cenário de seis peças](tests/p1-recuperacao.md). O servidor experimental recuperou esse conjunto após uma interrupção deliberada. O [cliente experimental](tools/luna/README.md) permite investigar o Retooled 1.13.0.11134. A campanha multiplayer completa ainda está em desenvolvimento. A base escolhida é o [LunaMultiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer). A [compatibilidade com a Lite](docs/compatibilidade.md) ainda precisa ser testada. A partida de uso diário fica fora do projeto.

## Comece aqui

| Se você quer… | Abra |
|---|---|
| Entender como vamos jogar | [As 42 decisões atualizadas](specs/01-regras.md) |
| Retomar uma tarefa com IA | [Regras de ouro](AGENTS.md) e [estado do projeto](STATUS.md) |
| Entender a simulação e as falhas possíveis | [Proposta técnica](specs/02-simulacao.md) |
| Planejar testes reproduzíveis | [Cenários de aceitação](tests/aceitacao.md) e [roteiro em dois PCs](tests/dois-pcs.md) |
| Consultar a base e os mods | [Compatibilidade](docs/compatibilidade.md) |
| Saber o que vem depois | [Plano por etapas](docs/plano.md) e [decisões em aberto](docs/decisoes.md) |
| Trabalhar com agentes | [Fluxo e skills](docs/agentes.md) |

## O voo que importa

Duas pessoas lançam juntas. Na separação, uma pousa o booster e a outra leva a carga à estação. Um alarme reduz a aceleração para ambas. Depois da acoplagem, o host usa F9. Os dois devem encontrar o mesmo universo de antes do lançamento, sem carga duplicada, pagamento indevido ou tripulação perdida.

## Verificar a documentação

Com Node.js 20 ou mais recente, execute na raiz do repositório

```powershell
node tools/check-docs.mjs
```

O comando verifica numeração, referências a cenários, links internos e presença das skills. A validação documental não mede a física nem a conexão entre computadores.

## Conteúdo privado

Mantenha o jogo, saves, configurações pessoais, endereços de rede e arquivos de mods fora do controle de versão. [Política de arquivos e reversão](docs/ambiente.md).
