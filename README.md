# Next Space Program

Projeto público de multiplayer para uma campanha privada de carreira para 3 a 5 amigos no **Homestead Lite**. Uma pessoa hospeda e joga pelo Radmin VPN. O grupo divide naves e infraestrutura, com caixa, ciência e tecnologia por agência.

**P2 • tempo e pilotagem compartilhada em laboratório, com protótipos de P3**

Comece pelo [roteiro da dupla](docs/roadmap.md) e pelo [estado do projeto](STATUS.md). Os [itens 1 e 2](tests/rodada-01-02.md) foram verificados sem abrir o jogo. A próxima entrega é generalizar a acoplagem. Para começar a revisão independente, use o [prompt de QA](docs/prompt-qa.txt).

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
