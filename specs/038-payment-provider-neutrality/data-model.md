# Data Model: Pagamentos sem expor o provedor (feature 038)

Nenhuma tabela nova, nenhuma coluna nova, nenhum dado copiado. Uma migração de renomeação.

## Migração `NeutralPaymentGatewayNames`

| Tabela | Coluna antiga | Coluna nova | Propriedade (Domain) antiga → nova |
|---|---|---|---|
| `avabot_users` | `asaas_customer_id` | `gateway_customer_id` | `User.AsaasCustomerId` → `GatewayCustomerId` |
| `avabot_user_saved_cards` | `asaas_customer_id` | `gateway_customer_id` | `UserSavedCard.AsaasCustomerId` → `GatewayCustomerId` |
| `avabot_agent_purchases` | `asaas_payment_id` | `gateway_payment_id` | `AgentPurchase.AsaasPaymentId` → `GatewayPaymentId` |
| `avabot_agent_subscriptions` | `asaas_subscription_id` | `gateway_subscription_id` | `AgentSubscription.AsaasSubscriptionId` → `GatewaySubscriptionId` |
| `avabot_payment_events` | `asaas_event_id` | `gateway_event_id` | `PaymentEvent.AsaasEventId` → `GatewayEventId` |
| `avabot_payment_events` | `asaas_payment_id` | `gateway_payment_id` | `PaymentEvent.AsaasPaymentId` → `GatewayPaymentId` |

| Índice antigo | Índice novo | Filtro (atualizado pelo PostgreSQL no rename da coluna) |
|---|---|---|
| `ux_agent_purchases_asaas_payment` | `ux_agent_purchases_gateway_payment` | `gateway_payment_id IS NOT NULL` |
| `ux_agent_subscriptions_asaas` | `ux_agent_subscriptions_gateway` | `gateway_subscription_id IS NOT NULL` |
| `ux_payment_events_event` | (sem mudança) | — |

Tipos, tamanhos (`varchar(40)`, `varchar(60)`), nulidade e unicidade não mudam.

### `Up`

```csharp
migrationBuilder.RenameColumn("asaas_customer_id", "avabot_users", "gateway_customer_id");
migrationBuilder.RenameColumn("asaas_customer_id", "avabot_user_saved_cards", "gateway_customer_id");
migrationBuilder.RenameColumn("asaas_payment_id", "avabot_agent_purchases", "gateway_payment_id");
migrationBuilder.RenameColumn("asaas_subscription_id", "avabot_agent_subscriptions", "gateway_subscription_id");
migrationBuilder.RenameColumn("asaas_event_id", "avabot_payment_events", "gateway_event_id");
migrationBuilder.RenameColumn("asaas_payment_id", "avabot_payment_events", "gateway_payment_id");
migrationBuilder.RenameIndex("ux_agent_purchases_asaas_payment", "ux_agent_purchases_gateway_payment", "avabot_agent_purchases");
migrationBuilder.RenameIndex("ux_agent_subscriptions_asaas", "ux_agent_subscriptions_gateway", "avabot_agent_subscriptions");
```

`Down` faz o inverso. Se o `dotnet ef migrations add` gerar `DropIndex`/`CreateIndex` por causa do
filtro, substitua à mão por `RenameIndex` (research R3). O snapshot do modelo deve refletir os nomes e
filtros novos.

## Contratos alterados (sem tabela)

- `BoletoDisplayInfo`: sai `bankSlipUrl`; entra `pdfAvailable` (`bool`). Ver
  [contracts/api.md](contracts/api.md).
- `external_reference` enviada ao provedor (`purchase:{id}`, `agent-subscription:{id}`) não muda: é
  neutra e as cobranças existentes dependem dela.

## Sem mudança

Situações da compra e da assinatura, cartão salvo (token cifrado, bandeira, final), eventos
(`outcome`), configuração `Payments` e `Asaas`.
