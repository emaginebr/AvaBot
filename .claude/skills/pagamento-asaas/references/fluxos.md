# Fluxos

Chamadas ao provedor seguem a skill `dotnet-asaas`. "Provedor" abaixo é o Asaas, mas nada deste
fluxo aparece para o usuário final com esse nome.

## 1. Cliente do pagador

1. O 1º pagamento pede o CPF ou CNPJ (validado pelo dígito verificador) e o grava no usuário.
2. Com `gateway_customer_id`, reaproveita. Sem ele, busca no provedor pelo documento
   (`GET customers?cpfCnpj=`) e, se não achar, cria (`POST customers`, com
   `notificationDisabled: true`: quem avisa o usuário é o sistema).
3. Se o provedor responder `404` para o cliente guardado, limpa o id, **apaga o cartão salvo** e cria
   de novo.

## 2. Cobrança avulsa

```mermaid
sequenceDiagram
    actor Dono
    participant Web as Frontend
    participant API
    participant DB
    participant GW as Provedor
    Dono->>Web: escolhe o produto e a forma
    Web->>API: POST resources/{id}/orders (productKey, payment)
    API->>API: trava por recurso + procura pedido pendente igual
    API->>GW: cliente (busca ou cria)
    API->>DB: pedido "pending" (valor calculado no servidor)
    API->>GW: POST payments (externalReference order:{id})
    GW-->>API: id + status
    API->>DB: gateway_payment_id
    alt PIX
        API->>GW: GET payments/{id}/pixQrCode
    else boleto
        API->>GW: GET payments/{id}/identificationField
    else cartão aprovado
        API->>DB: aplica na mesma requisição (PaymentApplyService)
    end
    API-->>Web: 201 PaymentCheckoutInfo (neutro)
    loop a cada 3 s, até 30 min
        Web->>API: GET orders/{id}/payment
    end
```

Regras:

- **Valor sempre do servidor**, com `decimal` e `MidpointRounding.AwayFromZero`. Abaixo do mínimo, o
  produto aparece indisponível e o pedido responde `400`.
- **Clique duplo / duas abas**: semáforo por recurso + busca de pedido pendente igual no banco. Pedido
  repetido devolve `409 payment_pending` com o `PaymentCheckoutInfo` do existente.
- **Vencimentos** em data de Brasília: PIX = hoje (QR válido por 24 h), boleto = hoje + 3, cartão = hoje.
- **Cartão**: só `invalid_creditCard` do provedor é recusa (`402 payment_refused`, pedido
  `refused`). Outro `400` vira `400` com mensagem fixa ("Não foi possível processar o cartão. Confira os
  dados."); `401/403/429/5xx/timeout` vira `503 payment_unavailable`. Nos dois casos, pedido `canceled`.
  Nunca reenvie automaticamente um `400`.
- `remoteIp` do comprador é obrigatório no cartão (leia de `X-Forwarded-For` confiável, atrás do proxy).
- O pedido pendente pode ser cancelado pelo dono (`POST orders/{id}/cancel`): apaga a cobrança no
  provedor e marca `canceled`. Renovação não se cancela por aqui (cancela-se a assinatura).

## 3. Aplicação do pagamento (`PaymentApplyService`)

Ponto único chamado pelo cartão aprovado, pelo webhook, pela conciliação e pelo polling.

1. Relê a cobrança no provedor (`GET payments/{id}`). **Nunca** confia só no corpo do aviso.
2. Situação `CONFIRMED` ou `RECEIVED` e **valor igual** ao `amount` → libera. Valor diferente →
   `review`, `outcome = amount_mismatch`, nada liberado.
3. Numa transação: `UPDATE ... SET applied_at = now(), payment_status = paid WHERE order_id = @id AND
   applied_at IS NULL`. Zero linhas afetadas = já aplicado; sai sem fazer nada.
4. Libera o produto (crédito, lote, plano, período) e grava o histórico na mesma transação.
5. Depois do commit: email de confirmação (fila), reposicionamento da próxima cobrança. Falha nessas
   etapas **não desfaz** a liberação; a conciliação corrige.

Mapeamento da situação relida:

| Situação no provedor | Ação |
|---|---|
| `CONFIRMED`, `RECEIVED`, `RECEIVED_IN_CASH` | aplica (com conferência de valor) |
| `OVERDUE` | avulso: `expired`; renovação: assinatura `Overdue` + aviso de congelamento |
| apagada / `404` | `canceled` |
| `REFUNDED`, `REFUND_REQUESTED`, `CHARGEBACK_*` | `refunded` e reversão do que resta do produto |
| evento `PAYMENT_CREDIT_CARD_CAPTURE_REFUSED` / `PAYMENT_REPROVED_BY_RISK_ANALYSIS` | `refused` (a recusa só chega pelo evento) |
| `PENDING`, `AWAITING_RISK_ANALYSIS` | nada |

Estorno: retira o saldo restante do que foi liberado; o já consumido não é cobrado de volta.

## 4. Cartão de crédito sem redirecionamento

O formulário fica no próprio site e envia, numa única requisição HTTPS à API:
número, nome impresso, validade, CVV, e titular (nome, email, CPF/CNPJ, CEP, número do endereço,
telefone). A API valida (Luhn, validade não vencida, CVV 3–4 dígitos, CEP 8 dígitos, telefone 10–11),
repassa ao provedor (`creditCard`, `creditCardHolderInfo`, `remoteIp`) e descarta tudo. Nenhum SDK JS
do provedor é carregado no navegador.

## 5. Cartão salvo

### Salvar (`saveCard: true`, caixa marcada)

1. Antes de cobrar, tokeniza: `POST creditCard/tokenizeCreditCard` (`customer`, `creditCard`,
   `creditCardHolderInfo`, `remoteIp`) → token, bandeira, final.
2. Cobra **com o token** (`creditCardToken`) — na cobrança avulsa, na criação da assinatura ou na troca
   do cartão da assinatura.
3. Grava o cartão (token cifrado) quando a cobrança é **aceita**: aprovada ou pendente (análise de
   risco, ou 1ª cobrança da assinatura ainda não gerada). Recusa imediata não salva. Marca
   `saved_card_on_order = true`.
4. Resposta com `cardSaved` e `cardSavedMessage`.

Falhas que **não bloqueiam a compra** (`cardSaved = false`, "Não foi possível salvar o cartão. A
compra foi concluída normalmente."): tokenização recusada (o recurso pode precisar ser liberado pelo
provedor na conta de produção), sem token na resposta, falta de cliente ou de IP, falha ao gravar
depois da aprovação. Nesses casos a cobrança segue com o cartão digitado.

### Usar (`useSavedCard: true`)

- Só com `credit_card`, sem `creditCard`/`creditCardHolder` e sem `saveCard`.
- Lê o cartão, confere que `gateway_customer_id` é o atual, decifra e cobra com o token. **O CVV não é
  pedido** (a cobrança por token não o aceita). O token decifrado vive só durante a requisição.
- Sem cartão → `400 saved_card_unavailable` "Não há cartão salvo. Use outro cartão.".
- Cartão de outro cliente, token ilegível ou cliente apagado no provedor → apaga o cartão e responde
  `400 saved_card_unavailable`.
- Recusa → `402 payment_refused` "O cartão salvo foi recusado. Use outro cartão."; o cartão
  **continua salvo** e a tela abre o formulário de outro cartão.
- Marca `paid_with_saved_card = true`.

### Quando o cartão é apagado

- o usuário remove (`DELETE me/saved-card`);
- troca do CPF/CNPJ ou do cliente no provedor;
- uso com cliente divergente;
- o pedido que salvou o cartão, aceito como pendente, termina **sem pagamento** (recusado, reprovado,
  cancelado, vencido) — só se o cartão ainda for o que ele salvou (`updated_at` do cartão ≤
  `created_at` do pedido, mesma bandeira e final).

Remover o cartão **não muda assinaturas ativas**: o provedor continua cobrando o cartão que está nelas.

### Troca do cartão da assinatura

`PUT resources/{id}/subscription/card` usa o **cliente da assinatura** (lido no provedor), que pode
ser anterior ao atual. Com `useSavedCard` e cartão de outro cliente: `400` "O cartão salvo é de outro
cadastro de pagador. Use outro cartão." (sem apagar). Com `saveCard`: tokeniza com o cliente da
assinatura e só salva se ele for o atual.

## 6. Assinatura

### Primeira cobrança

1. Só o dono; só plano pago; mesmo plano e ciclo da atual → `400`.
2. Grava assinatura `Pending` + pedido `subscription_first` `pending`.
3. `POST subscriptions` (`cycle` `MONTHLY`/`YEARLY`, `billingType`, `nextDueDate` = hoje no PIX e
   cartão, hoje + 3 no boleto, `externalReference subscription:{id}`).
4. Lê a 1ª cobrança (`GET subscriptions/{id}/payments`). Se ainda não existir: "A cobrança está sendo
   gerada. Esta tela atualiza sozinha." e o aviso `PAYMENT_CREATED` a associa depois.
5. Cartão confirmado na hora → aplica na mesma requisição.
6. Na confirmação: assinatura `Active`, plano aplicado, período aberto, próxima cobrança reposicionada.
7. Recusa, expiração ou cancelamento da 1ª cobrança → assinatura `Failed`.

### Período de 30 dias e próxima cobrança

O provedor não tem ciclo de 30 dias: a assinatura fica `MONTHLY`/`YEARLY` e, **a cada pagamento
confirmado**, a API chama `PUT subscriptions/{id}` com `nextDueDate` = último dia coberto e
`updatePendingPayments: true`. Sem isso, o mensal iria para o mesmo dia do mês seguinte (31 dias).

- Período começa na confirmação e vence 30 dias depois (o plano vale até o fim do dia do vencimento).
- Renovação paga em dia: o período seguinte começa no vencimento anterior (sem perder dias).
- Paga com atraso: começa na confirmação.
- Anual = 12 períodos (360 dias).
- Concentre a regra numa função pura (`PlanPeriod.Compute`) com testes de tabela.
- Falha ao reposicionar: só loga; a rotina diária confere e reaplica.

### Renovação

- Cada cobrança gerada pelo provedor vira um pedido `renewal` `pending` (aviso `PAYMENT_CREATED` ou
  rotina diária).
- Cartão: o provedor cobra sozinho. PIX/boleto: o sistema envia email com link para **a própria página
  de plano** (QR Code e linha digitável lá), nunca para uma página do provedor.
- Paga: abre o período, aplica o downgrade agendado, reposiciona a próxima cobrança, tira do atraso.
- Valor cobrado bate com o plano agendado → aplica o agendamento; bate com o atual → mantém; nenhum →
  `review`.

### Atraso: recurso congelado

- No fim do dia do vencimento sem pagamento, o recurso para de funcionar (derivado de
  `plan_renews_at`); dados e configurações ficam guardados.
- `PAYMENT_OVERDUE` → assinatura `Overdue`, `overdue_since`, email de congelamento (uma vez).
- Lembrete após `OverdueSecondNoticeDays` (rotina diária, `overdue_notices` evita repetição).
- Pagou → período novo a partir da confirmação, `Active`, avisos zerados.
- Cancelou com conta congelada → gratuito **na hora**.

### Upgrade e troca de mensal para anual

- Cria **assinatura nova** `Pending`; a antiga segue até a confirmação.
- 1ª cobrança = preço cheio − **crédito proporcional**:
  - crédito = valor pago × dias restantes ÷ dias do período (30 ou 360), truncado no centavo;
  - dias inteiros em data de Brasília; o dia do início e o dia da troca contam como usados (máximo 29
    de 30 restantes);
  - total = `max(preço cheio − crédito, mínimo)`; o excedente se perde (não vira saldo);
  - crédito zero sem pedido pago em vigor ou com a conta congelada.
- Recalcule a cotação no servidor; nunca confie no valor da prévia.
- O desconto vale **só na 1ª cobrança**: crie a assinatura com `value` descontado, guarde o preço
  cheio em `app_subscriptions.value` e, na confirmação, a mesma chamada que reposiciona `nextDueDate`
  envia `value` = cheio. A rotina diária reaplica se ficar com o desconto.
- Na confirmação: nova `Active`, antiga apagada no provedor e `Replaced` (downgrade agendado nela
  desfeito), período novo a partir da confirmação.
- Com outra assinatura pendente → `409 subscription_pending` (antes, relê a cobrança pendente no
  provedor: se já terminou, encerra e segue).
- Prévia: `GET resources/{id}/plan/preview?planKey=&billingCycle=` devolve tipo da troca, crédito, dias,
  total, mínimo aplicado, data de efeito e próxima cobrança.

### Downgrade e troca de anual para mensal

- **Agendado** para o fim do período pago: grava `scheduled_plan_key/cycle` e atualiza o `value` no
  provedor com `updatePendingPayments: false`. Sem cobrança agora, sem pedido, sem email.
- Escolher de novo o plano atual desfaz; um upgrade também desfaz.
- Renovação com downgrade **paga antes do vencimento**: pedido `paid` com `applied_at` nulo e
  `apply_at = plan_renews_at`. Aplicada no vencimento pela conciliação ou por quem verificar o
  congelamento primeiro (sempre por `UPDATE` atômico em `applied_at`).

### Cancelamento

- Apaga a assinatura no provedor (remove as cobranças pendentes), marca `canceled_at` e
  `ends_at = plan_renews_at`. O plano vale até lá; nada mais é cobrado.
- Em `ends_at`, a rotina diária leva o recurso ao gratuito (configurações guardadas) e envia email.
- Sem assinatura em vigor, cancela a pendente (vira `Failed`).

## 7. Webhook

`POST /api/webhooks/payments` (rota neutra, anônima):

1. Compara o header `asaas-access-token` com o `WebhookToken` em **tempo constante**
   (`CryptographicOperations.FixedTimeEquals`). Ausente, errado ou sem token configurado → `401` **sem
   ler o corpo**.
2. Limite de corpo de 256 KB; corpo inválido → `200` e ignora.
3. Insere o evento em `app_payment_events` (`received`) — violação do índice único → `duplicate`, `200`.
4. Só `PAYMENT_*` com id de cobrança; o resto `ignored`.
5. Acha o pedido por `gateway_payment_id`, `externalReference` ou assinatura. Não achou (outro
   ambiente, cobrança manual) → `unknown_payment`.
6. Chama o `PaymentApplyService` (que relê no provedor).
7. Grava o `outcome` final. **Sempre `200`** depois de autenticado, inclusive em erro de negócio:
   respostas não-2xx pausam a fila de avisos do provedor.

Cadastre o webhook no painel do provedor **em cada ambiente** com a URL
`https://{host}/api/webhooks/payments`, o token igual ao secret, API v3 e os eventos de cobrança.

## 8. Conciliação (`BackgroundService`)

- 1ª rodada 1 min após subir; depois a cada 10 min. Cada item no próprio escopo de DI e com
  `try/catch` próprio: um erro não para os outros.
- **A cada rodada**: pedidos `pending` com mais de 5 min (até 200) relidos no provedor e passados ao
  `PaymentApplyService`; renovações com `apply_at` vencido aplicadas.
- **Diária** (1ª rodada a partir das 06:00 UTC): cobranças de assinatura sem pedido; `nextDueDate` e
  `value` divergentes reaplicados; avisos de atraso; assinaturas canceladas com `ends_at` passado.
- Sem chave de API, rodam só as partes que não falam com o provedor.
- **Polling da tela**: `GET orders/{id}/payment` consulta o provedor se o pedido está pendente há mais
  de 1 min, no máximo 1 vez a cada 30 s por pedido (`status_checked_at`).

## Limitações conhecidas do padrão

- A trava contra clique duplo é por processo; com várias réplicas, use trava distribuída (advisory lock
  do PostgreSQL ou índice único parcial "um pedido pendente por recurso e produto").
- A marca "rotina diária já rodou" em memória repete a rotina após reinício; proteja cada efeito pelo
  banco (contadores, situações) ou persista a marca.
- A tokenização pode precisar ser liberada pelo provedor na conta de produção: item de lançamento.
