# Data Model: Modelos de IA, cota mensal e chat no painel (027)

Uma migração EF: `AddAiModelsAndTokenQuota`.

## `avabot_agents` (alterada)

| Coluna | Tipo | Nulo | Mudança |
|---|---|---|---|
| `ai_mode` | `integer` | não | **nova**. `AiMode`: 1 AvaBot, 2 Próprio. Padrão 1 |
| `ai_provider` | `integer` | sim | **nova**. `AiProvider`: 1 OpenAI, 2 Qwen, 3 Claude. Só no modo Próprio |
| `ai_api_format` | `integer` | sim | **nova**. `AiApiFormat`: 1 OpenAI-compatible, 2 Anthropic-compatible. Só no Qwen |
| `ai_base_url` | `varchar(300)` | sim | **nova**. URL do Qwen; nula = URL padrão do formato |
| `ai_api_key_encrypted` | `text` | sim | **renomeada** de `openai_api_key_encrypted`. Cifrada com `ISecretProtector` |
| `chat_model` | `varchar` | não | mantida; vale só no modo Próprio |
| `system_prompt` | `text` | não | mantida; agente novo recebe o prompt padrão |

**Carga da migração**: `ai_mode = 2` e `ai_provider = 1` onde `openai_api_key_encrypted` não é
nula; `ai_mode = 1` nos demais.

**Regras**
- Modo Próprio exige provedor, modelo e chave. Qwen exige também o formato. A URL é opcional e,
  quando informada, precisa ser `https://` absoluta.
- A troca de provedor sem chave nova **apaga** a chave salva, para que uma chave de um provedor
  nunca seja enviada a outro.
- O prompt de sistema não pode ser vazio e tem no máximo 20.000 caracteres.

## `avabot_agent_token_balances` (nova)

Saldo de um agente num mês.

| Coluna | Tipo | Nulo | Descrição |
|---|---|---|---|
| `agent_id` | `bigint` | não | PK (1/2). FK `avabot_fk_agents_token_balances` (Cascade) |
| `period_start` | `date` | não | PK (2/2). Dia 1 do mês, em Brasília |
| `quota_tokens` | `bigint` | não | cota do mês, copiada da configuração ao criar a linha |
| `used_tokens` | `bigint` | não | tokens debitados (entrada + saída); padrão 0; pode passar da cota (FR-019) |
| `blocked_messages` | `integer` | não | mensagens recusadas por falta de saldo; padrão 0 |
| `updated_at` | `timestamp without time zone` | não | última alteração (UTC) |

- Saldo = `quota_tokens − used_tokens`. Esgotado quando `used_tokens >= quota_tokens`.
- A linha do mês é criada sob demanda (`ON CONFLICT DO NOTHING`), sem job de renovação.
- Débito e bloqueio usam `UPDATE` incremental atômico.

## `avabot_chat_sessions` (alterada)

| Coluna | Tipo | Nulo | Mudança |
|---|---|---|---|
| `channel` | `integer` | sim | **nova**. `AiUsageChannel` de origem (Web, Widget, Telegram, Whatsapp, Panel); nula nas sessões antigas |

## `avabot_ai_usage` (feature 026, alterada)

| Coluna | Mudança |
|---|---|
| `provider` | passa a gravar o provedor real (`openai`, `qwen`, `claude`) |
| `ai_mode` | **nova**, `integer` não nula, padrão 2: 1 AvaBot, 2 Próprio. Os registros antigos ficam como Próprio (todos usavam chave do agente) |

## Enums (`AvaBot.DTO`, junto de `AiUsageEnums.cs`)

```csharp
public enum AiMode { AvaBot = 1, Own = 2 }
public enum AiProvider { OpenAI = 1, Qwen = 2, Claude = 3 }
public enum AiApiFormat { OpenAICompatible = 1, AnthropicCompatible = 2 }
```

## Configuração (não persistida)

- `AiModelsSettings`: catálogo por provedor (URLs padrão e lista de modelos).
- `AvaBotModelsSettings`: provedor, modelo, formato, URL, `ApiKey` (secret), `MonthlyTokenQuota`
  (padrão 1.000.000) e `DefaultSystemPrompt` (opcional; sem ele, vale o recurso embutido).

## Conexão resolvida por chamada (`AiConnection`, em memória)

Montada a cada consulta, e nunca guardada em campo:

| Campo | Origem (modo AvaBot / Próprio) |
|---|---|
| `Mode` | agente |
| `Provider` | `AvaBotModels:Provider` / `ai_provider` |
| `Format` | derivado: OpenAI → OpenAI-compatible; Claude → Anthropic-compatible; Qwen → `ai_api_format` (ou `AvaBotModels:ApiFormat`) |
| `BaseUrl` | `AvaBotModels:BaseUrl` / `ai_base_url`, ou a URL padrão do catálogo |
| `Model` | `AvaBotModels:Model` / `chat_model` |
| `ApiKey` | `AvaBotModels:ApiKey` / `ai_api_key_encrypted` decifrada |
