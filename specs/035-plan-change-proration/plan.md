# Implementation Plan: Pacote mínimo de tokens, upgrade proporcional e downgrade no fim do período

**Branch**: `035-plan-change-proration` | **Date**: 2026-12-09 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/035-plan-change-proration/spec.md`

## Summary

**Pacotes**: passam a 2, 5 e 10 milhões.

**Upgrade e troca para anual**: ganham o crédito proporcional aos dias restantes do período pago (R2),
com o total mínimo de R$ 5,00.
- A assinatura nova é criada no Asaas com o valor com desconto.
- Na confirmação, o valor volta ao cheio para as próximas cobranças (R3).
- A compra registra o preço cheio e o crédito (R4).

**Downgrade**: a renovação com downgrade paga antes do vencimento deixa de aplicar o plano na hora.
Fica "paga, aguardando o fim do período" e é aplicada em `plan_renews_at`, pela conciliação ou de forma
preguiçosa pelo `AgentFreezeService` (R5).

**Wizard**: a prévia do plano passa a devolver o tipo de troca, a cobrança e o efeito, e o wizard mostra
o selo e os textos de cada caso. O downgrade confirma o agendamento sem a etapa de pagamento (R6).

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend).

**Primary Dependencies**:
- Backend: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, Asaas REST v3 já integrado
  (`UpdateSubscriptionAsync` com `value`), `BackgroundService` de conciliação.
- Frontend: React Router 7, Tailwind 4, sonner 2.
- **Nenhuma dependência nova.**

**Storage**: PostgreSQL. A migração `PlanChangeProration` adiciona `list_amount`, `proration_credit` e
`apply_at` em `avabot_agent_purchases`.

**Testing**:
- xUnit + Moq: `PlanProration` (bordas), upgrade com crédito e valor cheio depois, downgrade pago antes,
  aplicação no `apply_at`, freeze sem congelar, pacote de 1 milhão recusado e prévia por `changeKind`.
- Frontend: tsc, lint e build.
- Quickstart no Sandbox.

**Target Platform**: cluster `do-nyc2-emagine-k8s`.

**Project Type**: web.

**Constraints**:
- O crédito é calculado só no servidor.
- O desconto vale só na primeira cobrança.
- Nenhuma cobrança abaixo de R$ 5,00.
- O downgrade nunca tira benefícios antes do fim do período pago.

**Scale/Scope**:
- Backend: cerca de 10 arquivos: settings, `PlanProration` (novo), `SubscriptionCheckoutService`,
  `SubscriptionService` (`OnRenewalPaidAsync`, `AfterSubscriptionPurchasePaidAsync`),
  `PaymentReconciliationService`, `AgentFreezeService`, `AgentPlanService.PreviewAsync`, DTOs,
  migração e validador de pacotes.
- Frontend: cerca de 8 arquivos: tipos, wizard (`CheckoutPlanStep`, `OrderSummary`, `CheckoutPage`),
  página "Plano", histórico e seletor de pacotes.

## Constitution Check

| Regra | Situação |
|---|---|
| Clean Architecture; Asaas atrás de `IAsaasAppService` | ✅ |
| Colunas snake_case, `numeric`/`timestamp without time zone`, migração nomeada | ✅ data-model.md |
| Só o dono troca o plano (`[Authorize]` + checagem atual) | ✅ |
| `appsettings.*.json` de ambiente com o `devops-engineer` | ✅ R1 |
| Telas especificadas pelo `ux-designer` antes do código | ✅ |
| Stack fechada | ✅ |

**Re-check pós-design**: sem violações.

## Project Structure

```text
specs/035-plan-change-proration/
├── plan.md, research.md (R1–R7), data-model.md, quickstart.md
├── contracts/api.md, contracts/ui.md
└── checklists/requirements.md

backend/
├── AvaBot.DTO/Settings/PlansSettings.cs, PlanDTOs.cs (PlanPreviewInfo), PurchaseDTOs.cs
├── AvaBot.API/appsettings.json (TokenPacks)
├── AvaBot.Domain/Models/AgentPurchase.cs (ListAmount, ProrationCredit, ApplyAt)
├── AvaBot.Infra/Context/AvaBotContext.cs, Migrations/*_PlanChangeProration.cs, Repository/AgentPurchaseRepository.cs
├── AvaBot.Application/Services/Plans/PlanProration.cs (novo), AgentPlanService.cs (PreviewAsync)
├── AvaBot.Application/Services/Payments/SubscriptionCheckoutService.cs, SubscriptionService.cs,
│   PaymentReconciliationService.cs, AgentFreezeService.cs, TokenCheckoutService.cs
└── AvaBot.Tests/...

frontend/src/
├── types/plan.ts, types/purchase.ts
├── components/admin/payments/checkout/CheckoutPlanStep.tsx, OrderSummary.tsx, CheckoutPackStep.tsx
├── pages/admin/CheckoutPage.tsx, PlanPage.tsx
└── components/admin/plans/PurchaseHistoryTable.tsx, purchaseFormat.ts

docs/PLANS.md, docs/PAYMENTS.md
```

**Responsáveis**:
- `ux-designer`: design;
- `dotnet-developer`: backend;
- `frontend-react-developer`: frontend;
- `qa-developer`: testes;
- `analyst`: docs;
- `devops-engineer`: `appsettings.*.json` de ambiente, se tiverem `TokenPacks`.

## Complexity Tracking

Sem violações.
