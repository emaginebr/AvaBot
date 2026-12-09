# Data Model: Cartão de crédito salvo

**Feature**: 034-saved-card-checkout | **Date**: 2026-12-09

Migração: `AddUserSavedCards`.

## Tabela nova `avabot_user_saved_cards`

| Coluna | Tipo | Regra |
|---|---|---|
| `saved_card_id` | `bigint` identity | PK `avabot_user_saved_cards_pkey` |
| `user_id` | `bigint` not null | FK `fk_user_saved_card` → `avabot_users` (`ClientSetNull`); índice único `ux_user_saved_cards_user` |
| `asaas_customer_id` | `varchar(40)` not null | cliente do Asaas que gerou o token (research R3) |
| `token_encrypted` | `varchar(600)` not null | `creditCardToken` cifrado com `ISecretProtector`; nunca sai da API |
| `brand` | `varchar(30)` not null | bandeira normalizada (ex.: `MASTERCARD`) |
| `last4` | `varchar(4)` not null | 4 últimos dígitos |
| `created_at` | `timestamp` not null | UTC |
| `updated_at` | `timestamp` not null | UTC; muda na substituição. Salvo por uma compra, é o `created_at` dela (research R10) |

**Ciclo de vida:**
- **Criação ou substituição**: `UPSERT` por `user_id`, com `saveCard`, quando:
  - a cobrança é **aceita** pelo Asaas: aprovada ou pendente (`AWAITING_RISK_ANALYSIS`, `PENDING`, ou a
    primeira cobrança da assinatura ainda não gerada). Só a recusa imediata não salva (research R10);
  - a troca do cartão da assinatura dá certo e o token é do cliente atual do usuário (research R10).
- **Remoção**: `DELETE` por `user_id`. Acontece quando:
  - o usuário pede (`DELETE me/saved-card`);
  - o CPF/CNPJ de pagador muda;
  - a cobrança encontra um `asaas_customer_id` diferente do atual;
  - a compra que salvou o cartão (`saved_card_on_purchase`) fecha **sem pagamento** (recusada,
    reprovada na análise de risco, cancelada ou vencida), se o cartão ainda for o dela (research R10).
    O `DELETE` é condicional: `updated_at <= created_at` da compra.
- **Recusa com o cartão salvo**: não altera a linha (FR-008).
- **Troca do cartão da assinatura com o cartão salvo de outro cliente** que não o da assinatura:
  `400`, e a linha **não** é apagada (continua válida para o cliente atual).

## `avabot_agent_purchases` (existente)

| Coluna nova | Tipo | Regra |
|---|---|---|
| `paid_with_saved_card` | `boolean` not null default `false` | compra paga com o cartão salvo (FR-013) |
| `saved_card_on_purchase` | `boolean` not null default `false` | a compra salvou o cartão (`saveCard` aceito, aprovado ou pendente). Se ela fechar sem pagamento, o cartão que ela salvou é apagado (research R10). Na assinatura, é a compra da primeira cobrança |

As colunas `card_brand` e `card_last4` continuam preenchidas como hoje.

## Nada mais muda

- `avabot_users` não ganha coluna.
- Nenhum dado de cartão além do token cifrado, da bandeira e do final.
