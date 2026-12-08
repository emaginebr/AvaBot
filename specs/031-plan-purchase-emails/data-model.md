# Data Model: Emails e histórico de compras

## AgentPurchase (nova), tabela `avabot_agent_purchases`

| Campo | Coluna | Tipo | Regra |
|---|---|---|---|
| `AgentPurchaseId` | `agent_purchase_id` | `bigint` identity | PK `avabot_agent_purchases_pkey` |
| `AgentId` | `agent_id` | `bigint` | obrigatório; FK `fk_agent_purchase_agent` → `avabot_agents`, ClientSetNull |
| `Type` | `type` | `integer` (enum `PurchaseType`) | `Upgrade = 1`, `Downgrade = 2`, `CycleChange = 3`, `TokenPack = 4` |
| `FromPlanKey` / `FromPlanName` | `from_plan_key` / `from_plan_name` | `varchar(40)` / `varchar(80)` | nulos em `TokenPack` |
| `ToPlanKey` / `ToPlanName` | `to_plan_key` / `to_plan_name` | `varchar(40)` / `varchar(80)` | nulos em `TokenPack` |
| `BillingCycle` | `billing_cycle` | `integer` nulo | ciclo do plano novo; nulo em `TokenPack` |
| `Tokens` | `tokens` | `bigint` nulo | só em `TokenPack` |
| `Amount` | `amount` | `numeric(12,2)` nulo | valor da época; nulo = "—" (tokens e carga inicial) |
| `Currency` | `currency` | `varchar(3)` | `BRL` |
| `PaymentStatus` | `payment_status` | `integer` (enum `PurchasePaymentStatus`) | `NotCharged = 1` nesta fase |
| `UserId` | `user_id` | `bigint` nulo | quem fez; FK `fk_agent_purchase_user` → `avabot_users`, ClientSetNull |
| `CreatedAt` | `created_at` | `timestamp without time zone` | UTC |

Índice: `ix_agent_purchases_agent_created` em `(agent_id, created_at DESC)`.

Migração `AddAgentPurchases`:
- cria a tabela, as FKs e o índice;
- faz a carga inicial (R2):
  - trocas com `reason = 2` de `avabot_agent_plan_changes`, com o `type` pelo `CASE` da ordem e os nomes
    dos planos do catálogo, também por `CASE`;
  - pacotes de `avabot_agent_token_packs`;
  - nos dois casos, `amount` nulo e `payment_status = 1`.

## Tabelas existentes

`avabot_agent_plan_changes` e `avabot_agent_token_packs` não mudam e continuam sendo gravadas.

## DTOs

- `AgentPurchaseInfo`:
  - `agentPurchaseId`, `agentId`, `agentName`;
  - `type` (`upgrade` | `downgrade` | `cycle_change` | `token_pack`);
  - `fromPlan`, `toPlan`, `billingCycle`, `tokens`;
  - `amount` (number | null), `currency`;
  - `paymentStatus` (`not_charged`), `createdBy`, `createdAt`.
- `AgentPurchaseListInfo`: `{ items, page, pageSize, total }`.

## Transições

- **Troca de plano (`AgentPlanService.ChangeAsync`)**:
  1. Grava `Agent`, `AgentPlanChange` e `AgentPurchase` (tipo por R4, valor por R3).
  2. Põe o email `plan-changed` na fila.
- **Compra de tokens (`TokenPackService.AddAsync`)**:
  1. Grava o saldo, `AgentTokenPack` e `AgentPurchase` (`TokenPack`, valor nulo).
  2. Põe o email `tokens-purchased` na fila.
- **Mesmo plano e ciclo**: nada é gravado e não sai email.
