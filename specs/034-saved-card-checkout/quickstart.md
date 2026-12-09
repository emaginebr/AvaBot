# Quickstart: validação da feature 034

Ambiente: homologação, com o Asaas Sandbox.
- Cartão que aprova: 5263 8372 5327 8275 (Mastercard).
- Cartão que recusa: 5184 0197 4037 3151.
- Validade: qualquer data futura.
- CVV: qualquer número.
- CPF: válido, gerado (4Devs).

## 1. Salvar

1. Em `/admin/tokens`, compre 5 milhões com cartão.
   - A caixa "Salvar" deve vir desmarcada.
   - Marque a caixa e pague com o Mastercard que aprova.
2. Confira:
   - o toast "Cartão salvo para as próximas compras.";
   - em "Minha conta", "Mastercard •••• 8275".
3. No banco de homologação, confira:
   - `avabot_user_saved_cards` tem `token_encrypted` cifrado, sem o token em claro;
   - nenhum log da API contém o token (`kubectl logs` + grep pelo token devolvido no Sandbox).

## 2. Comprar com o cartão salvo

1. Compre outro pacote. O cartão salvo deve vir selecionado.
2. Clique em "Pagar R$ 24,75 com Mastercard •••• 8275". Confira:
   - a cobrança aprovada e o lote criado;
   - o histórico com "Cartão •••• 8275".
3. Assine um plano pago com o cartão salvo. Confira:
   - a assinatura ativa no Asaas com esse cartão;
   - o plano aplicado.
4. Em `/admin/plan/cartao`, use o cartão salvo na assinatura.

## 3. Recusa e substituição

1. Pague com "Usar outro cartão" e o cartão que recusa, marcando "Salvar". Confira:
   - a recusa;
   - o cartão salvo anterior sem mudança.
2. Pague com outro cartão que aprova (Visa 4539 6560 4839 2220), marcando "Salvar". Confira:
   - o aviso de substituição;
   - depois, "Visa •••• 2220" em "Minha conta".

## 4. Remover e trocar CPF/CNPJ

1. Em "Minha conta", remova o cartão. O checkout deve voltar a pedir o cartão completo.
2. Salve de novo e troque o CPF/CNPJ de pagador. O cartão salvo deve sumir.

## 5. Tokenização indisponível

Se o Sandbox recusar a tokenização, confira:
- a compra concluída;
- o toast "Não foi possível salvar o cartão. A compra foi concluída normalmente."

Antes do lançamento, confirme com o suporte do Asaas que o recurso está liberado em produção.
