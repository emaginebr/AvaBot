# Frontend (React + TypeScript)

Padrões das skills `react-architecture` (service, types, hook), `react-alert` (toasts) e
`frontend-design`. Nada aqui cita o provedor: nem textos, nem nomes de arquivos, nem comentários,
nem nomes de tipos (o bundle e o mapa de fontes podem ser lidos por qualquer um).

## Checkout em página própria

Rota `/checkout?tipo=pedido|assinatura&recurso=&produto=&plano=&ciclo=&origem=` com um wizard:

1. **Produto ou plano** (pode ser pulado quando vem escolhido na URL).
2. **Pagador**: CPF ou CNPJ (mascarado ao exibir), pedido só no 1º pagamento.
3. **Forma**: PIX, boleto ou cartão de crédito (desabilitadas, com a dica, se `payments.enabled = false`).
4. **Pagamento**: formulário do cartão, cartão salvo, ou o PIX/boleto gerado.
5. **Confirmação**: "Pagamento confirmado" quando o polling vê `paid`.

- `origem` é uma **lista fechada** (`CHECKOUT_ORIGINS`) para decidir para onde voltar; valores
  desconhecidos caem no padrão (nunca use a URL de retorno vinda de query string: *open redirect*).
- Resumo do pedido sempre visível: produto, preço cheio, crédito proporcional, total, próxima cobrança.
- Só o dono vê os botões de pagar, cancelar e trocar cartão; membros veem situação e histórico.

## Formulário do cartão (`CreditCardForm`)

- **Todos os campos em `useState` local do componente.** Nunca em Zustand/Redux/Context, `localStorage`,
  `sessionStorage`, cookie, URL ou `console.log`.
- Limpe os campos depois do envio (sucesso ou recusa) e ao desmontar/fechar.
- `autocomplete` correto (`cc-number`, `cc-name`, `cc-exp`, `cc-csc`) e `inputMode="numeric"`.
- Validação local espelhando a da API (Luhn, validade, CVV, CPF/CNPJ, CEP, telefone) só para ajudar;
  a API é a fonte da verdade.
- Caixa **"Salvar este cartão para as próximas compras"**, **desmarcada por padrão**. Com cartão já
  salvo: "Este cartão vai substituir o {Bandeira} •••• {final} salvo.".
- Botão desabilitado durante o envio (proteção contra clique duplo além da trava do servidor).
- Erros de campo inline; erros gerais com toast usando a mensagem da API (já neutra).

## Cartão salvo (`SavedCardOption`)

- Com cartão salvo, ele vem **selecionado**: "{Bandeira} •••• {final}", com "Usar outro cartão".
- Botão: **"Pagar {valor} com {Bandeira} •••• {final}"**. Não pede CVV.
- `402 payment_refused` com cartão salvo → abre o formulário de outro cartão.
- `400 saved_card_unavailable` → recarrega o cartão salvo e abre o formulário.
- Em "Minha conta": "{Bandeira} •••• {final}, salvo em {data}" + "Remover cartão" com confirmação no
  próprio cartão. Texto: "Remover o cartão salvo? As assinaturas já ativas continuam cobrando no cartão
  delas.". Sem cartão: "Nenhum cartão salvo. Você pode salvar um cartão ao pagar com cartão de crédito.".

## PIX e boleto

- `PixPanel`: QR Code (imagem base64 vinda da API), "Copiar código PIX", valor e validade.
- `BoletoPanel`: linha digitável com "Copiar", vencimento e **"Baixar boleto (PDF)"** apontando para a
  rota da própria API (`/api/orders/{id}/boleto.pdf`), baixada com o token do usuário.
- Nada abre página externa de pagamento.

## Polling (`usePaymentStatus`)

- `GET orders/{id}/payment` a cada 3 s, por até 30 min, enquanto o painel estiver aberto e o status for
  `pending`. Para ao ver estado final, ao fechar ou ao trocar de aba por muito tempo (opcional:
  `document.visibilityState`).
- Ao confirmar: "Pagamento confirmado", atualiza plano/saldo/histórico sem recarregar a página.

## Histórico e assinatura

- Histórico com situação traduzida (`Aguardando pagamento`, `Paga`, `Recusada`, `Expirada`,
  `Cancelada`, `Estornada`, `Em revisão`), forma ("PIX", "Boleto", "Cartão •••• 1234") e, nas pendentes
  de PIX/boleto, "Ver PIX"/"Ver boleto" e "Cancelar".
- Assinatura: plano, ciclo, valor, próximo vencimento, cartão, troca agendada ("Muda para Pro em
  08/01/2027" com "Desfazer"), cancelada ("Cancelada — vale até ..."), congelada (aviso com "Pagar
  agora").

## Textos neutros

| Em vez de | Use |
|---|---|
| "Pagamentos processados pelo {provedor}." | "Pagamentos processados por instituição de pagamento parceira, com certificação PCI-DSS." |
| "Guardamos só uma referência segura do {provedor}..." | "Guardamos só uma referência segura do cartão, a bandeira e o final. O número e o código de segurança não ficam guardados." |
| "Você será redirecionado para..." | (não existe: não há redirecionamento) |
| erro original do provedor | mensagem fixa da API |
