# Contrato de UI: feature 038

Sem tela nova e sem mudança de layout: não precisa de proposta do `ux-designer`.

## Textos

| Componente | Antes | Depois |
|---|---|---|
| `OrderSummary` | "Pagamentos processados pelo Asaas. Os dados do cartão são enviados com segurança e não ficam guardados no AvaBot." | "Pagamentos processados por instituição de pagamento parceira, com certificação PCI-DSS. Os dados do cartão são enviados com segurança e não ficam guardados no AvaBot." |
| `CreditCardForm` (caixa "Salvar este cartão") | "Guardamos só uma referência segura do Asaas, a bandeira e o final. O número e o código de segurança não ficam no …" | "Guardamos só uma referência segura do cartão, a bandeira e o final. O número e o código de segurança não ficam no AvaBot." |
| `PurchaseHistoryTable` | "Pagamentos processados pelo Asaas. Os dados do cartão não ficam guardados no AvaBot." | "Pagamentos processados por instituição de pagamento parceira. Os dados do cartão não ficam guardados no AvaBot." |

## "Baixar boleto (PDF)" (`BoletoPanel`)

- Aparece quando `boleto.pdfAvailable` é `true` (antes: quando havia `bankSlipUrl`).
- Vira **botão** (não mais `<a href>` externo). Ao clicar:
  1. estado "Baixando…" (botão desabilitado);
  2. `PaymentService.downloadBoleto(purchaseId)` faz `GET /purchases/{id}/boleto` com o JWT e recebe
     um `Blob`;
  3. cria `URL.createObjectURL(blob)`, dispara um `<a download="boleto-{id}.pdf">` e revoga a URL;
  4. erro: toast com a mensagem da API ("Boleto indisponível no momento. Tente de novo em
     instantes."); a linha digitável continua na tela.
- Nenhuma nova aba, nenhum domínio externo.
- Vale no checkout, no diálogo "Ver boleto" do histórico e na página de plano (renovação por boleto).

## Tipos (`types/payment.ts`)

```ts
export interface BoletoDisplayInfo {
  identificationField: string | null
  pdfAvailable: boolean
  dueDate: string | null
}
```

## Neutralidade do código

`npm run lint` roda `scripts/check-provider-neutrality.mjs`, que falha se `src/` (ou `dist/`, quando
existir) contiver o nome do provedor, inclusive em comentários.
