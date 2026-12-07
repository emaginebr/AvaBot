# Data Model: Planos dos agentes

Migração única: `AddAgentPlans`.

## Catálogo de planos (configuração, não banco)

Seção `Plans` do `appsettings.json` (R1).

```json
"Plans": {
  "TokenPacks": [ 1000000, 5000000, 10000000 ],
  "Items": [
    { "Key": "free",        "Name": "Gratuito",      "MonthlyPrice": 0,    "AnnualDiscountPercent": 0,  "MonthlyTokens": 0,        "CustomBranding": false, "Telegram": false, "Whatsapp": false, "PowerBI": false, "Mcp": false, "Active": true, "Order": 1 },
    { "Key": "basic",       "Name": "Basic",         "MonthlyPrice": 120,  "AnnualDiscountPercent": 20, "MonthlyTokens": 0,        "CustomBranding": true,  "Telegram": false, "Whatsapp": false, "PowerBI": false, "Mcp": false, "Active": true, "Order": 2 },
    { "Key": "pro",         "Name": "Pro",           "MonthlyPrice": 490,  "AnnualDiscountPercent": 20, "MonthlyTokens": 1000000,  "CustomBranding": true,  "Telegram": true,  "Whatsapp": false, "PowerBI": false, "Mcp": false, "Active": true, "Order": 3 },
    { "Key": "business",    "Name": "Business",      "MonthlyPrice": 990,  "AnnualDiscountPercent": 20, "MonthlyTokens": 3000000,  "CustomBranding": true,  "Telegram": true,  "Whatsapp": true,  "PowerBI": false, "Mcp": true,  "Active": true, "Order": 4 },
    { "Key": "business_bi", "Name": "Business + BI", "MonthlyPrice": 1990, "AnnualDiscountPercent": 20, "MonthlyTokens": 5000000,  "CustomBranding": true,  "Telegram": true,  "Whatsapp": true,  "PowerBI": true,  "Mcp": true,  "Active": true, "Order": 5 },
    { "Key": "max",         "Name": "Max",           "MonthlyPrice": 2500, "AnnualDiscountPercent": 20, "MonthlyTokens": 10000000, "CustomBranding": true,  "Telegram": true,  "Whatsapp": true,  "PowerBI": true,  "Mcp": true,  "Active": true, "Order": 6 }
  ]
}
```

- Preço anual por mês = `MonthlyPrice × (1 − AnnualDiscountPercent / 100)`, arredondado a 2 casas;
  total anual = 12 × esse valor.
- `AvaBotModels:MonthlyTokenQuota` (feature 027) **sai**: a cota vem do plano.

## Tabelas

### `avabot_agents` (colunas novas)

| Coluna | Tipo | Regra |
|---|---|---|
| `plan_key` | `varchar(40)` NOT NULL | chave do catálogo; default da migração `max` (R9) |
| `billing_cycle` | `integer` NOT NULL DEFAULT 1 | 1 = mensal, 2 = anual |
| `plan_started_at` | `timestamp without time zone` NOT NULL | início do plano atual (UTC) |
| `plan_renews_at` | `timestamp without time zone` NOT NULL | início + 1 mês ou + 1 ano |
| `extra_token_balance` | `bigint` NOT NULL DEFAULT 0 | saldo de tokens avulsos; pode ficar negativo pela margem da resposta em andamento (R8) |

`name` continua sendo o nome escolhido; o nome exibido é calculado (R5).

### `avabot_agent_plan_changes` (nova)

| Coluna | Tipo | Regra |
|---|---|---|
| `agent_plan_change_id` | `bigint` identity, PK `avabot_agent_plan_changes_pkey` | |
| `agent_id` | `bigint` NOT NULL, FK `fk_agent_plan_change` → `avabot_agents`, `ClientSetNull` | |
| `from_plan_key` | `varchar(40)` NULL | nulo na criação do agente |
| `to_plan_key` | `varchar(40)` NOT NULL | |
| `billing_cycle` | `integer` NOT NULL | |
| `changed_by_user_id` | `bigint` NULL, FK `fk_user_agent_plan_change` → `avabot_users` | nulo na migração |
| `reason` | `integer` NOT NULL | 1 criação, 2 troca, 3 migração |
| `created_at` | `timestamp without time zone` NOT NULL | |

Índice `ix_avabot_agent_plan_changes_agent_id_created_at` (`agent_id`, `created_at`).

### `avabot_agent_token_packs` (nova)

| Coluna | Tipo | Regra |
|---|---|---|
| `agent_token_pack_id` | `bigint` identity, PK | |
| `agent_id` | `bigint` NOT NULL, FK `fk_agent_token_pack`, `ClientSetNull` | |
| `tokens` | `bigint` NOT NULL | um dos valores de `Plans:TokenPacks` |
| `added_by_user_id` | `bigint` NOT NULL, FK `fk_user_agent_token_pack` | sempre o dono |
| `created_at` | `timestamp without time zone` NOT NULL | |

Índice (`agent_id`, `created_at`).

### `avabot_agent_images` (nova)

| Coluna | Tipo | Regra |
|---|---|---|
| `agent_id` | `bigint` PK, FK `fk_agent_image`, `ClientSetNull` | uma imagem por agente |
| `content` | `bytea` NOT NULL | até 2 MB |
| `content_type` | `varchar(40)` NOT NULL | `image/png`, `image/jpeg`, `image/webp` |
| `size_bytes` | `integer` NOT NULL | |
| `sha256` | `varchar(64)` NOT NULL | ETag |
| `updated_at` | `timestamp without time zone` NOT NULL | |

### `avabot_agent_token_balances` (feature 027, sem coluna nova)

- `quota_tokens` da linha do mês nasce com `MonthlyTokens` do plano do agente.
- Troca de plano: `quota_tokens` da linha do mês corrente = cota do plano novo (R7).
- Migração: linhas do mês corrente passam a `quota_tokens` = 10.000.000 (plano Max).

## Entidades de domínio

- `Agent`: `PlanKey`, `BillingCycle` (`enum BillingCycle { Monthly = 1, Annual = 2 }`, em `AvaBot.DTO`),
  `PlanStartedAt`, `PlanRenewsAt`, `ExtraTokenBalance`; navegações `Image`, `PlanChanges`, `TokenPacks`.
- `AgentPlanChange`, `AgentTokenPack`, `AgentImage`: novas, uma por tabela.
- `PlanFeature` (`enum`, em `AvaBot.DTO`): `CustomBranding`, `Telegram`, `Whatsapp`, `PowerBI`, `Mcp`.
- `PlanChangeReason` (`enum`): `Created = 1`, `Changed = 2`, `Migration = 3`.

## Regras e transições

- **Criação**: plano e ciclo obrigatórios; plano ativo; no Gratuito, nome gravado "Ava" (o enviado é
  ignorado) e imagem não aceita. Grava a linha de histórico `Created`.
- **Troca** (só o dono; plano ativo): calcula os recursos perdidos (`lostFeatures`) = recursos do plano
  atual que o novo não tem **e** que o agente usa (Telegram com token, WhatsApp com sessão, Power BI
  ligado, nome/imagem próprios, MCP sempre que o plano atual o inclui). Com `lostFeatures` não vazio,
  exige `confirm = true`. Atualiza plano, ciclo, datas, a cota do mês corrente e grava `Changed`.
- **Mesmo plano, outro ciclo**: só ciclo e datas; histórico `Changed`.
- **Pacote avulso**: só o dono; valor da lista; soma em `extra_token_balance` e grava o pacote.
- **Imagem**: só o dono; plano com `CustomBranding`; substitui a anterior. Remover apaga a linha.
