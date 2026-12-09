# Tasks: Cartão de crédito salvo para compras sem redigitar

**Input**: Design documents from `/specs/034-saved-card-checkout/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui.md, quickstart.md

**Tests**: incluídos. A constitution exige testes do `qa-developer`, e o SC-002 pede um teste
automatizado de vazamento.

**Organization**: por história. A US1 (salvar) e a US2 (usar) são P1; a US3 (ver e remover) é P2. A US2
depende do cartão salvo da US1 para o teste ponta a ponta.

## Format: `[ID] [P?] [Story] Description`

---

## Phase 1: Setup

- [X] T001 [P] (ux-designer) Especificar em `specs/034-saved-card-checkout/design/spec.md`, com mockup `specs/034-saved-card-checkout/design/saved-card.html`, seguindo `contracts/ui.md`:
  - a caixa "Salvar este cartão" e o aviso de substituição no `CreditCardForm`;
  - o `SavedCardOption` no checkout e na troca de cartão, com o botão "Pagar … com …";
  - o cartão "Forma de pagamento" em "Minha conta".
  - Usar como referência o design da feature 032 (`specs/032-asaas-payments/design/plan-wizard/`).

---

## Phase 2: Foundational (Blocking Prerequisites)

**⚠️ CRITICAL**: nenhuma história começa antes desta fase

- [X] T002 [P] Criar a entidade `backend/AvaBot.Domain/Models/UserSavedCard.cs`, com os campos de `data-model.md`. Adicionar `PaidWithSavedCard` em `backend/AvaBot.Domain/Models/AgentPurchase.cs`.
- [X] T003 Mapear em `backend/AvaBot.Infra/Context/AvaBotContext.cs`:
  - a tabela `avabot_user_saved_cards`: PK `avabot_user_saved_cards_pkey`, FK `fk_user_saved_card` com `ClientSetNull`, índice único `ux_user_saved_cards_user`, `varchar` com tamanhos e `timestamp without time zone`;
  - a coluna `paid_with_saved_card` (default `false`).
- [X] T004 Gerar a migração `AddUserSavedCards` em `backend/AvaBot.Infra/Migrations/` (`dotnet ef migrations add AddUserSavedCards --project AvaBot.Infra --startup-project AvaBot.API`, de dentro de `backend/`).
- [X] T005 [P] Criar `backend/AvaBot.Infra.Interfaces/Repository/IUserSavedCardRepository.cs` (`GetByUserAsync`, `UpsertAsync`, `DeleteByUserAsync`) e `backend/AvaBot.Infra/Repository/UserSavedCardRepository.cs`.
- [X] T006 [P] Em `backend/AvaBot.DTO/Asaas/AsaasDtos.cs`:
  - adicionar `CreditCardToken` em `AsaasPaymentRequest`, `AsaasSubscriptionRequest` e `AsaasSubscriptionCreditCardRequest`;
  - criar `AsaasTokenizeRequest` (`customer`, `creditCard`, `creditCardHolderInfo`, `remoteIp`) e `AsaasTokenizeResult` (`creditCardNumber`, `creditCardBrand`, `creditCardToken`);
  - `ToString()` dos tipos com o token devolve o token mascarado (`"***"`);
  - atualizar o comentário de `AsaasCreditCardResult`.
- [X] T007 Adicionar `TokenizeCreditCardAsync` em `backend/AvaBot.Infra.Interfaces/AppServices/IAsaasAppService.cs` e implementar em `backend/AvaBot.Infra/AppServices/AsaasAppService.cs` (`POST creditCard/tokenizeCreditCard`). Sem logar corpo; erros pelo tratamento atual (`AsaasException`).
- [X] T008 [P] Em `backend/AvaBot.DTO/PaymentDTOs.cs`:
  - `PaymentInfo.SaveCard` e `PaymentInfo.UseSavedCard` (`saveCard`, `useSavedCard`);
  - `CardSaved` e `CardSavedMessage` em `PaymentCheckoutInfo` e `CardSummaryInfo`;
  - novo `SavedCardInfo` (`brand`, `last4`, `createdAt`).
  - Em `backend/AvaBot.DTO/PurchaseDTOs.cs`, adicionar `paidWithSavedCard`.
- [X] T009 Criar `backend/AvaBot.Application/Services/Payments/SavedCardService.cs` (research R1–R3):
  - `GetInfoAsync(userId)`;
  - `PrepareAsync(user, PaymentInfo, remoteIp)`, que devolve um `CardCharge`:
    - com `useSavedCard`: decifra o token e confere o `asaas_customer_id`. Se divergir, apaga o cartão e lança `SavedCardUnavailableException`;
    - com `saveCard`: tokeniza o cartão. Se falhar, segue com o cartão aberto e `cardSaved = false`;
    - sem os dois: cartão aberto, como hoje.
  - `CommitAsync(userId, charge)`: grava ou substitui o cartão só se a cobrança foi aprovada;
  - `DeleteAsync(userId)`.
  - Token cifrado com `ISecretProtector`; nunca logado.
  - Registrar em `backend/AvaBot.Application/DependencyInjection.cs`.
  - Real: `PrepareAsync(user, creditCard, creditCardHolder, saveCard, useSavedCard, remoteIp)` devolve um `CardCharge` (mesmo arquivo); `CommitAsync(userId, charge, approved)`.
- [X] T010 Em `backend/AvaBot.API/Validators/PaymentInfoValidator.cs`, aplicar as regras de `contracts/api.md`:
  - com `useSavedCard`, `creditCard` e `creditCardHolder` vazios e `saveCard` falso;
  - `saveCard` e `useSavedCard` só com `credit_card`;
  - mensagens fixas, sem `{PropertyValue}`.
  - Real: a troca do cartão da assinatura usa `SubscriptionCardUpdateInfo` (não `PaymentInfo`), validado por `SubscriptionCardUpdateValidator` em `backend/AvaBot.API/Validators/SubscriptionCheckoutValidator.cs`, que ganhou `saveCard`/`useSavedCard` com as mesmas regras.

**Checkpoint**: cartão salvo persistível, tokenização disponível, contrato pronto

---

## Phase 3: User Story 1 - Salvar o cartão ao pagar (Priority: P1) 🎯 MVP

**Goal**: com "Salvar" marcado, o cartão aprovado fica salvo (token cifrado, bandeira e final)

**Independent Test**: quickstart, seção 1

- [X] T011 [US1] Em `backend/AvaBot.Application/Services/Payments/TokenCheckoutService.cs`:
  - usar `SavedCardService.PrepareAsync` antes da cobrança no cartão;
  - montar o `AsaasPaymentRequest` com o token ou com o cartão aberto;
  - na aprovação, chamar `CommitAsync` e preencher `cardSaved`/`cardSavedMessage` em `PaymentCheckoutInfo`.
- [X] T012 [US1] Fazer o mesmo em `backend/AvaBot.Application/Services/Payments/SubscriptionCheckoutService.cs` (assinatura nova e upgrade, `AsaasSubscriptionRequest`) e em `SubscriptionService.UpdateCardAsync` (`backend/AvaBot.Application/Services/Payments/SubscriptionService.cs`, `AsaasSubscriptionCreditCardRequest`, com `CardSummaryInfo.cardSaved`).
- [X] T013 [P] [US1] Na UI, adicionar em `frontend/src/types/payment.ts` os campos `saveCard`, `useSavedCard`, `cardSaved`, `cardSavedMessage` e `SavedCardInfo`. Em `frontend/src/components/admin/payments/CreditCardForm.tsx`:
  - a caixa "Salvar este cartão para as próximas compras", desmarcada;
  - a nota de segurança;
  - o aviso de substituição quando há cartão salvo.
  - Real: também `SubscriptionCardUpdateInfo` (campos opcionais + `saveCard`/`useSavedCard`), `cardSaved`/`cardSavedMessage` em `CardSummaryInfo`, o código `saved_card_unavailable` em `PAYMENT_ERROR_CODES`; `savedCardBrandName`/`savedCardText` em `frontend/src/components/admin/payments/paymentFormat.ts` e o rótulo `frontend/src/components/admin/payments/SavedCardLabel.tsx`.
- [X] T014 [US1] Em `frontend/src/pages/admin/CheckoutPage.tsx` e `frontend/src/pages/admin/ChangeCardPage.tsx`:
  - enviar `saveCard`;
  - depois da resposta, exibir o toast com `cardSavedMessage` (sucesso ou aviso).
  - Real: no checkout, o envio e o toast ficam em `frontend/src/hooks/useCheckout.ts` (`submitCard` e `notifyCardSaved`, chamado na resposta aprovada); na troca de cartão, `useSubscription.updateCard` passou a receber o `SubscriptionCardUpdateInfo` inteiro.

**Checkpoint**: US1 validável (quickstart 1)

---

## Phase 4: User Story 2 - Comprar com o cartão salvo (Priority: P1)

**Goal**: o checkout usa o cartão salvo com um botão de confirmação, em todos os fluxos com cartão

**Independent Test**: quickstart, seções 2 e 3

- [X] T015 [US2] No backend, garantir `useSavedCard` nos três serviços da T011/T012:
  - grava `PaidWithSavedCard`;
  - na recusa, responde `payment_refused` com "O cartão salvo foi recusado. Use outro cartão." e mantém o cartão;
  - `SavedCardUnavailableException` vira 400 `saved_card_unavailable`, no tratamento de erros do `backend/AvaBot.API/Controllers/PaymentController.cs` e do `PlanController.cs`, ou em `PaymentResults`.
  - Real: mapeado em `backend/AvaBot.API/Controllers/PaymentResults.cs` (usado pelos dois controllers).
- [X] T016 [P] [US2] Adicionar `getSavedCard()` e `deleteSavedCard()` em `frontend/src/Services/PaymentService.ts` e criar `frontend/src/hooks/useSavedCard.ts`.
- [X] T017 [P] [US2] Criar `frontend/src/components/admin/payments/SavedCardOption.tsx`: o cartão salvo selecionado, "Usar outro cartão" e "Usar o cartão salvo", conforme o design.
- [X] T018 [US2] Integrar o cartão salvo:
  - em `frontend/src/components/admin/payments/checkout/CheckoutMethodStep.tsx`, `CheckoutPayerStep.tsx` (pula os dados do titular com o cartão salvo) e `CheckoutPaymentStep.tsx` (botão "Pagar {valor} com {Bandeira} •••• {final}"; na recusa, abre o formulário com o alerta);
  - em `frontend/src/pages/admin/ChangeCardPage.tsx` (botão "Usar {Bandeira} •••• {final} na assinatura");
  - envia `useSavedCard: true`, e o botão fica desabilitado durante o envio.
  - Real: tudo do passo 3 fica em `CheckoutMethodStep.tsx` (o `SavedCardOption`, o botão "Pagar … com …" no rodapé e o alerta de recusa). Os dados do titular estão dentro do `CreditCardForm`, que não é montado com o cartão salvo; `CheckoutPayerStep.tsx` (CPF/CNPJ do pagador) e `CheckoutPaymentStep.tsx` (passo 4, resultado) não mudaram. A cobrança (`payWithSavedCard`, com trava síncrona), a recusa e o `saved_card_unavailable` ficam em `frontend/src/hooks/useCheckout.ts`; o cartão salvo é carregado em `CheckoutPage.tsx` (só para o dono, antes da cobrança).
- [X] T019 [P] [US2] Mostrar "Cartão •••• {final}" nas compras com `paidWithSavedCard` (o texto não muda) em `frontend/src/types/purchase.ts` e `frontend/src/components/admin/plans/purchaseFormat.ts`, sem alteração visual além do necessário.
  - Real: `purchaseMethodLabel` em `purchaseFormat.ts` substituiu o `formatMethod` local de `frontend/src/components/admin/plans/PurchaseHistoryTable.tsx`.

**Checkpoint**: US1 + US2 validáveis (quickstart 1 a 3)

---

## Phase 5: User Story 3 - Ver e remover o cartão salvo (Priority: P2)

**Goal**: "Minha conta" mostra e remove o cartão; a troca de CPF/CNPJ o remove

**Independent Test**: quickstart, seção 4

- [X] T020 [US3] Em `backend/AvaBot.API/Controllers/PaymentController.cs`, criar `GET me/saved-card` e `DELETE me/saved-card` (autenticadas, `User.GetUserId()`; resposta conforme `contracts/api.md`).
- [X] T021 [US3] Em `backend/AvaBot.Application/Services/Payments/PaymentCustomerService.cs`, apagar o cartão salvo quando o CPF/CNPJ ou o cliente do Asaas mudar (FR-012).
- [X] T022 [US3] Em `frontend/src/pages/admin/AccountPage.tsx`, criar o cartão "Forma de pagamento":
  - com cartão: bandeira, final, data e "Remover cartão" com `InlineConfirm`, mais o toast "Cartão removido.";
  - sem cartão: a nota de "nenhum cartão salvo".

---

## Phase 6: Tests (qa-developer)

- [X] T023 [P] `backend/AvaBot.Tests/Application/Services/Payments/SavedCardServiceTest.cs`:
  - `PrepareAsync` nos três modos;
  - tokenização que falha e degrada;
  - divergência de cliente que apaga o cartão;
  - `CommitAsync` só na aprovação;
  - substituição;
  - remoção;
  - token cifrado no repositório.
- [X] T024 [P] Atualizar `TokenCheckoutServiceTest.cs`, `SubscriptionCheckoutServiceTest.cs` e `SubscriptionServiceTest.cs` (UpdateCard) em `backend/AvaBot.Tests/Application/Services/Payments/`:
  - token no request do Asaas;
  - `cardSaved`;
  - recusa com o cartão salvo mantendo o cartão;
  - `PaidWithSavedCard`.
- [X] T025 [P] Ampliar `CardDataLeakTest` em `backend/AvaBot.Tests/` para provar que o `creditCardToken` não aparece em logs, nas respostas (`PaymentCheckoutInfo`, `CardSummaryInfo`, `SavedCardInfo`) nem no `ToString()` dos DTOs.
- [X] T026 [P] Testes do `PaymentInfoValidator` (combinações válidas e inválidas de `saveCard`/`useSavedCard`) e das rotas `me/saved-card` em `backend/AvaBot.Tests/API/`. Garantir que `AvaBot.Tests.API` compila.
- [X] T027 [P] Testar a remoção na troca de CPF/CNPJ em `backend/AvaBot.Tests/Application/Services/Payments/PaymentCustomerServiceTest.cs`.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T028 [P] (analyst) Atualizar `docs/PAYMENTS.md`:
  - cartão salvo, consentimento e o que é guardado;
  - a regra "nenhum dado de cartão" passa a "só a referência cifrada, bandeira e final";
  - rotas `me/saved-card`;
  - risco de habilitação em produção.
  - Atualizar também o `README.md`, se listar as rotas de pagamento.
- [X] T029 Rodar `dotnet build` e `dotnet test AvaBot.Tests` de dentro de `backend/`.
- [X] T030 Rodar `npx tsc -b --noEmit`, `npm run lint` e `npm run build` de dentro de `frontend/`.
- [ ] T031 Executar `specs/034-saved-card-checkout/quickstart.md` em homologação, depois do deploy pedido pelo usuário.

---

## Dependencies & Execution Order

- **Setup (T001)**: precisa estar pronto antes das telas (T013, T017, T018, T022).
- **Fundação (T002–T010)**: bloqueia tudo. A ordem é T002 → T003 → T004. T005, T006 e T008 podem andar em paralelo; T007 vem depois da T006, e T009 depois de T005, T007 e T008.
- **US1 (T011–T014)**: depois da fundação.
- **US2 (T015–T019)**: o backend usa os mesmos serviços da US1, então a T015 vem depois de T011 e T012. O frontend pode andar em paralelo com a US1 depois da T001.
- **US3 (T020–T022)**: depende só da fundação.
- **Testes (T023–T027)**: depois do backend das histórias.
- **Polish**: no fim.

### Parallel Opportunities

- Backend (dotnet-developer) e frontend (frontend-react-developer) em paralelo, guiados pelo contrato.
- T005, T006 e T008 entre si; T016, T017 e T019 entre si; T023–T027 entre si.

## Implementation Strategy

1. **MVP**: fundação + US1 (salvar). Isso já valida a tokenização no Sandbox, que é o maior risco.
2. US2 (usar), que entrega o ganho ao usuário.
3. US3 (gerenciar), testes e documentação.

**Agentes:**
- `ux-designer`: T001;
- `dotnet-developer`: T002–T012, T015, T020, T021;
- `frontend-react-developer`: T013, T014, T016–T019, T022;
- `qa-developer`: T023–T027;
- `analyst`: T028.
