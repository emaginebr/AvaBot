# Quickstart: validar a feature 038 em homologação

## Antes da publicação (responsável pela conta, com confirmação)

1. GitHub → environment `homolog`: criar `AVABOT_HOMOLOG_PAYMENT_API_KEY` e
   `AVABOT_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` com os mesmos valores de `AVABOT_HOMOLOG_ASAAS_*`; apagar os
   antigos.
2. Publicar homologação: `gh workflow run deploy-homolog.yml -f ref=038-payment-provider-neutrality`.
3. Painel do Sandbox → Integrações → Webhooks: trocar a URL para
   `https://homolog.avabot.net/api/webhooks/payments` (mesmo token).

Produção repete os passos com `AVABOT_PAYMENT_*`, environment `production` e
`https://avabot.net/api/webhooks/payments`, no deploy de produção.

## Cenários

| # | Cenário | Esperado |
|---|---|---|
| 1 | Migração | `\d avabot_agent_purchases` mostra `gateway_payment_id` e `ux_agent_purchases_gateway_payment`; contagem de compras, assinaturas, cartões e eventos igual à de antes |
| 2 | Textos | checkout, caixa "Salvar este cartão" e histórico com "instituição de pagamento parceira"; nenhum texto cita o provedor |
| 3 | PIX | pagar no Sandbox: "Pagamento confirmado" em até 10 s (aviso pelo endereço novo) |
| 4 | Boleto | "Baixar boleto (PDF)" baixa `boleto-{id}.pdf`; na aba Rede do DevTools, só requisições ao `homolog.avabot.net` |
| 5 | Boleto antigo | "Ver boleto" de uma compra pendente de antes da publicação também baixa pelo AvaBot |
| 6 | Boleto indisponível | compra de PIX em `GET /api/purchases/{id}/boleto` → `400`; pagamento desligado → `503` com a mensagem fixa |
| 7 | Membro e estranho | membro baixa; usuário de outra conta recebe `404` |
| 8 | Cartão novo e salvo | aprovam como antes; nenhuma resposta com `pay_`, `cus_`, `sub_` ou o nome do provedor |
| 9 | Webhook | `curl -X POST https://homolog.avabot.net/api/webhooks/payments` sem header → `401`; `.../webhooks/asaas` → `404` |
| 10 | Aviso perdido | pagar um PIX com o webhook ainda no endereço antigo: a compra fica "Paga" em até 30 min (conciliação) |
| 11 | Secrets antigos | rodar a pipeline só com `AVABOT_HOMOLOG_ASAAS_*`: falha em "Validar secrets" citando os nomes novos |
| 12 | Chave de produção | `AVABOT_HOMOLOG_PAYMENT_API_KEY` com `$aact_prod_`: a pipeline falha |
| 13 | Sem secrets | pipeline passa; "Pagamento indisponível no momento." no painel |
| 14 | Neutralidade do código | `cd frontend && npm run lint` passa; inserir "Asaas" num comentário faz falhar |
| 15 | Bundle | depois do build, `grep -ri asaas frontend/dist` não encontra nada |

## Comandos úteis

```sql
SELECT column_name FROM information_schema.columns
WHERE table_name IN ('avabot_users','avabot_user_saved_cards','avabot_agent_purchases',
                     'avabot_agent_subscriptions','avabot_payment_events')
  AND (column_name LIKE 'asaas%' OR column_name LIKE 'gateway%');
```

```bash
cd backend && dotnet test AvaBot.Tests --filter "FullyQualifiedName~ProviderNeutrality|FullyQualifiedName~Payment"
```
