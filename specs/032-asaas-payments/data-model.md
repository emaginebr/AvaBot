# Data Model: Pagamento de planos e tokens

Migração única: `AddAsaasPayments`. Convenções do projeto: snake_case com prefixo `avabot_`, FKs `fk_*`
com `ClientSetNull` e `timestamp without time zone` (UTC). Dados de cartão **nunca** são gravados.

## Alterações em tabelas existentes

### `avabot_users`

| Coluna | Tipo | Regra |
|---|---|---|
| `cpf_cnpj` | `varchar(14)` nulo | Só dígitos (11 ou 14), com o dígito verificador validado. Devolvido mascarado. |
| `asaas_customer_id` | `varchar(40)` nulo | `cus_...` do ambiente atual. É limpo se o Asaas responder 404. |

### `avabot_agent_purchases` (feature 031)

Colunas novas:

| Coluna | Tipo | Regra |
|---|---|---|
| `payment_method` | `int` nulo | `Pix=1`, `Boleto=2`, `CreditCard=3`. Nulo nas compras sem cobrança. |
| `asaas_payment_id` | `varchar(40)` nulo | `pay_...`; índice único parcial (não nulo). |
| `agent_subscription_id` | `bigint` nulo | FK `fk_agent_purchase_subscription` → `avabot_agent_subscriptions`. |
| `due_date` | `date` nulo | Vencimento da cobrança. |
| `paid_at` | `timestamp` nulo | Data da confirmação. |
| `card_brand` | `varchar(20)` nulo | Bandeira, por exemplo `VISA`. |
| `card_last4` | `varchar(4)` nulo | Os 4 últimos dígitos. Nada mais do cartão é gravado. |
| `status_checked_at` | `timestamp` nulo | Última consulta ao Asaas, que limita a 1 consulta a cada 30 s. |
| `applied_at` | `timestamp` nulo | Quando o crédito ou o plano foi aplicado. Garante que se aplica uma vez só. |

Enums novos ou estendidos (`AvaBot.DTO/PurchaseDTOs.cs`):

- `PurchaseType`: acrescenta `Renewal = 5` (`renewal`).
- `PurchasePaymentStatus`:

  | Valor | Chave | Significado |
  |---|---|---|
  | `NotCharged = 1` | `not_charged` | Compras antigas (feature 031), downgrade e cancelamento |
  | `Pending = 2` | `pending` | Aguardando pagamento |
  | `Paid = 3` | `paid` | Confirmado e aplicado |
  | `Refused = 4` | `refused` | Cartão recusado ou recusado pela análise de risco |
  | `Expired = 5` | `expired` | PIX ou boleto vencido sem pagamento |
  | `Canceled = 6` | `canceled` | Cancelado pelo dono ou apagado no Asaas |
  | `Refunded = 7` | `refunded` | Estornado ou chargeback |
  | `Review = 8` | `review` | Valor diferente do cobrado; precisa de revisão manual |

- `PaymentMethod` (novo): `Pix = 1` (`pix`), `Boleto = 2` (`boleto`), `CreditCard = 3` (`credit_card`).

Transições: `Pending` → `Paid` | `Refused` | `Expired` | `Canceled` | `Review`; e `Paid` → `Refunded`.
Uma compra `Paid` tem sempre `applied_at` preenchido.

## Tabelas novas

### `avabot_agent_subscriptions`

| Coluna | Tipo | Regra |
|---|---|---|
| `agent_subscription_id` | `bigint` identity | PK `avabot_agent_subscriptions_pkey` |
| `agent_id` | `bigint` | FK `fk_agent_subscription_agent` |
| `asaas_subscription_id` | `varchar(40)` nulo | `sub_...`; índice único parcial |
| `plan_key` / `billing_cycle` | `varchar(40)` / `int` | Plano e ciclo cobrados |
| `value` | `numeric(12,2)` | Valor por período |
| `payment_method` | `int` | `Pix`, `Boleto` ou `CreditCard` |
| `status` | `int` | `Pending=1`, `Active=2`, `Overdue=3`, `Canceled=4`, `Replaced=5`, `Failed=6` |
| `scheduled_plan_key` / `scheduled_billing_cycle` | `varchar(40)` / `int`, nulos | Downgrade agendado para a próxima renovação |
| `card_brand` / `card_last4` | `varchar(20)` / `varchar(4)`, nulos | Só no cartão |
| `next_due_date` | `date` nulo | Próxima cobrança |
| `overdue_since` | `date` nulo | Vencimento da cobrança em atraso |
| `overdue_notices` | `int` default 0 | Avisos de atraso enviados (0, 1 ou 2) |
| `ends_at` | `timestamp` nulo | Fim do período pago, depois de cancelada |
| `canceled_at` | `timestamp` nulo | |
| `created_by_user_id` | `bigint` nulo | FK `fk_agent_subscription_user` |
| `created_at` / `updated_at` | `timestamp` | |

Índices:
- `ix_agent_subscriptions_agent` em `(agent_id, status)`;
- único parcial `ux_agent_subscriptions_agent_active` em `(agent_id)` onde `status IN (2,3)`: no máximo
  uma assinatura ativa ou em atraso por agente.

Transições: `Pending` → `Active` (primeiro pagamento) | `Failed` (recusa ou expiração); `Active` ⇄
`Overdue`; `Active` | `Overdue` → `Canceled` | `Replaced`.

### `avabot_payment_events`

| Coluna | Tipo | Regra |
|---|---|---|
| `payment_event_id` | `bigint` identity | PK |
| `asaas_event_id` | `varchar(60)` | Índice único `ux_payment_events_event`. É a idempotência. |
| `event` | `varchar(60)` | Por exemplo `PAYMENT_RECEIVED` |
| `asaas_payment_id` | `varchar(40)` nulo | |
| `outcome` | `varchar(40)` | `applied`, `ignored`, `duplicate`, `unknown_payment`, `amount_mismatch`, `error` |
| `received_at` | `timestamp` | |

O corpo do aviso **não** é gravado, porque traz nome, CPF e email do pagador.

## Entidades no Domain

- `User`: novas propriedades `CpfCnpj` e `AsaasCustomerId`.
- `AgentPurchase`: as colunas novas acima, mais a navegação `Subscription`.
- `AgentSubscription` (nova), com a navegação `Agent`.
- `PaymentEvent` (nova).

## Configuração (não é tabela)

- `Payments`: `TokenCostUsdPerMillion` (0.30), `TokenMarkup` (3), `UsdBrlRate` (5.50),
  `MinimumChargeBrl` (5.00), `PixExpirationHours` (24), `BoletoDueDays` (3), `OverdueGraceDays` (7),
  `OverdueSecondNoticeDays` (3), `SubscriptionInviteDays` (7).
- `Asaas`: `Environment`, `ApiKey`, `ApiUrl`, `WebhookToken`, `UserAgent` e `TimeoutSeconds` (skill).
