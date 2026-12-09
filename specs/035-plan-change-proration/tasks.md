# Tasks: Pacote mínimo de tokens, upgrade proporcional e downgrade no fim do período

**Input**: Design documents from `/specs/035-plan-change-proration/`
**Prerequisites**: plan.md, spec.md, research.md (R1–R7), data-model.md, contracts/api.md, contracts/ui.md, quickstart.md

**Tests**: incluídos. A constitution exige testes do `qa-developer`, e o SC-002 cobra a exatidão do
crédito.

**Organização**: US1 (pacotes, P1), US2 (upgrade proporcional, P1), US3 (downgrade no fim do período,
P1) e US4 (wizard, P2). A US4 depende da prévia da fundação e dos fluxos das US2 e US3.

## Format: `[ID] [P?] [Story] Description`

---

## Phase 1: Setup

- [X] T001 [P] (ux-designer) Especificar em `specs/035-plan-change-proration/design/spec.md`, com o mockup
  `specs/035-plan-change-proration/design/plan-change.html`, seguindo `contracts/ui.md`:
  - os selos e os textos do wizard para os seis casos;
  - o resumo do upgrade com o crédito, o mínimo e as próximas cobranças;
  - o passo de confirmação do downgrade ("Agendar troca para {data}");
  - a página "Plano" com o agendamento e com a renovação paga aguardando;
  - o crédito no histórico.

  Referência: o wizard da feature 032 (`specs/032-asaas-payments/design/plan-wizard/`) e o código real em
  `frontend/src/components/admin/payments/checkout/`.

---

## Phase 2: Foundational (Blocking Prerequisites)

**⚠️ CRITICAL**: bloqueia as US2, US3 e US4

- [X] T002 Adicionar `ListAmount` (decimal?), `ProrationCredit` (decimal?) e `ApplyAt` (DateTime?) em
  `backend/AvaBot.Domain/Models/AgentPurchase.cs` e mapear em
  `backend/AvaBot.Infra/Context/AvaBotContext.cs`:
  - colunas `list_amount numeric(12,2)`, `proration_credit numeric(12,2)` e
    `apply_at timestamp without time zone`;
  - índice parcial `ix_agent_purchases_apply_at` com `applied_at is null and apply_at is not null`.
- [X] T003 Gerar a migração `PlanChangeProration` em `backend/AvaBot.Infra/Migrations/` com
  `dotnet ef migrations add PlanChangeProration --project AvaBot.Infra --startup-project AvaBot.API`, de
  dentro de `backend/`. Conferir que o snapshot só traz as três colunas e o índice.
- [X] T004 [P] Criar `backend/AvaBot.Application/Services/Plans/PlanProration.cs` (research R2), uma função
  pura:
  - entrada: `paidAmount`, início e fim do período (UTC), `periodDays` (30 ou 360), `now`, `newListAmount`
    e `minimumCharge`;
  - saída: `Credit`, `RemainingDays`, `PeriodDays`, `Total` e `MinimumApplied`;
  - regras: dias em BRT, dias inteiros (usados = hoje − início + 1, máximo de 29 de 30 restantes), crédito truncado no centavo, nunca acima de
    `paidAmount`.
- [X] T005 Criar em `backend/AvaBot.Application/Services/Plans/PlanChangeQuoteService.cs`
  (`IPlanChangeQuoteService`, record `PlanChangeQuote`) o cálculo de cotação da troca:
  - classifica `changeKind` (`upgrade`, `downgrade`, `to_annual`, `to_monthly`, `cancel` ou `current`);
  - localiza a compra paga do período em vigor pelo lote do plano (`IAgentTokenLotRepository`, origem
    plano, a partir de `PurchaseId`);
  - aplica `PlanProration`.
  - Crédito zero sem período pago em vigor: Gratuito, `IAgentFreezeService` congelado ou sem compra.
  - Plano sem tokens (sem lote, ex.: Basic): a última compra de plano paga e aplicada no mesmo plano e ciclo
    (`IAgentPurchaseRepository.GetLastAppliedPlanPurchaseAsync`), com o período do agente.
  - Registrar no DI em `backend/AvaBot.Application/DependencyInjection.cs`.
- [X] T006 [P] Ampliar `PlanPreviewInfo` em `backend/AvaBot.DTO/PlanDTOs.cs` com os campos de
  `contracts/api.md`: `changeKind`, `chargeNow`, `listAmount`, `prorationCredit`, `prorationDays`,
  `prorationPeriodDays`, `paidAmount`, `totalAmount`, `minimumApplied`, `effectiveAt`, `nextChargeAmount`
  e `nextChargeDate`. Ampliar `AgentPurchaseInfo` em `backend/AvaBot.DTO/PurchaseDTOs.cs` com
  `listAmount`, `prorationCredit` e `scheduledApplyAt`, e preencher no mapeamento.
- [X] T007 Fazer `AgentPlanService.PreviewAsync` (`backend/AvaBot.Application/Services/Plans/AgentPlanService.cs`)
  usar a cotação da T005 e preencher os campos novos. Os campos atuais (`lostFeatures`, `isDowngrade`
  etc.) continuam.

**Checkpoint**: a prévia devolve o tipo de troca e o crédito

---

## Phase 3: User Story 1 - Pacote mínimo de 2 milhões (Priority: P1) 🎯 MVP

**Goal**: os pacotes 2, 5 e 10 milhões, e o de 1 milhão recusado

**Independent Test**: quickstart, seção 1

- [X] T008 [P] [US1] Trocar o padrão de `TokenPacks` para `2_000_000, 5_000_000, 10_000_000` em
  `backend/AvaBot.DTO/Settings/PlansSettings.cs` e `Plans:TokenPacks` em
  `backend/AvaBot.API/appsettings.json`.
  - Conferir os `appsettings.*.json` de ambiente e `deploy/` com o `devops-engineer`.
  - Não tocar em `appsettings.Development.json`, que é arquivo do usuário. Se ele tiver `TokenPacks`,
    apenas avisar.
- [X] T009 [US1] Em `backend/AvaBot.Application/Services/Plans/TokenPackService.cs` (`InvalidPackMessage`, usada
  por `TokenCheckoutService` e pelo validador `backend/AvaBot.API/Validators/TokenPackPurchaseValidator.cs`), recusar
  pacote fora do catálogo com 400 e a mensagem "Pacote indisponível. Escolha 2, 5 ou 10 milhões de tokens.".
- [X] T010 [P] [US1] Conferir que o seletor de pacotes do frontend usa `tokenPacks` de `GET plans`.
  Remover qualquer valor fixo de 1 milhão em `frontend/src/components/admin/payments/checkout/CheckoutPackStep.tsx`,
  `frontend/src/components/admin/plans/TokenPacksCard.tsx` e `frontend/src/components/admin/payments/checkout/checkoutParams.ts`.
  Só o `TokenPacksCard.tsx` tinha valor fixo (`FALLBACK_PACKS`), removido; os outros dois já usavam o catálogo.

**Checkpoint**: US1 validável

---

## Phase 4: User Story 2 - Upgrade com desconto proporcional (Priority: P1)

**Goal**: cobrar o plano novo menos o crédito dos dias restantes e voltar ao valor cheio nas renovações

**Independent Test**: quickstart, seção 2

- [X] T011 [US2] Em `backend/AvaBot.Application/Services/Payments/SubscriptionCheckoutService.cs`, no
  upgrade e na troca para anual:
  - recalcular a cotação (T005) no servidor;
  - criar a compra com `ListAmount`, `ProrationCredit` e `Amount = Total`;
  - criar a assinatura no Asaas com `value = Total`, gravando em `AgentSubscription.Value` o preço cheio
    do ciclo.
  - Se o upgrade tem um downgrade agendado, ele é desfeito na substituição (R7).
- [X] T012 [US2] Em `backend/AvaBot.Application/Services/Payments/SubscriptionService.cs`
  (`AfterSubscriptionPurchasePaidAsync`/`TryRepositionNextDueDateAsync`), enviar junto do `nextDueDate`
  o `value` = preço cheio do ciclo com `UpdatePendingPayments = false`, quando a compra tem
  `ProrationCredit > 0`.
  - Em `backend/AvaBot.Application/Services/Payments/PaymentReconciliationService.cs`, reaplicar se o
    valor remoto da assinatura ainda for o com desconto.
  - Ampliar `AsaasSubscriptionUpdateRequest` em `backend/AvaBot.DTO/Asaas/AsaasDtos.cs`, se faltar
    `value`.
- [X] T013 [P] [US2] Mostrar o crédito no histórico: "R$ {amount}" e, abaixo, "crédito de R$ {credit}",
  em `frontend/src/components/admin/plans/PurchaseHistoryTable.tsx` e `purchaseFormat.ts`, com os tipos
  em `frontend/src/types/purchase.ts`. Inclui o selo "Paga, vale a partir de {data}" (`scheduledApplyAt`).

**Checkpoint**: US2 validável pela API e pelo histórico (o resumo do wizard vem na US4)

---

## Phase 5: User Story 3 - Downgrade só no fim do período, depois de pago (Priority: P1)

**Goal**: a renovação com downgrade paga antes do vencimento só vale em `plan_renews_at`

**Independent Test**: quickstart, seção 3

- [X] T014 [US3] Em `SubscriptionService.OnRenewalPaidAsync`
  (`backend/AvaBot.Application/Services/Payments/SubscriptionService.cs`), quando o alvo é de ordem menor
  (ou anual → mensal) e `now < agent.PlanRenewsAt`:
  - não aplicar;
  - gravar `ApplyAt = agent.PlanRenewsAt` na compra paga, com `AppliedAt` nulo, sem `PlanChangeApplier`
    nem lotes.
  - Ajustar `PaymentApplyService` (`backend/AvaBot.Application/Services/Payments/PaymentApplyService.cs`)
    para não marcar `AppliedAt` nesse caso.
- [X] T015 [US3] Criar um método `ApplyDueScheduledRenewalsAsync(now)` (por exemplo em `SubscriptionService`)
  que aplica as compras pagas com `ApplyAt ≤ now` e `AppliedAt` nulo:
  - `PlanChangeApplier`;
  - `ReplacePlanLotsAsync` (encerra o lote do plano anterior);
  - `CreatePlanLotsAsync` (período a partir de `ApplyAt`);
  - limpar o agendamento da assinatura;
  - marcar `AppliedAt`, de forma idempotente e com trava.
  - Adicionar a consulta em `backend/AvaBot.Infra/Repository/AgentPurchaseRepository.cs` (+ interface).
  - Feito em `SubscriptionService`, exposto pela interface nova
    `backend/AvaBot.Application/Services/Payments/IScheduledRenewalApplier.cs` (também `ApplyDueForAgentAsync`).
- [X] T016 [US3] Chamar `ApplyDueScheduledRenewalsAsync` a cada rodada de
  `backend/AvaBot.Application/Services/Payments/PaymentReconciliationService.cs`. Em
  `backend/AvaBot.Application/Services/Plans/AgentFreezeService.cs` (ou onde estiver), aplicar de forma
  preguiçosa a compra vencida do agente antes de decidir que ele está congelado.
- [X] T017 [US3] Expor na página "Plano" a renovação paga aguardando, no DTO da assinatura ou do plano
  (`backend/AvaBot.DTO/PaymentDTOs.cs`/`PlanDTOs.cs`): `pendingApplyAt` e `pendingPlanName`.
  **Backend feito**: os dois campos estão em `AgentPlanInfo` (GET agents/{id}/plan) e em `AgentSubscriptionInfo`
  (GET agents/{id}/subscription). **Tela feita**: "Pagamento confirmado. O {plano} passa a valer em {data}."
  no `SubscriptionCard` da página "Plano" (design D8), em
  `frontend/src/components/admin/payments/SubscriptionCard.tsx`, com os tipos em `frontend/src/types/plan.ts`
  e `frontend/src/types/payment.ts`.

**Checkpoint**: US3 validável (quickstart 3)

---

## Phase 6: User Story 4 - Upgrade e downgrade claros no wizard (Priority: P2)

**Goal**: o selo e os textos de cada troca, o resumo com crédito e o downgrade sem pagamento

**Independent Test**: quickstart, seção 4

- [X] T018 [P] [US4] Adicionar os campos novos da prévia em `frontend/src/types/plan.ts` e a chamada da
  prévia com `planKey` e `billingCycle` em `frontend/src/Services/` (no service de plano existente).
  Feito em `frontend/src/Services/PlanService.ts` (`previewChange`, `billingCycle` opcional) e
  `frontend/src/hooks/useAgentPlan.ts`.
- [X] T019 [US4] No passo do plano do wizard (`frontend/src/components/admin/payments/checkout/CheckoutPlanStep.tsx`):
  - buscar a prévia ao escolher um plano ou ciclo;
  - mostrar o selo (Upgrade, Downgrade, Troca para anual, Troca para mensal, Cancelar plano pago ou
    Plano atual, desabilitado) e o texto do caso.
  - Bloco "O que acontece" em `frontend/src/components/admin/plans/PlanChangeOutcome.tsx`; selos e textos
    em `frontend/src/components/admin/plans/planFormat.ts` (`CHANGE_KIND_BADGES`, `planChangeText`...). A
    prévia continua sendo buscada em `frontend/src/pages/admin/CheckoutPage.tsx`, agora também para o Gratuito.
- [X] T020 [US4] Em `frontend/src/components/admin/payments/checkout/OrderSummary.tsx`, mostrar o resumo
  do upgrade:
  - preço cheio;
  - "Crédito do plano atual ({dias} de {período} dias não usados) − R$ {crédito}";
  - "Total a pagar";
  - "As próximas cobranças serão de R$ {cheio}.";
  - a nota do mínimo.
  - As linhas e o total são montados em `frontend/src/pages/admin/CheckoutPage.tsx`; o `OrderSummary` ganhou
    `line.tone`, `total.label`, `total.minimumNote`, `badge` e `showPrivacy`.
- [X] T021 [US4] Em `frontend/src/pages/admin/CheckoutPage.tsx` (e `frontend/src/hooks/useCheckout.ts`),
  nos casos sem cobrança agora (`downgrade`, `to_monthly` e `cancel`):
  - trocar a etapa de pagamento por uma confirmação com o resumo, "Você vai perder…" e o botão
    "Agendar troca para {data}" ou "Cancelar plano";
  - chamar `PUT agents/{id}/plan` (agendamento atual);
  - voltar para a página "Plano" com um toast.
  - Passo novo em `frontend/src/components/admin/payments/checkout/CheckoutConfirmStep.tsx` (`passo=confirmar`
    em `checkoutParams.ts`). O envio usa o `change` de `frontend/src/hooks/useAgentPlan.ts`; o `useCheckout.ts`
    não mudou. Na página "Plano", "Agendar troca" e "Cancelar assinatura" abrem o wizard (design D7).
- [X] T022 [P] [US4] Garantir que a página "Plano" (`frontend/src/pages/admin/PlanPage.tsx`) mostre "Muda
  para {plano} em {data}", com "Desfazer", que é a regra atual. O aviso fica no
  `frontend/src/components/admin/payments/SubscriptionCard.tsx` (design D8); o "Desfazer" vem da `PlanPage`.

---

## Phase 7: Tests (qa-developer)

- [X] T023 [P] `backend/AvaBot.Tests/Application/Services/Plans/PlanProrationTest.cs`:
  - primeiro dia, meio e último dia;
  - anual (360);
  - truncamento no centavo;
  - crédito nunca acima do pago;
  - mínimo de R$ 5,00.
- [X] T024 [P] Testes da cotação e da prévia (`changeKind` nos seis casos, crédito zero sem período pago
  ou congelado, compra encontrada pelo lote) em
  `backend/AvaBot.Tests/Application/Services/Plans/`.
- [X] T025 [P] Upgrade em `backend/AvaBot.Tests/Application/Services/Payments/SubscriptionCheckoutServiceTest.cs`
  e `SubscriptionServiceTest.cs`:
  - compra com `ListAmount`/`ProrationCredit`/`Amount`;
  - assinatura criada no Asaas com o total;
  - `value` cheio enviado na confirmação;
  - downgrade agendado desfeito.
- [X] T026 [P] Downgrade em `SubscriptionServiceTest.cs`, `PaymentReconciliationServiceTest.cs` e
  `AgentFreezeServiceTest.cs`:
  - renovação paga antes do vencimento não aplica e grava `ApplyAt`;
  - aplicação no `ApplyAt` desliga recursos, encerra o lote anterior e cria o novo;
  - idempotência;
  - freeze aplica em vez de congelar;
  - renovação paga depois do vencimento aplica na hora.
- [X] T027 [P] Pacotes: pacote de 1 milhão recusado com a mensagem e catálogo padrão 2, 5 e 10 milhões, em
  `backend/AvaBot.Tests/` (testes de `TokenCheckoutService`/validador e `PlansSettingsTest`).

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T028 [P] (analyst) Atualizar `docs/PLANS.md`:
  - upgrade com crédito proporcional;
  - downgrade aplicado só no fim do período;
  - wizard;
  - pacotes 2, 5 e 10 milhões.

  Atualizar `docs/PAYMENTS.md`:
  - valor da assinatura ajustado depois da primeira cobrança;
  - renovação paga aguardando.

  Atualizar o `README.md`, se citar os pacotes.
- [X] T029 Rodar `dotnet build`, `dotnet test AvaBot.Tests` e `dotnet build AvaBot.Tests.API`, de dentro de
  `backend/`.
- [X] T030 Rodar `npx tsc -b --noEmit`, `npm run lint` e `npm run build`, de dentro de `frontend/`.
- [ ] T031 Executar `specs/035-plan-change-proration/quickstart.md` em homologação, depois do deploy pedido
  pelo usuário.

---

## Dependencies & Execution Order

- **T001** (design) vem antes das telas: T013, T017 (parte frontend), T019–T022.
- **Fundação** (T002–T007): na ordem T002 → T003; T004 e T006 em paralelo; T005 depois de T004; T007
  depois de T005 e T006.
- **US1** (T008–T010) é independente da fundação e pode começar já.
- **US2** (T011–T013) e **US3** (T014–T017) dependem da fundação e mexem em `SubscriptionService`. No
  backend, rodam em sequência (mesmo arquivo).
- **US4** (T018–T022) depende da T007 e do design.
- **Testes** (T023–T027) vêm depois do backend das histórias.
- **Polish** fica por último.

### Parallel Opportunities

- O backend (`dotnet-developer`) e o frontend (`frontend-react-developer`) andam em paralelo, guiados
  pelos contratos.
- Podem rodar juntas: T004 e T006; T008 e T010; T018 e T022; T023–T027 entre si.

## Implementation Strategy

1. **MVP**: US1 (pacotes), que é pequena e independente e resolve a cobrança que falha hoje.
2. Fundação, depois US2 (crédito) e US3 (correção do downgrade), que são as regras de cobrança.
3. US4 (wizard), testes e documentação.

**Agentes**:
- `ux-designer`: T001;
- `dotnet-developer`: T002–T009, T011, T012, T014–T017 (backend);
- `frontend-react-developer`: T010, T013, T017 (tela), T018–T022;
- `qa-developer`: T023–T027;
- `analyst`: T028.
