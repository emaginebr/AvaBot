# Contrato de UI: MCP por agente

## Menu

- Item novo **MCP** no grupo do agente (ícone de chave), só com agente selecionado; cadeado quando o
  plano não inclui MCP (feature 028).
- O item "Chaves MCP" (Minha conta) sai do menu.

## Página MCP (`/admin/mcp`)

Plano sem MCP: só o `PlanLock` ("O plano Basic não inclui o MCP. Disponível a partir do plano
Business.").

1. **Conectar um assistente**: endereço do servidor (copiar), exemplo de configuração (Claude Code,
   Claude Desktop) com `Authorization: Bearer <token>` e a nota "O token opera só este agente.".
2. **Tokens do agente**: botão "Criar token" (campo Nome); depois de criar, um `Alert` com o valor
   completo, botão "Copiar" e "Este valor não aparece de novo."; tabela Nome, Início, Criado por,
   Criado em, Último uso, Situação, ação "Revogar" (confirmação "Revogar o token X? Assistentes que o
   usam perdem o acesso na hora."). Contador "3 de 10 tokens ativos".
3. **Registro de uso**: tabela Data, Função, Origem ("Token: nome" ou "Chat do painel: pessoa"),
   Resultado (ok / erro com a mensagem), paginada.

## Minha conta

A seção "Chaves MCP" vira um `Alert`: "O MCP agora é por agente. As chaves da conta deixaram de
funcionar: crie um token na página MCP de cada agente." com link para `/admin/mcp`.

## Chat flutuante do painel

- Conecta o WebSocket com `access_token`.
- Durante uma função, mostra uma linha discreta acima da resposta: "Consultando documentos…" /
  "Adicionando documento…" (nome amigável por função; genérico "Executando ação…").
- Pedido de confirmação é texto normal do agente; o usuário responde "sim" na conversa.
- Plano sem MCP: o chat continua igual (só conversa).
