# API Contract: Pacote mínimo, upgrade proporcional e downgrade no fim do período

Base `/api`, envelope `Result`, JSON camelCase.

## `GET agents/{id}/plan/preview?planKey={key}&billingCycle={monthly|annual}` (alterado)

```json
{
  "changeKind": "upgrade",
  "chargeNow": true,
  "listAmount": 399.00,
  "prorationCredit": 132.66,
  "prorationDays": 20,
  "prorationPeriodDays": 30,
  "paidAmount": 199.00,
  "totalAmount": 266.34,
  "minimumApplied": false,
  "effectiveAt": null,
  "nextChargeAmount": 399.00,
  "nextChargeDate": "2027-01-08",
  "lostFeatures": [],
  "isDowngrade": false
}
```

| `changeKind` | Quando | `chargeNow` | `effectiveAt` |
|---|---|---|---|
| `upgrade` | plano de ordem maior | true | nulo (na confirmação) |
| `to_annual` | mesmo plano, mensal → anual | true | nulo |
| `downgrade` | plano pago de ordem menor | false | fim do período pago |
| `to_monthly` | mesmo plano, anual → mensal | false | fim do período pago |
| `cancel` | Gratuito | false | fim do período pago (ou agora, sem assinatura ou congelado) |
| `current` | mesmo plano e ciclo | false | nulo |

No `downgrade` e no `to_monthly`, `nextChargeAmount` é o valor do plano novo e `nextChargeDate` é o
vencimento atual. Os valores do crédito são `0` quando não há período pago em vigor.

## `POST agents/{id}/subscription` (alterado)

Recalcula o crédito no servidor. A compra criada (`AgentPurchaseInfo`) passa a trazer `listAmount` e
`prorationCredit`, com `amount` igual ao valor cobrado. A resposta de checkout continua a mesma.

## `POST agents/{id}/token-packs`

`tokens` fora do catálogo (ex.: 1 000 000) → 400, "Pacote indisponível. Escolha 2, 5 ou 10 milhões de
tokens.".

## `GET plans`

`tokenPacks: [2000000, 5000000, 10000000]`.

## Histórico (`AgentPurchaseInfo`)

Campos novos: `listAmount` (number ou nulo), `prorationCredit` (number ou nulo) e `scheduledApplyAt`
(data ou nulo; renovação paga aguardando o fim do período, mostrada como "Paga, vale a partir de
{data}").
