# Data Model: Proteção das conversas contra abuso

Uma migração, `ChatAbuseProtection` (entrega B). A entrega A (US1) não muda o banco.

## `avabot_agents` (existente) — coluna nova

| Coluna | Tipo | Regra |
|---|---|---|
| `daily_public_cap_percent` | `smallint null` | 1–100. `null` = padrão (10). Teto em tokens = `MonthlyTokens do plano × percent / 100`. |
| `whatsapp_webhook_secret` | `varchar(64) null` | Segredo do webhook do WhatsApp (base64url de 32 bytes). Criado ao registrar o webhook. Nunca sai em DTO nem no MCP. |

## `avabot_chat_sessions` (existente) — colunas novas

| Coluna | Tipo | Regra |
|---|---|---|
| `client_ip` | `varchar(45) null` | Origem real (R5). Só em sessões públicas do site. |
| `user_agent` | `varchar(300) null` | Cortado em 300. |
| `origin_site` | `varchar(200) null` | Cabeçalho `Origin` (ou `Referer`) da criação da sessão. Informativo, não é usado para bloquear. |

Visíveis só no banco (operação). Não entram em `ChatSessionInfo`.

## `avabot_agent_daily_usage` (nova)

Consumo público do dia e controle dos e-mails ao dono.

| Coluna | Tipo | Regra |
|---|---|---|
| `agent_id` | `bigint` FK → `avabot_agents` (cascade) | PK composta |
| `day` | `date` | PK composta. Data de Brasília (America/Sao_Paulo). |
| `public_tokens` | `bigint not null default 0` | Somado a cada rodada dos canais Web, Widget, Telegram e WhatsApp, em qualquer modo de IA. |
| `low_balance_notified_at` | `timestamptz null` | E-mail "saldo abaixo de 10%" enviado no dia. |
| `exhausted_notified_at` | `timestamptz null` | E-mail "saldo esgotado" enviado no dia. |
| `daily_cap_notified_at` | `timestamptz null` | E-mail "teto diário atingido" enviado no dia. |

Regras:
- Upsert atômico: `INSERT ... ON CONFLICT (agent_id, day) DO UPDATE SET public_tokens = public_tokens + @n`.
- E-mail só sai quando `UPDATE ... SET x_notified_at = now() WHERE agent_id=@a AND day=@d AND x_notified_at IS NULL` afeta 1 linha.
- Limpeza: linhas com mais de 90 dias podem ser apagadas pela conciliação existente (opcional, sem impacto funcional).

## `avabot_chat_blocks` (nova)

| Coluna | Tipo | Regra |
|---|---|---|
| `agent_id` | `bigint` FK (cascade) | PK composta |
| `day` | `date` | PK composta (Brasília) |
| `channel` | `smallint` | PK composta. `AiUsageChannel` (Web, Widget, Telegram, Whatsapp, Panel). |
| `reason` | `varchar(30)` | PK composta. `rate`, `session_total`, `size`, `daily_cap`, `balance`, `sessions_per_origin`, `connections`. |
| `blocked_count` | `integer not null default 0` | Upsert `+1`. |

Bloqueios sem agente identificado (ex.: conexões recusadas antes de resolver o slug) não são contados.

## Enum novo: `ChatRefusalReason` (Domain)

`Rate`, `SessionTotal`, `Size`, `DailyCap`, `Balance`, `SessionsPerOrigin`, `Connections`, mapeados
para os textos da coluna `reason`.

## Configuração: `ChatLimitsSettings` (`appsettings.json`, seção `ChatLimits`)

| Chave | Padrão |
|---|---|
| `QuestionsPerMinutePerSession` | 10 |
| `QuestionsPerSession` | 100 |
| `SessionsPerHourPerOrigin` | 20 |
| `MessagesPerMinutePerContact` (Telegram/WhatsApp) | 10 |
| `ConnectionsPerOrigin` | 5 |
| `MaxQuestionChars` | 2000 |
| `MaxFrameBytes` | 16384 |
| `DefaultDailyCapPercent` | 10 |

## Transições

- **Canal público de um agente no dia**: `aberto` → (`public_tokens ≥ teto`) → `fechado até 00:00 de Brasília`.
  Mudar o percentual reavalia na hora (o teto novo vale para a próxima pergunta).
- **Sessão pública**: `ativa` → (`EndedAt` preenchido) → `encerrada` (recusa conexão e mensagens).
  Atingir 100 perguntas não encerra a sessão; só recusa novas perguntas.
