# Tasks: Novos preços, consultoria no Max e tokens de IA com validade

**Input**: Design documents from `/specs/033-plan-prices-token-expiry/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui.md, quickstart.md

**Tests**: incluídos. A constitution exige testes criados pelo `qa-developer` (checklist do backend), e o
plano lista os testes unitários de período, consumo, congelamento e lotes.

**Organization**: por história de usuário. US1, US2 e US3 são P1. A US2 (página) depende dos dados de
lotes da US3 para a tabela, mas o resumo e a compra funcionam com a fundação.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história de usuário (US1, US2, US3)
- Responsável entre parênteses quando não é o desenvolvedor óbvio da pasta

---

## Phase 1: Setup (configuração e design)

**Purpose**: catálogo, chaves de configuração e especificação visual

- [X] T001 (devops-engineer) Em `backend/AvaBot.API/appsettings.json`:
  - seção `Plans`: `MonthlyPrice` do `pro` = 199, `business` = 399, `business_bi` = 990, e `"Consulting": true` só no `max` (`false` nos demais);
  - seção `Payments`: remover `OverdueGraceDays` e incluir `PlanPeriodDays: 30`, `AnnualPeriods: 12` e `PurchasedTokenValidityHours: 720`;
  - conferir `appsettings.Homolog.json` e `appsettings.Production.json`, que não podem sobrescrever esses valores.
- [X] T002 [P] (ux-designer) Especificar em `specs/033-plan-prices-token-expiry/design/spec.md`, com mockup HTML em `specs/033-plan-prices-token-expiry/design/tokens-page.html`, seguindo `contracts/ui.md`:
  - a página "Tokens de IA" (resumo, compra, tabela de lotes e cartões no celular);
  - o `InfoTooltip`;
  - o item "Consultoria personalizada" no `PlanCard`;
  - o `FrozenPlanBanner`.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: entidade de lotes, período de 30 dias, settings e DTOs usados por todas as histórias

**⚠️ CRITICAL**: nenhuma história começa antes desta fase

- [X] T003 [P] Em `backend/AvaBot.DTO/Settings/PlansSettings.cs`, adicionar `bool Consulting` em `PlanDefinition` e atualizar `CreateDefault()`: preços 0/120/199/399/990/2500 e `Consulting` só no `max`.
- [X] T004 [P] Em `backend/AvaBot.DTO/Settings/PaymentsSettings.cs`, remover `OverdueGraceDays` e adicionar `PlanPeriodDays` (30), `AnnualPeriods` (12) e `PurchasedTokenValidityHours` (720). Validar na subida que os três são maiores que zero, no validador de settings existente em `backend/AvaBot.Application/Services/Payments/`.
- [X] T005 [P] Criar a entidade `backend/AvaBot.Domain/Models/AgentTokenLot.cs`:
  - campos e enums `TokenLotSource` (Plan = 1, Purchase = 2) e `TokenLotRevokeReason` (Refund = 1, Replaced = 2, PlanRefund = 3), conforme `data-model.md`;
  - remover `ExtraTokenBalance` de `backend/AvaBot.Domain/Models/Agent.cs`.
- [X] T006 Em `backend/AvaBot.Infra/Context/AvaBotContext.cs`:
  - mapear `avabot_agent_token_lots`: PK `avabot_agent_token_lots_pkey`, FKs `fk_agent_token_lot` e `fk_agent_purchase_token_lot` com `ClientSetNull`, `varchar(40)`/`varchar(80)` e `timestamp without time zone`;
  - índices `ix_agent_token_lots_agent_expires`, `ix_agent_token_lots_agent_starts` e o único `ux_agent_token_lots_purchase_start` (filtro `agent_purchase_id IS NOT NULL`);
  - remover o mapeamento de `extra_token_balance`.
- [X] T007 Gerar a migração `PlanPeriodsAndTokenLots` em `backend/AvaBot.Infra/Migrations/` (`dotnet ef migrations add PlanPeriodsAndTokenLots` de dentro de `backend/`). Ela cria a tabela, remove a coluna `extra_token_balance` e não converte dados.
- [X] T008 [P] Criar `backend/AvaBot.Infra.Interfaces/Repository/IAgentTokenLotRepository.cs` com:
  - `AddRangeAsync`;
  - `GetAvailableAsync(agentId, nowUtc)`, que devolve os restantes ativos por origem, a próxima expiração e o próximo lote do plano a liberar;
  - `HasAvailableAsync(agentId, nowUtc)`;
  - `DebitAsync(agentId, tokens, nowUtc)`, que devolve o perdoado;
  - `ListAsync(agentId, nowUtc, page, pageSize)`, sem os lotes a liberar;
  - `RevokeByPurchaseAsync(agentPurchaseId, reason, nowUtc)`;
  - `RevokePlanLotsAsync(agentId, reason, nowUtc)`, para os lotes do plano ativos ou a liberar.
- [X] T009 Implementar `backend/AvaBot.Infra/Repository/AgentTokenLotRepository.cs`:
  - `DebitAsync` numa transação com `SELECT ... FOR UPDATE` via `FromSqlInterpolated`, ordenado por `expires_at, source, lot_id`;
  - rateio em memória, `UPDATE` por lote e o excedente devolvido como perdoado (research R6);
  - `AddRangeAsync` ignora conflito no índice único `(agent_purchase_id, starts_at)` (idempotência).
- [X] T010 Enxugar `backend/AvaBot.Infra.Interfaces/Repository/IAgentTokenBalanceRepository.cs` e `backend/AvaBot.Infra/Repository/AgentTokenBalanceRepository.cs` (research R7):
  - remover `SetQuotaAsync`, `GetAgentQuotaStateAsync`, `AddExtraAsync` e `DebitExtraAsync`;
  - manter `EnsurePeriodAsync` (com cota 0), `GetAsync`, `AddUsedAsync` e `IncrementBlockedAsync` como estatística do mês.
- [X] T011 Criar `backend/AvaBot.Application/Services/Plans/PlanPeriod.cs` (research R2):
  - função pura `Compute(confirmedAtUtc, currentPaidUntilUtc, cycle, isReplacement, PaymentsSettings)`, que devolve `StartUtc`, `EndUtc` e `SubPeriods`;
  - dias de Brasília à 00:00 convertidos para UTC; início na data da confirmação, ou em `currentPaidUntil` se o pagamento for antecipado e não for substituição;
  - fim = início + `PlanPeriodDays`; no anual, `AnnualPeriods` subperíodos;
  - helpers `ExpiresOn(paidUntilUtc)`, que dá a data de Brasília do vencimento, e `NextDueDate(endUtc)`, que dá o último dia do período.
- [X] T012 Em `backend/AvaBot.Application/Services/Plans/AgentPlanPolicy.cs`, adicionar `IsFrozen(Agent agent, AgentSubscription? subscription, DateTime nowUtc)`: plano pago, `PlanRenewsAt <= now` e assinatura não cancelada (research R4). Expor também no `IAgentPlanPolicy`.
- [X] T013 Registrar `IAgentTokenLotRepository` e os serviços novos em `backend/AvaBot.Application/DependencyInjection.cs`.
- [X] T014 [P] (qa-developer) Testes de `PlanPeriod` em `backend/AvaBot.Tests/Application/Services/Plans/PlanPeriodTest.cs`:
  - 09/12 → vence 08/01;
  - pago em 12/01 → vence 11/02;
  - antecipado colado ao período anterior;
  - upgrade começa na confirmação;
  - anual com 12 subperíodos e fim em +360 dias;
  - virada de ano e confirmação perto da meia-noite de Brasília.
- [X] T015 [P] (qa-developer) Testes de `IsFrozen` em `backend/AvaBot.Tests/Application/Services/Plans/AgentPlanPolicyTest.cs`: Gratuito, pago em dia, vencido com assinatura `Active` ou `Overdue`, cancelado e sem assinatura.

**Checkpoint**: lotes persistem, período calculado, congelamento consultável

---

## Phase 3: User Story 1 - Novos preços e consultoria no Max (Priority: P1) 🎯 MVP

**Goal**: preços novos em todas as telas e cobranças; "Consultoria personalizada" só no Max, com dica acessível

**Independent Test**: quickstart, seção 1

- [X] T016 [P] [US1] Em `backend/AvaBot.DTO/PlanDTOs.cs`, adicionar `[JsonPropertyName("consulting")] bool Consulting` em `PlanInfo`. Mapear em `backend/AvaBot.Application/Profiles/` (ou onde o `PlanInfo` é montado), sem incluir `Consulting` em `PlanFeature`, `lostFeatures` ou `MinimumPlanFor`.
- [X] T017 [P] [US1] Em `frontend/src/types/plan.ts`, adicionar `consulting: boolean`. Em `frontend/src/components/admin/plans/planFormat.ts`:
  - rótulos "Consultoria personalizada" e "Personalizável" e o texto da dica (contracts/ui.md);
  - o rótulo de tokens passa a ser "tokens a cada 30 dias".
- [X] T018 [P] [US1] Criar `frontend/src/components/ui/InfoTooltip.tsx`:
  - um `button` com `aria-label` e `aria-describedby`;
  - abre no hover, no foco e no toque; fecha com Esc, no blur e no toque fora;
  - posicionado sem ser cortado pelo cartão.
- [X] T019 [US1] Exibir o item "Consultoria personalizada" com `InfoTooltip` quando `plan.consulting` em `frontend/src/components/admin/plans/PlanCard.tsx`, `frontend/src/components/admin/plans/PlanPicker.tsx` e `frontend/src/components/admin/payments/checkout/OrderSummary.tsx` (no resumo, "Personalizável").
- [X] T020 [US1] Confirmar que os valores das cobranças (`backend/AvaBot.Application/Services/Plans/AgentPurchaseService.cs`, `Amount`) e os emails `plan-changed` e `payment-pending` usam o catálogo, sem valor fixo. Corrigir o que houver de fixo.
- [X] T021 [P] [US1] (qa-developer) Testes em `backend/AvaBot.Tests/DTO/Settings/PlansSettingsTest.cs` e no teste de `GET plans` existente:
  - preços novos e anual derivado;
  - `consulting` só no Max;
  - `Consulting` fora de `lostFeatures`.

**Checkpoint**: US1 validável sozinha (quickstart 1)

---

## Phase 4: User Story 3 - Lotes com validade, período de 30 dias e conta congelada (Priority: P1)

**Goal**: plano em períodos de 30 dias a partir do pagamento, lotes de tokens com validade, consumo pela expiração mais próxima e congelamento no vencimento

**Independent Test**: quickstart, seções 2 a 7

> Vem antes da US2 porque a página "Tokens de IA" mostra os dados desta história.

### Saldo e consumo

- [X] T022 [US3] Reescrever `backend/AvaBot.Application/Services/AiConfig/TokenQuotaService.cs` (research R6):
  - `EnsureAvailableAsync` usa `HasAvailableAsync`, mantendo o contador de bloqueios do mês e a `TokenQuotaExceededException`;
  - `DebitAsync` debita os lotes, soma ao `used_tokens` do mês e loga o excedente perdoado como aviso;
  - `GetStatusAsync` devolve o `TokenQuotaInfo` novo.
  - Ajustar também `backend/AvaBot.Calibration/Local/NullTokenQuotaService.cs`.
- [X] T023 [P] [US3] Em `backend/AvaBot.DTO/AiConfigDTOs.cs`, trocar `TokenQuotaInfo` para o formato de `contracts/api.md`:
  - `availableTokens`, `planTokens`, `purchasedTokens`;
  - `nextExpiration`, `nextPlanCredit`, `planPeriodTokens`;
  - `frozen`, `status`, `monthUsedTokens`, `blockedMessages`.
  - Criar `backend/AvaBot.DTO/TokenLotDTOs.cs` (`TokenLotInfo`, `TokenLotPage`).
- [X] T024 [US3] Criar `backend/AvaBot.Application/Services/Plans/TokenLotService.cs`:
  - `CreatePurchaseLotAsync(purchase, confirmedAtUtc)`: validade de `PurchasedTokenValidityHours`;
  - `CreatePlanLotsAsync(agent, purchase, plan, periodResult)`: um lote por subperíodo; nenhum se `MonthlyTokens` = 0;
  - `ReplacePlanLotsAsync` e `RevokeForRefundAsync`;
  - `ListAsync`: situação derivada e `expiringSoon` em até 7 dias (data-model.md).

### Período, Asaas e pagamentos

- [X] T025 [US3] Em `backend/AvaBot.Application/Services/Payments/PaymentApplyService.cs`:
  - pacote pago cria o lote, em vez de `AddExtraAsync`;
  - estorno de pacote revoga o lote (`Refund`);
  - estorno de pagamento do plano revoga os lotes ligados (`PlanRefund`).
- [X] T026 [US3] Em `backend/AvaBot.Application/Services/Payments/SubscriptionService.cs`, nos métodos `OnPlanPurchasePaidAsync` e `OnRenewalPaidAsync`:
  - calcular o período com `PlanPeriod.Compute` (substituição no upgrade e na troca para anual);
  - gravar `Agent.PlanStartedAt`/`PlanRenewsAt` e criar os lotes do plano (no upgrade, `ReplacePlanLotsAsync` antes);
  - definir `subscription.NextDueDate = PlanPeriod.NextDueDate(end)`;
  - chamar `UpdateSubscriptionAsync` com `NextDueDate` e `UpdatePendingPayments = true` (research R3). Uma falha só loga, sem dados sensíveis;
  - remover o `NextDueDate(...)` por mês/ano.
- [X] T027 [US3] Em `backend/AvaBot.Application/Services/Payments/SubscriptionService.cs` (research R4):
  - trocar a tolerância pelo congelamento: `ProcessOverdueAsync` não leva mais ao Gratuito e só envia o lembrete depois de `OverdueSecondNoticeDays`;
  - remover o uso de `OverdueGraceDays` e o email `plan-expired` por atraso;
  - `ToInfo` sem `GraceEndsAt` e com `Frozen`;
  - cancelamento com a conta congelada aplica o Gratuito na hora (`ProcessCanceledEndingAsync` ou `CancelAsync`).
- [X] T028 [US3] Em `backend/AvaBot.Application/Services/Payments/PaymentReconciliationService.cs`:
  - para as assinaturas ativas cujo `nextDueDate` no Asaas difere de `subscription.NextDueDate`, reaplicar `UpdateSubscriptionAsync`;
  - rodar o lembrete de congelado.
- [X] T029 [US3] Em `backend/AvaBot.Application/Services/Plans/AgentPlanService.cs` e `backend/AvaBot.Application/Services/Plans/PlanChangeApplier.cs`:
  - remover o uso de `SetQuotaAsync` e da cota mensal;
  - `AgentPlanInfo` com `expiresOn`, `frozen` e `pendingPurchaseId`, campos adicionados em `backend/AvaBot.DTO/PlanDTOs.cs`;
  - a troca para o Gratuito sem assinatura não cria lotes.
- [X] T030 [P] [US3] Em `backend/AvaBot.DTO/PaymentDTOs.cs`, remover `graceEndsAt` e adicionar `frozen` em `AgentSubscriptionInfo`.

### Canais com a conta congelada

- [X] T031 [US3] Recusar atendimento quando `IsFrozen`, junto com a checagem `Status == 0`, e com as respostas de `contracts/api.md`, em:
  - `backend/AvaBot.API/Controllers/SessionController.cs`;
  - `backend/AvaBot.API/WebSocket/ChatWebSocketHandler.cs` (no chat do painel, a mensagem "O plano deste agente venceu em {dd/MM/yyyy}. Pague para reativar.");
  - `backend/AvaBot.API/Controllers/TelegramController.cs` e `backend/AvaBot.Application/Services/TelegramService.cs`;
  - `backend/AvaBot.Application/Services/WhatsappService.cs`;
  - `backend/AvaBot.API/Controllers/AgentController.cs` (rota pública do agente).
- [X] T032 [US3] No MCP, recusar as ferramentas de um agente congelado com "O plano do agente venceu em {dd/MM/yyyy}. O dono precisa pagar para reativar.", em `backend/AvaBot.API/Mcp/McpToolExecutionFilter.cs` (ou em `backend/AvaBot.API/Auth/AgentMcpTokenAuthenticationHandler.cs`, onde já houver acesso ao agente).

### Rotas e emails

- [X] T033 [US3] Em `backend/AvaBot.API/Controllers/AiConfigController.cs`:
  - `GET agents/{id}/token-quota` no formato novo;
  - rota nova `GET agents/{id}/token-lots?page&pageSize` (membros, `pageSize` de 1 a 50, 404 "Agente nao encontrado" para quem não é membro).
- [X] T034 [US3] Emails (research R10):
  - reescrever `backend/AvaBot.Application/EmailTemplates/payment-overdue/` como "agente congelado", sem `graceEndsAt`;
  - incluir o vencimento e a validade em `plan-changed`, `tokens-purchased` e `payment-pending`;
  - ajustar as variáveis em `backend/AvaBot.Application/Services/Email/EmailTemplate.cs` e `EmailNotificationService.cs`.

### Testes da US3 (qa-developer)

- [X] T035 [P] [US3] `backend/AvaBot.Tests/Application/Services/AiConfig/TokenQuotaServiceTest.cs`:
  - consumo pela expiração mais próxima, com o plano antes da compra na mesma data;
  - lote vencido não consumido;
  - excedente perdoado e saldo nunca negativo;
  - bloqueio sem saldo;
  - status `low` e `exhausted`.
- [X] T036 [P] [US3] `backend/AvaBot.Tests/Application/Services/Plans/TokenLotServiceTest.cs`:
  - lote de compra com 720 h;
  - 1 e 12 lotes do plano, nenhum lote no Basic;
  - substituição no upgrade e revogações;
  - situação derivada e soma Recebidos = Usados + Restantes + Expirados + Retirados.
- [X] T037 [P] [US3] Atualizar `backend/AvaBot.Tests/Application/Services/Payments/SubscriptionServiceTest.cs` e `PaymentApplyServiceTest.cs`:
  - período e lotes na confirmação, inclusive antecipada, atrasada e anual;
  - `UpdateSubscriptionAsync` com `nextDueDate` e `updatePendingPayments`;
  - atraso sem queda para o Gratuito;
  - cancelamento com a conta congelada.
- [X] T038 [P] [US3] Atualizar os testes de canais em `backend/AvaBot.Tests/` (Session, WebSocket, Telegram, WhatsApp, MCP) para a recusa com a conta congelada. Ajustar os testes de `AvaBot.Tests.API` que leem `token-quota` e `graceEndsAt` (só compilação).

**Checkpoint**: US3 validável no Sandbox (quickstart 2 a 7)

---

## Phase 5: User Story 2 - Página "Tokens de IA" (Priority: P1)

**Goal**: menu "Tokens de IA" abaixo de "Modelos de IA", com saldo, compra e tabela de lotes; "Modelos de IA" sem tokens

**Independent Test**: quickstart, seção 8 (e 3 para a tabela)

- [X] T039 [P] [US2] Em `frontend/src/types/aiConfig.ts`, trocar `TokenQuotaInfo` para o formato novo e criar `frontend/src/types/tokenLot.ts` (`TokenLotInfo`, `TokenLotPage`). Em `frontend/src/types/payment.ts`, remover `graceEndsAt` e adicionar `frozen`. Em `frontend/src/types/plan.ts`, adicionar `expiresOn`, `frozen` e `pendingPurchaseId`.
- [X] T040 [P] [US2] Adicionar `getTokenLots(agentId, page, pageSize)` em `frontend/src/Services/AiConfigService.ts`, criar `frontend/src/hooks/useTokenLots.ts` e ajustar `frontend/src/hooks/useTokenQuota.ts` ao formato novo.
- [X] T041 [P] [US2] Criar `frontend/src/components/admin/tokens/TokenBalanceSummary.tsx`, conforme `contracts/ui.md`:
  - disponível, do plano e comprados;
  - próxima expiração e próximo crédito;
  - selos `low` e `exhausted`;
  - notas de modelos próprios e de plano sem tokens;
  - consumo do mês e mensagens bloqueadas.
- [X] T042 [P] [US2] Criar `frontend/src/components/admin/tokens/TokenLotsTable.tsx`, com as colunas, badges de situação, destaque "Expira em breve", paginação, cartões no celular e o vazio "Nenhum token recebido ainda.".
- [X] T043 [US2] Criar `frontend/src/pages/admin/AiTokensPage.tsx`:
  - `PageHeader` "Tokens de IA" + `TokenBalanceSummary` + `TokenPacksCard` + `TokenLotsTable`;
  - compra só para o dono; a nota para os membros.
  - Registrar a rota `/admin/tokens` em `frontend/src/App.tsx`.
- [X] T044 [US2] Adicionar o item "Tokens de IA" logo abaixo de "Modelos de IA" em `frontend/src/components/admin/layout/adminNav.ts` (e `frontend/src/components/admin/AdminSidebar.tsx`, se a ordem estiver lá).
- [X] T045 [US2] Em `frontend/src/components/admin/plans/TokenPacksCard.tsx`:
  - nota "Válidos por 30 dias a partir da confirmação do pagamento.";
  - destino do checkout com `origem=tokens`.
  - Em `frontend/src/components/admin/payments/checkout/checkoutParams.ts`, incluir `tokens` na lista fechada de `origem`, com o "Voltar" para `/admin/tokens`.
- [X] T046 [US2] Em `frontend/src/pages/admin/AiModelsPage.tsx`:
  - remover o `QuotaCard` e o `TokenPacksCard`;
  - no modo AvaBot, adicionar o link "Saldo e compra de tokens em Tokens de IA".
  - Remover ou adaptar `frontend/src/components/admin/ai/QuotaCard.tsx` se ficar sem uso.
- [X] T047 [US2] Em `frontend/src/components/admin/dashboard/TokenBalanceCard.tsx`, mostrar `availableTokens` e a próxima expiração, com o link "Ver tokens" para `/admin/tokens`.

**Checkpoint**: US2 validável (quickstart 8)

---

## Phase 6: Conta congelada e vencimento nas telas (US3, frontend)

**Goal**: o painel mostra o vencimento e o aviso de conta congelada com "Pagar agora"

- [X] T048 [P] [US3] Criar `frontend/src/components/admin/plans/FrozenPlanBanner.tsx`:
  - o texto de `contracts/ui.md`;
  - "Pagar agora" só para o dono, com o checkout em `compra={pendingPurchaseId}` ou a página de plano;
  - a nota para os outros membros.
  - Exibir em `frontend/src/components/admin/AdminLayout.tsx` para o agente selecionado (dados de `useAgentPlan`).
- [X] T049 [US3] Em `frontend/src/pages/admin/PlanPage.tsx` e `frontend/src/components/admin/payments/SubscriptionCard.tsx`:
  - "Vence em {expiresOn}" no lugar de "Renova em";
  - a nota da próxima cobrança;
  - remover o texto de tolerância e de `graceEndsAt`.
- [X] T050 [US3] No chat de teste do painel (`frontend/src/pages/admin/AgentTestPage.tsx` ou o componente de chat que trata os erros do WebSocket), exibir a mensagem de plano vencido recebida do servidor.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T051 [P] (analyst) Atualizar:
  - `docs/PLANS.md`: preços, consultoria, período de 30 dias, conta congelada, lotes, ordem de consumo e página "Tokens de IA";
  - `docs/PAYMENTS.md`: `nextDueDate` reposicionado, congelamento no lugar da tolerância, `Payments:*` novos;
  - `docs/AI_MODELS.md`: tokens fora de "Modelos de IA";
  - `docs/EMAILS.md`: `payment-overdue` reescrito;
  - `README.md`, se citar preços.
- [X] T052 Rodar `dotnet build` e `dotnet test AvaBot.Tests` de dentro de `backend/` e conferir que `AvaBot.Tests.API` compila.
- [X] T053 Rodar `npx tsc --noEmit`, `npm run lint` e `npm run build` de dentro de `frontend/`.
- [ ] T054 Executar `specs/033-plan-prices-token-expiry/quickstart.md` em homologação (Sandbox), depois do deploy pedido pelo usuário.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (fase 1)**: sem dependências. A T002 (design) precisa estar pronta antes das tarefas de tela (T018, T019, T041–T050).
- **Foundational (fase 2)**: depende da T001 para os valores. Bloqueia todas as histórias.
- **US1 (fase 3)**: depende só da fundação (T003).
- **US3 (fases 4 e 6)**: depende da fundação. É a maior parte do backend.
- **US2 (fase 5)**: o frontend pode começar depois da T023 (DTOs) e da T033 (rotas). Os dados reais vêm da US3.
- **Polish**: depois das histórias.

### Within Each Story

- DTOs e entidades → serviços → controllers e canais → testes.
- No backend, as tarefas no mesmo arquivo são sequenciais: `SubscriptionService.cs` em T026 → T027.

### Parallel Opportunities

- Fase 2: T003, T004, T005 e T008 em paralelo; T014 e T015 em paralelo depois de T011 e T012.
- US1: T016, T017 e T018 em paralelo.
- US3: T023 e T030 em paralelo; os testes T035–T038 em paralelo depois dos serviços.
- US2: T039–T042 em paralelo.
- Backend (US3) e frontend (US1 e US2) podem andar juntos com agentes diferentes.

## Parallel Example: User Story 2

```text
Task: "T039 Tipos tokenLot/aiConfig/payment/plan no frontend"
Task: "T040 Service e hooks de token-lots e token-quota"
Task: "T041 TokenBalanceSummary"
Task: "T042 TokenLotsTable"
```

## Implementation Strategy

### MVP First

1. Fases 1 e 2.
2. US1: preços e consultoria. Já é entregável e corrige o valor cobrado.
3. US3 no backend: período, lotes e congelamento.
4. US2 e fase 6: telas.
5. Polish e quickstart no Sandbox.

### Agentes

- `devops-engineer`: T001.
- `ux-designer`: T002.
- `dotnet-developer`: T003–T013, T016, T020, T022–T034.
- `frontend-react-developer`: T017–T019, T039–T050.
- `qa-developer`: T014, T015, T021, T035–T038.
- `analyst`: T051.
