# Tasks: Pagamentos sem expor o provedor (regras da skill pagamento-asaas)

**Input**: Design documents from `/specs/038-payment-provider-neutrality/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui.md, quickstart.md

**Tests**: pedidos pela spec (US4, FR-010, SC-006). Entram nas fases das histórias que cobrem e na US4.

**Organization**: tarefas agrupadas por história. Agente responsável entre colchetes no fim de cada
grupo (constitution IV). Comandos .NET rodam de dentro de `backend/`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1 a US4 (spec.md)

---

## Phase 1: Setup

**Purpose**: ponto de partida verificado.

- [X] T001 Rodar `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` em `backend/` e `npm run lint` em `frontend/`, e registrar que estão verdes antes das mudanças (linha de base) — [dotnet-developer / frontend-react-developer]

---

## Phase 2: Foundational

Nenhuma tarefa bloqueante: as histórias mexem em partes independentes (textos/boleto, rota do
webhook, nomes de dados/secrets, verificação). A única ordem obrigatória é a da Phase 5 (renomeação de
propriedades) antes da Phase 6 (testes de neutralidade), descrita em Dependencies.

---

## Phase 3: User Story 1 - O cliente paga sem ver qual é o provedor (Priority: P1) 🎯 MVP

**Goal**: textos neutros no painel e PDF do boleto entregue pelo AvaBot; respostas sem URL do provedor.

**Independent Test**: em homologação, compra com PIX, boleto e cartão com o DevTools aberto: nenhum
texto, requisição ou resposta com o nome, ids ou domínio do provedor; "Baixar boleto (PDF)" baixa do
próprio AvaBot (quickstart cenários 2, 4–8).

### Backend [dotnet-developer]

- [X] T002 [US1] Adicionar `Task<byte[]?> DownloadBankSlipAsync(string bankSlipUrl, CancellationToken cancellationToken)` em `backend/AvaBot.Infra.Interfaces/AppServices/IAsaasAppService.cs` (doc: devolve `null` quando a URL não é permitida ou o arquivo não é um PDF válido) e corrigir o comentário da linha 25 para não citar `BankSlipUrl` como link exibido
- [X] T003 [US1] Implementar `DownloadBankSlipAsync` em `backend/AvaBot.Infra/AppServices/AsaasAppService.cs`: aceitar só `Uri` absoluta `https` cujo `Host` seja `asaas.com` ou termine em `.asaas.com`; usar o `HttpClient` nomeado já existente (`IHttpClientFactory`) com `HttpCompletionOption.ResponseHeadersRead`, timeout de `Asaas:TimeoutSeconds`, **sem** o header `access_token` (URL pública); recusar `Content-Length` > 5 MB e ler no máximo 5 MB + 1 byte (acima disso → `null`); conferir que os 4 primeiros bytes são `%PDF` (senão `null`); `404` → `null`; `401/403/429/5xx`/timeout → `AsaasException` transitória como os demais métodos; nunca logar a URL (só o motivo)
- [X] T004 [US1] Em `backend/AvaBot.DTO/PaymentDTOs.cs`, no `BoletoDisplayInfo`, remover `BankSlipUrl` (`bankSlipUrl`) e adicionar `[JsonPropertyName("pdfAvailable")] public bool PdfAvailable { get; set; }` com o resumo "Há PDF para baixar em GET purchases/{id}/boleto."; trocar o comentário do topo do arquivo (linha 5) para "provedor de pagamentos"
- [X] T005 [US1] Em `backend/AvaBot.Application/Services/Payments/PaymentCheckoutFactory.cs` (linhas ~75–85), preencher `PdfAvailable = !string.IsNullOrEmpty(slipUrl)` no lugar de `BankSlipUrl = slipUrl`, mantendo a leitura de `remote?.BankSlipUrl ?? GetPaymentAsync(...)`
- [X] T006 [US1] Criar `backend/AvaBot.Application/Services/Payments/BoletoDownloadService.cs` com `Task<BoletoDownloadResult> DownloadAsync(long purchaseId, long userId, CancellationToken ct)`: carregar a compra; usuário não membro do agente da compra (mesma checagem usada por `PaymentQueryService`) → `NotFound`; `PaymentMethod` diferente de boleto ou sem id da cobrança → `NoBoleto`; pagamento desligado (sem `Asaas:ApiKey`) → `Unavailable`; `GetPaymentAsync` → `BankSlipUrl` vazio → `Unavailable`; `DownloadBankSlipAsync` `null` ou `AsaasException` → `Unavailable` (log com `purchaseId` e motivo, sem URL); sucesso → `Ok(bytes, $"boleto-{purchaseId}.pdf")`. Resultado como record/enum no próprio arquivo. Registrar o serviço na DI no mesmo lugar dos outros serviços de `Services/Payments` (`backend/AvaBot.Application/Startup.cs` ou equivalente)
- [X] T007 [US1] Em `backend/AvaBot.API/Controllers/PaymentController.cs`, adicionar `[HttpGet("purchases/{purchaseId:long}/boleto")]` (`[Authorize]` herdado): `Ok` → `File(bytes, "application/pdf", fileName)` com `Response.Headers.CacheControl = "no-store"` e `X-Content-Type-Options: nosniff`; `NotFound` → `404`; `NoBoleto` → `400` "Esta compra não tem boleto."; `Unavailable` → `503` com código `boleto_unavailable` e mensagem "Boleto indisponível no momento. Tente de novo em instantes.", no envelope `Result` usado pelas outras rotas do controller (contracts/api.md §1)

### Frontend [frontend-react-developer]

- [X] T008 [P] [US1] Em `frontend/src/types/payment.ts`, trocar `bankSlipUrl: string | null` por `pdfAvailable: boolean` no `BoletoDisplayInfo`; reescrever os comentários das linhas 1 e 63 sem o nome do provedor ("provedor de pagamentos"; "Em maiúsculas, como vem do provedor")
- [X] T009 [US1] Em `frontend/src/Services/PaymentService.ts`, adicionar `downloadBoleto(purchaseId: number): Promise<Blob>` com Fetch API em `GET /purchases/{id}/boleto` usando os mesmos headers de autenticação do `request` existente; em erro, ler o envelope JSON e lançar com a mensagem da API (tratamento de 401 igual ao resto do service); reescrever os comentários das linhas 86 e 105 sem o nome do provedor
- [X] T010 [US1] Em `frontend/src/components/admin/payments/BoletoPanel.tsx`, trocar o `<a href={boleto.bankSlipUrl}>` por um botão "Baixar boleto (PDF)" exibido quando `boleto.pdfAvailable`; ao clicar: estado "Baixando…" com o botão desabilitado, `PaymentService.downloadBoleto(purchaseId)`, `URL.createObjectURL`, `<a download="boleto-{id}.pdf">` disparado e `URL.revokeObjectURL`; erro → toast sonner com a mensagem da API; o componente passa a receber `purchaseId` (prop); reescrever o comentário da linha 16 ("nenhuma página externa é aberta")
- [X] T011 [US1] Em `frontend/src/components/admin/payments/checkout/CheckoutPaymentStep.tsx` e nos demais pontos que renderizam `BoletoPanel` (procurar `BoletoPanel` em `frontend/src`: diálogo "Ver boleto" do histórico e página de plano), passar o `purchaseId` e remover qualquer uso de `bankSlipUrl`
- [X] T012 [P] [US1] Em `frontend/src/components/admin/payments/checkout/OrderSummary.tsx`, trocar o texto da linha 55 por "Pagamentos processados por instituição de pagamento parceira, com certificação PCI-DSS. Os dados do cartão são enviados com segurança e não ficam guardados no AvaBot." e o comentário da linha 47 por "aviso de privacidade do pagamento"
- [X] T013 [P] [US1] Em `frontend/src/components/admin/payments/CreditCardForm.tsx` (linha ~428), trocar o texto por "Guardamos só uma referência segura do cartão, a bandeira e o final. O número e o código de segurança não ficam no AvaBot." (contracts/ui.md)
- [X] T014 [P] [US1] Em `frontend/src/components/admin/plans/PurchaseHistoryTable.tsx` (linha ~197), trocar o texto por "Pagamentos processados por instituição de pagamento parceira. Os dados do cartão não ficam guardados no AvaBot."

### Testes [qa-developer]

- [X] T015 [P] [US1] Em `backend/AvaBot.Tests/Infra/AppServices/AsaasAppServiceTest.cs`, testar `DownloadBankSlipAsync` com handler falso: host `sandbox.asaas.com` e `www.asaas.com` baixam; `http://`, `evil.com`, `asaas.com.evil.com` → `null` sem chamar o handler; corpo sem `%PDF` → `null`; corpo de 5 MB + 1 → `null`; `404` → `null`; `503` → `AsaasException`; requisição sem header `access_token`
- [X] T016 [P] [US1] Criar `backend/AvaBot.Tests/Application/Services/Payments/BoletoDownloadServiceTest.cs` (usando `PaymentTestContext`): membro baixa; não membro → `NotFound`; compra PIX → `NoBoleto`; pagamento desligado, `BankSlipUrl` vazio, download `null` e `AsaasException` → `Unavailable`; nenhum log contém a URL
- [X] T017 [US1] Em `backend/AvaBot.Tests/API/Controllers/PaymentControllerTest.cs`, cobrir a rota `GET purchases/{id}/boleto`: `200` com `application/pdf`, nome do arquivo e `Cache-Control: no-store`; `400`, `404` e `503 boleto_unavailable` com as mensagens fixas
- [X] T018 [US1] Em `backend/AvaBot.Tests/Application/Services/Payments/TokenCheckoutServiceTest.cs` (linhas ~97–108), trocar a asserção de `checkout.Boleto.BankSlipUrl` por `checkout.Boleto.PdfAvailable == true` e acrescentar o caso sem URL → `false`

**Checkpoint**: US1 entregue — painel neutro e boleto baixado pelo AvaBot.

---

## Phase 4: User Story 2 - Os avisos de pagamento chegam por um endereço neutro (Priority: P1)

**Goal**: webhook em `/api/webhooks/payments`; rota antiga inexistente.

**Independent Test**: aviso sem credencial no endereço novo → `401`; endereço antigo → `404`; PIX pago
com o webhook cadastrado no endereço novo é liberado (quickstart cenários 3, 9, 10).

- [X] T019 [US2] Renomear `backend/AvaBot.API/Controllers/AsaasWebhookController.cs` para `backend/AvaBot.API/Controllers/PaymentWebhookController.cs` (`git mv`), classe `PaymentWebhookController`, `[Route("webhooks/payments")]`, `ILogger<PaymentWebhookController>`; manter `TokenHeader = "asaas-access-token"`, `MaxBodyBytes`, comparação em tempo constante e `200` depois de autenticado; atualizar o resumo XML para "avisos do provedor de pagamentos" — [dotnet-developer]
- [X] T020 [US2] Procurar `AsaasWebhookController` em `backend/` (fora de `bin/obj`) e atualizar referências restantes (ex.: registros, filtros, Swagger) — [dotnet-developer]
- [X] T021 [P] [US2] Renomear `backend/AvaBot.Tests/API/Controllers/AsaasWebhookControllerTest.cs` para `PaymentWebhookControllerTest.cs` (`git mv`), classe e usos de `PaymentWebhookController`, e trocar a asserção da linha 131 para `Assert.Equal("webhooks/payments", route.Template)` — [qa-developer]
- [X] T022 [P] [US2] Em `backend/AvaBot.Tests.API/Controllers/PaymentControllerTest.cs` (linhas ~186 e ~197), trocar `"webhooks/asaas"` por `"webhooks/payments"` e acrescentar um teste que `POST webhooks/asaas` responde `404` — [qa-developer]

**Checkpoint**: US2 entregue — webhook neutro, mesmo comportamento.

---

## Phase 5: User Story 3 - A equipe opera com nomes padronizados (Priority: P2)

**Goal**: colunas e propriedades `gateway_*`/`Gateway*Id` sem perda de dados; secrets `AVABOT_PAYMENT_*` e `AVABOT_HOMOLOG_PAYMENT_*`.

**Independent Test**: migração aplicada mantém contagens e ids; pipeline de homologação passa só com
os secrets novos, falha só com os antigos e falha com chave de produção (quickstart cenários 1, 11–13).

### Dados [dotnet-developer]

- [X] T023 [US3] Renomear as propriedades das entidades: `AsaasCustomerId` → `GatewayCustomerId` em `backend/AvaBot.Domain/Models/User.cs` e `backend/AvaBot.Domain/Models/UserSavedCard.cs`; `AsaasPaymentId` → `GatewayPaymentId` em `backend/AvaBot.Domain/Models/AgentPurchase.cs` e `backend/AvaBot.Domain/Models/PaymentEvent.cs`; `AsaasSubscriptionId` → `GatewaySubscriptionId` em `backend/AvaBot.Domain/Models/AgentSubscription.cs`; `AsaasEventId` → `GatewayEventId` em `backend/AvaBot.Domain/Models/PaymentEvent.cs`; comentários dessas classes passam a "provedor de pagamentos"
- [X] T024 [US3] Em `backend/AvaBot.Infra/Context/AvaBotContext.cs`, mapear as propriedades renomeadas para `gateway_customer_id` (linhas ~225 e ~621), `gateway_payment_id` (~379, ~512), `gateway_subscription_id` (~419), `gateway_event_id` (~510); índices `ux_agent_purchases_gateway_payment` com filtro `gateway_payment_id IS NOT NULL` (~387–390) e `ux_agent_subscriptions_gateway` com filtro `gateway_subscription_id IS NOT NULL` (~445–448); comentários sem o nome do provedor
- [X] T025 [US3] Renomear os métodos de repositório `GetByAsaasPaymentIdAsync` → `GetByGatewayPaymentIdAsync` e `GetByAsaasIdAsync` → `GetByGatewayIdAsync` em `backend/AvaBot.Infra.Interfaces/Repository/*.cs` e nas implementações em `backend/AvaBot.Infra/Repository/{AgentPurchaseRepository,AgentSubscriptionRepository,PaymentEventRepository,UserRepository,UserSavedCardRepository}.cs`, atualizando as propriedades usadas nas consultas
- [X] T026 [US3] Atualizar os usos das propriedades e métodos renomeados em `backend/AvaBot.Application/Services/Payments/{PaymentApplyService,PaymentCheckoutFactory,PaymentCustomerService,PaymentQueryService,PaymentReconciliationService,PaymentWebhookService,SavedCardService,SubscriptionCheckoutService,SubscriptionService,TokenCheckoutService}.cs` e `backend/AvaBot.Application/Services/Plans/AgentPurchaseService.cs` (os DTOs de `AvaBot.DTO.Asaas` e o `IAsaasAppService` não mudam)
- [X] T027 [US3] Gerar a migração em `backend/`: `dotnet ef migrations add NeutralPaymentGatewayNames --project AvaBot.Infra --startup-project AvaBot.API`; editar `backend/AvaBot.Infra/Migrations/*_NeutralPaymentGatewayNames.cs` para conter só os 6 `RenameColumn` e os 2 `RenameIndex` do data-model.md (substituindo qualquer `DropIndex`/`CreateIndex`/`DropColumn`/`AddColumn` gerado), com `Down` inverso; conferir que o `AvaBotContextModelSnapshot.cs` tem os nomes e filtros novos. Se não houver banco local, gerar o SQL com `dotnet ef migrations script <anterior> NeutralPaymentGatewayNames` e conferir que só há `ALTER TABLE ... RENAME COLUMN` e `ALTER INDEX ... RENAME TO`
- [X] T028 [US3] Atualizar os testes que usam as propriedades/métodos renomeados (mecânico, mesma troca de nomes) em `backend/AvaBot.Tests/API/Controllers/PaymentControllerTest.cs`, `backend/AvaBot.Tests/Application/Services/Payments/{CardDataLeakTest,PaymentApplyServiceTest,PaymentCustomerServiceTest,PaymentReconciliationServiceTest,PaymentTestContext,PaymentWebhookServiceTest,SavedCardServiceTest,SubscriptionCheckoutServiceTest,SubscriptionServiceTest,TokenCheckoutServiceTest}.cs` e `backend/AvaBot.Tests/Application/Services/Plans/{AgentFreezeServiceTest,AgentPlanServiceTest,PlanChangeQuoteServiceTest}.cs`; rodar `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` verdes — [qa-developer]

### Secrets [devops-engineer]

- [X] T029 [P] [US3] Em `.github/workflows/deploy-prod.yml` (linhas ~259–340), trocar `AVABOT_ASAAS_API_KEY`/`AVABOT_ASAAS_WEBHOOK_TOKEN` por `AVABOT_PAYMENT_API_KEY`/`AVABOT_PAYMENT_WEBHOOK_TOKEN` (env e mapeamento para `Asaas__ApiKey`/`Asaas__WebhookToken`, que não mudam); no passo "Validar secrets", ler também `secrets.AVABOT_ASAAS_API_KEY` e `secrets.AVABOT_ASAAS_WEBHOOK_TOKEN` só para checagem e falhar com "Secret AVABOT_ASAAS_API_KEY foi renomeado para AVABOT_PAYMENT_API_KEY. Crie o novo com o mesmo valor e apague o antigo." (idem token) quando o antigo existir e o novo não; manter a checagem de prefixo `$aact_prod_` e acrescentar "token obrigatório com a chave"; mensagens sem valores; comentários com "pagamento" no lugar do nome do provedor
- [X] T030 [P] [US3] Em `.github/workflows/deploy-homolog.yml` (linhas ~285–391), mesma troca para `AVABOT_HOMOLOG_PAYMENT_API_KEY`/`AVABOT_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` e, na comparação com produção, `PROD_PAYMENT_API_KEY: secrets.AVABOT_PAYMENT_API_KEY` e `PROD_PAYMENT_WEBHOOK_TOKEN: secrets.AVABOT_PAYMENT_WEBHOOK_TOKEN`; mesma falha orientada para os nomes antigos `AVABOT_HOMOLOG_ASAAS_*`; manter a recusa de `$aact_prod_` e de valores iguais aos de produção
- [X] T031 [P] [US3] Em `deploy/k8s/README.md` (linhas ~60–63 e ~241–244), atualizar as tabelas de secrets para os nomes novos, a URL do webhook para `https://avabot.net/api/webhooks/payments` e `https://homolog.avabot.net/api/webhooks/payments`, e acrescentar o passo de migração dos secrets (criar o novo com o mesmo valor, apagar o antigo, recadastrar o webhook)

**Checkpoint**: US3 entregue — nomes padronizados no banco, no código de domínio e nos secrets.

---

## Phase 6: User Story 4 - A neutralidade é verificada automaticamente (Priority: P3)

**Goal**: testes que falham se o provedor reaparecer nas respostas ou no painel.

**Independent Test**: inserir "Asaas" num texto do painel ou numa resposta de pagamento faz o teste
falhar (quickstart cenários 14–15).

- [X] T032 [P] [US4] Criar `backend/AvaBot.Tests/Application/Services/Payments/ProviderNeutralityTest.cs` (research R5): (a) com `PaymentTestContext`, gerar respostas reais de checkout PIX, boleto e cartão (`PaymentCheckoutInfo`), assinatura, histórico de compras, cartão salvo e perfil de cobrança, com o provedor simulado devolvendo ids `pay_`, `cus_`, `sub_`, `evt_` e `BankSlipUrl` `https://sandbox.asaas.com/b/pdf/x`; serializar com as opções JSON da API e afirmar que nenhuma contém `asaas` (case-insensitive), `pay_`, `cus_`, `sub_` ou `evt_`; (b) por reflexão, nenhum `JsonPropertyName` de tipos públicos de `AvaBot.DTO` fora de `AvaBot.DTO.Asaas` e `AvaBot.DTO.Settings` contém `asaas` ou `bankSlip`; (c) nenhuma rota de controller contém `asaas` e existe `webhooks/payments`; (d) as constantes de mensagem de pagamento (procurar as mensagens fixas em `Services/Payments` e `SensitivePayloadAttribute`) não contêm o nome do provedor — [qa-developer]
- [X] T033 [P] [US4] Criar `frontend/scripts/check-provider-neutrality.mjs` (Node, sem dependência): varrer recursivamente `src/` e, se existir, `dist/`, arquivos `.ts`, `.tsx`, `.js`, `.css`, `.html`, `.json`, `.map`; procurar `/asaas/i`; listar `arquivo:linha` e sair com código 1 se achar, ou imprimir "Neutralidade OK" e sair 0 — [frontend-react-developer]
- [X] T034 [US4] Em `frontend/package.json`, trocar o script `lint` para `eslint . && node scripts/check-provider-neutrality.mjs` e acrescentar `"check:neutral": "node scripts/check-provider-neutrality.mjs"`; rodar `npm run lint` e `npm run build` seguido de `npm run check:neutral` e corrigir qualquer ocorrência restante em `frontend/src` — [frontend-react-developer]
- [X] T035 [US4] Nas pipelines `.github/workflows/deploy-prod.yml` e `.github/workflows/deploy-homolog.yml`, depois do build do frontend (ou no Dockerfile do frontend, se o build for lá), rodar `node scripts/check-provider-neutrality.mjs` com `dist/` presente para checar o bundle — [devops-engineer]

**Checkpoint**: US4 entregue — regressões de neutralidade quebram testes e lint.

---

## Phase 7: Polish & Cross-Cutting

- [X] T036 [P] Atualizar `docs/PAYMENTS.md`: rota `POST /api/webhooks/payments` (linhas ~691, ~751, ~857, ~971, ~984, ~999), secrets `AVABOT_PAYMENT_*`/`AVABOT_HOMOLOG_PAYMENT_*` (~963–964), colunas `gateway_*` (~801–803), rota `GET purchases/{id}/boleto` na tabela de rotas, remoção do "único link externo é o PDF do boleto" (~59–63), seção curta "Provedor invisível" com as regras da skill `pagamento-asaas` e marcador "Feature 038" no topo — [analyst]
- [X] T037 [P] Atualizar `README.md` (linhas ~165, ~430, ~506) com a rota do webhook e os nomes novos dos secrets — [analyst]
- [X] T038 Rodar a validação completa: `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` em `backend/`; `npm run lint` e `npm run build` em `frontend/`; `grep -rniE "asaas" frontend/src` sem resultado; `grep -rn "webhooks/asaas" backend --include=*.cs` sem resultado — [qa-developer]
- [ ] T039 Publicação em homologação **com confirmação do usuário**: o dono cria `AVABOT_HOMOLOG_PAYMENT_*` com os valores atuais e apaga `AVABOT_HOMOLOG_ASAAS_*`; `gh workflow run deploy-homolog.yml -f ref=038-payment-provider-neutrality`; recadastrar o webhook do Sandbox em `https://homolog.avabot.net/api/webhooks/payments`; executar os 15 cenários de `specs/038-payment-provider-neutrality/quickstart.md` — [devops-engineer]
- [ ] T040 Produção, depois do merge e **com confirmação do usuário**: criar `AVABOT_PAYMENT_*`, apagar `AVABOT_ASAAS_*`, publicar pela skill `avabot-deploy` e recadastrar o webhook de produção em `https://avabot.net/api/webhooks/payments` logo após a publicação — [devops-engineer]

---

## Dependencies & Execution Order

- **Setup (T001)** → todas as fases.
- **US1 (Phase 3)**: T002 → T003; T004 → T005; T003 + T005 → T006 → T007; T008 → T009 → T010 → T011; T012–T014 livres; testes T015 (depois de T003), T016 (depois de T006), T017 (depois de T007), T018 (depois de T005).
- **US2 (Phase 4)**: independente da US1; T019 → T020; T021/T022 depois de T019.
- **US3 (Phase 5)**: T023 → T024 → T025 → T026 → T027 → T028. T029–T031 independentes do backend.
  Se US1 e US3 rodarem em paralelo, T006 usa os nomes antigos e T026 os atualiza: faça US1 primeiro
  ou aplique T023–T026 antes de T006.
- **US4 (Phase 6)**: T032 depois de US1 (T004/T005), US2 (T019) e US3 (T026); T033 → T034 depois de
  T008–T014; T035 depois de T033.
- **Polish**: T036–T038 depois das histórias; T039 depois de T038; T040 depois do merge e da
  validação em homologação.

### Parallel Opportunities

- US1: T008, T012, T013, T014 juntos (frontend, arquivos diferentes); T015 e T016 juntos.
- US2: T021 e T022 juntos.
- US3: T029, T030 e T031 em paralelo com T023–T028.
- US4: T032 e T033 juntos.
- Polish: T036 e T037 juntos.

## Parallel Example: User Story 1

```text
frontend-react-developer: T008, T012, T013, T014
dotnet-developer:         T002 → T003, T004 → T005, depois T006 → T007
qa-developer:             T015 (após T003) e T016 (após T006)
```

## Implementation Strategy

1. **MVP = US1 + US2** (ambas P1): o que o cliente e quem inspeciona o site veem fica neutro. Podem ir
   para homologação juntas (exigem só recadastrar o webhook; os secrets antigos continuam valendo
   até a US3).
2. **US3**: renomeação de dados e secrets, publicada com a troca dos secrets no GitHub.
3. **US4**: trava contra regressões.
4. Uma única publicação com tudo também é possível: a ordem T039/T040 cobre secrets e webhook juntos.

## Notes

- Nenhuma regra de cobrança muda (FR-012): qualquer diff fora de nomes, boleto, rota e textos é
  suspeito.
- Logs do servidor podem continuar citando o provedor (spec, Assumptions).
- Commits com prefixo `fix:`.
