# Contrato da API: Emails e histórico de compras

As respostas usam o envelope `Result` (`sucesso`, `mensagem`, `erros`, `dados`), em JSON camelCase, com
JWT.

## `GET /agents/{id}/purchases?page=1&pageSize=20` (membros do agente)

```json
{ "sucesso": true, "dados": {
  "items": [
    { "agentPurchaseId": 12, "agentId": 3, "agentName": "Ava", "type": "upgrade",
      "fromPlan": "Basic", "toPlan": "Business", "billingCycle": "monthly", "tokens": null,
      "amount": 990.00, "currency": "BRL", "paymentStatus": "not_charged",
      "createdBy": "Rodrigo", "createdAt": "2026-12-08T13:00:00Z" },
    { "agentPurchaseId": 11, "agentId": 3, "agentName": "Ava", "type": "token_pack",
      "fromPlan": null, "toPlan": null, "billingCycle": null, "tokens": 5000000,
      "amount": null, "currency": "BRL", "paymentStatus": "not_charged",
      "createdBy": "Rodrigo", "createdAt": "2026-12-08T12:40:00Z" }
  ],
  "page": 1, "pageSize": 20, "total": 2 } }
```

Regras:
- Mais recentes primeiro.
- `pageSize` vai de 1 a 50; o padrão é 20.
- Agente de que a pessoa não é membro → 404 "Agente nao encontrado".
- Sem exigência de plano.

## `GET /me/purchases?agentId=3&page=1&pageSize=20` (JWT)

- Mesmo formato, com as compras de todos os agentes de que o usuário é membro **hoje**, na ordem do mais
  recente.
- `agentId` é opcional. Com um agente de que a pessoa não é membro, a lista vem vazia (não 404, para não
  revelar ids).

## Alterados (sem mudança de contrato)

- `PUT /agents/{id}/plan`: grava a compra e põe o email `plan-changed` na fila. A resposta não muda.
- `POST /agents/{id}/token-packs`: grava a compra e põe o email `tokens-purchased` na fila. A resposta não
  muda.

## Emails (feature 025)

### `plan-changed`

| Campo | Exemplo |
|---|---|
| assunto | `{{changeLabel}}: {{agentName}} agora está no plano {{toPlan}}` |
| `changeLabel` | Upgrade de plano / Downgrade de plano / Troca de ciclo |
| `fromPlan` / `toPlan` | Basic / Business |
| `cycleLabel` | mensal / anual (20% de desconto) |
| `amountLabel` | R$ 990,00 por mês / R$ 9.504,00 por ano / Gratuito |
| `featuresSummary` | Recursos liberados: WhatsApp e MCP. |
| `actorName`, `changedAt` | Rodrigo, 08/12/2026 10:00 |
| `planUrl`, `purchasesUrl` | {app}/admin/plan, {app}/admin/purchases |

### `tokens-purchased`

| Campo | Exemplo |
|---|---|
| assunto | `Tokens adicionados ao agente {{agentName}}` |
| `tokensLabel` | 5.000.000 tokens |
| `extraBalanceLabel` | 6.000.000 tokens avulsos |
| `actorName`, `purchasedAt` | Rodrigo, 08/12/2026 10:00 |
| `planUrl`, `purchasesUrl` | idem |

Os dois emails trazem a frase "Nenhuma cobrança foi feita. A cobrança será ativada em breve, e você será
avisado antes." e vão só para o dono.
