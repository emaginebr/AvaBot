# API Contract: Cartão de crédito salvo

**Feature**: 034-saved-card-checkout

Base `/api`, envelope `Result` (`sucesso`, `mensagem`, `erros`, `dados`) e JSON em camelCase. As rotas de
cartão seguem com `[SensitivePayload]`.

## `PaymentInfo` (alterado)

Usado em `POST agents/{id}/token-packs`, `POST agents/{id}/subscription` e
`PUT agents/{id}/subscription/card`.

```json
{ "method": "credit_card", "useSavedCard": true }
```

```json
{ "method": "credit_card", "saveCard": true,
  "creditCard": { "holderName": "...", "number": "...", "expiryMonth": "05", "expiryYear": "2030", "ccv": "123" },
  "creditCardHolder": { "name": "...", "email": "...", "cpfCnpj": "...", "postalCode": "...", "addressNumber": "...", "phone": "..." } }
```

| Campo | Regra |
|---|---|
| `saveCard` | opcional, padrão `false`; só com `credit_card` e cartão aberto |
| `useSavedCard` | opcional, padrão `false`; com `true`, `creditCard` e `creditCardHolder` vazios e `saveCard` falso |

### Erros novos

| HTTP | Código | Mensagem | Quando |
|---|---|---|---|
| 400 | `saved_card_unavailable` | "Não há cartão salvo. Use outro cartão." | `useSavedCard` sem cartão salvo, ou com cartão ligado a outro cliente (o cartão é apagado) |
| 400 | `saved_card_unavailable` | "O cartão salvo é de outro cadastro de pagador. Use outro cartão." | troca do cartão da assinatura com `useSavedCard` e o cartão salvo de outro cliente que não o da assinatura; o cartão **não** é apagado (research R10) |
| 402 | `payment_refused` (o mesmo da 032) | "O cartão salvo foi recusado. Use outro cartão." | recusa com o cartão salvo; o cartão continua salvo |

## `PaymentCheckoutInfo` (alterado)

| Campo novo | Tipo | Regra |
|---|---|---|
| `cardSaved` | `bool` ou nulo | nulo sem `saveCard`; `true` se o cartão foi salvo, com a cobrança **aprovada ou pendente** (em análise de risco, ou a primeira cobrança da assinatura ainda não gerada); `false` se a tokenização ou a gravação falhou (compra seguiu normalmente) |
| `cardSavedMessage` | `string` ou nulo | "Cartão salvo para as próximas compras." ou "Não foi possível salvar o cartão. A compra foi concluída normalmente." |

A recusa imediata responde `402` e não salva. Se a compra pendente que salvou o cartão for recusada
ou reprovada depois (aviso do Asaas ou conciliação), o cartão salvo é apagado, se ainda for o dela
(research R10).

Na troca do cartão da assinatura, a resposta atual (`CardSummaryInfo`) ganha os mesmos dois campos. O
token é gerado com o **cliente da assinatura**; com `saveCard`, o cartão só é salvo se esse cliente for o
cliente atual do usuário. Senão, a troca segue e `cardSaved` vem `false` (research R10).

## `GET me/saved-card` (novo, autenticado)

```json
{ "sucesso": true, "dados": { "brand": "MASTERCARD", "last4": "8275", "createdAt": "2026-12-09T14:02:00Z" } }
```

Sem cartão salvo, `dados` é `null`. O token nunca aparece.

## `DELETE me/saved-card` (novo, autenticado)

Apaga o cartão salvo do usuário logado. Responde 200 com "Cartão removido.", inclusive quando não havia
cartão.

## Histórico de compras

`PurchaseInfo` ganha `paidWithSavedCard` (bool). A coluna "Forma" continua "Cartão •••• {final}".

## Asaas (chamadas novas e alteradas)

| Chamada | Uso |
|---|---|
| `POST creditCard/tokenizeCreditCard` | `customer`, `creditCard`, `creditCardHolderInfo`, `remoteIp` → `creditCardToken`, `creditCardBrand`, `creditCardNumber` |
| `POST payments` | aceita `creditCardToken` no lugar de `creditCard` + `creditCardHolderInfo` |
| `POST subscriptions` | idem |
| `PUT subscriptions/{id}/creditCard` | idem |
| `GET subscriptions/{id}` | na troca do cartão da assinatura, lê o `customer` da assinatura (research R10) |
