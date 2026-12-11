# API e erros

Rotas relativas à base da API (ex.: `/api`). Troque `resources` pelo recurso cobrado. **Nenhuma rota,
campo, código de erro ou mensagem cita o provedor.** As respostas nunca trazem ids do provedor
(`pay_`, `cus_`, `sub_`, `evt_`), URLs dele nem o token do cartão.

## Rotas

| Método | Rota | Quem | Descrição |
|---|---|---|---|
| GET | `plans` (ou `products`) | anônimo | catálogo com preços em R$, `available`, motivo de indisponibilidade e `payments { enabled, methods, minimumChargeBrl }` |
| GET / PUT | `me/billing-profile` | autenticado | CPF/CNPJ do pagador, mascarado; trocar apaga o cartão salvo |
| GET | `me/saved-card` | autenticado | `{ brand, last4, createdAt }` ou `null` |
| DELETE | `me/saved-card` | autenticado | remove; `200` "Cartão removido." mesmo sem cartão |
| POST | `resources/{id}/orders` | dono | compra avulsa com pagamento; `201` `PaymentCheckoutInfo` |
| GET | `resources/{id}/subscription` | membros | assinatura atual ou pendente, `status = "none"` sem nenhuma |
| POST | `resources/{id}/subscription` | dono | primeira assinatura, upgrade ou troca para anual |
| DELETE | `resources/{id}/subscription` | dono | cancela; o plano vale até `endsAt` |
| PUT | `resources/{id}/subscription/card` | dono | troca o cartão das próximas cobranças |
| GET | `resources/{id}/plan/preview?planKey=&billingCycle=` | dono | prévia: `changeKind`, `listAmount`, `prorationCredit`, `prorationDays`, `totalAmount`, `minimumApplied`, `effectiveAt`, `nextChargeAmount`, `nextChargeDate` |
| PUT | `resources/{id}/plan` | dono | downgrade agendado ou gratuito; upgrade responde `402 payment_required` |
| GET | `resources/{id}/orders` | membros | histórico paginado |
| GET | `orders/{orderId}/payment` | membros | situação atualizada + dados do PIX/boleto (polling) |
| GET | `orders/{orderId}/boleto.pdf` | membros | PDF do boleto **servido pela própria API** (proxy) |
| POST | `orders/{orderId}/cancel` | dono | cancela pedido pendente (renovação: `400`) |
| POST | `webhooks/payments` | provedor (header do token) | avisos de cobrança |

Rotas com dados de cartão ou CPF/CNPJ levam `[SensitivePayload]`: erro de *model binding* responde
`400` "Dados inválidos. Confira os campos e tente de novo.", sem os erros do `ModelState` (que podem
ecoar trechos do valor).

## Contratos

### `PaymentInfo` (entrada)

```json
{ "method": "pix" }
```

```json
{ "method": "credit_card", "saveCard": true,
  "creditCard": { "holderName": "...", "number": "...", "expiryMonth": "05", "expiryYear": "2030", "ccv": "123" },
  "creditCardHolder": { "name": "...", "email": "...", "cpfCnpj": "...", "postalCode": "...", "addressNumber": "...", "phone": "..." } }
```

```json
{ "method": "credit_card", "useSavedCard": true }
```

| Campo | Regra | Mensagem (`400`) |
|---|---|---|
| `method` | `pix`, `boleto` ou `credit_card` | "Forma de pagamento inválida." |
| `creditCard.number` | 13–19 dígitos, Luhn | "Número do cartão inválido." |
| `expiryMonth/Year` | mês 1–12; ano 2 ou 4 dígitos; não vencido | "Validade do cartão vencida." |
| `ccv` | 3–4 dígitos | "Código de segurança inválido." |
| `creditCardHolder.cpfCnpj` | DV válido | "CPF ou CNPJ inválido." |
| `postalCode` / `phone` | 8 dígitos / 10–11 dígitos | "CEP inválido." / "Telefone inválido." |
| `saveCard` | só com `credit_card` e cartão aberto | "O cartão salvo só vale no pagamento com cartão de crédito." |
| `useSavedCard` | só com `credit_card`, sem cartão aberto e sem `saveCard` | "Para usar o cartão salvo, não envie os dados de outro cartão." |

Os validadores **nunca repetem o valor enviado**. Os DTOs de cartão sobrescrevem `ToString()` com
`"***"`.

### `PaymentCheckoutInfo` (saída)

```json
{
  "orderId": 123,
  "status": "pending",
  "method": "pix",
  "amount": 24.75,
  "listAmount": 24.75,
  "prorationCredit": 0,
  "dueDate": "2027-01-08",
  "pix": { "qrCodeImage": "data:image/png;base64,...", "copyPaste": "000201...", "expiresAt": "2027-01-08T12:00:00Z" },
  "boleto": { "digitableLine": "...", "pdfUrl": "/api/orders/123/boleto.pdf" },
  "card": { "brand": "MASTERCARD", "last4": "8275" },
  "message": null,
  "cardSaved": true,
  "cardSavedMessage": "Cartão salvo para as próximas compras."
}
```

- `pdfUrl` aponta para a **própria API**, nunca para o domínio do provedor.
- `status`: `not_charged`, `pending`, `paid`, `refused`, `expired`, `canceled`, `refunded`, `review`.
- `cardSaved`: `null` sem `saveCard`; `true` salvo; `false` não foi possível (a compra seguiu).

### `SubscriptionInfo`

`status`, `planKey`, `planName`, `billingCycle`, `value`, `method`, `card { brand, last4 }`,
`nextDueDate`, `endsAt`, `scheduledPlanKey`, `scheduledBillingCycle`, `pendingOrderId`, `frozen`,
`overdueSince`, `pendingApplyAt`.

## Erros

Envelope do projeto (ex.: `Result { sucesso, mensagem, erros, dados }`), com um **código estável** para
o frontend decidir o que fazer:

| HTTP | Código | Quando | `dados` |
|---|---|---|---|
| 400 | — | dado inválido, produto indisponível ou abaixo do mínimo, combinação inválida | — |
| 400 | `saved_card_unavailable` | sem cartão salvo ou cartão de outro cliente | — |
| 402 | `payment_refused` | cartão recusado (só `invalid_creditCard`) | `PaymentCheckoutInfo` do pedido recusado |
| 402 | `payment_required` | troca de plano que precisa de pagamento pelo `PUT plan` | `{ requiresPayment, planKey, billingCycle }` |
| 403 | — | não é o dono | — |
| 404 | — | recurso ou pedido fora do alcance do usuário | — |
| 409 | `payment_pending` | já existe pedido pendente igual | `PaymentCheckoutInfo` dele |
| 409 | `subscription_pending` | já existe assinatura pendente | `{ pendingOrderId }` |
| 503 | `payment_unavailable` | pagamento desligado ou provedor indisponível | — |
| 500 | — | inesperado | — |

### Mensagens fixas (nunca a do provedor)

| Situação | Mensagem |
|---|---|
| cartão recusado | "Pagamento recusado pelo emissor do cartão." |
| cartão salvo recusado | "O cartão salvo foi recusado. Use outro cartão." |
| outro `400` no cartão | "Não foi possível processar o cartão. Confira os dados." |
| `400` ao gerar a cobrança | "Não foi possível gerar a cobrança. Confira o CPF ou CNPJ e os dados do pagador." |
| provedor fora / pagamento desligado | "Pagamento indisponível no momento." |
| inesperado | "Não foi possível concluir o pagamento agora. Tente de novo em instantes." |
| abaixo do mínimo | "Valor abaixo do mínimo de R$ 5,00 para pagamento." |
| cancelar não pendente | "Só é possível cancelar um pagamento pendente." |
| cancelar renovação | "A cobrança de renovação é cancelada pela assinatura." |
| cobrança da assinatura ainda não gerada | "A cobrança está sendo gerada. Esta tela atualiza sozinha." |
