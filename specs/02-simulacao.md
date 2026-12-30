# Desenho técnico proposto

Esta é uma hipótese de trabalho. Os nomes de mensagens e estruturas são ilustrativos. Escolher como implementar somente depois de inspecionar o LunaMultiplayer. [Regras acordadas](01-regras.md) têm precedência.

## Responsabilidades e identidade

| Componente | Responsabilidade proposta | Falha a evitar |
|---|---|---|
| Launcher | Comparar versões e perfil de configuração antes da entrada. Explicar a primeira divergência. | Conectar com peças, escala ou patches incompatíveis |
| Sessão no host | Ordenar eventos, tempo, pausa, instantâneos e efeitos persistentes | Contabilizar duas vezes o mesmo intervalo |
| Simulação física | Ter um único cálculo de referência por conjunto de naves em contato | Dois computadores decidirem a mesma colisão de formas diferentes |
| Cliente | Capturar comandos e reproduzir a visão compartilhada, preservando câmera e menus locais | Um espectador alterar a nave |
| Integrações | Ler e aplicar estados de contratos, agências, Kerbalism, Homestead e FMRS em pontos verificados | Supor que restaurar só as posições recupera a campanha |

Carregar identificadores distintos de sessão, geração após restauração, jogador, agência, evento, veículo e peças. Uma agência não representa automaticamente quem pilota. A composição física pode mudar de identidade ao acoplar. Manter a linhagem das peças para reconciliar mensagens antigas.

## Uma atualização da simulação

1. Validar geração e sequência da entrada. Reter a contribuição de cada jogador por tecla e por veículo até soltura, desconexão ou troca de foco. Comparar o efeito combinado com o teclado de referência de T03. Se dois jogadores seguram a mesma tecla, um soltar não libera o outro.
2. Aplicar a taxa global respeitando o primeiro evento de redução anunciado. Programar alarmes no host antes de avançar. Sob pausa, bloquear qualquer avanço de tempo, física e processamento em segundo plano. Ver D02 para comandos concorrentes do relógio.
3. Calcular contato numa única referência. Para acoplagem, capturar os dois conjuntos, confirmar a nova composição e invalidar atualizações de posição dos conjuntos antigos. A separação produz duas referências independentes. Evitar recriar naves ao receber confirmações repetidas.
4. Registrar eventos persistentes por identificador estável e geração. Se uma entrega ou conclusão já tiver sido aplicada, devolver o resultado anterior. Uma transferência debita e credita em conjunto ou falha inteira.
5. Publicar estado confirmado. Em caso de divergência, suspender a interação em risco e comparar com o estado canônico antes de aceitar nova gravação.

## Operações sensíveis

**Contrato** — Registrar separadamente o jogador que aceitou, quem completou cada ação e quem realizou a conclusão. Para um evento final atribuível, creditar somente a agência do executor. Não assumir que o dono da nave, o host ou o último pacote é o executor. Tratar D01 antes de implementar conclusão por temporizador ou múltiplos autores.

**Fabricação** — Verificar a agência solicitante, tecnologias de todas as peças, materiais e requisitos industriais no momento da encomenda. Recusar antes de reservar estoque ou cobrar. Acesso à nave existente usa caminho separado. Testar tanto o editor quanto o estaleiro.

**Restaurar** — Validar integridade e conjunto de módulos do F5 antes de substituir o estado atual. Suspender novas ações, carregar o mesmo ponto em todos, trocar a geração da sessão, descartar comandos antigos e obter confirmação de cada participante. Em caso de falha, manter o último ponto íntegro e não liberar clientes em gerações diferentes.

**FMRS** — Tratar iniciar recuperação e aceitar um segundo jogador como operações mutuamente exclusivas no host. Se a recuperação iniciar primeiro, recusar a entrada com mensagem. Se a entrada concluir primeiro, impedir o retorno do FMRS. Ainda é preciso verificar como identificar o início e o fim reais do ciclo em cada versão.

**Desconexão** — Saída voluntária preserva o andamento. Em perda inesperada de convidado, pausar, limpar entradas mantidas por ele e exibir recuperação. Retomar só uma vez mesmo que duas pessoas pressionem o botão. Sem host acessível, os demais clientes não podem confirmar um estado global sozinhos.

## Evidência mínima para um erro

Usar dados sintéticos. No relatório, incluir geração, sequência, data universal, taxa, tipo de evento, IDs pseudônimos, valores antes/depois e lado que observou o erro. Logs brutos e endereços de rede ficam fora do Git. [Cenários de aceitação](../tests/aceitacao.md).
