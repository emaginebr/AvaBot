# Implementation Plan: Cartão de crédito salvo para compras sem redigitar

**Branch**: `034-saved-card-checkout` | **Date**: 2026-12-09 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/034-saved-card-checkout/spec.md`

## Summary

O usuário pode salvar o cartão ao pagar, com consentimento explícito. O AvaBot guarda só o token do
Asaas (`creditCardToken`), cifrado, mais a bandeira e o final.

Fluxo:
- Com "Salvar" marcado, o cartão é tokenizado antes da cobrança, e a cobrança é feita com o token. O
  token só é gravado se a cobrança for aprovada.
- As próximas compras (pacote de tokens, assinatura, upgrade, troca do cartão da assinatura) usam o
  token com um botão de confirmação.
- "Minha conta" mostra e remove o cartão.
- Se a tokenização não estiver disponível, a compra segue sem salvar.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend).

**Primary Dependencies**:
- Backend: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, `ISecretProtector` (AES-GCM, já
  existe), Asaas REST v3 da feature 032 (chamada nova `creditCard/tokenizeCreditCard` e o campo
  `creditCardToken` nas chamadas existentes).
- Frontend: React Router 7, Zustand 5, Tailwind 4, sonner 2.
- **Nenhuma dependência nova.**

**Storage**: PostgreSQL. Migração `AddUserSavedCards`:
- tabela `avabot_user_saved_cards`;
- coluna `paid_with_saved_card` em `avabot_agent_purchases`.

**Testing**:
- xUnit + Moq em `AvaBot.Tests`:
  - salvar só na aprovação;
  - uso, recusa e substituição do cartão;
  - remoção na troca de CPF/CNPJ;
  - degradação sem tokenização;
  - validador de `PaymentInfo`;
  - `CardDataLeakTest` ampliado para o token.
- `AvaBot.Tests.API` compila.
- Frontend: `tsc`, lint e build.
- Quickstart no Sandbox.

**Target Platform**: API Linux no cluster `do-nyc2-emagine-k8s`; homologação com o Sandbox.

**Project Type**: web (backend + frontend).

**Performance Goals**: a compra com o cartão salvo sai em uma chamada ao Asaas; a compra com
"Salvar" marcado leva uma chamada a mais, a tokenização.

**Constraints**:
- Token cifrado, nunca logado nem devolvido.
- Número, validade e CVV continuam sem ser guardados.
- Consentimento explícito para salvar.
- A falha da tokenização não impede a compra.

**Scale/Scope**:
- Backend: ~12 arquivos:
  - DTOs (PaymentInfo, Asaas, CheckoutInfo);
  - entidade, repositório e migração;
  - `SavedCardService`;
  - ajustes em `TokenCheckoutService`, `SubscriptionCheckoutService`, `SubscriptionService.UpdateCardAsync`, `PaymentCustomerService`, `AsaasAppService`, `PaymentController` e no validador.
- Frontend: ~8 arquivos:
  - `SavedCardOption`, `CreditCardForm`;
  - checkout (etapas do método, do pagador e do pagamento), `ChangeCardPage`, `AccountPage`;
  - service, hook e tipos.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Situação |
|---|---|
| Skills `dotnet-architecture` (entidade nova), `react-architecture` (tipo/service/hook) | ✅ |
| Clean Architecture; Asaas em `Infra` atrás de `IAsaasAppService` | ✅ |
| Tabela `avabot_*` snake_case, FK `fk_*` `ClientSetNull`, `timestamp without time zone`, `varchar` com tamanho | ✅ data-model.md |
| Segredos novos no banco cifrados com `ISecretProtector`; nunca devolvidos pela API nem logados | ✅ R2, R6 |
| `[Authorize]`; o cartão é do usuário logado (`User.GetUserId()`); só o dono do agente paga | ✅ contracts/api.md |
| Stack fechada | ✅ |
| Telas especificadas pelo `ux-designer` antes do código | ✅ R8 |
| Commits `fix:` | ✅ |

**Re-check pós-design**: sem violações. O token do Asaas é tratado como segredo (cifrado), o que
cumpre a regra "segredos novos guardados no banco DEVEM ser cifrados com o `ISecretProtector`". A
regra da feature 032, "nenhum dado de cartão guardado", é atualizada na documentação (FR-014): fica só
a referência cifrada, com consentimento.

## Project Structure

### Documentation (this feature)

```text
specs/034-saved-card-checkout/
├── plan.md
├── research.md          # R1–R9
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
│   ├── PaymentDTOs.cs                            # PaymentInfo.saveCard/useSavedCard; PaymentCheckoutInfo/CardSummaryInfo.cardSaved(+Message); SavedCardInfo
│   ├── PurchaseDTOs.cs                           # paidWithSavedCard
│   └── Asaas/AsaasDtos.cs                        # CreditCardToken nos requests (ToString mascarado); tokenize request/response
├── AvaBot.Domain/Models/UserSavedCard.cs (novo), AgentPurchase.cs (PaidWithSavedCard)
├── AvaBot.Infra.Interfaces/
│   ├── AppServices/IAsaasAppService.cs           # TokenizeCreditCardAsync
│   └── Repository/IUserSavedCardRepository.cs    # Get, Upsert, Delete por usuário
├── AvaBot.Infra/
│   ├── AppServices/AsaasAppService.cs
│   ├── Repository/UserSavedCardRepository.cs
│   ├── Context/AvaBotContext.cs
│   └── Migrations/*_AddUserSavedCards.cs
├── AvaBot.Application/Services/Payments/
│   ├── SavedCardService.cs                       # tokenizar, resolver token para cobrança, salvar na aprovação, remover
│   ├── TokenCheckoutService.cs, SubscriptionCheckoutService.cs, SubscriptionService.cs (UpdateCardAsync)
│   └── PaymentCustomerService.cs                 # troca de CPF/CNPJ remove o cartão
├── AvaBot.API/
│   ├── Controllers/PaymentController.cs          # GET/DELETE me/saved-card
│   └── Validators/PaymentInfoValidator.cs
└── AvaBot.Tests/ (CardDataLeakTest, SavedCardServiceTest, checkouts)

frontend/src/
├── types/payment.ts, Services/PaymentService.ts, hooks/useSavedCard.ts
├── components/admin/payments/CreditCardForm.tsx, SavedCardOption.tsx (novo)
├── components/admin/payments/checkout/CheckoutMethodStep.tsx, CheckoutPayerStep.tsx, CheckoutPaymentStep.tsx
└── pages/admin/ChangeCardPage.tsx, AccountPage.tsx, CheckoutPage.tsx

docs/PAYMENTS.md                                  # analyst
```

**Structure Decision**: web app existente.

**Responsáveis**:
- `ux-designer`: design;
- `dotnet-developer`: backend;
- `frontend-react-developer`: frontend;
- `qa-developer`: testes;
- `analyst`: documentação;
- `devops-engineer`: nada novo de configuração (a chave do `ISecretProtector` já existe).

## Complexity Tracking

Sem violações a justificar.
