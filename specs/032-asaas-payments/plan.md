# Implementation Plan: Pagamento de planos e tokens (PIX, boleto e cartão)

**Branch**: `032-asaas-payments` | **Date**: 2026-12-08 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/032-asaas-payments/spec.md`

## Summary

O AvaBot passa a cobrar pelo Asaas (skill `dotnet-asaas`, API REST v3).

- **Formas de pagamento**: PIX, boleto e cartão de crédito. O cartão é preenchido no próprio painel e
  repassado ao Asaas pela API, sem redirecionamento e sem guardar dados sensíveis.
- **Tokens**: pagamento avulso, com o preço calculado como US$ 0,30 por milhão × 3 × cotação fixa
  (padrão R$ 5,50).
- **Planos**: assinatura recorrente no Asaas. O plano muda só no primeiro pagamento confirmado.
  - Upgrade: assinatura nova.
  - Downgrade: agendado para a próxima renovação.
  - Cancelamento: o plano vale até o fim do período.
  - Atraso de 7 dias: o agente volta ao Gratuito.
- **Confirmação**: pelos avisos do Asaas (webhook autenticado e idempotente, com conferência do valor) e
  por uma conciliação periódica.
- **Histórico**: o histórico da feature 031 passa a mostrar a situação real do pagamento.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend).

**Primary Dependencies**:
- Backend: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `IHttpClientFactory`
  (Asaas REST v3, skill `dotnet-asaas`), `BackgroundService` (conciliação), `IOptions` (`Asaas`,
  `Payments`) e os emails transacionais da feature 025.
- Frontend: React Router 7, Zustand 5, Tailwind 4, sonner 2.
- **Nenhuma dependência nova.** O QR Code do PIX vem pronto do Asaas, em base64.

**Storage**: PostgreSQL. Migração `AddAsaasPayments`:
- colunas novas em `avabot_users` e `avabot_agent_purchases`;
- tabelas `avabot_agent_subscriptions` e `avabot_payment_events`.

**Testing**:
- xUnit + Moq em `AvaBot.Tests`, com `HttpMessageHandler` falso para o Asaas, mais um teste de vazamento
  de dados de cartão.
- `AvaBot.Tests.API`: compila (sem banco local).
- Frontend: `tsc`, lint e build.
- Sandbox do Asaas: quickstart.

**Target Platform**: API Linux em contêiner no cluster `do-nyc2-emagine-k8s`. Homologação usa o Sandbox
e produção o ambiente real.

**Project Type**: web (backend + frontend).

**Performance Goals**: confirmação visível em até 10 s depois do aviso (consulta a cada 3 s); aviso
perdido recuperado em até 30 min (conciliação a cada 10 min); resposta do webhook em menos de 1 s.

**Constraints**:
- **Cartão**: nenhum dado do cartão em banco, log, cache, fila ou resposta; nenhuma página do Asaas.
- **Avisos**: idempotentes, com conferência de situação e valor no Asaas antes de liberar.
- **Valores**: sempre em `decimal`.
- **Emails**: uma falha nunca desfaz a ação.
- **Secrets**: chave e token do Asaas só em secrets do cluster.

**Scale/Scope**:
- Backend: ~30 arquivos (Asaas: settings, DTOs, interface, implementação; 4 entidades/colunas;
  repositórios; serviços de checkout, assinatura, avisos e conciliação; 3 controllers; validadores;
  4 modelos de email novos; migração).
- Frontend: ~12 arquivos (tipos, services, hooks, diálogo de pagamento, formulário de cartão, painéis
  de PIX e boleto, cartão de assinatura, ajustes no plano, nos tokens e no histórico).
- Infra: seção nos `appsettings`, secrets e pipelines.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Situação |
|---|---|
| Skills obrigatórias (`dotnet-architecture`, `react-architecture`) e de apoio (`dotnet-asaas`, `dotnet-env`, `dotnet-fluent-validation`) | ✅ R1 |
| Clean Architecture: Asaas em `Infra` atrás de `Infra.Interfaces`; regras em `Application`; rotas na `API` | ✅ |
| EF Core único ORM; `avabot_*` snake_case; FKs `fk_*` `ClientSetNull`; timestamps sem timezone | ✅ data-model.md |
| Secrets nunca no Git, em logs ou no código; credenciais nunca devolvidas pela API | ✅ R4, R13 |
| `[Authorize]` e filtro por dono ou membro; webhook anônimo autenticado por token próprio, sem esquema de autenticação novo | ✅ contracts/api.md |
| Emails: modelos embutidos, HTML codificado, falha não desfaz a ação | ✅ R12 |
| Stack fechada | ✅ nenhuma dependência nova |
| Arquivos de ambiente e pipelines pelo `devops-engineer`; secrets e cluster só com confirmação do usuário | ✅ R13 |
| Commits `fix:` | ✅ |

**Re-check pós-design**: sem violações. O webhook anônimo não é um esquema de autenticação novo: é uma
rota com verificação de token, como o webhook do Telegram já existente.

## Project Structure

### Documentation (this feature)

```text
specs/032-asaas-payments/
├── plan.md
├── research.md          # R1–R14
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
│   ├── Settings/AsaasSettings.cs, Settings/PaymentsSettings.cs
│   ├── Asaas/AsaasDtos.cs                                   # DTOs camelCase do Asaas
│   ├── PaymentDTOs.cs                                       # PaymentMethod, checkout, cartão (ToString "***"), assinatura, billing profile
│   └── PurchaseDTOs.cs                                      # status e tipo novos, campos novos
├── AvaBot.Domain/Models/
│   ├── User.cs, AgentPurchase.cs                            # colunas novas
│   ├── AgentSubscription.cs, PaymentEvent.cs                # novas
├── AvaBot.Infra.Interfaces/
│   ├── AppServices/IAsaasAppService.cs
│   └── Repository/IAgentSubscriptionRepository.cs, IPaymentEventRepository.cs (+ IAgentPurchaseRepository)
├── AvaBot.Infra/
│   ├── AppServices/AsaasAppService.cs, AsaasException.cs
│   ├── Repository/AgentSubscriptionRepository.cs, PaymentEventRepository.cs
│   ├── Context/AvaBotContext.cs
│   └── Migrations/*_AddAsaasPayments.cs
├── AvaBot.Application/
│   ├── Services/Payments/
│   │   ├── TokenPricing.cs                                  # preço dos pacotes (R3)
│   │   ├── PaymentCustomerService.cs                        # CPF/CNPJ e cliente no Asaas (R11)
│   │   ├── TokenCheckoutService.cs                          # compra de tokens (R4)
│   │   ├── SubscriptionService.cs                           # assinatura (R6)
│   │   ├── PaymentApplyService.cs                           # aplica/reverte uma compra (uma vez só)
│   │   ├── PaymentWebhookService.cs                         # avisos (R7)
│   │   └── PaymentReconciliationService.cs                  # BackgroundService (R7, R9)
│   ├── Services/Plans/AgentPlanService.cs, TokenPackService.cs, AgentPurchaseService.cs   # adaptados
│   ├── Services/AgentService.cs                             # criação nasce no Gratuito (R10)
│   ├── Services/Email/*                                     # paymentNote e 4 emails novos (R12)
│   ├── EmailTemplates/{payment-pending,payment-overdue,plan-expired,subscription-required}/
│   └── DependencyInjection.cs                               # HttpClient "Asaas", options, serviços
├── AvaBot.API/
│   ├── Controllers/PaymentController.cs                     # billing-profile, subscription, purchases/{id}
│   ├── Controllers/AsaasWebhookController.cs
│   ├── Controllers/PlanController.cs                        # token-packs com pagamento; PUT plan adaptado
│   ├── Validators/PaymentInfoValidator.cs, CreditCardInfoValidator.cs, BillingProfileValidator.cs
│   ├── appsettings.json, appsettings.Production.json        # devops-engineer
└── AvaBot.Tests/, AvaBot.Tests.API/

frontend/src/
├── types/payment.ts, types/purchase.ts
├── Services/PaymentService.ts                               # não loga o corpo
├── hooks/usePaymentStatus.ts, hooks/useSubscription.ts
├── components/admin/payments/
│   ├── PaymentDialog.tsx, CreditCardForm.tsx, PixPanel.tsx, BoletoPanel.tsx, CpfCnpjField.tsx
│   └── SubscriptionCard.tsx
├── components/admin/plans/TokenPacksCard.tsx, PurchaseHistoryTable.tsx, PlanPicker.tsx
└── pages/admin/PlanPage.tsx, AgentFormPage.tsx

deploy/ e .github/workflows/deploy-*.yml                     # secrets ASAAS (devops-engineer)
docs/PAYMENTS.md, docs/PLANS.md, docs/EMAILS.md              # analyst
```

**Structure Decision**: web app existente, Clean Architecture do backend.

**Responsáveis**:
- `dotnet-developer`: backend e modelos de email;
- `frontend-react-developer`: frontend;
- `qa-developer`: testes;
- `devops-engineer`: appsettings, secrets e pipelines (secrets e cluster só com confirmação);
- `analyst`: documentação.

## Complexity Tracking

Sem violações a justificar.
