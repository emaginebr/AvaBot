# Data Model: Consumo de tokens (026)

## Tabela `avabot_ai_usage`

Uma linha por consulta ao provedor de IA (uma rodada). Migração EF: `AddAiUsage`.

| Coluna | Tipo | Nulo | Descrição |
|---|---|---|---|
| `ai_usage_id` | `bigint` identity always | não | PK (`avabot_ai_usage_pkey`) |
| `agent_id` | `bigint` | não | Agente cuja chave fez a consulta. FK `avabot_fk_agents_ai_usage` (ClientSetNull) |
| `chat_session_id` | `bigint` | sim | Conversa, quando houver. FK `avabot_fk_chat_sessions_ai_usage` (ClientSetNull) |
| `usage_type` | `integer` | não | `AiUsageType` (abaixo) |
| `channel` | `integer` | sim | `AiUsageChannel` (abaixo); nulo na base de conhecimento |
| `provider` | `varchar(40)` | não | ex.: `openai` |
| `model` | `varchar(120)` | não | modelo pedido, ex.: `gpt-4o-mini`, `text-embedding-3-small` |
| `operation` | `varchar(20)` | não | `chat` ou `embedding` |
| `input_tokens` | `integer` | sim | nulo = provedor não informou |
| `output_tokens` | `integer` | sim | nulo = não informado; `0` em embeddings |
| `cached_input_tokens` | `integer` | sim | parte da entrada vinda do cache, se informada |
| `reasoning_tokens` | `integer` | sim | tokens de raciocínio, se informados |
| `duration_ms` | `integer` | não | duração da rodada |
| `created_at` | `timestamp without time zone` | não | momento da consulta, em UTC |

**Índices**
- `ix_avabot_ai_usage_agent_created` em `(agent_id, created_at)`, usado no filtro do dashboard.
- `ix_avabot_ai_usage_chat_session_id` em `(chat_session_id)`, usado para investigar uma conversa.

**Regras**
- Nenhuma coluna guarda texto de pergunta, de resposta ou de instruções (FR-008).
- Os tokens nunca são negativos.
- Os tokens desconhecidos ficam nulos e entram só na contagem de consultas, não nas somas (FR-007).
- Não há exclusão nem atualização: o registro é só de inserção.

## Enums (`AvaBot.DTO/AiUsageEnums.cs`, namespace `AvaBot.DTO`)

```csharp
public enum AiUsageType { Chat = 1, SearchRewrite = 2, AgentTest = 3, KnowledgeIngestion = 4 }
public enum AiUsageChannel { Web = 1, Widget = 2, Telegram = 3, Whatsapp = 4, Panel = 5, Mcp = 6 }
```

Valores novos são acrescentados no fim; os existentes não mudam (FR-004).

Os enums ficam no `AvaBot.DTO` porque o `AvaBot.Infra.Interfaces` (onde está o `AiUsageContext`) não
referencia o `Domain`. O `AvaBot.Domain` passou a referenciar o `AvaBot.DTO` para a entidade usar os
mesmos enums.

## Entidade de domínio `AiUsageRecord` (`AvaBot.Domain/Models/AiUsageRecord.cs`)

Espelha a tabela, com as navegações `Agent?` e `ChatSession?`.

## Contexto de chamada (`AvaBot.Infra.Interfaces/AppServices/AiUsageContext.cs`)

```csharp
public sealed class AiUsageContext
{
    public AiUsageType Type { get; init; }
    public AiUsageChannel? Channel { get; init; }
    public long? ChatSessionId { get; init; }
}
```

Os métodos de `IOpenAIService` recebem `AiUsageContext usage` como parâmetro obrigatório, para que
nenhum ponto de chamada esqueça de informar o contexto (SC-001). Quem chama:

| Chamada | `Type` | `Channel` | `ChatSessionId` |
|---|---|---|---|
| Resposta do chat (site/widget/Telegram/WhatsApp) | `Chat` | conforme o canal | a sessão |
| Reescrita no chat | `SearchRewrite` | conforme o canal | a sessão |
| Teste do agente (inclui a reescrita) | `AgentTest` | `Panel` ou `Mcp` | nulo |
| Ingestão de documento | `KnowledgeIngestion` | nulo | nulo |

`ProcessMessageAsync` ganha o parâmetro `AiUsageChannel channel`. `TestMessageAsync` ganha
`AiUsageChannel channel` (a calibração passa `Panel`, que o `NullAiUsageRecorder` descarta).

## Registrador (`IAiUsageRecorder`)

```csharp
public interface IAiUsageRecorder<T> where T : class   // T = AiUsageRecord
{
    /// Nunca lança nem bloqueia.
    void Record(T record);
}
```

- **API**: `AiUsageQueue` (Channel limitado, 10.000 itens, `TryWrite`) junto com
  `AiUsageWriterBackgroundService` (lotes de até 200 registros, escopo próprio).
- **Calibração**: `NullAiUsageRecorder`.

## Agregado de leitura (repositório)

`IAiUsageRepository<AiUsageRecord>.GetDailyAggregatesAsync(long userId, DateTime fromUtc, DateTime toUtc)` devolve
`List<AiUsageDailyAggregate>`:

| Campo | Descrição |
|---|---|
| `Day` (`DateTime`, só a data) | dia local (UTC−3) |
| `AgentId`, `AgentName` | agente |
| `UsageType` | tipo de uso |
| `InputTokens`, `OutputTokens` (`long`) | somas, ignorando nulos |
| `Requests` (`int`) | quantidade de registros |

O filtro é `created_at` em `[fromUtc, toUtc)` e o agente com membro `userId` em
`avabot_agent_members`.
