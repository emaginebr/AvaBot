# Contrato de API: feature 038

Só as mudanças. O resto do contrato de pagamentos segue
[`specs/032-asaas-payments/contracts/api.md`](../../032-asaas-payments/contracts/api.md) e as features
033 a 035.

## 1. `GET purchases/{purchaseId}/boleto` (nova)

| Item | Valor |
|---|---|
| Autenticação | JWT (`[Authorize]`), e-mail confirmado (policy padrão) |
| Quem | membros do agente da compra; outros usuários: `404` |
| Resposta `200` | corpo `application/pdf`; headers `Content-Disposition: attachment; filename="boleto-{purchaseId}.pdf"`, `Cache-Control: no-store`, `X-Content-Type-Options: nosniff` |
| `400` | "Esta compra não tem boleto." (forma diferente de boleto ou compra sem cobrança) |
| `404` | compra inexistente ou fora do alcance |
| `503` `boleto_unavailable` | "Boleto indisponível no momento. Tente de novo em instantes." (pagamento desligado, cobrança sem PDF, falha, timeout, URL fora da lista permitida, arquivo que não é PDF ou maior que 5 MB) |

Erros no envelope `Result` atual. Nenhum log com a URL do provedor; só `purchaseId`, id da cobrança e
o motivo.

Fluxo interno:

```text
compra (membro?) → forma = boleto e gateway_payment_id? → IAsaasAppService.GetPaymentAsync
→ bankSlipUrl https em *.asaas.com? → DownloadBankSlipAsync (≤ 5 MB, começa com %PDF) → 200 PDF
```

## 2. `BoletoDisplayInfo` (alterado)

Em `PaymentCheckoutInfo.boleto` (respostas de `POST agents/{id}/token-packs`,
`POST agents/{id}/subscription`, `GET purchases/{id}/payment`):

```json
{
  "identificationField": "23793.38128 60082.677219 63000.063305 9 10230000024750",
  "pdfAvailable": true,
  "dueDate": "2026-12-13"
}
```

| Campo | Antes | Agora |
|---|---|---|
| `bankSlipUrl` | URL do PDF no domínio do provedor | **removido** |
| `pdfAvailable` | — | `true` quando o provedor informou um PDF para a cobrança; o PDF é baixado por `GET purchases/{purchaseId}/boleto` |

## 3. Webhook (rota alterada)

| Antes | Agora |
|---|---|
| `POST webhooks/asaas` (`/api/webhooks/asaas`) | `POST webhooks/payments` (`/api/webhooks/payments`) |

Header `asaas-access-token`, `401` sem ler o corpo, limite de 256 KB, idempotência por evento e `200`
depois de autenticado: sem mudança. A rota antiga responde `404` (não existe).

## 4. Garantia de neutralidade (todas as rotas de pagamento)

Nenhuma resposta de `plans`, `me/billing-profile`, `me/saved-card`, `agents/{id}/token-packs`,
`agents/{id}/subscription*`, `agents/{id}/plan*`, `agents/{id}/purchases`, `purchases/{id}/*` contém:

- o nome do provedor (em qualquer caixa);
- ids com prefixo `pay_`, `cus_`, `sub_`, `evt_`;
- URLs do domínio do provedor.

Verificado pelo `ProviderNeutralityTest` (research R5).
