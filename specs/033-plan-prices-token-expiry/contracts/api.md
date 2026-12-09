# API Contract: Novos preços, consultoria no Max e tokens de IA com validade

**Feature**: 033-plan-prices-token-expiry

Base `/api`. Todas as respostas usam o envelope `Result` (`sucesso`, `mensagem`, `erros`, `dados`). JSON
em camelCase. Datas e horas em ISO 8601 UTC; datas sem hora (`yyyy-MM-dd`) no horário de Brasília.

---

## `GET plans` (alterado, anônimo)

Cada plano ganha `consulting`:

```json
{ "key": "max", "name": "Max", "monthlyPrice": 2500, "annualDiscountPercent": 20,
  "annualMonthlyPrice": 2000, "annualTotalPrice": 24000, "monthlyTokens": 10000000,
  "customBranding": true, "telegram": true, "whatsapp": true, "powerBI": true, "mcp": true,
  "consulting": true }
```

- `consulting` é `true` só no Max. É informativo e não aparece em `lostFeatures` nem em
  `plan_feature_unavailable`.
- Preços: `pro` 199, `business` 399, `business_bi` 990. O anual continua derivado deles
  (`annualMonthlyPrice`, `annualTotalPrice`).
- O campo `monthlyTokens` mantém o nome. Na tela, ele vira "tokens a cada 30 dias".

## `GET agents/{id}/plan` (alterado, membros)

O objeto `plan` ganha:

| Campo | Tipo | Descrição |
|---|---|---|
| `expiresOn` | `string` (`yyyy-MM-dd`) ou nulo | vencimento do período pago em vigor (Brasília); nulo no Gratuito |
| `frozen` | `bool` | plano pago vencido sem pagamento (research R4) |
| `pendingPurchaseId` | `long` ou nulo | compra em aberto para o botão "Pagar agora" quando `frozen` |

`renewsAt` continua sendo o instante UTC do fim da cobertura (`plan_renews_at`).

## `GET agents/{id}/subscription` (alterado, membros)

- `nextDueDate`: vencimento do período em vigor e data da próxima cobrança.
- `graceEndsAt`: **removido**. A tolerância deixou de existir.
- `overdueSince`: continua (data em que a conta congelou).
- `frozen` (novo, `bool`).

## `GET agents/{id}/token-quota` (alterado, membros)

Substitui os campos mensais e o avulso (`periodStart`, `renewsAt`, `quotaTokens`, `usedTokens`,
`monthlyQuotaTokens`, `monthlyUsedTokens`, `monthlyRemainingTokens` e `extraTokens` são removidos).

```json
{
  "appliesToAgent": true,
  "availableTokens": 4200000,
  "planTokens": 1200000,
  "purchasedTokens": 3000000,
  "nextExpiration": { "expiresAt": "2027-01-09T03:00:00Z", "tokens": 1200000 },
  "nextPlanCredit": { "startsAt": "2027-01-09T03:00:00Z", "tokens": 3000000 },
  "planPeriodTokens": 3000000,
  "frozen": false,
  "status": "ok",
  "monthUsedTokens": 1800000,
  "blockedMessages": 0
}
```

| Campo | Regra |
|---|---|
| `availableTokens` | soma do restante dos lotes ativos (`planTokens` + `purchasedTokens`) |
| `nextExpiration` | lote ativo com o menor `expiresAt` e o restante dele; nulo sem lotes ativos |
| `nextPlanCredit` | próximo lote do plano a liberar (plano anual); nulo se não houver |
| `planPeriodTokens` | `monthlyTokens` do plano atual (0 no Gratuito e no Basic) |
| `status` | `exhausted` se `availableTokens` ≤ 0; `low` se `planPeriodTokens` > 0 e `availableTokens` < 10% dele; senão `ok` |
| `monthUsedTokens`, `blockedMessages` | estatística do mês do calendário (Brasília) |

## `GET agents/{id}/token-lots?page=1&pageSize=20` (novo, membros)

Lotes do agente, exceto os a liberar, do `startsAt` mais recente para o mais antigo. `pageSize` vai de 1 a
50, com padrão 20. Quem não é membro recebe 404 "Agente nao encontrado".

```json
{
  "items": [
    {
      "lotId": 12,
      "source": "purchase",
      "planName": null,
      "tokensGranted": 5000000,
      "tokensUsed": 2000000,
      "tokensRemaining": 3000000,
      "tokensExpired": 0,
      "tokensRevoked": 0,
      "startsAt": "2026-12-10T17:00:00Z",
      "expiresAt": "2027-01-09T17:00:00Z",
      "status": "active",
      "expiringSoon": false,
      "agentPurchaseId": 31
    }
  ],
  "page": 1,
  "pageSize": 20,
  "total": 4
}
```

- `source`: `plan` ou `purchase`.
- `status`: `active`, `exhausted`, `expired`, `refunded` ou `replaced`.
- Em cada lote, `tokensGranted = tokensUsed + tokensRemaining + tokensExpired + tokensRevoked` (SC-007).

## `POST agents/{id}/token-packs` (sem mudança de contrato)

Na confirmação, o pacote vira um lote `purchase` com validade de 30 dias, em vez de somar ao saldo
avulso. A resposta e o checkout continuam os da feature 032.

## Canais com a conta congelada

| Canal | Resposta |
|---|---|
| `POST sessions` e retomada (site e widget) | mesma resposta de agente indisponível que a do agente suspenso |
| WebSocket do chat público | mensagem de indisponível, como no agente suspenso |
| WebSocket do chat do painel | evento de erro "O plano deste agente venceu em {dd/MM/yyyy}. Pague para reativar." |
| Webhook do Telegram e do WhatsApp | 200 sem processar (o bot não responde) |
| MCP (token do agente) | erro da ferramenta "O plano do agente venceu em {dd/MM/yyyy}. O dono precisa pagar para reativar." |

As rotas do painel (configuração, plano, pagamento, tokens) continuam funcionando.

## Webhook do Asaas (comportamento)

- `PAYMENT_CONFIRMED` ou `PAYMENT_RECEIVED` de uma cobrança da assinatura:
  - abre o período (research R2);
  - cria os lotes do plano;
  - reposiciona a próxima cobrança: `POST subscriptions/{id}` com `nextDueDate` e
    `updatePendingPayments: true` (R3).
- `PAYMENT_OVERDUE`: marca a assinatura `Overdue` e envia o email `payment-overdue`. **Não** muda o
  plano. O congelamento vem da data (R4).
- `PAYMENT_REFUNDED`:
  - de um pacote, revoga o lote;
  - de um pagamento do plano, revoga os lotes ligados e segue a regra da feature 032 para o plano.
