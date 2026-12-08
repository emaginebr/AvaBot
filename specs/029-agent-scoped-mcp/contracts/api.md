# Contrato da API: MCP por agente

Envelope `Result` (`sucesso`, `mensagem`, `erros`, `dados`), JSON camelCase, JWT. Membros do agente,
salvo indicação. Plano sem MCP → 403 `plan_feature_unavailable` (feature 028).

## `GET /agents/{id}/mcp-tokens`

```json
{ "sucesso": true, "dados": { "tokens": [
  { "agentMcpTokenId": 7, "name": "Claude do Rodrigo", "tokenPrefix": "Xk3fP0aQ", "createdBy": "Rodrigo",
    "createdAt": "2026-12-07T13:00:00Z", "lastUsedAt": null, "status": "active", "revokedAt": null }
], "activeCount": 1, "maxActive": 10 } }
```

Ativos primeiro, depois revogados (até 50).

## `POST /agents/{id}/mcp-tokens`

`{ "name": "Claude do Rodrigo" }`

- nome vazio ou > 100 → 400 "Informe um nome de até 100 caracteres.".
- 10 ativos → 400 "Limite de 10 tokens ativos por agente.".
- 201 com o item da lista **mais** `token` (valor completo, só nesta resposta) e `serverUrl`.

## `DELETE /agents/{id}/mcp-tokens/{tokenId}`

Revoga. 200 com o item atualizado; token de outro agente → 404 "Token não encontrado.". Revogar um já
revogado → 200 sem mudança.

## `GET /agents/{id}/mcp-logs?page=1&pageSize=20`

```json
{ "sucesso": true, "dados": { "items": [
  { "functionName": "adicionar_documento", "source": "panel", "author": "Rodrigo", "success": true,
    "errorMessage": null, "createdAt": "2026-12-07T13:05:00Z" }
], "page": 1, "pageSize": 20, "total": 1 } }
```

`source`: `token` (author = nome do token) | `panel` (author = nome da pessoa). Últimos 90 dias.

## Removidos

`GET/POST/DELETE /mcp-access-keys` (chaves por conta) deixam de existir.

## `POST /sessions` (canal painel, alterado)

Sem mudança no corpo; a sessão passa a guardar `panel_user_id`.

## WebSocket `/ws/chat/{slug}?sessionId=...&channel=panel&access_token=<JWT>` (alterado)

- Sessão com `panel_user_id`: exige `access_token` válido cujo `sub` = `panel_user_id`; senão 401 antes
  do upgrade.
- Mensagens novas do servidor durante a resposta, para o chat mostrar o que o agente está fazendo:
  `{ "type": "function", "name": "adicionar_documento", "status": "running" | "done" | "error" }`.

## MCP (`/mcp`)

### Autenticação

`Authorization: Bearer avabot_agt_...`.

- Valor com o prefixo antigo `avabot_mcp_` → 401 "Esta chave não vale mais: o MCP agora é por agente.
  Crie um token na área MCP do agente.".
- Inválido ou revogado → 401 "Token inválido ou revogado.".
- Agente com plano sem MCP → erro das ferramentas com a mensagem padrão do plano (a listagem de
  ferramentas continua respondendo, para o cliente conectar e mostrar a mensagem).

### Ferramentas

Todas as atuais, com o mesmo nome, **sem** o parâmetro `agentId`, exceto:

| Ferramenta | Mudança |
|---|---|
| `listar_agentes` | removida |
| `criar_agente` | removida |
| `definir_agente_ativo` | removida do token (só no painel ou no chat do painel, pelo dono) |
| `quem_sou_eu` | devolve `{ agente: { id, nome, slug, plano, recursos }, token: { nome } }` |

Funções irreversíveis ganham `destructiveHint: true`: `remover_documento`, `remover_contato_whatsapp`,
`rejeitar_solicitacao_whatsapp`, `desvincular_dataset_powerbi`.

As instruções do servidor (`McpServerInstructions`) passam a dizer que o token opera um único agente.

## Chat do painel (funções do agente)

- Disponíveis quando a sessão é do painel (R5), o usuário é membro e o plano inclui MCP.
- Mesmas funções do token, exceto `testar_agente`; `definir_agente_ativo` incluída, executada só se a
  pessoa for o dono (senão a função devolve "Só o dono do agente pode fazer isso.").
- Irreversíveis: primeira chamada devolve `{ "requiresConfirmation": true, "summary": "..." }`; executa
  só na mensagem seguinte do usuário com a mesma função e argumentos (research R6).
