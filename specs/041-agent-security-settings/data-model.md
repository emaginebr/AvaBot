# Data Model: Segurança configurável por agente

## Agent (`avabot_agents`) — colunas novas

| Coluna | Tipo | Nulo | Faixa | Padrão (`ChatLimits`) |
|---|---|---|---|---|
| `questions_per_minute` | smallint | sim | 1–60 | `QuestionsPerMinutePerSession` = 10 |
| `questions_per_session` | smallint | sim | 10–1000 | `QuestionsPerSession` = 100 |
| `sessions_per_hour_per_origin` | smallint | sim | 1–500 | `SessionsPerHourPerOrigin` = 20 |
| `connections_per_origin` | smallint | sim | 1–50 | `ConnectionsPerOrigin` = 5 |
| `messages_per_minute_per_contact` | smallint | sim | 1–60 | `MessagesPerMinutePerContact` = 10 |

Nulo = usar o padrão. Sem cópia de dados (todos começam no padrão).

## AgentSecurityChange (`avabot_agent_security_changes`) — nova

| Coluna | Tipo | Observação |
|---|---|---|
| `security_change_id` | bigserial PK | |
| `agent_id` | bigint FK → `avabot_agents` (cascade) | índice `(agent_id, created_at)` |
| `user_id` | bigint | quem alterou (dono) |
| `setting` | varchar(40) | `daily_cap_percent`, `questions_per_minute`, `questions_per_session`, `sessions_per_hour_per_origin`, `connections_per_origin`, `messages_per_minute_per_contact` |
| `old_value` | integer nulo | nulo = estava no padrão |
| `new_value` | integer nulo | nulo = voltou ao padrão |
| `created_at` | timestamp | UTC |

## AgentChatLimits (Application, sem tabela)

Valores efetivos de um agente: para cada configuração, `Value`, `IsDefault`, `DefaultValue`, `Min`, `Max`. Fonte única das faixas, usada pelo validador, pelo serviço, pelo limitador e pelo MCP.
