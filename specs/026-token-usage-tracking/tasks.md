# Tasks: Consumo de tokens por consulta e no dashboard

**Input**: Design documents from `specs/026-token-usage-tracking/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui.md, quickstart.md

**Tests**: incluídos. A constitution exige testes pelo `qa-developer` (Checklist do Backend) e
`npm test` / `npm run lint` no frontend.

**Agentes** (constitution IV):
- `dotnet-developer`: tarefas em `backend/` fora dos projetos de teste;
- `qa-developer`: `backend/AvaBot.Tests*`;
- `ux-designer`: revisão de `contracts/ui.md`;
- `frontend-react-developer`: `frontend/`;
- `analyst`: `docs/` e `specs/`.

Comandos .NET rodam de dentro de `backend/`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec (US1–US4)

---

## Phase 1: Setup

**Purpose**: confirmar a base antes de mexer em assinaturas compartilhadas.

- [X] T001 Rodar `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` em `backend/`, e `npm run lint` em `frontend/`, e anotar a linha de base (testes que já falham não entram na conta desta feature)

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: entidade, tabela, contrato de contexto e registrador. Bloqueia todas as histórias.

**⚠️ CRITICAL**: nenhuma história começa antes desta fase.

- [X] T002 [P] Criar os enums `AiUsageType { Chat = 1, SearchRewrite = 2, AgentTest = 3, KnowledgeIngestion = 4 }` em `backend/AvaBot.Domain/Enums/AiUsageType.cs` e `AiUsageChannel { Web = 1, Widget = 2, Telegram = 3, Whatsapp = 4, Panel = 5, Mcp = 6 }` em `backend/AvaBot.Domain/Enums/AiUsageChannel.cs`
- [X] T003 [P] Criar a entidade `AiUsageRecord` em `backend/AvaBot.Domain/Models/AiUsageRecord.cs`, com os campos de data-model.md (`AiUsageId`, `AgentId`, `ChatSessionId?`, `UsageType`, `Channel?`, `Provider`, `Model`, `Operation`, `InputTokens?`, `OutputTokens?`, `CachedInputTokens?`, `ReasoningTokens?`, `DurationMs`, `CreatedAt`) e as navegações `Agent?` e `ChatSession?`. Usar a skill `dotnet-architecture`
- [X] T004 Mapear `avabot_ai_usage` em `backend/AvaBot.Infra/Context/AvaBotContext.cs`:
  - `DbSet<AiUsageRecord> AiUsageRecords`;
  - Fluent API com as colunas snake_case e os tamanhos `provider` 40, `model` 120 e `operation` 20;
  - PK `avabot_ai_usage_pkey` com `UseIdentityAlwaysColumn`;
  - FKs `avabot_fk_agents_ai_usage` e `avabot_fk_chat_sessions_ai_usage`, ambas `ClientSetNull`, sem coleção inversa obrigatória;
  - índices `ix_avabot_ai_usage_agent_created` (`agent_id`, `created_at`) e `ix_avabot_ai_usage_chat_session_id`;
  - `created_at` como `timestamp without time zone`.
- [X] T005 Gerar a migração com `dotnet ef migrations add AddAiUsage -p AvaBot.Infra -s AvaBot.API` em `backend/`. Conferir em `backend/AvaBot.Infra/Migrations/*_AddAiUsage.cs` que ela só cria a tabela e os índices
- [X] T006 [P] Criar `AiUsageContext` (`Type`, `Channel?`, `ChatSessionId?`, todos `init`) em `backend/AvaBot.Infra.Interfaces/AppServices/AiUsageContext.cs` e `IAiUsageRecorder { void Record(AiUsageRecord record); }` em `backend/AvaBot.Infra.Interfaces/AppServices/IAiUsageRecorder.cs`. O comentário XML deve dizer que `Record` nunca lança nem bloqueia
- [X] T007 [P] Criar `IAiUsageRepository` em `backend/AvaBot.Infra.Interfaces/Repository/IAiUsageRepository.cs` com:
  - `Task CreateManyAsync(IReadOnlyList<AiUsageRecord> records)`;
  - `Task<List<AiUsageDailyAggregate>> GetDailyAggregatesAsync(long userId, DateTime fromUtc, DateTime toUtc)`;
  - a classe `AiUsageDailyAggregate` (`Day`, `AgentId`, `AgentName`, `UsageType`, `InputTokens` long, `OutputTokens` long, `Requests` int) no mesmo namespace.
- [X] T008 Implementar `AiUsageRepository` em `backend/AvaBot.Infra/Repository/AiUsageRepository.cs`:
  - `CreateManyAsync` faz `AddRange` e um `SaveChangesAsync`;
  - `GetDailyAggregatesAsync` filtra `created_at` em `[fromUtc, toUtc)` e só agentes com linha em `AgentMembers` para `userId`;
  - agrupa por (`CreatedAt.AddHours(-3).Date`, `AgentId`, `Agent.Name`, `UsageType`);
  - soma com `?? 0` para os nulos e conta os registros;
  - tudo em LINQ, sem SQL cru (research R7).
- [X] T009 Criar `AiUsageQueue : IAiUsageRecorder` em `backend/AvaBot.Application/Services/AiUsage/AiUsageQueue.cs`, no padrão de `Services/Email/EmailQueue.cs`:
  - `Channel.CreateBounded` com capacidade 10.000 e `SingleReader`;
  - `Record` usa `TryWrite` e, se a fila estiver cheia, loga aviso com agente e tipo, sem texto, e descarta;
  - expõe `Reader`.
- [X] T010 Criar `AiUsageWriterBackgroundService` em `backend/AvaBot.Application/Services/AiUsage/AiUsageWriterBackgroundService.cs`:
  - espera o primeiro item, junta até 200 itens já disponíveis e grava com um escopo novo (`IServiceScopeFactory` → `IAiUsageRepository.CreateManyAsync`);
  - se o lote falhar, loga o erro e descarta o lote;
  - na parada, drena o que restar com o mesmo limite.
- [X] T011 [P] Criar `NullAiUsageRecorder` (não faz nada) em `backend/AvaBot.Calibration/Local/NullAiUsageRecorder.cs`
- [X] T012 Registrar em `backend/AvaBot.Application/DependencyInjection.cs`:
  - `AiUsageQueue` singleton, com `IAiUsageRecorder` resolvendo para ele;
  - `AddHostedService<AiUsageWriterBackgroundService>()`;
  - `IAiUsageRepository` → `AiUsageRepository` scoped, seguindo onde os demais repositórios são registrados.
  
  Registrar também `IAiUsageRecorder` → `NullAiUsageRecorder` no container da calibração, em `backend/AvaBot.Calibration/Program.cs`.
- [X] T013 [P] Testes de `AiUsageQueue` em `backend/AvaBot.Tests/Application/Services/AiUsage/AiUsageQueueTest.cs`: enfileira e lê; com a fila cheia (capacidade 2 via construtor), `Record` não lança e descarta
- [X] T014 [P] Testes de `AiUsageWriterBackgroundService` em `backend/AvaBot.Tests/Application/Services/AiUsage/AiUsageWriterBackgroundServiceTest.cs`:
  - grava em lote (250 itens viram 2 chamadas de `CreateManyAsync`);
  - uma falha do repositório não derruba o serviço, e o lote seguinte é gravado.

**Checkpoint**: tabela, fila e escrita prontas; build verde.

---

## Phase 3: User Story 1 - Registrar o consumo de cada consulta (Priority: P1) 🎯 MVP

**Goal**: toda rodada de consulta ao provedor gera um `AiUsageRecord` com agente, tipo, canal,
sessão, modelo e tokens.

**Independent Test**: quickstart seções 1–3. Uma pergunta pelo chat gera linhas `Chat` (e
`SearchRewrite` na continuação) com tokens maiores que zero e a sessão certa.

### Tests for User Story 1

- [X] T015 [P] [US1] Atualizar os mocks de `IOpenAIService` para as novas assinaturas (`AiUsageContext`) nos arquivos abaixo, sem mudar o que cada teste verifica:
  - `backend/AvaBot.Tests/Application/Services/ChatServiceTest.cs`;
  - `IngestionServiceTest.cs`;
  - `KnowledgeChunkBackfillServiceTest.cs`;
  - `WhatsappServiceTest.cs`;
  - `backend/AvaBot.Tests/API/Controllers/AgentControllerTest.cs`;
  - `SessionControllerTest.cs`;
  - `backend/AvaBot.Tests/API/Mcp/ConversationToolsTest.cs`;
  - `ChannelToolsTest.cs`.
- [X] T016 [P] [US1] Testes de contexto em `backend/AvaBot.Tests/Application/Services/ChatServiceTest.cs`:
  - `ProcessMessageAsync(..., AiUsageChannel.Telegram)` chama o streaming com `Type = Chat`, `Channel = Telegram` e a sessão;
  - com histórico, a reescrita usa `Type = SearchRewrite` com o mesmo canal e a mesma sessão;
  - `TestMessageAsync(..., AiUsageChannel.Mcp)` usa `Type = AgentTest`, `Channel = Mcp`, sem sessão, inclusive na reescrita.
- [X] T017 [P] [US1] Teste em `backend/AvaBot.Tests/Application/Services/IngestionServiceTest.cs`: o embedding é pedido com `Type = KnowledgeIngestion`, sem canal e sem sessão
- [X] T018 [P] [US1] Testes do mapeamento do usage em `backend/AvaBot.Tests/Infra/AppServices/OpenAIUsageMapperTest.cs`:
  - `ChatTokenUsage` mapeia entrada, saída, cache e raciocínio, criado com `OpenAIChatModelFactory.ChatTokenUsage`;
  - `usage` nulo gera tokens nulos;
  - o embedding gera saída 0;
  - provider é `"openai"`.

### Implementation for User Story 1

- [X] T019 [US1] Mudar `backend/AvaBot.Infra.Interfaces/AppServices/IOpenAIService.cs` para que `GenerateEmbeddingAsync`, `ChatCompletionAsync`, `StreamChatCompletionAsync`, `StreamChatCompletionWithToolsAsync` e `ChatCompletionWithToolsAsync` recebam `AiUsageContext usage` como parâmetro obrigatório, logo após `agentId`
- [X] T020 [US1] Criar o helper estático `OpenAIUsageMapper` em `backend/AvaBot.Infra/AppServices/OpenAIUsageMapper.cs`:
  - recebe agente, contexto, modelo, operação, `ChatTokenUsage?` ou `EmbeddingTokenUsage?` e duração, e monta o `AiUsageRecord`;
  - `Provider = "openai"` (constante `ProviderName`);
  - `CreatedAt = DateTime.UtcNow`;
  - cache em `InputTokenDetails?.CachedTokenCount` e raciocínio em `OutputTokenDetails?.ReasoningTokenCount`.
- [X] T021 [US1] Ajustar `backend/AvaBot.Infra/AppServices/OpenAIService.cs`:
  - injetar `IAiUsageRecorder` e `ILogger<OpenAIService>`;
  - criar o método privado `RecordUsage(...)` que chama o mapper e o `Record` dentro de `try/catch`, com log de aviso sem texto do prompt (FR-006/FR-008).
  
  Por método:
  - `ChatCompletionAsync` e `ChatCompletionWithToolsAsync`: registrar cada rodada, com sucesso (usage da resposta) ou exceção (tokens nulos), medindo a duração com `Stopwatch`;
  - `StreamChatCompletionAsync` e `StreamChatCompletionWithToolsAsync`: guardar `update.Usage` quando não nulo e registrar cada rodada num `finally` ao redor do `await foreach`, para cobrir também o cancelamento;
  - `GenerateEmbeddingAsync`: usar `GenerateEmbeddingsAsync(new[] { text })` e registrar `Usage.InputTokenCount` com `operation = "embedding"` (research R3).
- [X] T022 [US1] Ajustar `backend/AvaBot.Application/Services/ChatService.cs`:
  - `ProcessMessageAsync` ganha `AiUsageChannel channel`, antes do `CancellationToken`, e passa `new AiUsageContext { Type = Chat, Channel = channel, ChatSessionId = sessionId }` às chamadas de streaming;
  - `TestMessageAsync` ganha `AiUsageChannel channel` e passa `Type = AgentTest`;
  - `BuildSearchQueryAsync` recebe o contexto. No chat ele vira `SearchRewrite` com o mesmo canal e a mesma sessão; no teste mantém `AgentTest`.
- [X] T023 [P] [US1] Em `backend/AvaBot.Application/Services/IngestionService.cs`, passar `new AiUsageContext { Type = AiUsageType.KnowledgeIngestion }` em `GenerateEmbeddingAsync`. Conferir também `KnowledgeChunkBackfillService.cs` e qualquer outro chamador encontrado com `grep -rn "GenerateEmbeddingAsync" backend --include=*.cs`
- [X] T024 [P] [US1] Passar o canal nos chamadores de `ProcessMessageAsync`: `AiUsageChannel.Telegram` em `backend/AvaBot.Application/Services/TelegramService.cs` e `AiUsageChannel.Whatsapp` em `backend/AvaBot.Application/Services/WhatsappService.cs`
- [X] T025 [US1] Em `backend/AvaBot.API/WebSocket/ChatWebSocketHandler.cs`, ler o parâmetro de query `channel`: o valor `widget` vira `AiUsageChannel.Widget`, qualquer outro vira `Web`. Passar o canal a `ProcessMessageAsync`
- [X] T026 [P] [US1] Passar o canal ao teste do agente:
  - `AiUsageChannel.Panel` em `backend/AvaBot.API/Controllers/AgentController.cs`;
  - `AiUsageChannel.Mcp` em `backend/AvaBot.API/Mcp/Tools/ConversationTools.cs`;
  - `AiUsageChannel.Panel` em `backend/AvaBot.Calibration/Program.cs`, que é descartado pelo `NullAiUsageRecorder`.
- [X] T027 [P] [US1] Em `frontend/src/hooks/useChatWidget.ts`, acrescentar `&channel=widget` às três URLs do WebSocket (`/ws/chat/${slug}?sessionId=...`)
- [X] T028 [US1] Rodar `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` em `backend/`; todos os testes de T013–T018 devem passar

**Checkpoint**: consumo gravado em todos os canais e tipos (SC-001), validável por SQL (quickstart 1–3).

---

## Phase 4: User Story 2 - Total de tokens do período no dashboard (Priority: P1)

**Goal**: o endpoint `GET usage/summary` e os números do cartão "Consumo de tokens" (total, entrada,
saída e variação) no dashboard.

**Independent Test**: quickstart seção 4, itens 1–3, e seção 5. O total exibido bate com o SQL
para 7, 14 e 30 dias, e outra conta não vê o consumo.

### Tests for User Story 2

- [X] T029 [P] [US2] Testes de `AiUsageQueryService` em `backend/AvaBot.Tests/Application/Services/AiUsage/AiUsageQueryServiceTest.cs`, com um repositório mockado devolvendo agregados:
  - `daily` tem exatamente `days` itens em ordem crescente, e os dias vazios vêm zerados;
  - os totais e `requests` estão certos;
  - `changeRatio` é calculado corretamente, e é `null` quando o período anterior é zero;
  - `byAgent` vem em ordem decrescente, com `share`;
  - `byType` usa nomes camelCase e só inclui tipos com consumo;
  - a janela em UTC passada ao repositório é `[início do dia local − (2×days−1) dias, agora)` (UTC−3).
- [X] T030 [P] [US2] Testes de `UsageController` em `backend/AvaBot.Tests/API/Controllers/UsageControllerTest.cs`: `days` 7, 14 e 30 devolvem 200 com `sucesso = true`; 0, 15 e ausente devolvem 400 com "Período inválido. Use 7, 14 ou 30 dias."; o userId vem das claims
- [X] T031 [P] [US2] Testes de API em `backend/AvaBot.Tests.API/Controllers/UsageControllerTest.cs`: 401 sem token; 200 com o formato de contracts/api.md; 400 com `days=10`. Seguir o fixture de `Support/`; o teste precisa de banco

### Implementation for User Story 2

- [X] T032 [P] [US2] Criar os DTOs com `[JsonPropertyName]` camelCase em `backend/AvaBot.DTO/TokenUsageSummaryInfo.cs`: `TokenUsageSummaryInfo`, `TokenUsageTotalInfo`, `TokenUsageDayInfo`, `TokenUsageAgentInfo` e `TokenUsageTypeInfo`, conforme contracts/api.md. As datas são strings `yyyy-MM-dd`
- [X] T033 [US2] Criar `AiUsageQueryService` em `backend/AvaBot.Application/Services/AiUsage/AiUsageQueryService.cs`:
  - constante `BrasiliaOffsetHours = -3`;
  - `GetSummaryAsync(long userId, int days, DateTime nowUtc)` calcula o dia local de hoje, pede os agregados de `2×days` dias ao repositório, separa o período atual do anterior e monta `TokenUsageSummaryInfo` com as regras de contracts/api.md.
  
  Registrar como scoped em `DependencyInjection.cs`.
- [X] T034 [US2] Criar `UsageController` (`[Authorize]`, `[ApiController]`) em `backend/AvaBot.API/Controllers/UsageController.cs`:
  - `GET usage/summary?days=` valida 7/14/30 e devolve 400 com a mensagem do contrato;
  - chama o serviço com `User.GetUserId()` e `DateTime.UtcNow`;
  - devolve `{ sucesso, mensagem, dados }`;
  - em exceção, `StatusCode(500, ex.Message)`.
- [X] T035 [P] [US2] Criar as interfaces espelhando os DTOs em `frontend/src/types/tokenUsage.ts` (`TokenUsageSummaryInfo`, `TokenUsageTotalInfo`, `TokenUsageDayInfo`, `TokenUsageAgentInfo`, `TokenUsageTypeInfo`). Usar a skill `react-architecture`
- [X] T036 [P] [US2] Criar `TokenUsageService.getSummary(days)` em `frontend/src/Services/TokenUsageService.ts`, com Fetch e header Bearer no mesmo padrão de `Services/ChatHistoryService.ts`. Deve devolver o envelope `{ sucesso, mensagem, dados }`
- [X] T037 [US2] Criar `useTokenUsage(period)` em `frontend/src/hooks/useTokenUsage.ts`: carrega a cada mudança de período, ignora respostas atrasadas de um período anterior e expõe `{ data, loading, error, reload }`
- [X] T038 [P] [US2] Acrescentar `fmtCompact` em `frontend/src/components/admin/dashboard/format.ts`, com as regras de contracts/ui.md ("850", "1,2 mil", "345 mil", "1,4 mi", "2,1 bi"), e os testes do formatador no padrão de testes do frontend. Verificar com `npm test` onde ficam os testes existentes
- [ ] T039 [US2] Pedir ao `ux-designer` que revise `specs/026-token-usage-tracking/contracts/ui.md` (posição, números, estados) e incorporar os ajustes no próprio contrato antes de T040
- [X] T040 [US2] Criar `TokenUsageCard` em `frontend/src/components/admin/dashboard/TokenUsageCard.tsx`:
  - `DashboardCard` "Consumo de tokens" com o subtítulo do período;
  - linha de números: Total com o selo de variação no padrão do `KpiCard` e `title`/`aria-label` com o valor exato; Entrada e Saída com percentual;
  - estados de carregando (`Skeleton`), vazio (`EmptyState` com o texto do contrato) e erro ("Tentar de novo").
- [X] T041 [US2] Inserir o `TokenUsageCard` em `frontend/src/pages/admin/DashboardPage.tsx`, abaixo da linha de KPIs e acima do gráfico de sessões, usando `useTokenUsage(period)` com o `period` do `PeriodToggle`

**Checkpoint**: o dashboard mostra o total do período com a variação; o isolamento está verificado.

---

## Phase 5: User Story 3 - Gráfico do gasto ao longo do período (Priority: P1)

**Goal**: o gráfico diário de entrada × saída dentro do cartão.

**Independent Test**: quickstart seção 4, item 4. O gráfico tem um dia por posição, inclusive os
dias zerados, e a dica mostra a data, a entrada, a saída e o total.

- [X] T042 [P] [US3] Acrescentar a prop opcional `formatValue?: (n: number) => string` (padrão `fmtInt`) em `frontend/src/components/admin/dashboard/ChannelChart.tsx`, usada no eixo, na legenda, na dica e no `aria-label` de cada dia. O gráfico de sessões não pode mudar de comportamento
- [X] T043 [US3] No `TokenUsageCard` (`frontend/src/components/admin/dashboard/TokenUsageCard.tsx`), renderizar o `ChannelChart`:
  - `days` montado a partir de `daily`, com as datas `yyyy-MM-dd` convertidas para `Date` local sem deslocar o dia;
  - séries `input` ("Entrada", `var(--color-ava-700)`) e `output` ("Saída", `var(--color-ava-300)`);
  - `unitLabel="tokens"` e `formatValue={fmtCompact}`;
  - `description` com o total e o maior dia, no modelo de contracts/ui.md.
- [ ] T044 [US3] Conferir no navegador, em 375 px de largura, que o gráfico não gera rolagem horizontal na página e que a navegação por Tab mostra a dica de cada dia (FR-016). Ajustar em `frontend/src/components/admin/dashboard/TokenUsageCard.tsx` se preciso

**Checkpoint**: total e gráfico funcionando juntos; US1–US3 formam a entrega pedida.

---

## Phase 6: User Story 4 - Qual agente e qual uso mais gastam (Priority: P2)

**Goal**: as divisões por agente e por tipo de uso abaixo do gráfico.

**Independent Test**: com consumo em dois agentes e em tipos de uso diferentes, as divisões batem
com o SQL e somam o total (quickstart seção 4).

- [X] T045 [P] [US4] Criar `TokenUsageBreakdown` em `frontend/src/components/admin/dashboard/TokenUsageBreakdown.tsx`:
  - duas colunas, que viram uma no celular;
  - **Por agente**: os 5 maiores com barra proporcional ao `share` e valor compacto; o restante somado em "Outros";
  - **Por tipo de uso**: rótulos "Conversas", "Reescrita da busca", "Teste do agente" e "Base de conhecimento", com o percentual.
- [X] T046 [US4] Renderizar o `TokenUsageBreakdown` dentro do `TokenUsageCard`, abaixo do gráfico, só quando houver consumo no período, em `frontend/src/components/admin/dashboard/TokenUsageCard.tsx`
- [X] T047 [P] [US4] Garantir em `backend/AvaBot.Tests/Application/Services/AiUsage/AiUsageQueryServiceTest.cs` um caso com agente suspenso que teve consumo: ele aparece em `byAgent` (o repositório não filtra por status)

**Checkpoint**: todas as histórias entregues.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T048 [P] Escrever `docs/TOKEN_USAGE.md` (`analyst`):
  - o que é registrado e o que não é (sem texto);
  - os tipos de uso e os canais;
  - como o dia é calculado (UTC−3);
  - o endpoint `GET usage/summary`;
  - as consultas SQL úteis do quickstart;
  - a limitação da fila (perda de registros em reinício);
  - a observação sobre os embeddings não usados na busca (research R3).
- [X] T049 [P] Atualizar `README.md` (seção de funcionalidades do painel) com o cartão "Consumo de tokens", em uma linha, com link para `docs/TOKEN_USAGE.md`
- [X] T050 Rodar a validação completa:
  - `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` em `backend/`;
  - `npm test` e `npm run lint` em `frontend/`;
  - comparar com a linha de base de T001.
- [ ] T051 Executar o quickstart (`specs/026-token-usage-tracking/quickstart.md`) num ambiente com banco (Docker via WSL ou homologação). Registrar o resultado das seções 1–5

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (1)** → **Foundational (2)** → histórias.
- **US1 (3)** depende só da fase 2.
- **US2 (4)** depende da fase 2. O endpoint funciona sem a US1, mas só mostra dados depois que ela
  grava registros. Para testar a US2 sem a US1, insira linhas em `avabot_ai_usage` à mão.
- **US3 (5)** depende do `TokenUsageCard` da US2 (T040).
- **US4 (6)** depende do `TokenUsageCard` (T040). Os dados `byAgent` e `byType` já vêm da US2.
- **Polish (7)** depois das histórias desejadas.

### Dentro das histórias

- T019 (interface) vem antes de T015 (mocks), T020–T026 e T028.
- T020 vem antes de T021.
- T032 vem antes de T033, que vem antes de T034.
- T035 vem antes de T036, que vem antes de T037, que vem antes de T040, que vem antes de T041.
- T039 (revisão de UX) vem antes de T040.
- T042 vem antes de T043.

### Parallel Opportunities

- **Fase 2**: T002, T003, T006, T007 e T011 juntos; depois T013 e T014 juntos.
- **US1**: depois de T019, T015–T018 (testes) e T023, T024, T026 e T027 rodam em paralelo; T021 e
  T022 ficam em sequência.
- **US2**: T029–T032, T035, T036 e T038 em paralelo; o backend (T033 e T034) e o frontend (T037 a
  T041) podem andar em paralelo, por agentes diferentes.
- **US3 e US4**: T042 e T045 em paralelo.

## Parallel Example: User Story 2

```text
dotnet-developer:          T032 → T033 → T034
qa-developer:              T029, T030, T031
frontend-react-developer:  T035, T036, T038 → T037 → (T039 ux) → T040 → T041
```

## Implementation Strategy

### MVP First (User Story 1)

1. Fases 1 e 2.
2. US1: o consumo passa a ser gravado em produção imediatamente, mesmo antes da tela. Cada dia sem a
   US1 é consumo perdido para sempre, porque não há histórico retroativo.
3. **Stop and validate**: quickstart 1–3.

### Incremental Delivery

1. Fases 1, 2 e US1: registros gravados, já com valor de auditoria via SQL.
2. US2 e US3: o cartão com total e gráfico, que é o pedido do usuário. Publicar.
3. US4: as divisões por agente e por tipo.
4. Polish: documentação e validação final.

## Notes

- Commits com prefixo `fix:`.
- Nenhum log pode conter texto de prompt, resposta ou chave.
- Não mudar `appsettings.*`, `deploy/` nem `.github/`: a feature não tem configuração nova.
- A migração é aplicada na subida pela API (`StartupMigrator`). Não há script SQL manual.
