# Carreira no host

Protótipo do servidor e do painel de agências para [T06 e T07](../../../tests/aceitacao.md). O perfil Sandbox continua sem economia. A execução local usa PowerShell 7, Roslyn e o runtime .NET 6.0. Cada rodada cria um diretório descartável dentro da pasta temporária ou de `-Output`.

~~~powershell
./tools/luna/career/Test-Career.ps1 -Dotnet 'D:\NSP-Lab\kit\runtime\dotnet.exe'
~~~

## Transporte e painel

O servidor experimental só ativa a economia se encontrar uma imagem da carreira em `Universe/NSP-Career.bin`. Um universo novo de Sandbox segue sem saldos. O [teste com o plugin](../lan/Test-GlobalSession.ps1) cria duas agências em uma cópia descartável antes de iniciar o relógio. A agência A começa com 500 fundos e 50 de ciência e a B começa zerada. Esses valores servem apenas ao teste.

O primeiro vínculo ao relógio envia o saldo da agência ao jogador. O painel fica no KSC e pede o identificador da agência de destino, os valores e uma confirmação. Um novo clique após perder a resposta repete o mesmo pedido. O servidor identifica a origem pelo nome associado à conexão autenticada no Luna da dupla. A geração muda após F9 e a revisão avança a cada operação. Um pedido repetido pode receber o saldo atual sem novo débito. Mesmo durante um pedido pendente, F5 e F9 têm prioridade e o host pode responder ocupado.

## Regras implementadas e pendências

- O host cria uma carreira nova com `Create` ou reabre o arquivo existente com `Open`. Um arquivo ausente ou inválido ao reabrir exige intervenção. Nunca inicialize um saldo substituto por conta própria.
- O host associa a sessão autenticada a um integrante e constrói cada evento com um identificador estável. As retransmissões precisam usar o mesmo identificador e conteúdo. Resultados confirmados voltam com o recibo original e a indicação de repetição. Uma recusa permite nova tentativa depois que os requisitos forem cumpridos.
- A transferência debita e credita as duas moedas numa confirmação. Pesquisa só afeta a agência do pesquisador. O protótipo usa valores decimais não negativos até 10¹⁵ com até seis casas. O adaptador futuro ainda precisa definir o tratamento das frações do KSP.
- Para produzir no KSC ou em qualquer estaleiro, o host deve fornecer o identificador único da encomenda, o custo, as tecnologias de **todas** as peças e a disponibilidade real de materiais e capacidade industrial. O registro autoriza e cobra a encomenda. Ainda falta coordenar a reserva de estoque e a criação da nave. Pilotar e acoplar uma nave pronta continuam fora desse caminho.
- O aceite registra a recompensa sem pagá-la. Cada contribuição tem evento próprio. A conclusão exige um único executor identificado pelo host e paga apenas à agência dele. As aprovações de uma estratégia precisam cobrir os integrantes da agência. Essas aprovações, os preços, as recompensas e a autoria jamais devem vir diretamente de um pacote do cliente.
- Pendem as [decisões D01](../../../docs/decisoes.md) e os adaptadores de eventos da Lite, Strategia e KSP. A associação por nome no ambiente entre amigos ainda depende da identidade que o Luna aceitou na entrada. Conclusões automáticas ou simultâneas sem executor inequívoco ficam sem crédito até decisão do grupo.

## Persistência e restauração

Um único host grava `Universe/NSP-Career.bin`. O arquivo reúne a configuração inicial e o histórico confirmado. A cada operação, o host verifica a imagem anterior e escreve uma cópia temporária completa antes de substituí-la. A soma de verificação detecta corrupção acidental. Uma falha de gravação deve interromper o fluxo de eventos até a reconciliação. O protótipo impede duas instâncias na mesma pasta dentro do processo. O custo por confirmação cresce com o histórico e ainda exige avaliação antes de campanhas longas.

Há dois níveis de teste. A suíte local simula uma restauração em disco e executa o painel com a interface do KSP simulada. O teste de sessão usa F5, F9 e a troca de processo do plugin compilado. O host suspende transferências durante a recuperação do FMRS, a pausa, a janela de gravação e o retorno dos participantes. Antes de marcar uma restauração, verifica a modalidade e a identidade da campanha no save. No reinício, abre o arquivo restaurado com geração nova.

A economia é experimental e separada dos saldos internos do KSP. Nenhum contrato do jogo foi pago e nenhum avião ou foguete real foi cobrado nestes testes.
