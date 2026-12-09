# UI Contract: Cartão de crédito salvo

**Feature**: 034-saved-card-checkout

Textos em pt-BR. O ux-designer detalha o visual em `specs/034-saved-card-checkout/design/`.

## Formulário de cartão (`CreditCardForm`)

- Caixa **"Salvar este cartão para as próximas compras"**, desmarcada por padrão.
- Quando já há um cartão salvo e a caixa está marcada, aparece abaixo: "Este cartão vai substituir o
  {bandeira} •••• {final} salvo."
- Nota fixa: "Guardamos só uma referência segura do Asaas, a bandeira e o final. O número e o código de
  segurança não ficam no AvaBot."

## Cartão salvo no checkout (`SavedCardOption`)

- Com cartão salvo e a forma "Cartão de crédito" escolhida, a opção aparece selecionada: ícone da
  bandeira + **"{Bandeira} •••• {final}"**, com o link **"Usar outro cartão"**, que abre o
  `CreditCardForm`.
- Quem estiver no formulário pode voltar com **"Usar o cartão salvo"**.
- Com o cartão salvo selecionado, a etapa de dados do titular do cartão é pulada. Os dados de pagador
  (CPF/CNPJ) continuam como estão.
- O botão da etapa de pagamento passa a ser **"Pagar {valor} com {Bandeira} •••• {final}"**.
  - Na troca de cartão da assinatura: **"Usar {Bandeira} •••• {final} na assinatura"**.
- Recusa: alerta "O cartão salvo foi recusado. Use outro cartão.", com o formulário aberto e a caixa
  "Salvar" desmarcada.
- Depois de uma compra com `cardSaved`: um toast com `cardSavedMessage` (sucesso ou aviso).

Lugares:
- `CheckoutMethodStep` e `CheckoutPaymentStep` (plano e tokens);
- `ChangeCardPage` (`/admin/plan/cartao`).

## "Minha conta" (`AccountPage`): cartão "Forma de pagamento"

- **Com cartão salvo**: "{Bandeira} •••• {final}", "Salvo em {dd/MM/yyyy}" e o botão **"Remover
  cartão"**.
  - O botão abre uma confirmação inline (`InlineConfirm`): "Remover o cartão salvo? As assinaturas já
    ativas continuam cobrando no cartão delas." com "Remover" / "Cancelar".
  - Depois de remover, o toast "Cartão removido."
- **Sem cartão salvo**: "Nenhum cartão salvo. Você pode salvar um cartão ao pagar com cartão de
  crédito."
