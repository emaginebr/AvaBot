# Tasks: MCP por agente

**Input**: `specs/029-agent-scoped-mcp/` (plan.md, spec.md, research.md R1–R9, data-model.md,
contracts/api.md, contracts/ui.md, quickstart.md)

**Tests**: incluídos (o plan.md lista os testes; `qa-developer` cuida de `AvaBot.Tests` e
`AvaBot.Tests.API`). Testes de API só compilam (sem banco local).

**Responsáveis**: `dotnet-developer` (backend), `frontend-react-developer` (frontend), `qa-developer`
(testes), `analyst` (docs). Comandos .NET rodam de dentro de `backend/`.

## Format: `[ID] [P?] [Story] Description`

---

## Phase 1: Setup

- [X] T001 Criar o enum `AgentFunctionSource` (`Token = 1`, `Panel = 2`) com `ToKey()` (`token`/`panel`) em backend/AvaBot.DTO/AgentFunctionEnums.cs
- [X] T002 [P] Criar os DTOs `AgentMcpTokenInfo`, `AgentMcpTokenInsertInfo`, `AgentMcpTokenCreatedInfo` (item + `token` + `serverUrl`), `AgentMcpTokenListInfo` (`tokens`, `activeCount`, `maxActive`) e `AgentFunctionLogInfo`/`AgentFunctionLogPageInfo`, JSON camelCase conforme contracts/api.md, em backend/AvaBot.DTO/AgentMcpTokenDTOs.cs

---

## Phase 2: Foundational (bloqueia todas as histórias)

**Dados**

- [X] T003 Criar a entidade `AgentMcpToken` (campos do data-model.md; `Prefix = "avabot_agt_"`, `LegacyPrefix = "avabot_mcp_"`, `ExpectedLength = 54`, `GenerateToken()`, `ComputeHash()` SHA-256 hex, `IsActive`) em backend/AvaBot.Domain/Models/AgentMcpToken.cs
- [X] T004 [P] Criar a entidade `AgentFunctionLog` (data-model.md) em backend/AvaBot.Domain/Models/AgentFunctionLog.cs
- [X] T005 [P] Acrescentar `PanelUserId` (long?) e navegação `PanelUser` em backend/AvaBot.Domain/Models/ChatSession.cs
- [X] T006 Mapear `avabot_agent_mcp_tokens`, `avabot_agent_function_logs` e `panel_user_id` (snake_case, FKs `fk_*` ClientSetNull, índices do data-model.md, timestamps sem timezone) e remover o mapeamento de `McpAccessKey` em backend/AvaBot.Infra/Context/AvaBotContext.cs
- [X] T007 Criar `IAgentMcpTokenRepository` (GetActiveByHashAsync, ListByAgentAsync(agentId, limit 50), CountActiveAsync, GetByIdAsync(agentId, tokenId), InsertAsync, UpdateAsync, TouchLastUsedAsync) e `IAgentFunctionLogRepository` (InsertAsync, ListPageAsync(agentId, page, pageSize, since), DeleteOlderThanAsync) em backend/AvaBot.Infra.Interfaces/Repository/IAgentMcpTokenRepository.cs e backend/AvaBot.Infra.Interfaces/Repository/IAgentFunctionLogRepository.cs
- [X] T008 Implementar os repositórios (Include de `CreatedBy`, `User` e `Token` para nomes; `TouchLastUsedAsync` com `ExecuteUpdate` só se `last_used_at` for nulo ou mais antigo que 1 min) em backend/AvaBot.Infra/Repository/AgentMcpTokenRepository.cs e backend/AvaBot.Infra/Repository/AgentFunctionLogRepository.cs
- [X] T009 Remover chave por conta: `McpAccessKey`, `IMcpAccessKeyRepository`, `McpAccessKeyRepository`, `McpAccessKeyService`, `McpAccessKeyProfile`, `McpAccessKeyDTOs`, `McpAccessKeyController`, `McpAccessKeyInsertInfoValidator` e registros no DI (backend/AvaBot.Application/DependencyInjection.cs)
- [X] T010 Gerar a migração `AgentScopedMcp` (cria as 2 tabelas e a coluna, remove `avabot_mcp_access_keys`; `Down` recria a tabela vazia) com `dotnet ef migrations add AgentScopedMcp` em backend/AvaBot.Infra/Migrations/

**Catálogo de funções (research R1, R3, R4)**

- [X] T011 Criar `IAgentFunction` (Name, Title, Description, ParametersJsonSchema sem `agentId`, ReadOnly, Irreversible, RequiredFeature `PlanFeature?`, OwnerOnly, `AvailableToToken`, `AvailableToPanel`, `ExecuteAsync(AgentFunctionContext, JsonElement args, CancellationToken)` → object) e `AgentFunctionContext` (Agent, ActingUserId, Source, TokenId?, TokenName?, UserName?, IsOwner) em backend/AvaBot.Application/Services/AgentFunctions/IAgentFunction.cs e backend/AvaBot.Application/Services/AgentFunctions/AgentFunctionContext.cs
- [X] T012 Criar `AgentFunctionArgs` (leitura tipada e validada de `JsonElement`: string obrigatória/opcional, long, bool, int com limites; erro `ArgumentException` com mensagem pt-BR) em backend/AvaBot.Application/Services/AgentFunctions/AgentFunctionArgs.cs
- [X] T013 [P] Portar as funções de agente (`obter_agente`, `atualizar_agente`, `definir_agente_ativo` com OwnerOnly e AvailableToToken=false, `quem_sou_eu` descrevendo o agente e o token) de backend/AvaBot.API/Mcp/Tools/AgentTools.cs e AccountTools.cs para backend/AvaBot.Application/Services/AgentFunctions/Functions/AgentFunctions.cs (sem `listar_agentes` e `criar_agente`)
- [X] T014 [P] Portar `obter_modelos_ia` e `atualizar_modelos_ia` de backend/AvaBot.API/Mcp/Tools/AiModelTools.cs para backend/AvaBot.Application/Services/AgentFunctions/Functions/AiModelFunctions.cs
- [X] T015 [P] Portar `obter_telegram`, `registrar_webhook_telegram` (RequiredFeature Telegram) e `obter_whatsapp` (WhatsApp) de backend/AvaBot.API/Mcp/Tools/ChannelTools.cs para backend/AvaBot.Application/Services/AgentFunctions/Functions/ChannelFunctions.cs
- [X] T016 [P] Portar `listar_sessoes`, `listar_mensagens`, `listar_consultas_bi` e `testar_agente` (AvailableToPanel=false) de backend/AvaBot.API/Mcp/Tools/ConversationTools.cs para backend/AvaBot.Application/Services/AgentFunctions/Functions/ConversationFunctions.cs
- [X] T017 [P] Portar `listar_documentos`, `adicionar_documento`, `reprocessar_documento` e `remover_documento` (Irreversible) de backend/AvaBot.API/Mcp/Tools/KnowledgeTools.cs para backend/AvaBot.Application/Services/AgentFunctions/Functions/KnowledgeFunctions.cs
- [X] T018 [P] Portar as 10 funções de Power BI (RequiredFeature PowerBI; `desvincular_dataset_powerbi` Irreversible) de backend/AvaBot.API/Mcp/Tools/PowerBITools.cs para backend/AvaBot.Application/Services/AgentFunctions/Functions/PowerBIFunctions.cs
- [X] T019 [P] Portar as 9 funções de acesso do WhatsApp (RequiredFeature WhatsApp; `remover_contato_whatsapp` e `rejeitar_solicitacao_whatsapp` Irreversible) de backend/AvaBot.API/Mcp/Tools/WhatsappAccessTools.cs para backend/AvaBot.Application/Services/AgentFunctions/Functions/WhatsappAccessFunctions.cs
- [X] T020 Criar `AgentFunctionCatalog` (todas as funções registradas; `ForToken()`, `ForPanel()`, `Find(name)`; nomes únicos validados na construção) em backend/AvaBot.Application/Services/AgentFunctions/AgentFunctionCatalog.cs
- [X] T021 Criar `AgentFunctionRunner.RunAsync(function, context, args)`: confere disponibilidade pela origem, `Ensure(Mcp)` e o recurso exigido (IAgentPlanPolicy), OwnerOnly ("Só o dono do agente pode fazer isso."), executa, mapeia exceções conhecidas (KeyNotFound, Argument, InvalidOperation, PlanFeatureUnavailable) para mensagem, aplica a guarda de credenciais do `McpSecretGuardFilter` ao resultado, grava o `AgentFunctionLog` (sem argumentos nem resultado) e devolve `AgentFunctionResult` (Success, Data, ErrorMessage, ErrorCode) em backend/AvaBot.Application/Services/AgentFunctions/AgentFunctionRunner.cs
- [X] T022 Registrar catálogo, funções, runner e repositórios no DI em backend/AvaBot.Application/DependencyInjection.cs

**Checkpoint**: catálogo compila e cobre as 36 funções (38 − `listar_agentes` − `criar_agente`).

---

## Phase 3: User Story 1 — Token de acesso do agente (P1) 🎯 MVP

**Goal**: criar/revogar tokens por agente e usar o MCP com um token que opera só aquele agente.

**Independent Test**: quickstart.md §1 e §2.

### Testes (US1)

- [X] T023 [P] [US1] Testes de `AgentMcpToken` (formato, tamanho, hash determinístico, prefixo legado) em backend/AvaBot.Tests/Domain/AgentMcpTokenTest.cs (substitui backend/AvaBot.Tests/Domain/McpAccessKeyTest.cs)
- [X] T024 [P] [US1] Testes de `AgentMcpTokenService` (criar com nome inválido, limite de 10, valor só na criação, revogar, revogar token de outro agente → não encontrado, autenticar válido/revogado/legado, plano sem MCP → 403) em backend/AvaBot.Tests/Application/Services/AgentMcpTokenServiceTest.cs (substitui McpAccessKeyServiceTest.cs)
- [X] T025 [P] [US1] Testes do catálogo e do runner (nenhuma função com `agentId`; `listar_agentes`/`criar_agente` ausentes; `definir_agente_ativo` fora do token; recurso exigido; dono; log gravado com origem; credenciais nunca no resultado) em backend/AvaBot.Tests/Application/Services/AgentFunctions/AgentFunctionCatalogTest.cs e AgentFunctionRunnerTest.cs
- [X] T026 [P] [US1] Adaptar os testes das ferramentas (AgentToolsTest, AiModelToolsTest, ChannelToolsTest, ConversationToolsTest, PowerBIToolsTest, WhatsappAccessToolsTest, McpOutputDtoTest, McpSecretGuardFilterTest, McpToolRegistrationTest, McpAgentAccessTest, McpTestContext) às funções do catálogo, movendo para backend/AvaBot.Tests/Application/Services/AgentFunctions/Functions/
- [X] T027 [P] [US1] Testes do handler de autenticação (sem header, prefixo legado → mensagem de FR-012, revogado, válido gera claims de agente e token) em backend/AvaBot.Tests/API/Auth/AgentMcpTokenAuthenticationHandlerTest.cs
- [X] T028 [P] [US1] Testes de API: rotas `agents/{id}/mcp-tokens` (criar, listar, revogar, 403 sem plano) e MCP com token de agente (`quem_sou_eu`, `listar_documentos` sem agentId, token revogado), em backend/AvaBot.Tests.API/Controllers/AgentMcpTokenControllerTest.cs e ajuste de backend/AvaBot.Tests.API/Controllers/McpServerTest.cs; remover McpAccessKeyControllerTest.cs

### Implementação (US1)

- [X] T029 [US1] Criar `AgentMcpTokenService` (ListAsync, CreateAsync com limite 10 e "Informe um nome de até 100 caracteres.", RevokeAsync, AuthenticateAsync(token) → (agente, token) ou erro tipado legado/inválido, TouchLastUsed; membros via `AgentService.GetAccessibleByIdAsync`; plano com `Ensure(Mcp)` em criar e listar) em backend/AvaBot.Application/Services/AgentMcpTokenService.cs
- [X] T030 [P] [US1] Criar `AgentMcpTokenInsertInfoValidator` em backend/AvaBot.API/Validators/AgentMcpTokenInsertInfoValidator.cs e o AutoMapper `AgentMcpTokenProfile` em backend/AvaBot.Application/Profiles/AgentMcpTokenProfile.cs
- [X] T031 [US1] Criar `AgentMcpTokenController` (`GET/POST agents/{id}/mcp-tokens`, `DELETE agents/{id}/mcp-tokens/{tokenId}`, `GET agents/{id}/mcp-logs`; `serverUrl` a partir da URL pública da API) em backend/AvaBot.API/Controllers/AgentMcpTokenController.cs
- [X] T032 [US1] Substituir `McpAccessKeyAuthenticationHandler` por `AgentMcpTokenAuthenticationHandler` (claims `agent_id`, `mcp_token_id`, `mcp_token_name`; mensagens de contracts/api.md; nunca logar o token) em backend/AvaBot.API/Auth/AgentMcpTokenAuthenticationHandler.cs, ajustando backend/AvaBot.API/Auth/ClaimsPrincipalExtensions.cs
- [X] T033 [US1] Criar `AgentFunctionMcpTool : McpServerTool` (ProtocolTool do catálogo com `inputSchema`, `readOnlyHint`, `destructiveHint`, `idempotentHint`; `InvokeAsync` lê o agente do token, monta o `AgentFunctionContext` com o `OwnerUserId` como usuário que age, chama o runner e devolve `CallToolResult` no formato de hoje (`McpToolResults`)) em backend/AvaBot.API/Mcp/AgentFunctionMcpTool.cs
- [X] T034 [US1] Ajustar `McpCaller` (agente + token), remover `McpAgentAccess` e as classes de backend/AvaBot.API/Mcp/Tools/, ajustar `McpToolExecutionFilter`, `McpErrorMapper` e `McpServerInstructions` ("o token opera um único agente") em backend/AvaBot.API/Mcp/
- [X] T035 [US1] Registrar o servidor MCP com `.WithTools(catalog.ForToken().Select(f => new AgentFunctionMcpTool(f)))`, o novo esquema de autenticação e o `AgentMcpTokenService` em backend/AvaBot.API/Program.cs

**Checkpoint**: um cliente MCP com token do agente opera só aquele agente; chaves antigas são recusadas.

---

## Phase 4: User Story 2 — O agente usa o próprio MCP no chat do painel (P1)

**Goal**: no chat do painel, o agente executa as funções sobre si mesmo, com segurança e confirmação.

**Independent Test**: quickstart.md §3.

### Testes (US2)

- [X] T036 [P] [US2] Testes de `AgentFunctionConfirmations` (1ª chamada pede confirmação; mesma rodada não executa; rodada seguinte com mesma função e argumentos executa; argumentos diferentes não; uso único; expira após uma rodada) em backend/AvaBot.Tests/Application/Services/AgentFunctions/AgentFunctionConfirmationsTest.cs
- [X] T037 [P] [US2] Testes do toolset no `ChatService` (sessão do painel com membro e plano com MCP → funções oferecidas, sem `testar_agente`; plano sem MCP → nenhuma, com a linha no prompt; canal público → nenhuma; não membro → nenhuma; combinação com o Power BI) em backend/AvaBot.Tests/Application/Services/ChatServiceAgentFunctionsTest.cs
- [X] T038 [P] [US2] Testes do WebSocket/sessão do painel (`panel_user_id` gravado; conexão sem `access_token`, com token inválido ou de outro usuário → 401; sessão pública não exige) em backend/AvaBot.Tests/API/WebSocket/ChatWebSocketPanelAuthTest.cs e backend/AvaBot.Tests/API/Controllers/SessionControllerTest.cs

### Implementação (US2)

- [X] T039 [US2] Gravar `PanelUserId` na criação da sessão do painel (`ChatService.CreateSessionAsync` com parâmetro opcional) em backend/AvaBot.Application/Services/ChatService.cs e backend/AvaBot.API/Controllers/SessionController.cs
- [X] T040 [US2] No `ChatWebSocketHandler`, para sessões com `PanelUserId`: validar `access_token` (mesmos `TokenValidationParameters` do JwtBearer) e exigir `sub == PanelUserId` antes do `AcceptWebSocketAsync` (401 caso contrário); enviar eventos `{ type: "function", name, status }` durante a resposta, em backend/AvaBot.API/WebSocket/ChatWebSocketHandler.cs
- [X] T041 [US2] Criar `AgentFunctionConfirmations` (IMemoryCache por sessão, 10 min; pendente = função + argumentos normalizados + rodada; `TryConsume`) em backend/AvaBot.Application/Services/AgentFunctions/AgentFunctionConfirmations.cs
- [X] T042 [US2] Criar `AgentFunctionToolset` (`Definitions` de `catalog.ForPanel()` filtradas pelo recurso do plano; `ExecuteAsync(ChatToolCall)` → runner com origem Panel e usuário da sessão; irreversíveis passam por `AgentFunctionConfirmations` e devolvem `{ requiresConfirmation, summary }`; `PromptAddendum` com as regras de gestão e confirmação) e `AgentFunctionToolProvider.GetToolsetAsync(agent, session, userTurn)` (sessão do painel com `PanelUserId`, membro, plano com MCP) em backend/AvaBot.Application/Services/AgentFunctions/AgentFunctionToolset.cs
- [X] T043 [US2] Em `ChatService.StreamResponseAsync`, combinar o toolset do agente com o do Power BI (definições e despacho por nome), somar o prompt addendum, usar `AgentFunctions:MaxCallsPerMessage` (padrão 8) e, sem MCP no plano, acrescentar ao prompt a linha de que a gestão pelo chat exige o plano Business, em backend/AvaBot.Application/Services/ChatService.cs
- [X] T044 [US2] Frontend: enviar o JWT em `access_token` ao abrir o WebSocket do chat do painel e tratar eventos `function` (status "Consultando documentos…", "Adicionando documento…", genérico "Executando ação…") em frontend/src/hooks/useChat.ts e frontend/src/components/admin/dashboard/AgentChatWidget.tsx

**Checkpoint**: chat do painel administra o agente; conversas públicas não têm as funções; WebSocket do painel exige login.

---

## Phase 5: User Story 3 — Passagem das chaves por conta (P2)

**Goal**: interface reflete o MCP por agente; chaves antigas orientam o usuário.

**Independent Test**: quickstart.md §1.

- [X] T045 [P] [US3] Criar tipos, service e hook dos tokens e do log (`types/mcpToken.ts`, `Services/AgentMcpTokenService.ts`, `hooks/useAgentMcpTokens.ts`) em frontend/src/
- [X] T046 [US3] Criar a página MCP (`/admin/mcp`) com `PlanLock`, "Conectar um assistente", tokens do agente (criar, valor uma vez com copiar, revogar com confirmação, contador) e registro de uso paginado, conforme contracts/ui.md, em frontend/src/pages/admin/McpPage.tsx e frontend/src/components/admin/mcp/
- [X] T047 [US3] Rota `/admin/mcp` em frontend/src/App.tsx; item "MCP" no grupo do agente (cadeado sem plano) e remoção de "Chaves MCP" em frontend/src/components/admin/layout/adminNav.ts
- [X] T048 [US3] Trocar a seção de chaves de "Minha conta" pelo aviso com link (contracts/ui.md) e remover `McpAccessKeysPanel.tsx`, `McpKeyCreatedModal.tsx`, `McpAccessKeyService.ts`, `useMcpAccessKeyStore.ts`, `types/mcpAccessKey.ts`, em frontend/src/pages/admin/AccountPage.tsx e arquivos citados
- [X] T049 [US3] Ajustar o estado de MCP no dashboard (conexões e carregamento) para os tokens do agente em frontend/src/components/admin/dashboard/connections.ts e frontend/src/hooks/useAgentDashboard.ts

---

## Phase 6: Polish & Cross-Cutting

- [X] T050 [P] Criar `AgentFunctionLogCleanupService` (BackgroundService diário, apaga registros com mais de 90 dias) e registrar no DI em backend/AvaBot.Application/Services/AgentFunctionLogCleanupService.cs
- [X] T051 [P] Atualizar docs/MCP_SETUP.md (token por agente, chaves antigas, ferramentas sem `agentId`, chat do painel), README.md e criar docs/agent-mcp-flow.mmd (analyst)
- [X] T052 Rodar `dotnet build` e `dotnet test AvaBot.Tests` em backend/ e `npx tsc -b`, `npm run lint`, `npm run build` em frontend/
- [ ] T053 Validar o quickstart.md em homologação (depende de commit, PR, merge e deploy pedidos pelo usuário)

---

## Dependencies & Execution Order

- **Setup (T001–T002)** → **Foundational (T003–T022)** → US1 e US2 (podem correr em paralelo depois do catálogo) → US3 → Polish.
- US1 independe de US2: o MCP por token funciona sem o chat. US2 usa o catálogo e o runner (Foundational), não o token.
- US3 depende das rotas de US1 (T031) para a página MCP; T048 pode ser feito a qualquer momento depois de T009.
- Dentro de cada história: testes ([P]) junto com a implementação; T033–T035 depois de T029 e T032; T042–T043 depois de T041.

## Parallel Examples

- Foundational: T013–T019 (um arquivo de funções cada) em paralelo, depois T020–T022.
- US1: T023–T028 (testes) em paralelo com T029–T030.
- US2: T036–T038 em paralelo; T044 (frontend) em paralelo com T039–T043.
- US3: T045 em paralelo com T047 e T048.

## Implementation Strategy

1. **MVP**: Setup + Foundational + US1 → MCP por token do agente, chaves antigas recusadas.
2. **US2**: o agente se administra pelo chat do painel (com o WebSocket autenticado).
3. **US3**: página MCP e limpeza de "Minha conta".
4. Polish: limpeza do log, docs, verificação e quickstart em homologação.
