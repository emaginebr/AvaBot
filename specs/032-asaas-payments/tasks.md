---
description: "Tarefas da feature 032: pagamento de planos e tokens pelo Asaas"
---

# Tasks: Pagamento de planos e tokens (PIX, boleto e cartão)

**Input**: Design documents from `/specs/032-asaas-payments/`

**Prerequisites**: plan.md, spec.md, research.md (R1–R14), data-model.md, contracts/api.md, contracts/ui.md,
quickstart.md

**Tests**: incluídos (plan.md e research R14).

**Responsáveis**:

| Agente | Tarefas |
|---|---|
| `devops-engineer` | T001, T002, T055 |
| `dotnet-developer` | backend: T003–T020, T024–T027, T031–T034, T038–T046, T050–T051 |
| `frontend-react-developer` | frontend: T021–T023, T028–T030, T035–T037, T047–T049, T052–T053 |
| `qa-developer` | T054 |
| `analyst` | T056 |

Regras que valem para **todas** as tarefas (research R4):
- nenhum dado de cartão (número, CVV, validade) em banco, log, cache, fila, exceção ou resposta;
- os logs registram só ids (`pay_`, `sub_`, `cus_`, `evt_`), situação e valor;
- CPF/CNPJ sempre mascarado nos logs;
- valores em `decimal`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente).
- **[Story]**: história da spec.
  - US1: tokens com PIX (P1);
  - US2: cartão de crédito sem sair do painel (P1);
  - US3: boleto (P2);
  - US4: assinatura recorrente do plano (P1);
  - US5: acompanhar pagamentos e assinatura (P3).

---

## Phase 1: Setup

- [X] T001 [P] Configuração versionada, sem segredos (`devops-engineer`, skill `dotnet-env`):
  - em `backend/AvaBot.API/appsettings.json`:
    - seção `Asaas` (`Environment: "Sandbox"`, `ApiKey: ""`, `ApiUrl: ""`, `WebhookToken: ""`,
      `UserAgent: "AvaBot"`, `TimeoutSeconds: 30`);
    - seção `Payments` (`TokenCostUsdPerMillion: 0.30`, `TokenMarkup: 3`, `UsdBrlRate: 5.50`,
      `MinimumChargeBrl: 5.00`, `PixExpirationHours: 24`, `BoletoDueDays: 3`, `OverdueGraceDays: 7`,
      `OverdueSecondNoticeDays: 3`, `SubscriptionInviteDays: 7`);
  - em `backend/AvaBot.API/appsettings.Production.json`: `Asaas: { Environment: "Production" }`.
  - **Não** tocar em `appsettings.Development.json` (arquivo do usuário).
- [X] T002 [P] Pipelines (`devops-engineer`). **Não criar secrets no GitHub nem mexer no cluster sem
  confirmação do usuário.**
  - `.github/workflows/deploy-prod.yml`:
    - mapear os secrets opcionais `AVABOT_ASAAS_API_KEY` → `Asaas__ApiKey` e
      `AVABOT_ASAAS_WEBHOOK_TOKEN` → `Asaas__WebhookToken` no Secret da API, no mesmo padrão do
      `AVABOT_MAILERSEND_API_TOKEN`; sem eles, o pagamento fica desligado e a pipeline passa;
    - recusar uma chave que não comece com `$aact_prod_`.
  - `.github/workflows/deploy-homolog.yml`:
    - mapear `AVABOT_HOMOLOG_ASAAS_API_KEY` e `AVABOT_HOMOLOG_ASAAS_WEBHOOK_TOKEN`;
    - recusar valores iguais aos de produção;
    - recusar uma chave `$aact_prod_` em homologação.
  - Documentar os secrets em `deploy/k8s/README.md`.

---

## Phase 2: Foundational (Blocking Prerequisites)

**⚠️ CRITICAL**: nenhuma história começa antes desta fase.

### Cliente Asaas (skill `dotnet-asaas`, seções 2–5, R1/R2)

- [X] T003 [P] Criar `backend/AvaBot.DTO/Settings/AsaasSettings.cs`, como na seção 2 da skill:
  - `Environment` (Sandbox/Production), `ApiKey`, `ApiUrl`, `WebhookToken`, `UserAgent` e
    `TimeoutSeconds`;
  - `ResolveApiUrl()`;
  - `IsConfigured` (`ApiKey` não vazio);
  - `Validate()`, que **só roda com a chave presente**: a chave tem de bater com o ambiente
    (`$aact_hmlg_` ↔ Sandbox, `$aact_prod_` ↔ Production), o `WebhookToken` é obrigatório, a URL tem de
    ser HTTPS, e as mensagens nunca contêm o valor da chave.
  - No mesmo lote, criar `backend/AvaBot.DTO/Settings/PaymentsSettings.cs` com os campos da seção
    `Payments` (T001).
- [X] T004 [P] Criar `backend/AvaBot.DTO/Asaas/AsaasDtos.cs`, com os DTOs camelCase da skill (seção 2):
  - customer, payment request/info, `AsaasBillingType` (`PIX`, `BOLETO`, `CREDIT_CARD`);
  - `AsaasCreditCard` e `AsaasCreditCardHolderInfo`, os dois com `ToString()` devolvendo `"***"`;
  - pixQrCode, identificationField, `AsaasErrorResponse` e `AsaasWebhookEvent`;
  - subscription request/info, mais `AsaasSubscriptionUpdateRequest` (`value`, `cycle`,
    `updatePendingPayments`) e `AsaasPaymentList` (`data[]`, `totalCount`).
- [X] T005 Criar `backend/AvaBot.Infra.Interfaces/AppServices/IAsaasAppService.cs`, com:
  - `IsConfigured`;
  - clientes: `FindCustomerByCpfCnpjAsync`, `CreateCustomerAsync`;
  - cobranças: `CreatePaymentAsync`, `GetPaymentAsync` (404 → null), `DeletePaymentAsync`,
    `GetPixQrCodeAsync`, `GetBoletoAsync`;
  - assinaturas: `CreateSubscriptionAsync`, `UpdateSubscriptionAsync`, `DeleteSubscriptionAsync`,
    `ListSubscriptionPaymentsAsync`, `UpdateSubscriptionCreditCardAsync`.
  - Criar também `AsaasException`, com `StatusCode`, `ErrorCodes`, `IsTransient`, `IsMisconfigured` e
    `IsCardRefused`. A mensagem é fixa; nunca carrega o corpo da resposta.
- [X] T006 Criar `backend/AvaBot.Infra/AppServices/AsaasAppService.cs`, como na seção 4 da skill:
  - cliente `IHttpClientFactory` com nome `"Asaas"`, header `access_token` por requisição e JSON
    camelCase sem nulos;
  - mapear 400/401/403/404/429/5xx/timeout;
  - `remoteIp` obrigatório no cartão;
  - CPF só com dígitos;
  - sem chave, lançar `AsaasException` (IsMisconfigured) sem chamar a rede;
  - **nunca** logar corpo de requisição nem de resposta: só o método, a rota sem query, o status e os
    ids;
  - rotas das assinaturas: `PUT subscriptions/{id}`, `GET subscriptions/{id}/payments` e
    `PUT subscriptions/{id}/creditCard`.
- [X] T007 Registrar tudo em `backend/AvaBot.Application/DependencyInjection.cs`:
  - `Configure<AsaasSettings>` e `Configure<PaymentsSettings>`;
  - a validação da subida chama `AsaasSettings.Validate()` só quando `IsConfigured`;
  - `AddHttpClient("Asaas")`, com `BaseAddress` de `ResolveApiUrl()`, timeout e `User-Agent`;
  - `IAsaasAppService` → `AsaasAppService`.

### Dados (data-model.md)

- [X] T008 [P] Atualizar `backend/AvaBot.DTO/PurchaseDTOs.cs`:
  - `PurchaseType.Renewal = 5` (`renewal`);
  - `PurchasePaymentStatus`: `Pending=2` … `Review=8`, com `ToKey()` e `Parse`;
  - campos novos em `AgentPurchaseInfo` (contracts/api.md): `paymentMethod`, `card`, `dueDate`,
    `paidAt`, `canReopen` e `canCancel`.
- [X] T009 [P] Criar `backend/AvaBot.DTO/PaymentDTOs.cs`, com:
  - `PaymentMethod` (`pix`, `boleto`, `credit_card`);
  - `PaymentInfo`, `CreditCardInfo` e `CreditCardHolderInfo`, os dois últimos com `ToString()` = `"***"`;
  - `PaymentCheckoutInfo`, com `PixDisplayInfo`, `BoletoDisplayInfo` e `CardSummaryInfo`;
  - `TokenPackPriceInfo` e `PaymentsAvailabilityInfo`;
  - `BillingProfileInfo` e `BillingProfileUpdateInfo`;
  - `AgentSubscriptionInfo`, `SubscriptionCheckoutInfo` e `SubscriptionCardUpdateInfo`;
  - enum `AgentSubscriptionStatus`.
- [X] T010 [P] Criar `backend/AvaBot.Domain/Models/AgentSubscription.cs` e `PaymentEvent.cs`. Acrescentar
  as propriedades novas em `User.cs` (`CpfCnpj`, `AsaasCustomerId`) e em `AgentPurchase.cs`
  (`PaymentMethod`, `AsaasPaymentId`, `AgentSubscriptionId` com a navegação, `DueDate`, `PaidAt`,
  `CardBrand`, `CardLast4`, `StatusCheckedAt`, `AppliedAt`).
- [X] T011 Mapear em `backend/AvaBot.Infra/Context/AvaBotContext.cs`:
  - as colunas novas;
  - as tabelas `avabot_agent_subscriptions` e `avabot_payment_events`;
  - as FKs `fk_agent_purchase_subscription`, `fk_agent_subscription_agent` e
    `fk_agent_subscription_user` (`ClientSetNull`);
  - os índices `ux_agent_purchases_asaas_payment` (único, filtro `asaas_payment_id IS NOT NULL`),
    `ix_agent_subscriptions_agent`, `ux_agent_subscriptions_agent_active` (único, filtro
    `status IN (2,3)`) e `ux_payment_events_event`.
- [X] T012 [P] Criar os repositórios, cada um com interface em `backend/AvaBot.Infra.Interfaces/Repository/`
  e implementação em `backend/AvaBot.Infra/Repository/`:
  - `IAgentSubscriptionRepository`: `GetActiveByAgentAsync`, `GetPendingByAgentAsync`,
    `GetByAsaasIdAsync`, `AddAsync`, `UpdateAsync`, `ListOverdueAsync(today)` e
    `ListCanceledEndingAsync(now)`;
  - `IPaymentEventRepository`: `TryAddAsync(eventId, …)`, que devolve false se já existir;
  - em `IAgentPurchaseRepository`, acrescentar `GetByIdAsync`, `GetByAsaasPaymentIdAsync`,
    `UpdateAsync`, `ListPendingAsync(olderThan)` e `GetPendingTokenPackAsync(agentId, tokens)`.
  - Acrescentar no repositório de usuário `UpdateBillingAsync(userId, cpfCnpj, asaasCustomerId)`.
  - Registrar tudo no DI.
- [X] T013 Gerar a migração `AddAsaasPayments`, de dentro de `backend/`, com `dotnet ef migrations add
  AddAsaasPayments --project AvaBot.Infra --startup-project AvaBot.API`. Conferir o snapshot e ver que
  não há mudanças espúrias.

### Serviços de base

- [X] T014 [P] Criar `backend/AvaBot.Application/Services/Payments/TokenPricing.cs` (R3):
  - `PriceUsd(tokens)` e `PriceBrl(tokens)`, com `Math.Round(…, 2, MidpointRounding.AwayFromZero)`;
  - `List(packs)`, que devolve `TokenPackPriceInfo` com `available` e `unavailableReason` "Valor abaixo
    do mínimo de R$ 5,00 para pagamento." (valor formatado em pt-BR).
- [X] T015 [P] Criar `backend/AvaBot.Application/Services/Payments/CpfCnpj.cs`, com `Normalize`,
  `IsValid` (dígitos verificadores de CPF e CNPJ) e `Mask` (`***.456.789-**` e
  `**.345.678/0001-**`).
- [X] T016 Criar `backend/AvaBot.Application/Services/Payments/PaymentCustomerService.cs` (R11):
  - `GetProfileAsync` e `UpdateProfileAsync`, com validação e devolvendo o CPF/CNPJ mascarado;
  - `EnsureCustomerAsync(user, cpfCnpj?)`: reaproveita o `AsaasCustomerId`; sem ele, busca por CPF e,
    se não achar, cria com `notificationDisabled: true`; depois grava o id.
- [X] T017 Criar `backend/AvaBot.Application/Services/Payments/PaymentApplyService.cs`, o núcleo que aplica
  uma compra uma única vez:
  - `ApplyAsync(purchase, asaasPayment)`:
    - só aplica com situação `CONFIRMED` ou `RECEIVED` e `applied_at` nulo;
    - **confere o valor**: valor diferente → `Review` e log, sem aplicar;
    - pacote de tokens: chama `AddExtraAsync` e grava o `AgentTokenPack`;
    - plano: aplica pela rotina da feature 031 (agente, histórico, cota) via um método interno novo
      `AgentPlanService.ApplyPaidChangeAsync`;
    - renovação: chamada do `SubscriptionService`;
    - marca `Paid`, `paid_at`, `applied_at`, bandeira e final do cartão;
    - tudo numa transação `IUnitOfWork`; o email entra na fila depois.
  - `MarkAsync(purchase, status)`: `Refused`, `Expired`, `Canceled`.
  - `RevertAsync(purchase)`: `Refunded`.
    - tokens: debita do saldo avulso o menor valor entre os tokens do pacote e o saldo atual
      (`DebitExtraAsync`);
    - plano: cancela a assinatura com `ends_at` e avisa por email.
- [X] T018 Criar `backend/AvaBot.Application/Services/Payments/PaymentWebhookService.cs` (R7):
  - `HandleAsync(AsaasWebhookEvent)`:
    - `TryAddAsync(event.Id)`: se o evento for repetido, sai com `duplicate`;
    - localiza a compra pelo `payment.id` (ou pelo `externalReference`);
    - sem compra, `PAYMENT_CREATED` de uma assinatura conhecida delega ao `SubscriptionService` (US4);
    - **confere no Asaas** (`GetPaymentAsync`) antes de aplicar;
    - escolhe a ação pela tabela de eventos do R7;
    - grava o `outcome`;
    - nunca lança: erro vira `outcome = error`.
- [X] T019 Criar `backend/AvaBot.API/Controllers/AsaasWebhookController.cs`:
  - rota `webhooks/asaas`, `[AllowAnonymous]`, como na seção 7 da skill;
  - compara o token em tempo constante; ausente ou errado → `401`;
  - sempre `200` depois de validar;
  - não loga o corpo.
- [X] T020 Criar `backend/AvaBot.Application/Services/Payments/PaymentQueryService.cs` e as rotas
  `GET purchases/{purchaseId}/payment` e `POST purchases/{purchaseId}/cancel` em
  `backend/AvaBot.API/Controllers/PaymentController.cs`:
  - membros leem e só o dono cancela; quem não é membro recebe `404`;
  - **atualização da situação**: com a compra pendente há mais de 1 minuto e `status_checked_at` com
    mais de 30 segundos, consulta o Asaas e aplica pela T017;
  - lê o PIX ou o boleto do Asaas para montar o `PaymentCheckoutInfo`;
  - mesmo controller: rotas `GET` e `PUT me/billing-profile`;
  - o validador `BillingProfileValidator` fica em `backend/AvaBot.API/Validators/`.
- [X] T021 [P] Frontend, criar `frontend/src/types/payment.ts` conforme `contracts/api.md`, e atualizar
  `frontend/src/types/purchase.ts` com as situações, o tipo `renewal`, a forma de pagamento e o resumo
  do cartão.
- [X] T022 Frontend, criar `frontend/src/Services/PaymentService.ts`, com:
  - `getBillingProfile`, `updateBillingProfile`;
  - `getPayment(purchaseId)`, `cancelPayment`;
  - `buyTokens(agentId, tokens, payment)`;
  - `getSubscription`, `subscribe`, `cancelSubscription`, `updateSubscriptionCard`.
  - Segue o padrão dos services do projeto, mas **nunca loga o corpo nem o erro bruto** em chamadas
    com cartão; os logs usam só "[PaymentService] <operação> falhou (status)".
- [X] T023 Frontend, criar `frontend/src/hooks/usePaymentStatus.ts`:
  - consulta `getPayment` a cada 3 s, enquanto a compra está `pending`, por até 30 minutos;
  - para ao desmontar e ao chegar numa situação final.

**Checkpoint**: compila (`dotnet build AvaBot.sln`, `npx tsc -b`). O webhook responde 401 sem token.

---

## Phase 3: User Story 1 - Comprar tokens com PIX (Priority: P1) 🎯 MVP

**Goal**: comprar um pacote com PIX, ver o QR Code e o crédito ser liberado na confirmação.

**Independent Test**: quickstart 1–3.

- [X] T024 [US1] Criar `backend/AvaBot.Application/Services/Payments/TokenCheckoutService.cs`, com
  `StartAsync(agentId, userId, tokens, PaymentInfo, remoteIp)`:
  1. **Verificações**: só o dono compra; o pagamento precisa estar ligado (senão
     `PaymentUnavailableException` → 503); o pacote precisa estar no catálogo e acima do mínimo.
  2. **Compra pendente do mesmo pacote**: devolve a existente (`409` com o checkout dela).
  3. **Cobrança**: `EnsureCustomerAsync`; grava a compra `Pending`, do tipo `TokenPack`, com o valor da
     T014; cria a cobrança PIX com `externalReference = "purchase:{id}"` e vencimento em
     `PixExpirationHours`; grava o `asaas_payment_id` **antes** de responder.
  4. **Resposta**: lê o QR Code e devolve o `PaymentCheckoutInfo`.
  - **Falha do Asaas**: a compra fica `Canceled` e a resposta é `503`.
- [X] T025 [US1] Em `backend/AvaBot.Application/Services/Plans/TokenPackService.cs` e
  `backend/AvaBot.API/Controllers/PlanController.cs`, trocar o `POST agents/{id}/token-packs`:
  - o corpo passa a ser `{ tokens, payment }`, com o validador `TokenPackPurchaseValidator`;
  - a rota chama o `TokenCheckoutService`, e o crédito direto sai do fluxo público (fica só na T017);
  - o `GET plans` ganha `tokenPackPrices` e `payments` (T014).
- [X] T026 [US1] Emails em `backend/AvaBot.Application/Services/Email/` e
  `EmailTemplates/tokens-purchased/`:
  - campo `paymentNote` no lugar da frase fixa de "Nenhuma cobrança foi feita";
  - `EnqueueTokensPurchased` passa a ser chamado pela T017, só na confirmação, com "Pagamento
    confirmado por PIX em 08/12/2026 15:30.".
- [X] T027 [US1] Em `backend/AvaBot.Application/Services/Plans/AgentPurchaseService.cs`, mapear os campos
  novos do histórico (`paymentStatus`, `paymentMethod`, `card`, `dueDate`, `paidAt`, `canReopen`,
  `canCancel`). `canCancel` só vale para o dono.
- [X] T028 [P] [US1] Criar `frontend/src/components/admin/payments/CpfCnpjField.tsx` (máscara e
  validação) e `PixPanel.tsx` (QR Code em base64, "Copiar código PIX" com toast, valor e validade), com
  os textos do `contracts/ui.md`.
- [X] T029 [US1] Criar `frontend/src/components/admin/payments/PaymentDialog.tsx`:
  - etapas: pagador (CPF/CNPJ, se faltar) → forma de pagamento (abas; nesta história só PIX ativo) →
    resultado;
  - usa o `usePaymentStatus`;
  - estados de confirmado, expirado ("Gerar novo PIX") e erro;
  - "Cancelar pagamento" com confirmação.
- [X] T030 [US1] Em `frontend/src/components/admin/plans/TokenPacksCard.tsx`:
  - preço em R$ (e US$ na dica) por pacote;
  - pacote indisponível desabilitado, com o motivo;
  - o botão "Comprar" abre o `PaymentDialog`;
  - pagamento desligado: botão desabilitado, com "Pagamento indisponível no momento.";
  - membros não veem o botão.

**Checkpoint**: compra de tokens com PIX de ponta a ponta no Sandbox.

---

## Phase 4: User Story 2 - Cartão de crédito sem sair do painel (Priority: P1)

**Goal**: pagar com cartão no próprio painel, com aprovação na hora e nenhum dado sensível guardado.

**Independent Test**: quickstart 4, 5 e 13.

- [X] T031 [US2] Criar `backend/AvaBot.API/Validators/CreditCardInfoValidator.cs` e
  `CreditCardHolderInfoValidator.cs`, e incluí-los no `PaymentInfoValidator`:
  - cartão: Luhn, 13 a 19 dígitos, mês, validade não vencida, CCV de 3 ou 4 dígitos;
  - titular: CPF/CNPJ, CEP com 8 dígitos e email;
  - mensagens fixas, **sem `{PropertyValue}`**;
  - `CascadeMode.Stop`.
- [X] T032 [US2] Cartão no `TokenCheckoutService` (T024):
  - `billingType = CREDIT_CARD`, com `creditCard`, `creditCardHolderInfo` e `remoteIp` (de
    `HttpContext.Connection.RemoteIpAddress`, passado pelo controller);
  - **resposta do Asaas**:
    - `CONFIRMED`: aplica pela T017 na mesma requisição e responde `paid`;
    - `400` de recusa: compra `Refused` e `402` "Pagamento recusado pelo emissor do cartão.";
    - outros `400`: mensagem fixa "Não foi possível processar o cartão. Confira os dados.";
  - grava só a bandeira e o final devolvidos pelo Asaas, não o `creditCardToken`;
  - o objeto do cartão não é guardado em nenhum campo nem passado a logger.
- [X] T033 [US2] Revisar a API para garantir que o cartão não vaza:
  - **Corpo das requisições**: confirmar que nenhum middleware, filtro ou `UseHttpLogging` loga o corpo
    em `backend/AvaBot.API/Program.cs`. Se houver, excluir as rotas de pagamento.
  - **Erros de model binding**: `InvalidModelStateResponseFactory`, ou um filtro nas rotas de pagamento,
    não devolve os valores tentados.
  - **Exceções**: os `catch` dos controllers de pagamento respondem com mensagens fixas, e não com
    `ex.Message` de exceções do Asaas.
- [X] T034 [US2] Emails: a `paymentNote` do cartão sai como "Pagamento confirmado no cartão VISA final
  1234 em …".
- [X] T035 [P] [US2] Criar `frontend/src/components/admin/payments/CreditCardForm.tsx`:
  - campos e máscaras do `contracts/ui.md`, com bandeira detectada pelo prefixo e Luhn no cliente;
  - `autocomplete` `cc-number`, `cc-name`, `cc-exp` e `cc-csc`;
  - titular preenchido com o nome e o email da conta;
  - **estado local apenas**, limpo ao desmontar e depois do envio (número e CVV limpos também na
    recusa);
  - nenhum `console.*` com dados;
  - nota de privacidade;
  - botão "Pagar R$ X" desabilitado durante o envio.
- [X] T036 [US2] Ligar a aba "Cartão de crédito" no `PaymentDialog.tsx`: tela de sucesso imediato e de
  recusa, conforme o `contracts/ui.md`.
- [X] T037 [US2] Conferir que os dados do cartão não entram no `useAgentStore` nem em outro store, no
  localStorage ou no sessionStorage. Busca no código por `localStorage` e `persist` perto dos componentes
  de pagamento.

**Checkpoint**: tokens com cartão de teste aprovado e recusado no Sandbox, sem nenhum dado do cartão no
banco nem nos logs.

---

## Phase 5: User Story 4 - Assinatura recorrente do plano (Priority: P1)

**Goal**: assinar planos com PIX, boleto ou cartão. O plano muda só no primeiro pagamento, com renovação
automática, downgrade agendado, cancelamento e tratamento de atraso.

**Independent Test**: quickstart 7–11.

- [X] T038 [US4] Criar `backend/AvaBot.Application/Services/Payments/SubscriptionService.cs` (R6). Método
  `StartAsync(agentId, userId, planKey, cycle, confirm, PaymentInfo, remoteIp)`:
  1. **Verificações**: só o dono; plano pago e ativo; o mesmo controle de perda de recursos do
     `AgentPlanService.LostFeaturesAsync` (`409` sem `confirm`); se já houver uma assinatura `Pending`,
     `409` com o `pendingPurchaseId`.
  2. **Assinatura**: `EnsureCustomerAsync`; grava a `AgentSubscription` `Pending`; cria a assinatura no
     Asaas com `externalReference = "agent-subscription:{id}"`, `cycle` `MONTHLY` ou `YEARLY`, valor do
     catálogo, e `nextDueDate` de hoje (hoje + `BoletoDueDays` no boleto). No cartão, envia `creditCard`,
     `creditCardHolderInfo` e `remoteIp`.
  3. **Primeira cobrança**: lê a primeira cobrança (`ListSubscriptionPaymentsAsync`) e grava a compra
     `Pending` do tipo `Upgrade` ou `CycleChange`, com `agent_subscription_id`.
  4. **Cartão já confirmado**: aplica na hora.
  - **Recusa**: assinatura `Failed` e compra `Refused`.
- [X] T039 [US4] Ativação no `SubscriptionService`, chamada pela T017 quando a compra paga pertence a uma
  assinatura `Pending`:
  - a assinatura fica `Active`, com `next_due_date`;
  - o plano é aplicado (`ApplyPaidChangeAsync`);
  - a assinatura anterior do agente é apagada no Asaas e marcada `Replaced`;
  - tudo numa transação;
  - o email de troca de plano sai com a `paymentNote`.
- [X] T040 [US4] Renovação no `SubscriptionService`:
  - **`PAYMENT_CREATED`** de uma assinatura `Active` ou `Overdue`: grava a compra `Pending` do tipo
    `Renewal` e envia o email `payment-pending` (PIX e boleto).
  - **Confirmação de uma renovação**:
    - estende `plan_started_at` e `plan_renews_at` por um ciclo;
    - aplica `scheduled_plan_key` e `scheduled_billing_cycle`, se houver, e limpa os dois;
    - ajusta a cota do mês;
    - volta a assinatura para `Active`;
    - zera `overdue_since` e `overdue_notices`.
- [X] T041 [US4] Downgrade e cancelamento:
  - `ScheduleChangeAsync` (downgrade pago, ou troca de anual para mensal): grava o agendamento e chama
    `UpdateSubscriptionAsync` com o novo valor e ciclo e `updatePendingPayments=false`.
  - `CancelAsync`:
    - apaga a assinatura no Asaas;
    - marca `Canceled`, `canceled_at` e `ends_at = plan_renews_at`;
    - cancela as compras pendentes dela;
    - envia o email da feature 031 com a `paymentNote` de cancelamento.
  - `UpdateCardAsync`: chama `UpdateSubscriptionCreditCardAsync` e grava só a bandeira e o final.
- [X] T042 [US4] Em `backend/AvaBot.Application/Services/Plans/AgentPlanService.cs`:
  - `ChangeAsync`:
    - upgrade, troca de mensal para anual ou plano pago sem assinatura → `PaymentRequiredException`
      (`402`, `requiresPayment`);
    - downgrade pago → `SubscriptionService.ScheduleChangeAsync`, e o `AgentPlanInfo` traz `scheduled`;
    - Gratuito → `CancelAsync`; sem assinatura, troca direta, como hoje.
  - Extrair a aplicação atual (transação da feature 031) para `ApplyPaidChangeAsync`, usada pela T017.
- [X] T043 [US4] Em `backend/AvaBot.Application/Services/AgentService.cs` (R10): a criação com plano pago
  grava o Gratuito, e a resposta traz `requiresPayment` com o plano e o ciclo pedidos (campo novo no DTO
  de resposta da criação).
- [X] T044 [US4] Criar `backend/AvaBot.Application/Services/Payments/PaymentReconciliationService.cs`
  (`BackgroundService`, registrado no DI):
  - **a cada 10 minutos**: compras `Pending` com mais de 5 minutos → `GetPaymentAsync` → aplica ou marca
    pela T017.
  - **uma vez por dia**, às 06:00 UTC:
    - (a) assinaturas em atraso: aviso no vencimento (pelo webhook `PAYMENT_OVERDUE` ou pela rotina) e
      segundo aviso com `OverdueSecondNoticeDays` de atraso, controlados por `overdue_notices`; com
      `OverdueGraceDays` de atraso, Gratuito pela rotina de downgrade (configurações guardadas), apaga
      a assinatura no Asaas, `Canceled`, email `plan-expired`;
    - (b) assinaturas `Canceled` com `ends_at` passado: Gratuito e email `plan-expired`;
    - (c) agentes em plano pago sem assinatura (R9): email `subscription-required` com
      `SubscriptionInviteDays` de antecedência e Gratuito em `plan_renews_at`.
  - Cada item é tratado isoladamente: um erro não para os outros.
  - O lock é por `IServiceScopeFactory`, como os outros `BackgroundService` do projeto.
- [X] T045 [US4] Modelos de email novos em `backend/AvaBot.Application/EmailTemplates/`:
  `payment-pending/`, `payment-overdue/`, `plan-expired/` e `subscription-required/`, cada um com
  `subject.txt`, `body.html` e `body.txt`, em pt-BR com acento, com link para `/admin/plan`.
  - Registrar os modelos em `EmailTemplate.cs` (campos) e em `EmailNotificationService` (`Enqueue*`, que
    nunca lançam).
  - Para o pagamento pendente, o email traz o link para o painel, nunca para a página do Asaas.
- [X] T046 [US4] Na rota de assinatura, em `backend/AvaBot.API/Controllers/PaymentController.cs`:
  - rotas `GET`, `POST` e `DELETE agents/{id}/subscription` e `PUT agents/{id}/subscription/card`, com o
    validador `SubscriptionCheckoutValidator`;
  - em `PlanController`, tratar `PaymentRequiredException` → `402`.
- [X] T047 [P] [US4] Criar `frontend/src/hooks/useSubscription.ts` e
  `frontend/src/components/admin/payments/SubscriptionCard.tsx`, com as situações, o downgrade agendado,
  o alerta de atraso com "Pagar agora", o aviso de agente antigo sem assinatura com "Assinar", "Trocar
  cartão" (`CreditCardForm` num diálogo) e "Cancelar assinatura" com confirmação. Só o dono vê as ações.
- [X] T048 [US4] Em `frontend/src/pages/admin/PlanPage.tsx` e
  `frontend/src/components/admin/plans/PlanPicker.tsx`:
  - incluir o `SubscriptionCard` acima do histórico;
  - botões por caso: upgrade "Assinar e pagar" abre o `PaymentDialog` em modo assinatura; downgrade
    "Agendar troca", com resumo; Gratuito "Cancelar assinatura";
  - tratar o `402 requiresPayment`.
- [X] T049 [US4] Em `frontend/src/pages/admin/AgentFormPage.tsx`: quando a criação responder
  `requiresPayment`, navegar para `/admin/plan` com o diálogo de assinatura do plano escolhido aberto
  (parâmetro na URL).

**Checkpoint**: assinatura com cartão e com PIX, downgrade agendado e cancelamento no Sandbox.

---

## Phase 6: User Story 3 - Boleto (Priority: P2)

**Goal**: pagar tokens e assinaturas com boleto.

**Independent Test**: quickstart 6.

- [X] T050 [US3] Boleto no `TokenCheckoutService` e no `SubscriptionService`:
  - `billingType = BOLETO`, com vencimento em hoje + `BoletoDueDays`;
  - a resposta traz `BoletoDisplayInfo` (`GetBoletoAsync`: linha digitável e `bankSlipUrl`);
  - `PAYMENT_OVERDUE` de um boleto avulso → `Expired`.
- [X] T051 [US3] Ajustar a `paymentNote` para o boleto ("Pagamento confirmado por boleto em …").
- [X] T052 [P] [US3] Criar `frontend/src/components/admin/payments/BoletoPanel.tsx` (linha digitável com
  "Copiar", "Baixar boleto (PDF)", vencimento e aviso de compensação) e ligar a aba "Boleto" no
  `PaymentDialog.tsx`.

**Checkpoint**: boleto de ponta a ponta no Sandbox.

---

## Phase 7: User Story 5 - Acompanhar pagamentos (Priority: P3)

**Goal**: ver no histórico a situação e a forma de pagamento, reabrir o PIX ou o boleto e cancelar.

**Independent Test**: gerar um PIX, sair, reabrir pelo histórico e cancelar.

- [X] T053 [US5] Em `frontend/src/components/admin/plans/PurchaseHistoryTable.tsx`:
  - coluna "Pagamento" com as badges do `contracts/ui.md` e coluna "Forma";
  - tipo "Renovação";
  - ações "Ver PIX" e "Ver boleto" (abrem o `PaymentDialog` no resultado, por `purchaseId`) e
    "Cancelar" (só o dono);
  - nota nova do rodapé;
  - vale também em `frontend/src/pages/admin/PurchasesPage.tsx`.

---

## Phase 8: Testes

- [X] T054 Testes (`qa-developer`) em `backend/AvaBot.Tests/` e `backend/AvaBot.Tests.API/`:
  - **`AsaasSettingsTest`**: URL por ambiente, chave trocada de ambiente, mensagens sem a chave.
  - **`AsaasAppServiceTest`**, com `HttpMessageHandler` falso:
    - `access_token`, sem `Authorization`, camelCase sem nulos, `User-Agent`;
    - mapeamento 400/401/403/404/429/5xx/timeout;
    - cartão sem `remoteIp`;
    - sem chave, a rede não é chamada;
    - as rotas de assinatura.
  - **`TokenPricingTest`**: 1, 5 e 10 milhões com R$ 5,50; arredondamento; mínimo.
  - **`CpfCnpjTest`**.
  - **`PaymentCustomerServiceTest`**.
  - **`TokenCheckoutServiceTest`**:
    - PIX, cartão aprovado e recusado, boleto;
    - só o dono; pagamento desligado; compra pendente repetida; falha do Asaas.
  - **`PaymentApplyServiceTest`**:
    - aplica uma vez só;
    - valor divergente vira `Review`;
    - estorno de tokens limitado ao saldo.
  - **`PaymentWebhookServiceTest`**: evento duplicado, cobrança desconhecida, conferência no Asaas, cada
    evento do R7, nunca lança.
  - **`SubscriptionServiceTest`**: início, ativação e troca da antiga, renovação com agendamento,
    downgrade, cancelamento, troca de cartão, recusa.
  - **`PaymentReconciliationServiceTest`**: pendentes, atraso de 3 e de 7 dias, fim de cancelada,
    agentes antigos.
  - **`AgentPlanServiceTest`** e **`TokenPackServiceTest`**: atualizar para o fluxo novo (402, agendamento).
  - **Controllers**: `PaymentControllerTest`, `AsaasWebhookControllerTest` (401 sem token, 200 com token)
    e `PlanControllerTest`.
  - **Validadores**: as mensagens não contêm o valor.
  - **Emails**: `EmailTemplateRendererTest` com os 4 modelos novos e a `paymentNote`.
  - **Teste de vazamento**: rodar o checkout com o cartão de teste `5162306219378829` e CVV `318`,
    capturar os logs (`ILogger` de teste), as entidades gravadas (mocks) e as respostas serializadas, e
    verificar que nenhum contém o número, o CVV ou a validade.
  - **`AvaBot.Tests.API`**: rotas com pagamento desligado (`503`) e webhook sem token (`401`). Os testes
    compilam, mas não rodam sem banco local.
  - Rodar `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests`.

---

## Phase 9: Polish & Cross-Cutting Concerns

- [X] T055 Revisão de infraestrutura (`devops-engineer`):
  - conferir que a pipeline de homologação passa sem os secrets do Asaas (pagamento desligado);
  - descrever ao usuário os passos manuais: conta no Sandbox, secrets e cadastro do webhook com a URL
    `https://homolog.avabot.net/api/webhooks/asaas`.
  - **Não** executar nada no cluster nem nos secrets sem confirmação.
- [X] T056 [P] Documentação (`analyst`):
  - criar `docs/PAYMENTS.md`: formas de pagamento, preço dos tokens (fórmula e tabela), assinatura
    (ciclo de vida, downgrade, atraso), avisos e conciliação, dados sensíveis (o que é e o que não é
    guardado), configuração e secrets, e testes no Sandbox, com diagramas Mermaid de estados e de fluxo;
  - atualizar `docs/PLANS.md` (planos pagos por assinatura; tokens com preço), `docs/EMAILS.md` (4 novos
    emails e `paymentNote`) e o `README.md` (variáveis `Asaas__*`).
- [X] T057 Verificação final:
  - de dentro de `backend/`: `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests`;
  - de dentro de `frontend/`: `npx tsc -b`, `npm run lint` (sem problemas novos) e `npm run build`;
  - busca no diff por logs de corpo e por campos de cartão gravados.
- [ ] T058 Validar o `quickstart.md` em homologação, com o Sandbox, depois dos passos manuais e do deploy,
  que só acontece a pedido do usuário.

---

## Dependencies & Execution Order

1. **Setup (T001–T002)**: independente. T001 vem antes de rodar a API configurada.
2. **Foundational (T003–T023)**:
   - T003, T004, T008, T009, T010, T014, T015 e T021 podem rodar em paralelo;
   - depois: T005 → T006 → T007; T011 → T012 → T013; T016 → T017 → T018 → T019 → T020; T022 → T023.
3. **US1 (T024–T030)**: depende da Foundational. É o MVP.
4. **US2 (T031–T037)**: depende de T024, porque estende o `TokenCheckoutService`.
5. **US4 (T038–T049)**: depende da Foundational e de T031 (validadores do cartão). Pode correr em
   paralelo com a US2, coordenando o `PaymentDialog.tsx`.
6. **US3 (T050–T052)**: depende de T024 e de T038.
7. **US5 (T053)**: depende de T027 e de T029.
8. **Testes (T054)**: vêm depois do código das histórias. Podem começar por partes já prontas.
9. **Polish (T055–T058)**: vem por último. T058 depende de ação do usuário (Sandbox, secrets) e do deploy.

## Parallel Example

```text
devops-engineer:           T001, T002 (sem criar secrets)
dotnet-developer:          T003–T020 → T024–T027 → T031–T034 → T038–T046 → T050–T051
frontend-react-developer:  T021–T023 → T028–T030 → T035–T037 → T047–T049 → T052–T053
analyst:                   T056 (a partir de research.md e contracts/)
```

## Implementation Strategy

1. **MVP**: Setup, Foundational e US1. Tokens com PIX e webhook idempotente.
2. **US2**: cartão de crédito sem redirecionamento, com a revisão de vazamento.
3. **US4**: assinatura recorrente dos planos, a maior parte da receita.
4. **US3 e US5**: boleto e acompanhamento.
5. **Testes e verificação**.
6. **Homologação**: Sandbox e deploy, a pedido do usuário.
