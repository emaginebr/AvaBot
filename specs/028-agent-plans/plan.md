# Implementation Plan: Planos dos agentes

**Branch**: `028-agent-plans` | **Date**: 2026-12-07 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/028-agent-plans/spec.md`

## Summary

Cada agente passa a ter um plano: Gratuito, Basic, Pro, Business, Business + BI ou Max, com ciclo
mensal ou anual (20% de desconto). O catálogo fica na configuração (`Plans`), e o agente guarda a chave
do plano, o ciclo e as datas, com histórico das trocas. Não há cobrança: escolher ou trocar vale na
hora.

Um serviço único (`IAgentPlanPolicy`) aplica as regras em todos os pontos de entrada:
- painel e API: 403 com a mensagem padrão e o plano mínimo;
- MCP: mesma mensagem, via `McpErrorMapper`;
- tempo de execução: webhooks do Telegram e do WhatsApp ignoram a mensagem, e o chat não oferece as
  ferramentas de Power BI. A configuração fica guardada e volta quando o plano volta.

Nome e imagem viram valores **efetivos**: no Gratuito, "Ava" e a imagem padrão, sem apagar o que o dono
escolheu. A imagem do agente é nova (tabela própria, até 2 MB).

A cota mensal da feature 027 passa a vir do plano (0 a 10 milhões). Tokens avulsos, em pacotes de 1, 5
ou 10 milhões, ficam num saldo do agente que não expira e é usado depois do mensal. Todos os agentes
existentes vão para o Max.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend)

**Primary Dependencies**: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper,
`IOptions` (catálogo `Plans`), `ModelContextProtocol.AspNetCore` 2.2.0 (já na API); frontend com React
Router 7, Zustand 5, Tailwind 4, sonner 2. **Nenhuma dependência nova.**

**Storage**: PostgreSQL. Migração `AddAgentPlans`:
- 5 colunas em `avabot_agents` (`plan_key`, `billing_cycle`, `plan_started_at`, `plan_renews_at`,
  `extra_token_balance`);
- 3 tabelas novas: `avabot_agent_plan_changes`, `avabot_agent_token_packs`, `avabot_agent_images`;
- carga: agentes existentes no Max e cota do mês corrente em 10 milhões.

**Testing**:
- xUnit + Moq em `AvaBot.Tests`: política de plano (todas as combinações plano × recurso), troca e
  `lostFeatures`, débito mensal → avulso, validação da imagem pelos bytes, nome efetivo, MCP e
  webhooks com plano sem o recurso, validação do catálogo na subida;
- `AvaBot.Tests.API`: rotas novas e 403 nas rotas de integração (precisam de banco);
- frontend: `npm run lint` e `tsc`.

**Target Platform**: API Linux em contêiner no cluster `do-nyc2-emagine-k8s` (produção e homologação).

**Project Type**: web (backend + frontend).

**Performance Goals**: a regra do plano lê colunas do agente já carregado (sem consulta extra); o
débito avulso acrescenta no máximo 1 `UPDATE` por rodada, só quando o mensal acabou. Imagem servida com
`ETag` e cache de 5 minutos.

**Constraints**:
- Nenhum agente existente perde integração na implantação (SC-006).
- Troca de plano não apaga configuração (SC-004).
- Regras iguais no painel, na API e no MCP (SC-002).
- Sem cobrança, sem dados de pagamento.

**Scale/Scope**: ~30 arquivos de backend e ~15 de frontend; 9 rotas novas, 1 página nova, 1
componente de trava e mudanças em 4 páginas existentes.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Situação |
|---|---|
| Clean Architecture (DTO → Domain → Infra.Interfaces → Infra → Application → API) | ✅ Enums e settings em `AvaBot.DTO`; entidades em `Domain`; repositórios em `Infra`; política e serviços em `Application` |
| EF Core único ORM; tabelas `avabot_*` snake_case; FKs `fk_*` `ClientSetNull`; timestamps sem timezone | ✅ ver data-model.md |
| FluentValidation nos DTOs de entrada | ✅ `AgentPlanChangeInfoValidator`, `TokenPackInfoValidator`, `AgentInsertInfoValidator` (plano e ciclo) |
| Envelope `Result` (`sucesso`, `mensagem`, `erros`, `dados`) | ✅ |
| Isolamento por membro; ações sensíveis só do dono | ✅ troca de plano, pacotes e imagem só do dono, como suspender/reativar |
| Agentes não são excluídos | ✅ planos não excluem nem suspendem agentes |
| Nenhuma credencial devolvida pela API ou MCP | ✅ nada novo de credencial |
| Stack fechada | ✅ nenhuma dependência nova; imagem no PostgreSQL, sem storage novo |
| Frontend: Fetch em `Services/`, stores Zustand, `interface`, arrow functions, Tailwind, pt-BR | ✅ `usePlanStore`, `PlanService` |
| Arquivos de ambiente pelo `devops-engineer` | ✅ seção `Plans` no `appsettings.json` (base); ambientes só sobrescrevem se precisarem |
| Commits `fix:` | ✅ |

**Re-check pós-design**: sem violações. Nenhuma emenda da constitution é necessária.

## Project Structure

### Documentation (this feature)

```text
specs/028-agent-plans/
├── plan.md
├── research.md          # R1–R10
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md           # REST, webhooks e MCP
│   └── ui.md            # cadastro, página Plano, travas, tokens avulsos, imagem
├── checklists/requirements.md
└── tasks.md             # /speckit.tasks
```

### Source Code

```text
backend/
├── AvaBot.DTO/
│   ├── PlanEnums.cs                         # BillingCycle, PlanFeature, PlanChangeReason (novo)
│   ├── PlanDTOs.cs                          # PlanInfo, PlanCatalogInfo, AgentPlanInfo, AgentPlanChangeInfo, PlanPreviewInfo, TokenPackInfo (novo)
│   ├── Settings/PlansSettings.cs            # catálogo + TokenPacks (novo)
│   ├── Settings/AvaBotModelsSettings.cs     # sai MonthlyTokenQuota
│   ├── AgentDTOs.cs                         # planKey/billingCycle no InsertInfo; planKey, planName, displayName, imageUrl, features no AgentInfo
│   ├── AiConfigDTOs.cs                      # TokenQuotaInfo com mensal/avulso
│   └── McpDTOs.cs                           # plano e mcp no resumo do agente
├── AvaBot.Domain/Models/
│   ├── Agent.cs                             # PlanKey, BillingCycle, PlanStartedAt, PlanRenewsAt, ExtraTokenBalance
│   ├── AgentPlanChange.cs, AgentTokenPack.cs, AgentImage.cs   # novos
├── AvaBot.Infra.Interfaces/Repository/
│   ├── IAgentPlanChangeRepository.cs, IAgentTokenPackRepository.cs, IAgentImageRepository.cs
│   └── IAgentTokenBalanceRepository.cs      # SetQuotaAsync, DebitExtraAsync
├── AvaBot.Infra/
│   ├── Repository/AgentPlanChangeRepository.cs, AgentTokenPackRepository.cs, AgentImageRepository.cs
│   ├── Repository/AgentTokenBalanceRepository.cs
│   ├── Context/AvaBotContext.cs
│   └── Migrations/*_AddAgentPlans.cs
├── AvaBot.Application/
│   ├── Services/Plans/AgentPlanPolicy.cs    # IAgentPlanPolicy: Get, Ensure, MinimumPlanFor, EffectiveName
│   ├── Services/Plans/AgentPlanService.cs   # catálogo, plano do agente, preview, troca, histórico
│   ├── Services/Plans/TokenPackService.cs
│   ├── Services/Plans/AgentImageService.cs  # validação por bytes, ETag
│   ├── Services/Plans/PlanFeatureUnavailableException.cs
│   ├── Services/AiConfig/TokenQuotaService.cs  # cota do plano, débito mensal → avulso
│   ├── Services/AgentService.cs             # plano na criação, nome no Gratuito, campos de Telegram
│   ├── Services/TelegramService.cs, WhatsappService.cs, PowerBIService.cs, PowerBIToolProvider.cs
│   └── DependencyInjection.cs               # PlansSettings com ValidateOnStart
├── AvaBot.API/
│   ├── Controllers/PlanController.cs        # plans, agents/{id}/plan(+preview), token-packs
│   ├── Controllers/AgentImageController.cs  # PUT/DELETE agents/{id}/image, GET agents/{slug}/image
│   ├── Controllers/AgentController.cs, TelegramController.cs, WhatsappController.cs,
│   │   WhatsappAccessController.cs, PowerBIController.cs   # 403 de plano
│   ├── Validators/AgentInsertInfoValidator.cs, AgentPlanChangeInfoValidator.cs, TokenPackInfoValidator.cs
│   ├── Mcp/McpAgentAccess.cs                # resolve agente + Ensure(Mcp) (novo)
│   ├── Mcp/McpErrorMapper.cs
│   ├── Mcp/Tools/*.cs                       # usam McpAgentAccess; criar_agente com plano
│   └── appsettings.json                     # seção Plans (devops-engineer)
├── AvaBot.Tests/                            # política, serviços, MCP, webhooks, validadores
└── AvaBot.Tests.API/                        # rotas novas e 403

frontend/src/
├── types/plan.ts                            # PlanInfo, AgentPlanInfo, PlanPreview, TokenPack, PlanFeature
├── Services/PlanService.ts, AgentImageService.ts
├── stores/usePlanStore.ts                   # catálogo
├── hooks/useAgentPlan.ts, useTokenPacks.ts
├── components/admin/plans/PlanCards.tsx     # cartões + alternância mensal/anual
├── components/admin/plans/PlanLock.tsx
├── components/admin/plans/TokenPacksCard.tsx
├── components/admin/AgentImageField.tsx
├── pages/admin/PlanPage.tsx                 # nova (/admin/plan)
├── pages/admin/AgentFormPage.tsx, components/admin/AgentForm.tsx   # plano no cadastro, Gratuito
├── pages/admin/TelegramBotPage.tsx, WhatsappPage.tsx, PowerBIPage.tsx, McpKeysPage.tsx  # PlanLock
├── pages/admin/AiModelsPage.tsx, components/admin/ai/QuotaCard.tsx  # mensal + avulso
├── components/chat/*                        # displayName e imageUrl
├── components/admin/layout/adminNav.ts      # item Plano, cadeados
└── App.tsx                                  # rota /admin/plan
```

**Structure Decision**: web app existente (`backend/` + `frontend/`); nenhuma pasta nova de topo.
Responsáveis: `dotnet-developer` (backend), `frontend-react-developer` (frontend), `qa-developer`
(testes), `devops-engineer` (`appsettings.json`), `analyst` (`docs/PLANS.md`, README).

## Complexity Tracking

Nenhuma violação da constitution a justificar.
