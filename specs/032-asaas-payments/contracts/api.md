# Contrato da API: pagamentos

Todas as rotas usam o envelope `Result` do projeto e exigem `[Authorize]`, exceto o webhook. Com o
pagamento desligado (sem `Asaas:ApiKey`), as rotas que iniciam pagamento respondem `503` com "Pagamento
indisponível no momento.".

## Catálogo

### `GET /plans` (alterada, sem quebrar o contrato)

Campo novo `tokenPackPrices` ao lado de `tokenPacks`:

```json
{
  "tokenPacks": [1000000, 5000000, 10000000],
  "tokenPackPrices": [
    { "tokens": 1000000, "priceUsd": 0.90, "priceBrl": 4.95, "available": false,
      "unavailableReason": "Valor abaixo do mínimo de R$ 5,00 para pagamento." },
    { "tokens": 5000000, "priceUsd": 4.50, "priceBrl": 24.75, "available": true, "unavailableReason": null }
  ],
  "payments": { "enabled": true, "methods": ["pix", "boleto", "credit_card"], "minimumChargeBrl": 5.00 }
}
```

## Dados do pagador

- `GET /me/billing-profile` → `{ "cpfCnpj": "***.456.789-**" | null, "hasCpfCnpj": true }`
- `PUT /me/billing-profile` `{ "cpfCnpj": "12345678909" }` → `200` com o mesmo formato. Um CPF ou CNPJ
  inválido responde `400` "Informe um CPF ou CNPJ válido.".

## Corpo de pagamento (comum)

```json
{
  "method": "pix | boleto | credit_card",
  "cpfCnpj": "12345678909",
  "creditCard": {
    "holderName": "NOME IMPRESSO", "number": "5162306219378829",
    "expiryMonth": "05", "expiryYear": "2028", "ccv": "318"
  },
  "creditCardHolder": {
    "name": "Nome do titular", "email": "titular@exemplo.com", "cpfCnpj": "12345678909",
    "postalCode": "01310100", "addressNumber": "1000", "phone": "11999999999"
  }
}
```

- **Campos opcionais**: `cpfCnpj` só é obrigatório se o usuário ainda não tiver um guardado.
  `creditCard` e `creditCardHolder` só valem em `credit_card`.
- **Validação**:
  - número pelo algoritmo de Luhn, com 13 a 19 dígitos;
  - mês de 01 a 12;
  - ano e mês não vencidos;
  - CCV com 3 ou 4 dígitos;
  - CPF ou CNPJ válido;
  - CEP com 8 dígitos.
  - As mensagens **não** repetem o valor enviado. Exemplos: "Número do cartão inválido.", "Validade do
    cartão vencida.".
- **Dados do cartão**: nunca são gravados, logados nem devolvidos.

## Resposta de pagamento `PaymentCheckoutInfo`

```json
{
  "purchaseId": 123,
  "status": "pending | paid | refused | expired | canceled | refunded | review",
  "method": "pix",
  "amount": 24.75,
  "currency": "BRL",
  "pix": { "qrCodeImage": "<base64 png>", "payload": "000201...", "expiresAt": "2026-12-09T15:00:00Z" },
  "boleto": { "identificationField": "23793.38128 ...", "bankSlipUrl": "https://...", "dueDate": "2026-12-11" },
  "card": { "brand": "MASTERCARD", "last4": "8829" },
  "message": "Pagamento confirmado."
}
```

`pix`, `boleto` e `card` aparecem só na forma correspondente. O `bankSlipUrl` é o PDF do boleto, para
baixar; não é uma página de pagamento.

## Tokens

### `POST /agents/{id}/token-packs` (alterada)

- **Corpo**: `{ "tokens": 5000000, "payment": { ...corpo de pagamento... } }`.
- **Antes**: creditava na hora.
- **Agora**:
  - cria a compra e a cobrança;
  - responde `201` com `PaymentCheckoutInfo`;
  - credita só na confirmação. Cartão aprovado: `status = "paid"` e crédito já feito.
- **Erros**:
  - `400`: pacote inválido ou abaixo do mínimo, ou dado inválido;
  - `402`: cartão recusado ("Pagamento recusado pelo emissor do cartão.");
  - `403`: não é o dono;
  - `404`: agente não encontrado;
  - `409`: já existe uma compra pendente do mesmo pacote; a resposta traz o `PaymentCheckoutInfo` dela;
  - `503`: pagamento desligado ou Asaas indisponível.

## Assinatura do plano

### `GET /agents/{id}/subscription` (membros)

```json
{
  "status": "none | pending | active | overdue | canceled",
  "planKey": "business", "planName": "Business", "billingCycle": "monthly",
  "value": 990.00, "method": "credit_card", "card": { "brand": "VISA", "last4": "1234" },
  "nextDueDate": "2027-01-08", "endsAt": null,
  "scheduledPlanKey": null, "scheduledPlanName": null, "scheduledBillingCycle": null,
  "pendingPurchaseId": null
}
```

### `POST /agents/{id}/subscription` (dono)

- **Corpo**: `{ "planKey": "business", "billingCycle": "monthly", "confirm": false, "payment": { ... } }`.
- **Para quê**: upgrade, troca de mensal para anual ou primeira assinatura.
- **Resposta**: `201` com `PaymentCheckoutInfo`. O plano muda só na confirmação; no cartão aprovado, já
  na resposta.
- **Perda de recursos**: segue a regra da feature 028; sem `confirm`, responde `409` com `lostFeatures`.
- **Erros**:
  - `400`: plano gratuito ou inválido. Para o Gratuito, use `DELETE`;
  - `409`: já existe uma assinatura pendente; a resposta traz o `pendingPurchaseId`;
  - `402`: cartão recusado;
  - `503`: pagamento desligado ou Asaas indisponível.

### `PUT /agents/{id}/plan` (alterada)

- **Continua valendo para**: downgrade para outro plano pago e troca de anual para mensal. Nesses casos,
  agenda a troca para a próxima renovação, responde `200` com o `AgentPlanInfo` e traz `scheduled`.
- **Upgrade, troca de mensal para anual ou plano pago sem assinatura**: responde `402` com
  `{ "requiresPayment": true }`, e o painel usa o `POST /subscription`.
- **Gratuito**: equivale a `DELETE /subscription`.

### `DELETE /agents/{id}/subscription` (dono)

Cancela a assinatura e apaga as cobranças pendentes no Asaas. O plano continua até `endsAt`. Responde
`200` com a assinatura.

### `PUT /agents/{id}/subscription/card` (dono)

- **Corpo**: `{ "creditCard": {...}, "creditCardHolder": {...} }`.
- **O que faz**: troca o cartão das próximas cobranças.
- **Resposta**: `200` com `card { brand, last4 }`. Sem assinatura no cartão: `400`.

## Compras

### `GET /purchases/{purchaseId}/payment` (membros do agente)

- **Resposta**: `PaymentCheckoutInfo` atualizado. O PIX e o boleto são lidos do Asaas na hora.
- **Situação**: com a compra pendente há mais de 1 minuto, a rota consulta o Asaas, no máximo uma vez a
  cada 30 segundos por compra.
- **Erros**: `404` para quem não é membro.

### `POST /purchases/{purchaseId}/cancel` (dono)

Só para compras `pending`. Apaga a cobrança no Asaas e marca "Cancelada". Se a compra pertence a uma
assinatura pendente, a assinatura vira `Failed`. Responde `200` com `PaymentCheckoutInfo`.

### `GET /agents/{id}/purchases` e `GET /me/purchases` (feature 031, campos novos)

Cada item ganha os campos:
- `paymentMethod`: `pix`, `boleto`, `credit_card` ou `null`;
- `paymentStatus`: os valores novos do enum;
- `card`: `{ brand, last4 }` ou `null`;
- `dueDate` e `paidAt`;
- `canReopen`: `true` em PIX ou boleto pendente;
- `canCancel`: `true` em compra pendente, quando quem pergunta é o dono.

O `type` ganha `renewal`.

## Webhook

### `POST /webhooks/asaas` (anônima)

- **Autenticação**: header `asaas-access-token`. Ausente ou errado: `401`, sem processar.
- **Corpo**: `{ id, event, dateCreated, payment }`. Não é logado nem gravado.
- **Resposta**: sempre `200`, inclusive para evento repetido, ignorado ou de cobrança desconhecida. O
  resultado é registrado em `avabot_payment_events`.
- **Eventos tratados**: ver research R7.
