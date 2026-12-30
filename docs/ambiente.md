# Ambiente e proteção dos arquivos

## Limite entre repositório e jogo

O Git guarda os documentos, procedimentos e, quando autorizado, o código original do projeto. O laboratório de jogo fica em outra pasta. Manter instâncias distintas para o controle com 1.12.5 e para o alvo Retooled. Verificar o caminho real e links antes de escrever. Não usar hardlinks para arquivos mutáveis, compartilhamento de saves ou atalhos que apontem para a campanha habitual.

Só trabalhar com builds ou cópias legítimas do grupo. Cada participante mantém sua instalação. Não enviar o conteúdo proprietário de GameData, assemblies do KSP/Unity, mods, licenças pessoais, caches, saves ou pastas do Steam e CKAN ao GitHub.

## Antes de testar

1. Verificar a instância ativa e a pasta de saves. Usar uma campanha sintética nova com nomes fictícios. Não conectar a Estelaris ao protótipo.
2. Anotar revisão do código e perfil da instância em um [registro de ensaio](modelos/ensaio.md). Distinguir configuração da campanha de ajustes visuais locais.
3. Guardar uma cópia íntegra do estado inicial do laboratório fora do Git. Testar que pode ser reaberta antes de simular quedas.
4. Restaurar apenas a instância descartável após uma falha. Se o destino for duvidoso, preservar os arquivos e esclarecer o caminho.

## Antes de enviar ao GitHub

Use `git status --short`, `git diff --cached --stat` e `git diff --cached`. Inclua caminhos explicitamente. Remova das evidências nomes pessoais, endereços, tokens e dados do Radmin. O arquivo `.gitignore` reduz erros de staging e não protege conteúdo já rastreado. Não publique arquivos protegidos mesmo em repositório privado. Não altere visibilidade nem adicione colaboradores sem pedido.

## Reversão

Para documentação, faça uma correção rastreável ou reverta somente o commit do projeto que originou o problema, preservando mudanças alheias. Para experimentos, mantenha a geração anterior íntegra até o grupo confirmar o novo estado. Nunca use a restauração de um save como forma de reverter uma alteração no Git.
