---
description: "Tarefas da feature 031: emails e histórico de compras de planos e tokens"
---

# Tasks: Emails e histórico de compras de planos e tokens

**Input**: Design documents from `/specs/031-plan-purchase-emails/`

**Prerequisites**: plan.md, spec.md, research.md (R1–R7), data-model.md, contracts/api.md, contracts/ui.md,
quickstart.md

**Tests**: incluídos (o plano define testes xUnit no `AvaBot.Tests` e no `AvaBot.Tests.API`).

**Responsáveis**:

| Agente | Tarefas |
|---|---|
| `dotnet-developer` | backend e modelos de email: T001–T017 |
| `frontend-react-developer` | frontend: T018–T025 |
| `qa-developer` | testes: T026–T031 |
| `analyst` | docs: T032 |

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente).
- **[Story]**: história da spec. US1 = email de troca de plano; US2 = email de compra de tokens; US3 =
  histórico de compras.

---

## Phase 1: Setup

Sem tarefas: o projeto, a fila de email e os modelos embutidos (`EmailTemplates\**\*.html;*.txt` no
`AvaBot.Application.csproj`) já existem.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: registro de compras, usado por todas as histórias.

**⚠️ CRITICAL**: as histórias só começam depois desta fase.

- [X] T001 [P] Criar `backend/AvaBot.DTO/PurchaseDTOs.cs`:
  - enum `PurchaseType` (`Upgrade = 1`, `Downgrade = 2`, `CycleChange = 3`, `TokenPack = 4`), serializado
    como `upgrade`, `downgrade`, `cycle_change` e `token_pack`;
  - enum `PurchasePaymentStatus` (`NotCharged = 1`), serializado como `not_charged`;
  - `AgentPurchaseInfo` e `AgentPurchaseListInfo`, no formato de `contracts/api.md`.
  - Na serialização, siga o padrão dos enums de `PlanEnums.cs`: conversor ou `ToKey()`.
- [X] T002 [P] Criar `backend/AvaBot.Domain/Models/AgentPurchase.cs` com os campos de `data-model.md` e as
  navegações `Agent` e `User`.
- [X] T003 Mapear `AgentPurchase` em `backend/AvaBot.Infra/Context/AvaBotContext.cs`:
  - tabela `avabot_agent_purchases` e PK `avabot_agent_purchases_pkey`;
  - colunas snake_case, `numeric(12,2)` e `timestamp without time zone`;
  - FKs `fk_agent_purchase_agent` e `fk_agent_purchase_user`, ambas `ClientSetNull`;
  - índice `ix_agent_purchases_agent_created` em `(agent_id, created_at)`, descendente em `created_at`.
- [X] T004 [P] Criar `backend/AvaBot.Infra.Interfaces/Repository/IAgentPurchaseRepository.cs` com:
  - `AddAsync`;
  - `ListByAgentAsync(agentId, page, pageSize)`, que devolve itens com `Agent` e `User` mais o total;
  - `ListByAgentsAsync(IReadOnlyCollection<long> agentIds, page, pageSize)`, com o mesmo retorno.
- [X] T005 Criar `backend/AvaBot.Infra/Repository/AgentPurchaseRepository.cs`:
  - ordem por `created_at desc` e depois por `agent_purchase_id desc`;
  - `AsNoTracking`, `Include` de `Agent` e `User`;
  - `Count` e `Skip`/`Take`.
  - Registrar o repositório no DI do projeto, no mesmo lugar dos outros repositórios.
- [X] T006 Gerar a migração `AddAgentPurchases`, de dentro de `backend/`, com `dotnet ef migrations add
  AddAgentPurchases --project AvaBot.Infra --startup-project AvaBot.API`. No `Up`, depois de criar a
  tabela, acrescentar a carga inicial (R2) com `migrationBuilder.Sql`:
  - `INSERT ... SELECT` de `avabot_agent_plan_changes` com `reason = 2`:
    - `type` por `CASE` da ordem das chaves `free=1, basic=2, pro=3, business=4, business_bi=5, max=6`:
      destino maior que origem = 1, menor = 2, igual = 3;
    - nomes dos planos por `CASE`: Gratuito, Basic, Pro, Business, Business + BI e Max;
    - `billing_cycle` da troca, `user_id = changed_by_user_id` e `created_at` da troca;
    - `amount` nulo, `currency = 'BRL'` e `payment_status = 1`;
  - `INSERT ... SELECT` de `avabot_agent_token_packs`:
    - `type = 4`, `tokens`, `user_id = added_by_user_id` e `created_at` do pacote;
    - `amount` nulo, `currency = 'BRL'` e `payment_status = 1`.
  - Conferir os nomes reais das colunas no `AvaBotContext` e o snapshot, e confirmar que a migração não
    traz mudanças espúrias.
- [X] T007 Criar `backend/AvaBot.Application/Services/Plans/AgentPurchaseService.cs`:
  - `static PurchaseType Classify(PlanDefinition from, PlanDefinition to, BillingCycle fromCycle, BillingCycle toCycle)`,
    pela ordem dos planos (R4);
  - `static decimal Amount(PlanDefinition plan, BillingCycle cycle)`: `MonthlyPrice` no mensal e
    `AnnualTotalPrice` no anual; Gratuito = 0 (R3);
  - `Task<AgentPurchase> RecordPlanChangeAsync(Agent agent, PlanDefinition from, PlanDefinition to, BillingCycle fromCycle, BillingCycle toCycle, long userId, DateTime now)`;
  - `Task<AgentPurchase> RecordTokenPackAsync(Agent agent, long tokens, long userId, DateTime now)`, com
    `Amount` nulo;
  - `Task<AgentPurchaseListInfo> ListByAgentAsync(long agentId, long userId, int page, int pageSize)`:
    exige ser membro, com o mesmo método de acesso de `AgentService.GetAccessibleByIdAsync`, e lança
    `KeyNotFoundException` para quem não é membro;
  - `Task<AgentPurchaseListInfo> ListForUserAsync(long userId, long? agentId, int page, int pageSize)`:
    junta os agentes de que o usuário é membro hoje; um `agentId` fora dessa lista devolve uma lista vazia.
  - A paginação é saneada assim: `page >= 1` e `pageSize` entre 1 e 50, com padrão 20.
  - Registrar o serviço em `backend/AvaBot.Application/DependencyInjection.cs`.

**Checkpoint**: solução compila (`dotnet build AvaBot.sln`).

---

## Phase 3: User Story 1 - Email ao trocar de plano (Priority: P1) 🎯 MVP

**Goal**: cada troca de plano grava a compra e põe na fila o email de upgrade, downgrade ou troca de
ciclo para o dono.

**Independent Test**: trocar Basic → Business e receber o email "Upgrade de plano" (quickstart 1–3).

- [X] T008 [US1] Criar os modelos `backend/AvaBot.Application/EmailTemplates/plan-changed/subject.txt`,
  `body.html` e `body.txt`, seguindo `EmailTemplates/README.md`, o padrão de `agent-suspended` e o texto
  de `contracts/api.md`:
  - assunto: `{{changeLabel}}: {{agentName}} agora está no plano {{toPlan}}`;
  - corpo:
    - saudação com `{{userName}}`;
    - `{{fromPlan}}` → `{{toPlan}}`, `{{cycleLabel}}`, `{{amountLabel}}` e `{{featuresSummary}}`;
    - "Feito por {{actorName}} em {{changedAt}}.";
    - a frase "Nenhuma cobrança foi feita. A cobrança será ativada em breve, e você será avisado antes.";
    - botão "Ver o plano" (`{{planUrl}}`) e link "Histórico de compras" (`{{purchasesUrl}}`).
  - Tudo em pt-BR com acento.
- [X] T009 [US1] Em `backend/AvaBot.Application/Services/Email/EmailTemplate.cs`:
  - acrescentar `PlanChanged` (pasta `plan-changed`), com os campos `userName`, `agentName`,
    `changeLabel`, `fromPlan`, `toPlan`, `cycleLabel`, `amountLabel`, `featuresSummary`, `actorName`,
    `changedAt`, `planUrl` e `purchasesUrl`;
  - acrescentar `TokensPurchased` (pasta `tokens-purchased`), com os campos `userName`, `agentName`,
    `tokensLabel`, `extraBalanceLabel`, `actorName`, `purchasedAt`, `planUrl` e `purchasesUrl`.
- [X] T010 [P] [US1] Acrescentar `Plan()` → `{BaseUrl}/admin/plan` e `Purchases()` → `{BaseUrl}/admin/purchases`
  em `backend/AvaBot.Application/Services/Email/EmailLinkBuilder.cs`.
- [X] T011 [US1] Em `backend/AvaBot.Application/Services/Email/EmailNotificationService.cs` (interface e
  classe), criar `EnqueuePlanChanged(User owner, Agent agent, AgentPurchase purchase, PlanDefinition from, PlanDefinition to, IReadOnlyList<PlanFeature> gained, IReadOnlyList<PlanFeature> lost, string actorName)`.
  Ele nunca lança: captura os erros e registra com `LogNotifyError`. Os campos:
  - `changeLabel`: "Upgrade de plano", "Downgrade de plano" ou "Troca de ciclo";
  - `cycleLabel`: "mensal" ou "anual (20% de desconto)"; o percentual vem do plano;
  - `amountLabel`: "R$ 990,00 por mês", "R$ 9.504,00 por ano" ou "Gratuito", no formato pt-BR;
  - `featuresSummary`:
    - com ganhos: "Recursos liberados: X e Y.";
    - com perdas: "Recursos desligados: X. As configurações continuam guardadas e voltam se você mudar
      de plano de novo.";
    - com ganhos e perdas, as duas frases;
    - sem mudança: "Os recursos do plano não mudam.".
  - Os nomes dos recursos em pt-BR: Nome e imagem personalizados, Telegram, WhatsApp, Power BI, MCP. Se
    já existir um mapa de nomes de recursos (por exemplo, em `PlanFeatureUnavailableException`),
    reaproveitar.
- [X] T012 [US1] Em `backend/AvaBot.Application/Services/Plans/AgentPlanService.cs`, no `ChangeAsync`,
  depois de `_planChanges.AddAsync` e do ajuste da cota:
  1. chamar `AgentPurchaseService.RecordPlanChangeAsync`;
  2. calcular `gained` (recursos do destino que a origem não tem, pelo `PlanDefinition`) e `lost` (o
     `lost` já calculado ou a diferença de recursos);
  3. buscar o dono (`IUserRepository`; hoje o dono é o `userId`);
  4. chamar `EnqueuePlanChanged`.
  - Mesmo plano e ciclo continuam saindo antes, sem gravar nada e sem email.
  - Injetar as dependências novas nos construtores e manter o construtor com `Func<DateTime>`.

**Checkpoint**: US1 funcional.

---

## Phase 4: User Story 2 - Email ao comprar tokens (Priority: P1)

**Goal**: cada compra de tokens grava a compra e põe o email na fila para o dono.

**Independent Test**: comprar 5 milhões de tokens e receber o email com a quantidade e o saldo avulso
(quickstart 4).

- [X] T013 [P] [US2] Criar os modelos `backend/AvaBot.Application/EmailTemplates/tokens-purchased/subject.txt`,
  `body.html` e `body.txt`:
  - assunto: `Tokens adicionados ao agente {{agentName}}`;
  - corpo:
    - `{{tokensLabel}}` adicionados;
    - saldo avulso `{{extraBalanceLabel}}`;
    - "Feito por {{actorName}} em {{purchasedAt}}.";
    - a mesma frase de não cobrança;
    - botão "Ver o plano" e link "Histórico de compras".
- [X] T014 [US2] Em `backend/AvaBot.Application/Services/Email/EmailNotificationService.cs`, criar
  `EnqueueTokensPurchased(User owner, Agent agent, long tokens, long extraBalance, string actorName, DateTime purchasedAtUtc)`.
  Os rótulos `tokensLabel` ("5.000.000 tokens") e `extraBalanceLabel` ("6.000.000 tokens avulsos") usam
  separador de milhar pt-BR. O método nunca lança.
- [X] T015 [US2] Em `backend/AvaBot.Application/Services/Plans/TokenPackService.cs`, no `AddAsync`,
  depois de `_packs.AddAsync`:
  1. chamar `RecordTokenPackAsync`;
  2. ler o saldo avulso resultante, que já vem no `TokenQuotaInfo` devolvido;
  3. chamar `EnqueueTokensPurchased` para o dono.

**Checkpoint**: US1 e US2 funcionais.

---

## Phase 5: User Story 3 - Histórico de compras na tela (Priority: P2)

**Goal**: histórico por agente na página de plano e da conta na página "Compras".

**Independent Test**: depois de uma troca e de uma compra, ver as duas linhas nos dois lugares
(quickstart 5–7).

### Backend (US3)

- [X] T016 [US3] Criar `backend/AvaBot.API/Controllers/PurchaseController.cs` (`[Authorize]`), com:
  - `GET agents/{id:long}/purchases?page&pageSize`, que chama `ListByAgentAsync`; não membro → 404
    "Agente nao encontrado", como nas outras rotas;
  - `GET me/purchases?agentId&page&pageSize`, que chama `ListForUserAsync`;
  - erros com o mesmo padrão `Failure` dos controllers de plano.
- [X] T017 [US3] Conferir em `AgentPurchaseService` o mapeamento de `AgentPurchaseInfo`: `agentName`, os
  nomes de plano guardados, `billingCycle` com `ToKey()`, `createdBy` com o nome do usuário (nulo se ele
  foi removido) e `amount` nulo preservado.

### Frontend (US3)

- [X] T018 [P] [US3] Criar `frontend/src/types/purchase.ts` com `PurchaseType`, `PurchasePaymentStatus`,
  `AgentPurchaseInfo` e `AgentPurchaseListInfo`, conforme `contracts/api.md`.
- [X] T019 [US3] Criar `frontend/src/Services/PurchaseService.ts` com `listByAgent(agentId, page,
  pageSize)` e `listMine(agentId | null, page, pageSize)`, no padrão dos services existentes: `Result`,
  `AuthService.getAuthHeaders` e logs `[PurchaseService]`.
- [X] T020 [US3] Criar `frontend/src/hooks/usePurchases.ts`:
  - `useAgentPurchases(agentId)` e `usePurchases(agentId | null)`;
  - estado `items`, `page`, `total`, `loading` e `error`, mais `setPage` e `reload`;
  - recarregar quando o agente mudar.
- [X] T021 [US3] Criar `frontend/src/components/admin/plans/PurchaseHistoryTable.tsx`, seguindo
  `contracts/ui.md`:
  - `DataTable` com Data, Agente (opcional pela prop `showAgent`), Tipo (badges), Descrição, Valor
    (`R$` pt-BR ou "—"), Por e Pagamento ("Sem cobrança");
  - paginação "1–20 de 43" com Anterior e Próxima;
  - estados vazio e de erro;
  - nota "A cobrança ainda não está ativa: nenhuma compra foi cobrada.".
  - Descrições:
    - upgrade e downgrade: "Basic → Business, mensal";
    - troca de ciclo: "Pro, mensal → anual", ou só o ciclo novo quando a origem não vier;
    - tokens: "5.000.000 tokens".
- [X] T022 [US3] Criar `frontend/src/components/admin/plans/PurchaseHistoryCard.tsx`:
  - título "Histórico de compras";
  - subtítulo "Trocas de plano e tokens avulsos deste agente.";
  - a tabela sem a coluna Agente e o link "Ver todas as compras" para `/admin/purchases`.
  - Em `frontend/src/pages/admin/PlanPage.tsx`, trocar o cartão "Histórico" pelo `PurchaseHistoryCard`,
    removendo as colunas e os rótulos de histórico que ficarem sem uso.
- [X] T023 [US3] Criar `frontend/src/pages/admin/PurchasesPage.tsx`:
  - título "Compras";
  - subtítulo "Trocas de plano e tokens avulsos de todos os seus agentes.";
  - select "Agente" com "Todos os agentes" e os agentes do `useAgentStore`, sincronizado com
    `?agentId=`;
  - `PurchaseHistoryTable` com `showAgent`.
- [X] T024 [US3] Em `frontend/src/components/admin/layout/adminNav.ts`, acrescentar
  `{ id: 'compras', label: 'Compras', to: '/admin/purchases', icon: 'card', requiresAgent: false }` no
  grupo da conta, ao lado de "Minha conta", e ajustar o breadcrumb, se houver mapa de títulos.
- [X] T025 [US3] Registrar a rota `/admin/purchases` em `frontend/src/App.tsx`, dentro do `AdminLayout`.

**Checkpoint**: as três histórias funcionam.

---

## Phase 6: Testes

- [X] T026 [P] Criar `backend/AvaBot.Tests/Application/Services/Plans/AgentPurchaseServiceTest.cs` com:
  - `Classify`: upgrade, downgrade, troca de ciclo e plano inativo pela ordem;
  - `Amount`: mensal, anual e Gratuito = 0;
  - `RecordPlanChangeAsync` e `RecordTokenPackAsync`: campos gravados e valor nulo nos tokens;
  - `ListByAgentAsync`: membro, não membro (404) e paginação saneada;
  - `ListForUserAsync`: só agentes de que é membro, filtro válido e filtro de outro agente (vazio).
- [X] T027 [P] Atualizar `backend/AvaBot.Tests/Application/Services/Plans/AgentPlanServiceTest.cs`:
  - a troca grava a compra e põe o email com o rótulo certo;
  - mesmo plano e ciclo não gravam nem enviam;
  - a falha no email (mock lança dentro do serviço de notificação) não derruba a troca.
- [X] T028 [P] Atualizar `backend/AvaBot.Tests/Application/Services/Plans/TokenPackServiceTest.cs`: a
  compra grava a compra e põe o email na fila com a quantidade e o saldo.
- [X] T029 [P] Atualizar `backend/AvaBot.Tests/Application/Services/Email/EmailNotificationServiceTest.cs`
  e `EmailTemplateRendererTest.cs`:
  - os rótulos (`changeLabel`, `amountLabel`, `featuresSummary` e os de tokens);
  - um envio só, para o dono;
  - os dois modelos novos renderizam sem campo faltando e codificam o HTML;
  - o assunto sai em uma linha.
- [X] T030 [P] Criar `backend/AvaBot.Tests/API/Controllers/PurchaseControllerTest.cs`: as duas rotas,
  com 200, 404, paginação e filtro.
- [X] T031 [P] Criar `backend/AvaBot.Tests.API/Controllers/PurchaseTest.cs` com o fluxo do quickstart:
  - trocar o plano, comprar tokens e listar por agente e na conta;
  - mesmo plano não grava.
  - Os testes compilam, mas não rodam sem banco local.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T032 [P] Atualizar `docs/EMAILS.md`, com os dois emails novos, campos e gatilhos, e
  `docs/PLANS.md`, com o histórico de compras, as rotas e a carga inicial.
- [X] T033 Verificação final:
  - de dentro de `backend/`: `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests`;
  - de dentro de `frontend/`: `npx tsc -b`, `npm run lint` (sem problemas novos) e `npm run build`.
- [ ] T034 Validar o `quickstart.md` em homologação, depois do deploy, que só acontece a pedido do
  usuário.

---

## Dependencies & Execution Order

1. **Foundational (T001–T007)** vem antes de tudo.
   - T001, T002 e T004 podem rodar em paralelo.
   - Depois: T003 → T005 → T006 → T007.
2. **US1 (T008–T012)**:
   - T008, T009 e T010 podem rodar em paralelo;
   - T011 depende de T009 e T010;
   - T012 depende de T007 e T011.
3. **US2 (T013–T015)** depende de T009 e T010.
   - T014 vem depois de T011, porque os dois mexem no mesmo arquivo.
4. **US3**:
   - backend: T016 e T017 dependem de T007;
   - frontend: T018 → T019 → T020 → T021 → T022/T023 → T024/T025, a partir do contrato e em paralelo com
     o backend.
5. **Testes (T026–T031)** vêm depois do código das histórias.
6. **Polish (T032–T034)** vem por último. T034 depende do deploy.

## Parallel Example

```text
dotnet-developer:          T001–T007 → T008–T012 → T013–T015 → T016–T017
frontend-react-developer:  T018 → T019 → T020 → T021 → T022 → T023 → T024 → T025
analyst:                   T032 (a partir de contracts/ e research.md)
```

## Implementation Strategy

1. **MVP**: Foundational e US1 (email de troca de plano, com a compra gravada).
2. **US2**: email de compra de tokens.
3. **US3**: histórico por agente e da conta.
4. **Testes e verificação**; deploy em homologação a pedido do usuário.
