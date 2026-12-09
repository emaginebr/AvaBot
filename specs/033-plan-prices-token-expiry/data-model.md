# Data Model: Novos preços, consultoria no Max e tokens de IA com validade

**Feature**: 033-plan-prices-token-expiry | **Date**: 2026-12-09

Migração única: `PlanPeriodsAndTokenLots`.

---

## Tabela nova `avabot_agent_token_lots`

Um lote de tokens dos modelos da AvaBot. Ver research R5.

| Coluna | Tipo | Regra |
|---|---|---|
| `lot_id` | `bigint` identity | PK `avabot_agent_token_lots_pkey` |
| `agent_id` | `bigint` not null | FK `fk_agent_token_lot` → `avabot_agents` (`ClientSetNull`) |
| `source` | `integer` not null | 1 `plan`, 2 `purchase` |
| `agent_purchase_id` | `bigint` null | FK `fk_agent_purchase_token_lot` → `avabot_agent_purchases`: compra que gerou o lote (pacote ou pagamento do plano) |
| `plan_key` | `varchar(40)` null | só nos lotes do plano |
| `plan_name` | `varchar(80)` null | nome da época, para a tabela |
| `tokens_granted` | `bigint` not null | > 0 |
| `tokens_used` | `bigint` not null default 0 | 0 ≤ `tokens_used` ≤ `tokens_granted` |
| `starts_at` | `timestamp` not null | UTC; lote "a liberar" enquanto `starts_at` > agora |
| `expires_at` | `timestamp` not null | UTC; > `starts_at` |
| `revoked_at` | `timestamp` null | UTC; lote retirado |
| `revoke_reason` | `integer` null | 1 `refund`, 2 `replaced`, 3 `plan_refund` |
| `created_at` | `timestamp` not null | UTC |

Índices:
- `ix_agent_token_lots_agent_expires` em `(agent_id, expires_at)`: consumo e saldo.
- `ix_agent_token_lots_agent_starts` em `(agent_id, starts_at DESC)`: tabela da tela.
- `ux_agent_token_lots_purchase_start`, único em `(agent_purchase_id, starts_at)` com
  `agent_purchase_id` não nulo: a mesma confirmação aplicada duas vezes não duplica lotes.

### Situação (derivada, não gravada)

| Situação | Condição (`now` = agora em UTC) |
|---|---|
| `refunded` / `replaced` | `revoked_at` não nulo (motivo 1 e 3 → `refunded`; 2 → `replaced`) |
| `scheduled` (a liberar) | `starts_at > now` |
| `expired` | `expires_at <= now` e `tokens_used < tokens_granted` |
| `exhausted` | `tokens_used >= tokens_granted` |
| `active` | os demais casos |

Valores derivados:
- **Restante**: `tokens_granted − tokens_used` (0 se revogado ou expirado).
- **Expirado**: `tokens_granted − tokens_used` quando a situação é `expired`.
- **Retirado**: `tokens_granted − tokens_used` quando revogado.

`expiringSoon` = `active` e `expires_at − now ≤ 7 dias` (FR-013).

### Criação

| Evento | Lotes |
|---|---|
| Pacote pago (`TokenPack` confirmado) | 1 lote `purchase`: `starts_at` = confirmação, `expires_at` = confirmação + `PurchasedTokenValidityHours` (720 h) |
| Pagamento de plano mensal confirmado (primeira assinatura, upgrade, renovação) | 1 lote `plan`, com o período do R2 e `tokens_granted` = `MonthlyTokens` |
| Pagamento de plano anual confirmado | 12 lotes `plan`, um por subperíodo de 30 dias |
| Plano com `MonthlyTokens` = 0 | nenhum lote |

### Revogação

| Evento | Lotes revogados |
|---|---|
| Estorno de pacote | o lote do pacote (`refund`) |
| Upgrade ou troca mensal → anual confirmados | lotes `plan` ativos ou a liberar do agente (`replaced`), antes de criar os novos |
| Estorno de pagamento do plano | lotes `plan` ativos ou a liberar ligados àquela compra (`plan_refund`) |

---

## `avabot_agents` (colunas existentes, semântica nova)

| Coluna | Antes | Agora |
|---|---|---|
| `plan_started_at` | ativação do plano | início do período pago em vigor (UTC, 00:00 de Brasília do dia inicial) |
| `plan_renews_at` | próxima renovação (+1 mês ou +1 ano) | **fim da cobertura paga** (UTC, 00:00 de Brasília do dia seguinte ao vencimento). vencimento = início + 30 dias (anual: + 360), cobertura até o fim do dia do vencimento (R2); renovação em dia começa no dia do vencimento, e o lote novo libera em `plan_renews_at` anterior |
| `extra_token_balance` | saldo avulso | **removida** (R7) |

- **Vencimento exibido** (`expiresOn`): a data, em Brasília, de `plan_renews_at` menos 1 segundo.
- **Congelado** (derivado, R4): `plan_key` ≠ `free`, `plan_renews_at` ≤ agora e assinatura não
  cancelada.

## `avabot_agent_token_balances` (existente)

Passa a ser só estatística do mês do calendário (R7):
- `used_tokens` e `blocked_messages` continuam sendo somados;
- `quota_tokens` é gravado como 0 e não é lido.

## `avabot_agent_subscriptions` (existente)

Não muda de estrutura.
- `next_due_date` passa a ser o **vencimento do período em vigor**, que é a data da próxima cobrança
  (R3).
- A situação `Overdue` continua marcando o atraso. Ela não leva mais ao Gratuito: o efeito é o
  congelamento (R4).
- `overdue_notices` controla o aviso ao congelar e o lembrete.

## Catálogo `Plans` (configuração, `PlanDefinition`)

| Campo | Mudança |
|---|---|
| `MonthlyPrice` | Pro 199, Business 399, Business + BI 990 (Gratuito 0, Basic 120, Max 2500 mantidos) |
| `Consulting` (novo, `bool`, padrão `false`) | `true` só no Max; informativo, fora do `PlanFeature` |

## `PaymentsSettings` (configuração)

| Chave | Mudança |
|---|---|
| `OverdueGraceDays` | removida |
| `OverdueSecondNoticeDays` | mantida: lembrete depois de N dias congelado |
| `PlanPeriodDays` (nova) | 30 |
| `AnnualPeriods` (nova) | 12 |
| `PurchasedTokenValidityHours` (nova) | 720 |

## Transições do período do plano

```mermaid
stateDiagram-v2
    [*] --> Ativo: pagamento confirmado\n(período de 30 dias, lote do plano)
    Ativo --> Ativo: renovação paga até o vencimento\n(período colado, lote novo)
    Ativo --> Congelado: vencimento sem pagamento
    Congelado --> Ativo: pagamento confirmado\n(período a partir da confirmação)
    Ativo --> Gratuito: cancelado e cobertura acabou
    Congelado --> Gratuito: cancelamento ou troca para o Gratuito (na hora)
```
