# Data Model: Pacote mínimo, upgrade proporcional e downgrade no fim do período

**Feature**: 035-plan-change-proration | Migração: `PlanChangeProration`

## `avabot_agent_purchases` (existente)

| Coluna nova | Tipo | Regra |
|---|---|---|
| `list_amount` | `numeric(12,2)` null | preço cheio do plano no upgrade ou na troca para anual; nulo nas demais |
| `proration_credit` | `numeric(12,2)` null | crédito aplicado (R2); `amount` = `max(list_amount − proration_credit, 5,00)` |
| `apply_at` | `timestamp` null | renovação com downgrade paga antes do vencimento: quando aplicar (= `plan_renews_at`) |

Índice parcial `ix_agent_purchases_apply_at` em `(apply_at)` com `applied_at is null and apply_at is not null`.

## Catálogo (`Plans:TokenPacks`)

`[2000000, 5000000, 10000000]`.

## Regras

- **Crédito**: `trunc2(valorPago × diasRestantes ÷ diasDoPeriodo)`. Dias inteiros em datas de Brasília,
  sem contagem parcial: `usados = hoje − início + 1` (o dia do início e o da troca contam como usados) e
  `diasRestantes = diasDoPeriodo − usados`, em `[0, diasDoPeriodo − 1]` (máximo 29 de 30 ou 359 de 360).
  Período que ainda não começou: `diasRestantes = diasDoPeriodo`.
- **Renovação paga antes do vencimento**:
  - **downgrade**: estado "paga, aguardando o fim do período" (`paid`, `applied_at` nulo, `apply_at`
    preenchido). Passa a aplicada no `apply_at`, pela conciliação ou pelo `AgentFreezeService`.
  - **mesmo plano**: continua como hoje.
- Nenhuma tabela nova.
