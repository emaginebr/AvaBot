# Implementation Plan: Consumo de tokens por consulta e no dashboard

**Branch**: `026-token-usage-tracking` | **Date**: 2026-12-07 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `specs/026-token-usage-tracking/spec.md`

## Summary

Hoje o consumo de tokens só é lido no teste do agente e no relatório de calibração, e se perde nas
conversas reais. Esta feature registra o consumo de **toda** rodada de consulta ao provedor de IA:
- conversas;
- reescrita da busca;
- rodadas de ferramentas;
- teste do agente;
- embeddings da base de conhecimento.

O registro é gravado na tabela nova `avabot_ai_usage`. O dashboard ganha o cartão "Consumo de
tokens", com o total do período (7/14/30 dias), a variação, um gráfico diário (entrada × saída) e as
divisões por agente e por tipo de uso.

A captura fica no `OpenAIService`, que recebe um `AiUsageContext` de quem chama. A gravação passa
por uma fila em memória com escrita em lote em segundo plano, então não atrasa a conversa. A leitura
é um endpoint agregado no banco por dia de Brasília, filtrado pelos agentes de que o usuário é
membro.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend)
**Primary Dependencies**: ASP.NET Core 9, EF Core 9 + Npgsql, OpenAI SDK 2.10 (`ChatTokenUsage`,
`StreamingChatCompletionUpdate.Usage`, `OpenAIEmbeddingCollection.Usage`), `System.Threading.Channels`
(fila, como a de emails da 025), `BackgroundService`; frontend com Tailwind 4 e o `ChannelChart`
existente (SVG próprio). **Nenhuma dependência nova.**
**Storage**: PostgreSQL. Uma tabela nova (`avabot_ai_usage`) com o índice `(agent_id, created_at)`.
Migração `AddAiUsage`.
**Testing**: xUnit + Moq + FluentAssertions (`AvaBot.Tests`); xUnit + Flurl (`AvaBot.Tests.API`,
precisa de banco); `npm test` / `npm run lint` no frontend.
**Target Platform**: API no cluster Kubernetes (Linux); painel web.
**Project Type**: webapp (backend + frontend).
**Performance Goals**:
- até 50 ms a mais por pergunta (SC-004); na prática ~0, porque a gravação é fora da requisição;
- o cartão em até 2 s com 90 dias × 10 mil registros por dia (SC-005).
**Constraints**:
- nenhum texto de conversa no registro (FR-008);
- uma falha ao gravar nunca quebra a conversa (FR-006);
- os tokens não informados ficam nulos, sem estimativa (FR-007);
- o dia é o de America/Sao_Paulo (UTC−3 fixo).
**Scale/Scope**: dezenas de agentes; até ~10 mil rodadas por dia num agente movimentado. São 5
métodos do `IOpenAIService`, 6 pontos de chamada, 1 endpoint e 1 cartão no dashboard.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio | Verificação | Status |
|---|---|---|
| I. Skills obrigatórias | `dotnet-architecture` para entidade, repositório, DTO e migração; `react-architecture` para type, service e hook | ✅ |
| II. Regras gerais | sem secrets novos; commits `fix:`; documentação em `docs/` pelo `analyst` (`docs/TOKEN_USAGE.md`) | ✅ |
| III. Estrutura | backend em `backend/`, frontend em `frontend/`; DTO ↔ type com os mesmos nomes camelCase | ✅ |
| IV. Agentes | `dotnet-developer` (backend), `ux-designer` (revisa `contracts/ui.md`), `frontend-react-developer` (cartão), `qa-developer` (testes), `analyst` (docs); sem mudança de infraestrutura, então o `devops-engineer` não é acionado | ✅ |
| V. Backend: banco | tabela `avabot_ai_usage`, snake_case, PK `ai_usage_id` identity, FKs `avabot_fk_*` com ClientSetNull, `timestamp without time zone`, `varchar` com tamanho, enums como `integer` | ✅ |
| V. Backend: segurança | `[Authorize]` na classe `UsageController`; usuário de `User.GetUserId()`; isolamento por `avabot_agent_members`; nenhuma credencial nem texto exposto ou logado | ✅ |
| V. Backend: ORM | só EF Core e LINQ (o agrupamento por dia local usa `AddHours(-3).Date`, sem SQL cru) | ✅ |
| VI. Frontend | Tailwind, Fetch em `Services/`, `interface` para tipos, arrow functions, pt-BR, casing dos diretórios; nenhuma biblioteca de gráfico; nenhum store novo (dado local da página) | ✅ |
| VII. Infraestrutura | sem variável, secret ou manifesto novo; a migração é aplicada na subida | ✅ |

Sem violações, então a seção Complexity Tracking fica vazia.

**Re-check pós-design**: o design (research, data-model e contratos) mantém todos os itens acima.
O parâmetro `channel=widget` no WebSocket é só um rótulo, sem efeito de acesso, então não toca a
segurança.

## Project Structure

### Documentation (this feature)

```text
specs/026-token-usage-tracking/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md          # GET usage/summary + parâmetro channel do WebSocket
│   └── ui.md           # cartão "Consumo de tokens"
├── checklists/requirements.md
└── tasks.md            # /speckit.tasks
```

### Source Code (repository root)

```text
backend/
├── AvaBot.Domain/
│   ├── Enums/AiUsageType.cs, AiUsageChannel.cs                 # novos
│   └── Models/AiUsageRecord.cs                                  # novo
├── AvaBot.DTO/TokenUsageSummaryInfo.cs (+ Total/Day/Agent/Type)  # novos
├── AvaBot.Infra.Interfaces/
│   ├── AppServices/AiUsageContext.cs, IAiUsageRecorder.cs       # novos
│   ├── AppServices/IOpenAIService.cs                            # + AiUsageContext em todos os métodos
│   └── Repository/IAiUsageRepository.cs                         # novo (CreateManyAsync, GetDailyAggregatesAsync)
├── AvaBot.Infra/
│   ├── AppServices/OpenAIService.cs                             # captura o usage por rodada; embeddings via GenerateEmbeddingsAsync
│   ├── Context/AvaBotContext.cs                                 # DbSet + Fluent API de avabot_ai_usage
│   ├── Repository/AiUsageRepository.cs                          # novo
│   └── Migrations/<ts>_AddAiUsage.cs                            # nova
├── AvaBot.Application/
│   ├── Services/AiUsage/AiUsageQueue.cs                         # novo (IAiUsageRecorder)
│   ├── Services/AiUsage/AiUsageWriterBackgroundService.cs       # novo
│   ├── Services/AiUsage/AiUsageQueryService.cs                  # novo (monta o resumo)
│   ├── Services/ChatService.cs                                  # canal em ProcessMessageAsync/TestMessageAsync; contexto nas chamadas
│   ├── Services/IngestionService.cs                             # contexto KnowledgeIngestion
│   ├── Services/TelegramService.cs, WhatsappService.cs          # passam o canal
│   └── DependencyInjection.cs                                   # registros
├── AvaBot.API/
│   ├── Controllers/UsageController.cs                           # novo
│   ├── Controllers/AgentController.cs                           # TestMessageAsync(..., Panel)
│   ├── Mcp/Tools/ConversationTools.cs                           # TestMessageAsync(..., Mcp)
│   └── WebSocket/ChatWebSocketHandler.cs                        # lê channel=widget
├── AvaBot.Calibration/                                          # NullAiUsageRecorder; TestMessageAsync(..., Panel)
├── AvaBot.Tests/                                                # queue, query service, ChatService (contexto), controller
└── AvaBot.Tests.API/                                            # usage/summary: 200, 400, 401, isolamento

frontend/src/
├── types/tokenUsage.ts                                          # novo
├── Services/TokenUsageService.ts                                # novo
├── hooks/useTokenUsage.ts                                       # novo
├── hooks/useChatWidget.ts                                       # &channel=widget
├── components/admin/dashboard/TokenUsageCard.tsx                # novo
├── components/admin/dashboard/TokenUsageBreakdown.tsx           # novo
├── components/admin/dashboard/ChannelChart.tsx                  # prop formatValue
├── components/admin/dashboard/format.ts                         # fmtCompact
└── pages/admin/DashboardPage.tsx                                # insere o cartão

docs/TOKEN_USAGE.md                                              # novo (analyst)
```

**Structure Decision**: webapp com `backend/` (Clean Architecture existente) e `frontend/`. A captura
fica na Infra (`OpenAIService`), a fila, a escrita e a consulta ficam na Application, e o endpoint
fica na API. O frontend reaproveita os componentes do dashboard.

## Pontos de atenção para as tarefas

- **Assinaturas**: os métodos de `IOpenAIService` passam a exigir `AiUsageContext usage`. Todos os
  mocks de `IOpenAIService` nos testes existentes precisam ser atualizados.
- **Captura em streaming**: guardar o `Usage` do último update de cada rodada e registrar num
  `finally`, para cobrir também o cancelamento e a exceção. Cada rodada do laço de ferramentas gera
  um registro.
- **Captura sem streaming**: registrar também em exceção (os tokens ficam nulos) e antes de devolver.
- **Isolamento do registrador**: `Record` nunca lança. O `OpenAIService` envolve a chamada em
  `try/catch` com log de aviso, e o log não contém texto do prompt.
- **Escrita em lote**: o `AiUsageWriterBackgroundService` grava com `AddRange` e um `SaveChanges`
  por lote. Uma falha do lote é logada e o lote é descartado, para não travar a fila.
- **Achado da pesquisa**: os embeddings ainda são gerados, mas não são usados na busca desde a 021
  (research R3). Fica registrado como sugestão de feature futura, fora do escopo.

## Complexity Tracking

Nenhuma violação da constitution.
