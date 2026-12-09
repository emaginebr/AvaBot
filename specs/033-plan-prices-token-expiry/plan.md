# Implementation Plan: Novos preços, consultoria no Max e tokens de IA com validade

**Branch**: `033-plan-prices-token-expiry` | **Date**: 2026-12-09 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/033-plan-prices-token-expiry/spec.md`

## Summary

**Preços e catálogo**
- Pro passa a R$ 199, Business a R$ 399 e Business + BI a R$ 990.
- O Max ganha o item informativo "Consultoria personalizada", com uma dica acessível.

**Período do plano**
- O plano deixa de seguir o mês do calendário. Cada pagamento confirmado abre um período de 30 dias
  (anual: 12 períodos), contado da data da confirmação. Um pagamento antecipado cola o período novo no
  anterior.
- A assinatura do Asaas continua, com a próxima cobrança reposicionada a cada pagamento
  (`nextDueDate`).
- Sem pagamento até o vencimento, a conta fica **congelada**: o agente para em todos os canais e o
  painel continua aberto. O congelamento substitui a tolerância de 7 dias com queda para o Gratuito.

**Tokens**
- Os tokens viram **lotes com validade**. Cada pagamento do plano dá um lote que vence junto com o
  período; cada pacote comprado dá um lote de 30 dias.
- O consumo sai do lote que expira primeiro. O saldo avulso sem validade deixa de existir.

**Telas**
- A página nova "Tokens de IA" (abaixo de "Modelos de IA") reúne o saldo, a compra e a tabela de lotes.
- "Modelos de IA" deixa de mostrar tokens.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend).

**Primary Dependencies**:
- Backend: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `IOptions` (`Plans` e
  `Payments`), Asaas REST v3 já integrado (feature 032, `UpdateSubscriptionAsync` com `nextDueDate` e
  `updatePendingPayments`), `BackgroundService` de conciliação que já existe.
- Frontend: React Router 7, Zustand 5, Tailwind 4, sonner 2.
- **Nenhuma dependência nova.**

**Storage**: PostgreSQL. Migração `PlanPeriodsAndTokenLots`:
- tabela nova `avabot_agent_token_lots`;
- remoção de `avabot_agents.extra_token_balance`;
- sem conversão de dados (spec FR-006).

**Testing**:
- xUnit + Moq em `AvaBot.Tests`:
  - `PlanPeriod` (datas, antecipado, atrasado, anual);
  - consumo por expiração e excedente perdoado;
  - congelamento derivado;
  - lotes criados e revogados em cada evento de pagamento;
  - preços e `consulting` do catálogo.
- `AvaBot.Tests.API`: compila (sem banco local).
- Frontend: `tsc`, lint e build.
- Quickstart no Sandbox.

**Target Platform**: API Linux em contêiner no cluster `do-nyc2-emagine-k8s`; homologação com o Asaas
Sandbox.

**Project Type**: web (backend + frontend).

**Performance Goals**:
- Um lote vencido deixa de contar em até 1 minuto (na prática, na hora: o filtro é por
  `expires_at > now`).
- O débito trava só os lotes do agente, numa transação curta.

**Constraints**:
- Valores em `decimal`.
- Datas de período em dias de Brasília, gravadas em UTC.
- O débito nunca derruba a resposta já entregue.
- O saldo nunca fica negativo.
- Nenhum dado de cartão guardado (feature 032 inalterada).

**Scale/Scope**:
- Backend: ~20 arquivos:
  - catálogo, settings e validadores;
  - entidade e repositório de lotes, migração;
  - `PlanPeriod`, `TokenQuotaService`, `PaymentApplyService`, `SubscriptionService`;
  - política de congelamento e checagens nos canais;
  - DTOs, `PlanController`/`AiConfigController`, emails.
- Frontend: ~12 arquivos:
  - página, resumo, tabela, `InfoTooltip`, aviso de congelamento;
  - menu, rota, tipos e service;
  - ajustes em `PlanCard`, `SubscriptionCard`, Dashboard e "Modelos de IA".
- Infra: `appsettings.json` (preços, `Consulting`, chaves de `Payments`).

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Situação |
|---|---|
| Skills obrigatórias (`dotnet-architecture` para a entidade de lotes, `react-architecture` para tipos/service/hook) | ✅ |
| Clean Architecture: entidade em `Domain`, repositório em `Infra` atrás de `Infra.Interfaces`, regras em `Application`, rotas na `API` | ✅ |
| EF Core único ORM; `avabot_agent_token_lots` em snake_case; FKs `fk_*` com `ClientSetNull`; `timestamp without time zone` | ✅ data-model.md |
| `FOR UPDATE` via SQL no EF (sem Dapper) | ✅ R6 |
| `[Authorize]` e filtro por membro nas rotas novas; compra só do dono | ✅ contracts/api.md |
| Emails: modelos embutidos, falha não desfaz a ação | ✅ R10 |
| Agentes não são excluídos; o congelamento não é suspensão (não altera `status`) | ✅ R4 |
| Stack fechada | ✅ nenhuma dependência nova |
| `appsettings.*.json` pelo `devops-engineer`; telas especificadas pelo `ux-designer` antes do código | ✅ R9, R11 |
| Commits `fix:` | ✅ |

**Re-check pós-design**: sem violações.

## Project Structure

### Documentation (this feature)

```text
specs/033-plan-prices-token-expiry/
├── plan.md
├── research.md          # R1–R11
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md
│   └── ui.md
├── checklists/requirements.md
└── tasks.md             # /speckit.tasks
```

### Source Code

```text
backend/
├── AvaBot.DTO/
│   ├── Settings/PlansSettings.cs                 # Consulting; CreateDefault com preços novos
│   ├── Settings/PaymentsSettings.cs              # PlanPeriodDays, AnnualPeriods, PurchasedTokenValidityHours; sai OverdueGraceDays
│   ├── PlanDTOs.cs                               # PlanInfo.consulting; AgentPlanInfo.expiresOn/frozen/pendingPurchaseId
│   ├── AiConfigDTOs.cs                           # TokenQuotaInfo novo formato
│   ├── TokenLotDTOs.cs                           # TokenLotInfo, TokenLotPage
│   └── PaymentDTOs.cs                            # AgentSubscriptionInfo: sai graceEndsAt, entra frozen
├── AvaBot.Domain/Models/AgentTokenLot.cs (novo), Agent.cs (sai ExtraTokenBalance)
├── AvaBot.Infra.Interfaces/Repository/IAgentTokenLotRepository.cs (novo), IAgentTokenBalanceRepository.cs (enxuto)
├── AvaBot.Infra/
│   ├── Repository/AgentTokenLotRepository.cs     # saldo, débito com FOR UPDATE, listagem, revogação
│   ├── Repository/AgentTokenBalanceRepository.cs # só estatística do mês
│   ├── Context/AvaBotContext.cs
│   └── Migrations/*_PlanPeriodsAndTokenLots.cs
├── AvaBot.Application/
│   ├── Services/Plans/PlanPeriod.cs              # regra pura do período (R2)
│   ├── Services/Plans/AgentPlanPolicy.cs         # IsFrozen (R4)
│   ├── Services/Plans/TokenLotService.cs         # cria/revoga lotes, lista para a tela (R5)
│   ├── Services/AiConfig/TokenQuotaService.cs    # saldo e débito por lotes (R6)
│   ├── Services/Payments/PaymentApplyService.cs  # pacote → lote; estorno → revogação
│   ├── Services/Payments/SubscriptionService.cs  # período, lotes, nextDueDate, congelamento no lugar da tolerância
│   ├── Services/Payments/PaymentReconciliationService.cs # reajuste de nextDueDate; lembrete de congelado
│   ├── Services/Plans/AgentPlanService.cs, PlanChangeApplier.cs # sem cota mensal; expiresOn/frozen
│   ├── Services/TelegramService.cs, WhatsappService.cs # recusa quando congelado
│   ├── Services/Email/* e EmailTemplates/{payment-overdue,plan-changed,tokens-purchased,payment-pending}
│   └── DependencyInjection.cs
├── AvaBot.API/
│   ├── Controllers/AiConfigController.cs         # token-quota novo; GET token-lots
│   ├── Controllers/SessionController.cs, TelegramController.cs, WebSocket/ChatWebSocketHandler.cs # congelado
│   ├── Mcp/* (handler do token do agente)        # congelado
│   └── appsettings.json                          # devops-engineer
└── AvaBot.Tests/, AvaBot.Tests.API/

frontend/src/
├── types/aiConfig.ts, types/plan.ts, types/payment.ts, types/tokenLot.ts
├── Services/AiConfigService.ts (token-lots)
├── hooks/useTokenLots.ts, hooks/useTokenQuota.ts
├── components/ui/InfoTooltip.tsx
├── components/admin/tokens/TokenBalanceSummary.tsx, TokenLotsTable.tsx
├── components/admin/plans/FrozenPlanBanner.tsx, PlanCard.tsx, PlanPicker.tsx, TokenPacksCard.tsx, planFormat.ts
├── components/admin/payments/SubscriptionCard.tsx, checkout/OrderSummary.tsx, checkout/checkoutParams.ts
├── components/admin/AdminSidebar (menu), layout do admin (banner)
└── pages/admin/AiTokensPage.tsx (novo), AiModelsPage.tsx, DashboardPage.tsx, App.tsx

docs/PLANS.md, docs/PAYMENTS.md, docs/AI_MODELS.md, docs/EMAILS.md   # analyst
```

**Structure Decision**: web app existente, Clean Architecture do backend.

**Responsáveis**:
- `ux-designer`: especificação da página "Tokens de IA", da tabela, da `InfoTooltip` e do aviso de
  conta congelada (`specs/033-plan-prices-token-expiry/design/`);
- `dotnet-developer`: backend e emails;
- `frontend-react-developer`: frontend;
- `qa-developer`: testes;
- `devops-engineer`: `appsettings.json`;
- `analyst`: documentação.

## Complexity Tracking

Sem violações a justificar.
