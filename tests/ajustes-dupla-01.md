# Revisão do primeiro voo em dois PCs

**Escopo** — T01, T03, T04 e T05. Sandbox privado com Retooled 1.13.0.11134, Harmony e Luna NSP. Os dois PCs precisam de clientes correspondentes ao servidor. O teste usa os efeitos originais do KSP. Não há Waterfall instalado neste perfil.

## O que aconteceu

Os relatos da dupla e o registro local do anfitrião permitem ordenar os acontecimentos. Falta medir a imagem dos dois PCs.

| Horário local | Observação |
| --- | --- |
| 21h38min18s | Uma separação anterior gerou um aviso de estado de porta. Cinco segundos depois, duas confirmações adicionais de porta expiraram. |
| 21h40min45s | O anfitrião recebeu o contato da outra nave, mudou de foco e confirmou o conjunto de 42 peças. |
| 21h41min30s | Na soltura seguinte, o espectador recarregou a nave e recebeu duas composições com 21 peças cada. |
| 21h41min34s | Cerca de 3,86 s depois, houve troca de foco e aquisição de controle. A proximidade com o recuo relatado é uma pista. O registro não mede a distância do salto. |

No cliente que recebe o acoplamento, o Luna aplica o contato confirmado com `DockToVessel`. A troca de foco pode encurtar a aproximação visível. O NSP não altera a força dos ímãs. Não repetir a captura nem criar um segundo impulso para alongar a animação. Investigar separadamente o aviso das portas da primeira separação se reaparecer.

## Alterações e evidência local

- R09 a R11. Uma pessoa pilota cada nave. As outras podem assistir e usar a câmera. O servidor filtra eventos de espectadores antes da gravação e do repasse, inclusive mensagens atrasadas de carenagem e de tanques retirados. Os testes de entradas verificam a troca de foco, menus e EVA.
- O perfil do voo continha o Poodle e blocos RV-105. A réplica usa potência do motor e intensidade de cada bocal de RCS em 1×. A amostragem guarda pulsos entre envios de 100 ms. O corte explícito e a expiração de 300 ms impedem que o RCS fique ligado por falta de atualização. Sem aplicar forças ou gastar combustível no observador. Testes com módulos simulados incluem perda, pausa e troca de piloto.
- Em órbita, corrigir a ordem dos eixos ao adiar uma atualização, usar a rotação recebida para posicionar a nave pelo centro de massa e recusar pacotes pendentes quando o piloto já assumiu. A suíte orbital passou em 87 verificações. Os 17 cenários de acoplagem passaram sem iniciar o KSP.
- A inscrição dos eventos de tripulação usa um objeto válido no KSP e a consulta de locais de lançamento tolera locais ausentes. Revalidar a inicialização sem DLC e o embarque em jogo.
- Os testes executados aqui usam compilações locais, mensagens simuladas e o leitor do servidor. Nem a suavidade da imagem nem a latência real ficam demonstradas por esses testes.

## Repetição em dois PCs

1. Preparar um [Sandbox separado](sandbox-dupla.md). Encerrar o servidor anterior após a saída dos dois jogadores. Conferir revisão e perfil idênticos na abertura.
2. Com A pilotando e B em **Assistir**, testar [T03](aceitacao.md). Em 1×, alternar motor desligado, meia potência, potência total e corte. Com SAS desligado, ligar o RCS em repouso e dar pulsos curtos de translação nos dois sentidos. Comparar a chama, cada bocal, o nível dos tanques e a câmera em ambos os PCs.
3. Aproximar as portas devagar e filmar desde antes do contato. Anotar a distância no início da atração, a troca de foco, a composição e qualquer deslocamento. Separar e aguardar dez segundos antes de trocar de nave. Repetir assumindo a outra nave ao terceiro segundo. Comparar as trajetórias em relação à outra nave e à câmera.
4. Liberar a nave e inverter os papéis. Registrar o horário e o piloto de cada ocorrência. Se o erro vier acompanhado de peças duplicadas ou perdidas, parar o ensaio e conservar os dois registros privados. Não publicar endereços, saves ou logs brutos.
