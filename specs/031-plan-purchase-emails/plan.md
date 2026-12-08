# Implementation Plan: Emails e histórico de compras de planos e tokens

**Branch**: `031-plan-purchase-emails` | **Date**: 2026-12-08 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/031-plan-purchase-emails/spec.md`

## Summary

Cada troca de plano (upgrade, downgrade ou troca de ciclo) e cada compra de tokens avulsos passa a:
- gravar uma linha em `avabot_agent_purchases`, ligada ao **agente**, com o valor da época e a situação
  "Sem cobrança";
- pôr um email na fila para o dono, pelos dois modelos novos da feature 025.

O histórico de compras aparece em dois lugares:
- no cartão "Histórico de compras" da página de plano, para o agente selecionado;
- na página nova `/admin/purchases`, que junta os agentes de que o usuário é membro, com filtro por
  agente.

A carga inicial traz as trocas e os pacotes já feitos, com valor "—". Nada é cobrado.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend)

**Primary Dependencies**:
- Backend: ASP.NET Core 9, EF Core 9 + Npgsql, AutoMapper e o envio de email da feature 025
  (`EmailNotificationService`, `EmailQueue`, MailerSend, modelos embutidos).
- Frontend: React Router 7, Zustand 5, Tailwind 4, sonner 2.
- **Nenhuma dependência nova.**

**Storage**: PostgreSQL. A migração `AddAgentPurchases` cria a tabela `avabot_agent_purchases`, com o
índice `(agent_id, created_at desc)` e a carga inicial das trocas e dos pacotes existentes.

**Testing**:
- xUnit + Moq em `AvaBot.Tests`:
  - classificação upgrade/downgrade/ciclo;
  - valor por ciclo e no Gratuito;
  - linha gravada na troca e na compra;
  - nada gravado com o mesmo plano;
  - email na fila só para o dono, com os campos certos;
  - falha no email não derruba a ação;
  - serviço de listagem: membro, não membro, paginação, filtro da conta;
  - os modelos novos renderizam sem campo faltando, como os testes atuais dos modelos;
  - controllers.
- `AvaBot.Tests.API`: as duas rotas. Compilam, mas não rodam sem banco local.
- Frontend: `tsc`, `npm run lint` e build.

**Target Platform**: API Linux em contêiner no cluster `do-nyc2-emagine-k8s` (produção e homologação).

**Project Type**: web (backend + frontend).

**Performance Goals**:
- O histórico pagina pelo índice `(agent_id, created_at desc)`.
- A visão da conta filtra por `agent_id IN (agentes do membro)`.
- O email vai para a fila e não atrasa a resposta da troca.

**Constraints**:
- Nenhuma cobrança.
- A falha de email nunca desfaz a ação (constitution).
- Dados codificados no HTML do email.
- Nunca logar o corpo do email.

**Scale/Scope**:
- Backend: ~15 arquivos (entidade, enums, DTOs, repositório, serviço de compras, 2 modelos de email com
  3 arquivos cada, notificação, controller, migração).
- Frontend: ~6 arquivos (tipos, serviço, hook, tabela, página nova, cartão da página de plano, menu).
- 2 rotas novas, 2 alteradas sem mudança de contrato, 1 página nova.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Situação |
|---|---|
| Clean Architecture | ✅ entidade em `Domain`, repositório em `Infra`, serviços em `Application`, rotas na `API` |
| EF Core, `avabot_*` snake_case, FKs `fk_*` ClientSetNull, timestamps sem timezone | ✅ data-model.md |
| Emails transacionais: modelos embutidos, HTML codificado, falha não desfaz a ação, sem logar o corpo | ✅ R5/R6 |
| Envelope `Result`; `[Authorize]`; dados filtrados por membro | ✅ |
| FluentValidation nos DTOs de entrada | ✅ sem DTO de entrada novo; a paginação é validada no controller, como em `mcp-logs` |
| Stack fechada | ✅ nenhuma dependência nova |
| Arquivos de ambiente só pelo devops-engineer | ✅ nenhum muda (`App:PublicUrl` já existe) |
| Commits `fix:` | ✅ |

**Re-check pós-design**: sem violações.

## Project Structure

### Documentation (this feature)

```text
specs/031-plan-purchase-emails/
├── plan.md
├── research.md          # R1–R7
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md           # rotas e campos dos emails
│   └── ui.md
├── checklists/requirements.md
└── tasks.md             # /speckit.tasks
```

### Source Code

```text
backend/
├── AvaBot.DTO/PurchaseDTOs.cs                         # PurchaseType, PurchasePaymentStatus, AgentPurchaseInfo, AgentPurchaseListInfo
├── AvaBot.Domain/Models/AgentPurchase.cs
├── AvaBot.Infra.Interfaces/Repository/IAgentPurchaseRepository.cs
├── AvaBot.Infra/Repository/AgentPurchaseRepository.cs
├── AvaBot.Infra/Context/AvaBotContext.cs
├── AvaBot.Infra/Migrations/*_AddAgentPurchases.cs     # tabela, índice e carga inicial (SQL)
├── AvaBot.Application/
│   ├── EmailTemplates/plan-changed/{subject.txt,body.html,body.txt}
│   ├── EmailTemplates/tokens-purchased/{subject.txt,body.html,body.txt}
│   ├── Services/Email/EmailTemplate.cs                # 2 valores + campos
│   ├── Services/Email/EmailLinkBuilder.cs             # Plan(), Purchases()
│   ├── Services/Email/EmailNotificationService.cs     # EnqueuePlanChanged, EnqueueTokensPurchased
│   ├── Services/Plans/AgentPurchaseService.cs         # Record*, ListByAgent, ListForUser, Classify, Amount
│   ├── Services/Plans/AgentPlanService.cs             # grava a compra e põe o email na fila
│   ├── Services/Plans/TokenPackService.cs             # idem
│   └── DependencyInjection.cs
├── AvaBot.API/Controllers/PurchaseController.cs       # GET agents/{id}/purchases, GET me/purchases
├── AvaBot.Tests/, AvaBot.Tests.API/

frontend/src/
├── types/purchase.ts, Services/PurchaseService.ts, hooks/usePurchases.ts
├── components/admin/plans/PurchaseHistoryTable.tsx
├── components/admin/plans/PurchaseHistoryCard.tsx     # cartão da página de plano
├── pages/admin/PlanPage.tsx                           # troca o cartão "Histórico"
├── pages/admin/PurchasesPage.tsx                      # nova (/admin/purchases)
├── components/admin/layout/adminNav.ts                # item "Compras"
└── App.tsx                                            # rota

docs/EMAILS.md, docs/PLANS.md                          # analyst
```

**Structure Decision**: web app existente.

Responsáveis:
- `dotnet-developer`: backend e modelos de email;
- `frontend-react-developer`: frontend;
- `qa-developer`: testes;
- `analyst`: `docs/EMAILS.md` e `docs/PLANS.md`.

## Complexity Tracking

Sem violações a justificar.
