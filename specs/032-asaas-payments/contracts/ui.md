# Contrato de UI: pagamentos

Textos em pt-BR com acento. As cores e os componentes seguem o tema do painel (`components/admin/ui`).
Nenhuma página do Asaas é aberta, nem em nova aba nem em iframe. O único link externo é o PDF do boleto,
com o rótulo "Baixar boleto (PDF)".

## Diálogo de pagamento (`PaymentDialog`)

Abre ao comprar tokens ou assinar um plano. O título é "Comprar 5.000.000 tokens" ou "Assinar Business
(mensal)". O resumo mostra o valor em R$ e, nos tokens, "US$ 4,50 × cotação R$ 5,50".

1. **Dados do pagador**: só se o usuário ainda não tiver CPF/CNPJ. O campo "CPF ou CNPJ" tem máscara e
   validação.
2. **Forma de pagamento**: abas "PIX", "Boleto" e "Cartão de crédito". Uma forma indisponível aparece
   desabilitada, com o motivo na dica.
3. **Cartão de crédito**: formulário no próprio diálogo.
   - **Campos**: número (com a bandeira detectada), nome impresso, validade (MM/AA), CVV, e "Dados do
     titular": nome, email, CPF/CNPJ, CEP, número e telefone. O titular vem preenchido com os dados da
     conta, e o dono pode editar.
   - **Envio**: o botão "Pagar R$ 24,75" fica desabilitado durante o envio; não é possível enviar duas
     vezes.
   - **Privacidade**: os campos usam `autocomplete` (`cc-number`, `cc-name`, `cc-exp`, `cc-csc`).
     Nenhum dado do cartão vai para o estado global, para o localStorage ou para o console, e todos são
     apagados ao fechar o diálogo ou depois do envio.
   - **Nota**: "Os dados do cartão são enviados com segurança para o processamento e não ficam
     guardados no AvaBot."
4. **Depois de enviar**:
   - **PIX**: QR Code, botão "Copiar código PIX" (toast "Código copiado"), o valor, "Válido até
     09/12/2026 15:00" e o texto "Assim que o pagamento for confirmado, esta tela atualiza sozinha.".
   - **Boleto**: linha digitável com "Copiar", "Baixar boleto (PDF)", "Vence em 11/12/2026" e "A
     compensação leva até 3 dias úteis.".
   - **Cartão aprovado**: tela de sucesso.
   - **Cartão recusado**: "Pagamento recusado pelo emissor do cartão. Confira os dados ou use outra
     forma de pagamento.", com o formulário mantido, exceto o número e o CVV, que são limpos.
   - **Confirmado**: ícone de sucesso, "Pagamento confirmado" e o que foi liberado ("5.000.000 tokens
     adicionados ao saldo avulso." ou "O agente agora está no plano Business."). Botão "Fechar".
   - **Expirado**: "Este PIX expirou. Gere um novo." e o botão "Gerar novo PIX".
   - **Rodapé**, enquanto pendente: "Cancelar pagamento", que confirma antes de cancelar.
5. **Pagamento desligado**: o botão de compra fica desabilitado, com a dica "Pagamento indisponível no
   momento.".

## Página de plano (`PlanPage`)

- **Cartão "Assinatura"** (novo, acima do histórico):
  - situação ("Ativa", "Aguardando pagamento", "Em atraso", "Cancelada — vale até 08/01/2027" ou "Sem
    assinatura"), forma de pagamento (com bandeira e final, no cartão), próxima cobrança e valor;
  - downgrade agendado: "Muda para Pro na renovação de 08/01/2027";
  - ações do dono: "Trocar cartão" (só no cartão), "Cancelar assinatura" (com confirmação, explicando
    que o plano vale até o fim do período) e, se houver pagamento pendente, "Ver pagamento";
  - em atraso: um alerta "Pagamento em atraso desde 08/01. Pague até 15/01 para manter o plano.", com o
    botão "Pagar agora", que abre o diálogo da cobrança pendente;
  - agente antigo sem assinatura em plano pago: "Seu plano vale até 08/01/2027. Assine para manter.",
    com o botão "Assinar".
- **Escolha de plano**:
  - upgrade ou plano pago sem assinatura: o botão "Assinar e pagar" abre o diálogo;
  - downgrade para outro plano pago: "Agendar troca", com o resumo "vale a partir de 08/01/2027";
  - Gratuito: "Cancelar assinatura".
- **Cartão "Tokens avulsos"**: cada pacote mostra o preço em R$. Pacote indisponível: desabilitado, com o
  motivo. O botão "Comprar" abre o diálogo.
- **Membros**: veem tudo, sem os botões de pagar, trocar cartão ou cancelar.

## Histórico de compras (feature 031)

- **Coluna "Pagamento"**: badges "Aguardando pagamento" (amarela), "Paga" (verde), "Recusada" e
  "Estornada" (vermelhas), "Expirada" e "Cancelada" (cinza), "Em revisão" (laranja) e "Sem cobrança"
  (cinza, nas antigas).
- **Coluna "Forma"**: "PIX", "Boleto", "Cartão •••• 1234" ou "—".
- **Tipo novo**: "Renovação", com badge.
- **Ações nas linhas pendentes**: "Ver PIX" ou "Ver boleto", que reabre o diálogo na etapa 4, e
  "Cancelar" (só o dono).
- **Nota**: "A cobrança ainda não está ativa" é trocada por "Pagamentos processados pelo Asaas. Os
  dados do cartão não ficam guardados no AvaBot.".

## Criação de agente

Um agente criado com um plano pago nasce no Gratuito. A tela segue para a página de plano, com o diálogo
de assinatura do plano escolhido aberto.
