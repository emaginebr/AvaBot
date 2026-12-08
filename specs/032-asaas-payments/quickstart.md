# Quickstart: Pagamentos (homologação com o Sandbox do Asaas)

## Pré-requisitos

Os itens 1 a 3 dependem de ação do usuário ou exigem a confirmação dele.

1. Ter uma conta no Sandbox do Asaas (`https://sandbox.asaas.com`), com uma chave de API `$aact_hmlg_...`.
2. Criar os secrets `AVABOT_HOMOLOG_ASAAS_API_KEY` e `AVABOT_HOMOLOG_ASAAS_WEBHOOK_TOKEN` no environment
   `homolog` do GitHub.
3. Cadastrar o webhook no painel do Sandbox (Integrações → Webhooks):
   - URL `https://homolog.avabot.net/api/webhooks/asaas`;
   - o token igual ao secret;
   - API v3 e os eventos de cobrança.
4. Fazer o deploy em homologação.

## Cenários

1. **Preços**: na página de plano, o cartão de tokens mostra R$ 24,75 (5 milhões) e R$ 49,50 (10
   milhões). O pacote de 1 milhão aparece indisponível (R$ 4,95, abaixo do mínimo).
2. **Tokens com PIX**:
   - comprar 5 milhões com PIX; aparecem o QR Code e o código;
   - no Sandbox, confirmar o pagamento da cobrança;
   - em até 10 s, o diálogo mostra "Pagamento confirmado", o saldo avulso sobe 5 milhões, o histórico
     mostra "Paga · PIX" e o email chega com "Pagamento confirmado".
3. **Aviso repetido**: reenviar o mesmo aviso pelo painel do Sandbox. O saldo não muda.
4. **Tokens com cartão aprovado**: usar um cartão de teste do Sandbox. O crédito aparece na hora, sem
   nenhuma página do Asaas, e o histórico mostra "Cartão •••• final".
5. **Cartão recusado**: usar o cartão de teste de recusa. A mensagem de recusa aparece, nada é
   creditado, e a compra fica "Recusada".
6. **Boleto**: comprar 10 milhões com boleto. Aparecem a linha digitável e o PDF. Confirmar no Sandbox:
   o crédito é liberado.
7. **Assinatura com cartão**: assinar o Business mensal num agente Basic. O plano muda na hora, e o
   cartão "Assinatura" mostra "Ativa", a próxima cobrança e "VISA •••• final".
8. **Assinatura com PIX**: em outro agente, assinar o Pro com PIX. O plano não muda até a confirmação;
   depois, muda.
9. **Downgrade agendado**: Business → Pro. Aparece "Muda para Pro na renovação de ..." e o plano
   continua Business.
10. **Cancelamento**: cancelar a assinatura. Aparece "Cancelada — vale até ...", e o Sandbox não tem
    mais cobranças pendentes.
11. **Atraso**: numa assinatura com PIX, deixar vencer (ou simular `PAYMENT_OVERDUE`). Chega o email de
    atraso. Com 7 dias de atraso (rotina diária; em teste, ajustar a data da cobrança), o agente volta
    para o Gratuito e o email chega.
12. **Webhook sem token**: `POST /api/webhooks/asaas` sem o header responde `401`.
13. **Dados sensíveis**: depois dos testes com cartão, procurar o número do cartão de teste e o CVV nos
    logs da API (`kubectl logs`) e no banco (`avabot_agent_purchases`, `avabot_agent_subscriptions`,
    `avabot_payment_events`). Nada pode aparecer. Só a bandeira e os 4 últimos dígitos.
14. **Membro**: um membro não dono vê a assinatura e o histórico, sem os botões de pagar ou cancelar.
15. **Pagamento desligado**: sem os secrets, o painel mostra "Pagamento indisponível no momento.", e
    downgrades e cancelamentos continuam funcionando.
