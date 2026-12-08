# Data Model: MCP por agente

Migração `AgentScopedMcp`.

## `avabot_agent_mcp_tokens` (nova)

| Coluna | Tipo | Regra |
|---|---|---|
| `agent_mcp_token_id` | bigint PK identity | |
| `agent_id` | bigint NOT NULL | FK `fk_agent_mcp_token_agent` → `avabot_agents` (ClientSetNull) |
| `name` | varchar(100) NOT NULL | 1–100 caracteres |
| `token_hash` | varchar(64) NOT NULL | SHA-256 hex; índice único `ix_agent_mcp_tokens_hash` |
| `token_prefix` | varchar(8) NOT NULL | início do valor depois de `avabot_agt_`, para exibição |
| `created_by_user_id` | bigint NULL | FK `fk_agent_mcp_token_user` → `avabot_users` (ClientSetNull) |
| `status` | int NOT NULL default 1 | 1 ativo, 0 revogado |
| `created_at` | timestamp without time zone NOT NULL | |
| `last_used_at` | timestamp without time zone NULL | atualizado no máximo 1×/min por token |
| `revoked_at` | timestamp without time zone NULL | |

Índice `ix_agent_mcp_tokens_agent_status (agent_id, status)`. Máximo de 10 ativos por agente (regra do
service). Revogar: `status = 0`, `revoked_at = now`.

## `avabot_agent_function_logs` (nova)

| Coluna | Tipo | Regra |
|---|---|---|
| `agent_function_log_id` | bigint PK identity | |
| `agent_id` | bigint NOT NULL | FK `fk_agent_function_log_agent` (ClientSetNull) |
| `function_name` | varchar(80) NOT NULL | ex.: `adicionar_documento` |
| `source` | int NOT NULL | 1 token, 2 chat do painel |
| `agent_mcp_token_id` | bigint NULL | FK `fk_agent_function_log_token` (ClientSetNull) |
| `user_id` | bigint NULL | FK `fk_agent_function_log_user` (ClientSetNull); pessoa do chat do painel |
| `success` | boolean NOT NULL | |
| `error_message` | varchar(500) NULL | mensagem já tratada (nunca segredo) |
| `created_at` | timestamp without time zone NOT NULL | |

Índice `ix_agent_function_logs_agent_created (agent_id, created_at)`. Limpeza: registros com mais de 90
dias.

## `avabot_chat_sessions` (alterada)

| Coluna | Tipo | Regra |
|---|---|---|
| `panel_user_id` | bigint NULL | FK `fk_chat_session_panel_user` → `avabot_users` (ClientSetNull); só em sessões do canal painel |

## `avabot_mcp_access_keys` (removida)

Chaves por conta deixam de existir (Q3 = A). A tabela é removida; o `Down` a recria vazia.

## Enums (DTO)

- `AgentFunctionSource`: `Token = 1`, `Panel = 2`.

## Estados

Token: `ativo` → (revogar) → `revogado` (definitivo). Plano sem MCP não muda o estado: a chamada é
recusada e volta a funcionar quando o plano inclui MCP.

Confirmação pendente (memória, não persistida): `pendente(função, argumentos, rodada N)` → executada
na rodada N+1 se a mesma função e argumentos forem chamados; descartada em qualquer outro caso.
