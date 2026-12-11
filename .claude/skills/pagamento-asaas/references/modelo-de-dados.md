# Modelo de dados

Nomes em `snake_case` (PostgreSQL + EF Core). Troque o prefixo `app_` pelo do projeto e `resource` pelo
recurso cobrado (agente, loja, conta, workspace...). As colunas que guardam ids do provedor usam o
prefixo neutro **`gateway_`**: o esquema não revela o provedor num vazamento de banco ou num dump
compartilhado.

## Usuário (colunas novas)

| Coluna | Tipo | Conteúdo |
|---|---|---|
| `cpf_cnpj` | `varchar(14)` nulo | só dígitos, validado pelo dígito verificador; sempre devolvido e logado mascarado (`***.456.789-**`) |
| `gateway_customer_id` | `varchar(64)` nulo | id do cliente no provedor; limpo se o provedor responder `404` |

Trocar o CPF/CNPJ troca o cliente no provedor e **apaga o cartão salvo** (o token pertence ao cliente
que o gerou).

## Pedido — `app_orders`

Um pedido por cobrança: compra avulsa, primeira cobrança de assinatura ou renovação.

| Coluna | Tipo | Conteúdo |
|---|---|---|
| `order_id` | `bigint` PK | |
| `resource_id` | FK | recurso cobrado |
| `user_id` | FK | quem pagou (dono) |
| `kind` | `varchar(20)` | `one_time`, `subscription_first`, `renewal`, `plan_change` (sem cobrança) |
| `product_key` | `varchar(40)` | pacote ou plano |
| `billing_cycle` | `varchar(10)` nulo | `monthly` / `yearly` nas assinaturas |
| `list_amount` | `numeric(12,2)` | preço cheio |
| `proration_credit` | `numeric(12,2)` | crédito do upgrade (0 quando não houver) |
| `amount` | `numeric(12,2)` | valor cobrado = `max(list_amount − proration_credit, mínimo)` |
| `payment_method` | `varchar(20)` nulo | `pix`, `boleto`, `credit_card` |
| `payment_status` | `smallint` | ver máquina de estados abaixo |
| `gateway_payment_id` | `varchar(64)` nulo, índice único parcial | id da cobrança no provedor |
| `subscription_id` | FK nula | assinatura da cobrança |
| `card_brand` / `card_last4` | `varchar(20)` / `char(4)` nulos | devolvidos pelo provedor |
| `paid_with_saved_card` | `bool` padrão `false` | pago com o cartão salvo |
| `saved_card_on_order` | `bool` padrão `false` | este pedido salvou o cartão (para apagá-lo se for recusado depois) |
| `due_date` | `date` nulo | vencimento do PIX/boleto |
| `paid_at` | `timestamptz` nulo | confirmação |
| `applied_at` | `timestamptz` nulo | **quando o produto foi liberado; garante a aplicação única** |
| `apply_at` | `timestamptz` nulo | renovação paga que só vale no fim do período (índice parcial `apply_at is not null and applied_at is null`) |
| `status_checked_at` | `timestamptz` nulo | última consulta ao provedor pelo polling (limita a 1 a cada 30 s) |
| `created_at` / `updated_at` | `timestamptz` | UTC |

Índices: `(resource_id, created_at desc)` para o histórico; único parcial em `gateway_payment_id`;
parcial em `apply_at`.

A `externalReference` enviada ao provedor é `order:{order_id}` (cobrança avulsa) ou
`subscription:{subscription_id}` (assinatura): permite achar o pedido mesmo se a gravação do id da
cobrança for interrompida. Ela é neutra e não carrega dados pessoais.

### Situação do pedido (`payment_status`)

| Valor | Chave | Na tela | Significado |
|---|---|---|---|
| 1 | `not_charged` | Sem cobrança | troca sem pagamento (downgrade agendado, cancelamento) |
| 2 | `pending` | Aguardando pagamento | cobrança criada, sem confirmação |
| 3 | `paid` | Paga | confirmada (e aplicada, salvo `apply_at` futuro) |
| 4 | `refused` | Recusada | cartão recusado ou reprovado na análise de risco |
| 5 | `expired` | Expirada | PIX ou boleto vencido sem pagamento |
| 6 | `canceled` | Cancelada | cancelada pelo dono, apagada no provedor ou recusada por dados inválidos |
| 7 | `refunded` | Estornada | estorno ou chargeback depois da liberação |
| 8 | `review` | Em revisão | valor pago diferente do cobrado; revisão manual, nada liberado |

```mermaid
stateDiagram-v2
    [*] --> Pending: cobrança criada
    [*] --> Paid: cartão aprovado na hora
    [*] --> Refused: cartão recusado na hora
    [*] --> Canceled: provedor recusou os dados ou indisponível
    [*] --> NotCharged: troca sem cobrança
    Pending --> Paid: confirmação conferida no provedor
    Pending --> Refused: captura recusada ou análise de risco
    Pending --> Expired: venceu sem pagamento
    Pending --> Canceled: dono cancela ou cobrança apagada
    Pending --> Review: valor pago diferente do cobrado
    Paid --> Refunded: estorno ou chargeback
```

Estados finais não voltam. Uma transição só acontece a partir do estado esperado (`UPDATE ... WHERE
payment_status = 2`), o que protege contra avisos fora de ordem.

## Assinatura — `app_subscriptions`

| Coluna | Tipo | Conteúdo |
|---|---|---|
| `subscription_id` | `bigint` PK | |
| `resource_id` | FK | |
| `plan_key` / `billing_cycle` | | plano e ciclo cobrados |
| `value` | `numeric(12,2)` | **preço cheio** do ciclo (o desconto do upgrade vale só na 1ª cobrança) |
| `payment_method` | | forma da renovação |
| `card_brand` / `card_last4` | | cartão da assinatura |
| `status` | `smallint` | ver abaixo |
| `gateway_subscription_id` | `varchar(64)` nulo | id no provedor |
| `next_due_date` | `date` nulo | vencimento do período em vigor |
| `scheduled_plan_key` / `scheduled_billing_cycle` | nulos | downgrade agendado para o fim do período |
| `overdue_since` | `timestamptz` nulo | início do atraso |
| `overdue_notices` | `smallint` | avisos de atraso já enviados (0, 1, 2) |
| `canceled_at` / `ends_at` | nulos | cancelamento e fim da cobertura paga |
| `created_at` / `updated_at` | | |

Índice **único parcial** em `resource_id` onde `status in (Active, Overdue)`: no máximo uma assinatura
em vigor por recurso.

| Valor | Situação | Quando |
|---|---|---|
| 1 | `Pending` | criada, esperando o 1º pagamento |
| 2 | `Active` | 1º pagamento confirmado; renova a cada período |
| 3 | `Overdue` | renovação vencida sem pagamento; recurso congelado |
| 4 | `Canceled` | cancelada pelo dono, troca para o gratuito ou estorno |
| 5 | `Replaced` | substituída por outra (upgrade ou troca de ciclo) |
| 6 | `Failed` | 1º pagamento recusado, expirado ou cancelado, ou falha ao criar no provedor |

```mermaid
stateDiagram-v2
    [*] --> Pending: dono assina
    Pending --> Active: 1º pagamento confirmado
    Pending --> Failed: recusa, expiração, cancelamento ou falha no provedor
    Active --> Active: renovação paga
    Active --> Overdue: venceu sem pagamento (congela)
    Overdue --> Active: pagamento confirmado
    Active --> Canceled: dono cancela
    Overdue --> Canceled: dono cancela (gratuito na hora)
    Active --> Replaced: nova assinatura confirmada
    Overdue --> Replaced: nova assinatura confirmada
```

No recurso cobrado, guarde `plan_key`, `billing_cycle` e **`plan_renews_at`** (fim da cobertura paga:
00:00 de Brasília do dia seguinte ao vencimento). O congelamento é **derivado** dessa data (plano pago,
`plan_renews_at` no passado e assinatura não cancelada), sem job para "congelar".

## Eventos do webhook — `app_payment_events`

| Coluna | Conteúdo |
|---|---|
| `payment_event_id` | PK |
| `gateway_event_id` | id do evento; **índice único** (idempotência) |
| `event` | tipo (`PAYMENT_RECEIVED`...) |
| `gateway_payment_id` | id da cobrança |
| `outcome` | `received`, `applied`, `ignored`, `duplicate`, `unknown_payment`, `amount_mismatch`, `error` |
| `received_at` / `processed_at` | |

**O corpo do aviso nunca é gravado nem logado**: ele traz nome, CPF e email do pagador.

## Cartão salvo — `app_user_saved_cards`

| Coluna | Conteúdo |
|---|---|
| `saved_card_id` | PK |
| `user_id` | **índice único**: um cartão por usuário |
| `gateway_customer_id` | cliente que gerou o token (o token só vale com ele) |
| `token_encrypted` | `creditCardToken` cifrado com `ISecretProtector` (AES-GCM 256, nonce aleatório, base64 de nonce + tag + cifra) |
| `brand` | bandeira em maiúsculas |
| `last4` | 4 últimos dígitos |
| `created_at` / `updated_at` | `updated_at` muda na substituição |

Salvar outro faz `UPSERT` por `user_id`; remover é `DELETE` (o token não fica depois de removido). Um
cartão salvo no Sandbox não existe em produção e vice-versa. A validade não é guardada: um cartão
vencido aparece como recusa na cobrança.

## Configuração de negócio — `PaymentsSettings`

| Chave | Padrão | Uso |
|---|---|---|
| `Payments:MinimumChargeBrl` | `5.00` | mínimo por cobrança |
| `Payments:PixExpirationHours` | `24` | validade do PIX avulso |
| `Payments:BoletoDueDays` | `3` | vencimento do boleto |
| `Payments:PlanPeriodDays` | `30` | duração do período do plano |
| `Payments:AnnualPeriods` | `12` | períodos cobertos pelo anual |
| `Payments:OverdueSecondNoticeDays` | `3` | lembrete de atraso |
| `Payments:PollingMinIntervalSeconds` | `30` | consulta ao provedor pelo polling |

Preços ficam num catálogo de configuração (`Plans`, `Products`) ou em tabela; o valor cobrado é
calculado no servidor e gravado no pedido.
