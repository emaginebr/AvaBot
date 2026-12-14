# Tasks: Segurança configurável por agente

**Input**: Design documents from `/specs/041-agent-security-settings/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/

**Tests**: incluídos (o projeto testa toda regra nova; `AvaBot.Tests` roda sem banco).

## Format: `[ID] [P?] [Story] Description`

## Phase 1: Setup

- [X] T001 Conferir a base: `dotnet build AvaBot.sln` em `backend/` e `npm run lint` em `frontend/` passam antes das mudanças

---

## Phase 2: Foundational (bloqueia todas as histórias)

- [X] T002 [P] Adicionar ao `backend/AvaBot.Domain/Models/Agent.cs` as propriedades `short?` `QuestionsPerMinute`, `QuestionsPerSession`, `SessionsPerHourPerOrigin`, `ConnectionsPerOrigin`, `MessagesPerMinutePerContact` (nulo = padrão)
- [X] T003 [P] Criar `backend/AvaBot.Domain/Models/AgentSecurityChange.cs` (`SecurityChangeId`, `AgentId`, `UserId`, `Setting`, `OldValue int?`, `NewValue int?`, `CreatedAt`, navegação `Agent`)
- [X] T004 Mapear em `backend/AvaBot.Infra/Context/AvaBotContext.cs` as 5 colunas (`questions_per_minute`, `questions_per_session`, `sessions_per_hour_per_origin`, `connections_per_origin`, `messages_per_minute_per_contact`) e a tabela `avabot_agent_security_changes` (PK `security_change_id`, FK `avabot_fk_agents_security_changes` cascade, índice `(agent_id, created_at)`, `setting` varchar(40))
- [X] T005 [P] Criar `backend/AvaBot.Infra.Interfaces/Repository/IAgentSecurityChangeRepository.cs` (`AddRangeAsync(IEnumerable<AgentSecurityChange>)`) e `backend/AvaBot.Infra/Repository/AgentSecurityChangeRepository.cs`; registrar em `backend/AvaBot.Application/DependencyInjection.cs`
- [X] T006 Criar `backend/AvaBot.Application/Services/Chat/AgentChatLimits.cs`: chaves das 5 configurações, faixas (data-model.md), `For(Agent, ChatLimitsSettings)` → valores efetivos com `Value`, `IsDefault`, `DefaultValue`, `Min`, `Max`; registrar como singleton (usa `IOptions<ChatLimitsSettings>`)
- [X] T007 Gerar a migração `AgentSecuritySettings` em `backend/` (`dotnet ef migrations add AgentSecuritySettings --project AvaBot.Infra --startup-project AvaBot.API`) e conferir que só adiciona colunas e a tabela
- [X] T008 [P] Teste `backend/AvaBot.Tests/Application/Services/ChatProtection/AgentChatLimitsTest.cs`: padrão quando nulo, valor próprio quando definido, faixas

**Checkpoint**: modelo, migração e resolvedor prontos.

---

## Phase 3: User Story 1 - Ajustar os limites do meu agente (P1) 🎯 MVP

**Goal**: cada agente usa seus próprios 5 limites; só o dono altera, dentro das faixas; alterações registradas.

**Independent Test**: quickstart passos 2 a 6.

### Tests

- [X] T009 [P] [US1] Em `backend/AvaBot.Tests/Application/Services/ChatProtection/ChatRateLimiterTest.cs`: limites recebidos por chamada, isolamento por agente (inclusive conexões) e valor novo valendo na chamada seguinte
- [X] T010 [P] [US1] Em `backend/AvaBot.Tests/Application/Services/ChatProtection/ChatGuardTest.cs`: o agente com limite próprio de perguntas por minuto e por conversa é recusado no valor dele; outro agente segue o padrão
- [X] T011 [P] [US1] Em `backend/AvaBot.Tests/Application/Services/ChatProtection/ChatProtectionServiceTest.cs`: GET traz `limits`; PUT grava, volta ao padrão com nulo, recusa fora da faixa (`ArgumentException`), recusa membro e grava uma linha de registro por campo alterado (nenhuma quando nada muda)

### Implementation

- [X] T012 [US1] `backend/AvaBot.Application/Services/Chat/ChatRateLimiter.cs`: `TryQuestion(agentId, sessionId, limit)`, `TryContactMessage(channel, agentId, contact, limit)`, `TryStartSession(agentId, origin, limit)`, `TryOpenConnection(agentId, origin, limit)`; chave da partição com agente e valor (research R2/R3); 0 continua sem limite
- [X] T013 [US1] `backend/AvaBot.Application/Services/Chat/ChatGuard.cs`: usar `AgentChatLimits` para perguntas por conversa, por minuto e por contato
- [X] T014 [US1] `backend/AvaBot.API/Controllers/SessionController.cs`: passar o limite de conversas novas do agente; `backend/AvaBot.API/WebSocket/ChatWebSocketHandler.cs`: passar o agente e o limite de conexões e de conversas novas
- [X] T015 [US1] DTOs em `backend/AvaBot.DTO/ChatProtectionDTOs.cs`: `ChatLimitInfo` (key, value, isDefault, defaultValue, min, max), `ChatProtectionInfo.Limits`, e os 5 campos opcionais em `ChatProtectionUpdateInfo` (contracts/http-api.md)
- [X] T016 [US1] `backend/AvaBot.Application/Services/Chat/ChatProtectionService.cs`: GET com `limits`; PUT com estado completo, validação das faixas, só dono, gravação e registro em `IAgentSecurityChangeRepository` (inclui o teto `daily_cap_percent`)
- [X] T017 [US1] `backend/AvaBot.API/Validators/ChatProtectionUpdateInfoValidator.cs`: faixas dos 5 campos com mensagem em português
- [X] T018 [US1] Ajustar os testes existentes que chamam os métodos antigos do `ChatRateLimiter` e rodar `dotnet test AvaBot.Tests`

**Checkpoint**: limites por agente funcionando pela API.

---

## Phase 4: User Story 2 - Toda a segurança num lugar só (P1)

**Goal**: item "Segurança" no menu, página com limites, teto diário e bloqueios; "Tokens" sem esses blocos.

**Independent Test**: quickstart passo 1.

- [X] T019 [P] [US2] Tipos `ChatLimitInfo`/`ChatLimitKey` e campos novos em `frontend/src/types/aiConfig.ts`; `updateChatProtection` passa a enviar o estado completo em `frontend/src/Services/AiConfigService.ts`
- [X] T020 [P] [US2] Dividir `frontend/src/components/admin/tokens/ChatProtectionCard.tsx` em `frontend/src/components/admin/security/DailyCapCard.tsx` e `frontend/src/components/admin/security/ChatBlocksCard.tsx` (mesmo comportamento)
- [X] T021 [US2] Criar `frontend/src/components/admin/security/ChatLimitsCard.tsx` (contracts/ui.md): uma linha por limite, selo "Padrão", Salvar e Voltar ao padrão, faixa no campo, somente leitura para membro
- [X] T022 [US2] Criar `frontend/src/pages/admin/AgentSecurityPage.tsx` (PageHeader, estado sem agente, os 3 cartões, carregando os dados uma vez e repassando) e a rota `/admin/security`
- [X] T023 [US2] Item "Segurança" (ícone `shield`) depois de "Aparência" em `frontend/src/components/admin/layout/adminNav.ts`
- [X] T024 [US2] `frontend/src/pages/admin/AiTokensPage.tsx`: remover o cartão de proteção e mostrar o aviso com link para "Segurança"; apagar `ChatProtectionCard.tsx`
- [X] T025 [US2] `npm run lint` e `npm run build` em `frontend/`

**Checkpoint**: página "Segurança" completa.

---

## Phase 5: User Story 3 - Consultar os limites pelo assistente (P3)

- [X] T026 [US3] `backend/AvaBot.DTO/McpDTOs.cs`: `AgentMcpInfo.ChatLimits` (lista de `ChatLimitInfo`); preencher em `Effective` de `backend/AvaBot.Application/Services/AgentFunctions/Functions/AgentFunctions.cs` e citar na descrição de `obter_agente`
- [X] T027 [P] [US3] Teste em `backend/AvaBot.Tests/Application/Services/AgentFunctions/Functions/AgentInfoFunctionsTest.cs`: `obter_agente` traz `chatLimits` com o valor alterado e os demais no padrão

---

## Phase 6: Polish

- [X] T028 [P] Teste de API `backend/AvaBot.Tests.API/Controllers/AgentSecuritySettingsTest.cs`: PUT com `sessionsPerHourPerOrigin = 3` → a 4ª conversa recebe 429; fora da faixa → 400 (precisa de banco) — *escrito e compilando; precisa de ambiente com banco para rodar.*
- [X] T029 [P] Documentação (agente `analyst`): `docs/WIDGET.md` (limites por agente) e `docs/base-conhecimento/11-protecao-e-teto-diario.md` (página "Segurança")
- [X] T030 Rodar `dotnet test AvaBot.Tests`, `npm run lint` e `npm run build`; marcar as tarefas

---

## Dependencies & Execution Order

- Phase 2 bloqueia tudo. US1 (backend) antes de US2 (frontend usa o contrato novo). US3 depende de T006/T015.
- Paralelos: T002/T003/T005; T008–T011; T019/T020; T027–T029.

## Implementation Strategy

MVP = Phases 1–3 (limites por agente pela API). Depois US2 (página), US3 (MCP) e Polish. Tudo numa entrega.
