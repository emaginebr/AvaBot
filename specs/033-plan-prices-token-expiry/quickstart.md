# Quickstart: validação da feature 033

Ambiente: homologação (`https://homolog.avabot.net`), Asaas Sandbox, com o webhook cadastrado como na
feature 032. Datas em horário de Brasília.

## 1. Preços e consultoria

1. Abra `/admin/agents/new`.
   - **Mensal**: Pro R$ 199, Business R$ 399, Business + BI R$ 990, Max R$ 2.500.
   - **Anual**: 20% a menos por mês.
2. Confira que só o Max mostra "Consultoria personalizada". A dica deve abrir no mouse, pelo Tab
   (foco) e no toque (celular), e fechar com Esc.
3. Assine o Business por PIX e confira, no Asaas, que a cobrança é de R$ 399,00.

## 2. Período de 30 dias e lote do plano

1. Pague o PIX do Business no Sandbox.
2. Em `/admin/plan`, confira "Vence em {hoje + 30 dias}".
3. Em `/admin/tokens`, confira:
   - um lote "Plano Business" com 3.000.000 tokens que expira no fim do vencimento;
   - "Tokens disponíveis" = 3.000.000.
4. No Asaas, confira que a próxima cobrança da assinatura vence no mesmo dia do vencimento, e não no
   mesmo dia do mês seguinte (research R3).

## 3. Compra de tokens e ordem de consumo

1. Em `/admin/tokens`, compre 5 milhões e pague.
2. Confira o lote "Compra", com expiração 30 dias depois da confirmação.
3. Converse com o agente no modo AvaBot. O consumo deve sair do lote com a expiração mais próxima:
   - o lote do plano, se vencer antes;
   - senão, o comprado.
4. Confira que a soma Recebidos = Usados + Restantes + Expirados + Retirados bate em cada linha.

## 4. Expiração

1. No banco de homologação, mude o `expires_at` de um lote ativo para 1 minuto no futuro.
2. Depois de 1 minuto, confira na tabela:
   - o lote aparece "Expirado";
   - o restante aparece como expirado;
   - o total disponível caiu.
3. Com todos os lotes expirados, confira que o agente responde a mensagem de indisponível.

## 5. Congelamento e pagamento atrasado

1. No Sandbox, deixe a próxima cobrança vencer sem pagar. Para acelerar, mude `plan_renews_at` do
   agente para o passado e marque a cobrança como vencida no Sandbox.
2. Confira o congelamento:
   - o widget, o Telegram e o MCP param de responder;
   - o painel mostra "O plano Business venceu em…" com "Pagar agora";
   - o email `payment-overdue` chega ao dono.
3. Pague a cobrança em atraso pelo botão. Confira:
   - "Vence em {data do pagamento + 30 dias}";
   - um lote novo do plano com a quota cheia;
   - o agente volta a responder;
   - a próxima cobrança no Asaas vence na data nova.

## 6. Anual

1. Assine o Pro anual e pague.
2. Confira "Vence em {hoje + 360 dias}" e, em `/admin/tokens`, um lote ativo de 1.000.000 com
   "Próximo crédito do plano: 1.000.000 em {hoje + 30 dias}".

## 7. Upgrade

1. Com o Pro ativo e parte do lote usada, assine o Business e pague.
2. Confira:
   - o lote antigo como "Substituído";
   - um lote novo de 3.000.000;
   - "Vence em {hoje + 30 dias}";
   - os lotes comprados sem mudança.

## 8. Modelos de IA e menu

1. Confira "Tokens de IA" no menu, logo abaixo de "Modelos de IA".
2. Abra "Modelos de IA" e confira que não há saldo nem compra de tokens, só o link para "Tokens de IA".
3. Entre como membro que não é o dono e confira que "Tokens de IA" mostra o saldo e a tabela, sem o
   botão de compra.
