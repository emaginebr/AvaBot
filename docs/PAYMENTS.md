# Pagamentos (Asaas)

> Cobrança dos planos e dos pacotes de tokens pelo Asaas: formas de pagamento, preço dos tokens,
> assinatura recorrente com períodos de 30 dias, conta congelada no atraso, avisos (webhook) e
> conciliação, dados sensíveis, configuração e testes no Sandbox (features 032 e 033).

**Created:** 2026-12-08
**Last Updated:** 2026-12-09

---

## Visão geral

Até a feature 031, a troca de plano e a compra de tokens valiam na hora, com a situação "Sem
cobrança". Desde a feature 032, as duas são **cobradas de verdade** pelo [Asaas](https://www.asaas.com),
pela API REST v3 (skill `dotnet-asaas`):

- **Pacotes de tokens**: uma cobrança avulsa por pacote. Desde a feature 033, cada pacote pago vira
  um lote válido por 30 dias.
- **Planos pagos**: uma **assinatura recorrente**, mensal ou anual conforme o ciclo, que cobra sozinha
  a cada período.
- **Nada é liberado antes do pagamento**: o plano ou os tokens só entram depois da confirmação do
  Asaas. No cartão de crédito aprovado, a confirmação vem na mesma requisição, e a liberação é imediata.
- **Só o dono** do agente inicia ou cancela um pagamento ou uma assinatura e troca o cartão. Os membros
  veem o histórico, a assinatura e as situações, sem os botões.

Regras de plano, tokens e histórico de compras em [PLANS.md](PLANS.md). Emails em [EMAILS.md](EMAILS.md).

> **Feature 033.** Cada pagamento confirmado abre um **período de 30 dias** do plano (o anual, 12
> períodos), e a próxima cobrança do Asaas é reposicionada para o vencimento. O atraso não leva mais
> ao Gratuito: a **conta fica congelada** até o pagamento. Os tokens comprados viram um **lote válido
> por 30 dias**. Preços novos dos planos em [PLANS.md](PLANS.md#catálogo-e-preços).

---

## Formas de pagamento

| Forma | Chave | Como aparece no painel | Prazo | Liberação |
|---|---|---|---|---|
| PIX | `pix` | QR Code, "Copiar código PIX", valor e validade | 24 horas | na confirmação (segundos) |
| Boleto | `boleto` | linha digitável, "Baixar boleto (PDF)" e vencimento | vence em 3 dias corridos; compensação em até 3 dias úteis | na compensação |
| Cartão de crédito | `credit_card` | formulário no próprio diálogo de pagamento | à vista, sem parcelamento | na hora, se aprovado |

- **Sem redirecionamento**: nenhuma página do Asaas é aberta, nem em nova aba nem em quadro embutido.
  No cartão, a pessoa preenche número, nome impresso, validade, CVV e os dados do titular (nome, email,
  CPF ou CNPJ, CEP, número do endereço e telefone) no painel do AvaBot. O único link externo é o PDF do
  boleto, para baixar; ele não é uma página de pagamento.
- **Cartão de débito: fora por ora.** No Asaas, o débito só funciona na fatura hospedada por ele, o
  que contraria a regra de não redirecionar. Fica para uma feature futura.
- **CPF ou CNPJ**: o Asaas exige o documento do pagador. Ele é pedido no primeiro pagamento, validado
  pelo dígito verificador, guardado no cadastro do usuário e sempre devolvido mascarado
  (`***.456.789-**`).
- **Cliente no Asaas**: criado uma vez por usuário e reaproveitado (`asaas_customer_id`). Sem ele, a
  API busca o cliente pelo CPF ou CNPJ e, se não achar, cria. O cliente é criado com
  `notificationDisabled: true`, porque quem avisa o dono é o AvaBot, não o Asaas.
- **Duplo clique ou duas abas**: cada compra tem no máximo uma cobrança ativa. Um pedido repetido do
  mesmo pacote devolve a cobrança pendente existente (`409` `payment_pending`, com o
  `PaymentCheckoutInfo` dela), e um pedido de assinatura com outra pendente responde `409`
  `subscription_pending`. A trava contra o clique duplo é por processo (veja
  [Limitações conhecidas](#limitações-conhecidas)).
- **Tela que se atualiza sozinha**: com o diálogo aberto, o painel consulta
  `GET purchases/{id}/payment` a cada 3 segundos, por até 30 minutos, e mostra "Pagamento confirmado"
  sem recarregar a página.

---

## Preço dos pacotes de tokens

O custo de referência é **US$ 6,00 por 20 milhões de tokens**, ou US$ 0,30 por milhão. O preço de
venda é **três vezes** o custo: US$ 0,90 por milhão. O valor cobrado é em reais, por uma **cotação
fixa** guardada na configuração e ajustada à mão (padrão R$ 5,50 por dólar):

```text
preço (R$) = round(tokens / 1.000.000 × TokenCostUsdPerMillion × TokenMarkup × UsdBrlRate, 2)
           = round(tokens / 1.000.000 × 0,30 × 3 × 5,50, 2)
```

- O cálculo usa `decimal` e arredonda para o centavo, com `MidpointRounding.AwayFromZero`.
- O Asaas não aceita cobranças abaixo de **R$ 5,00** (`MinimumChargeBrl`). Um pacote abaixo do mínimo
  aparece **indisponível**, com o motivo "Valor abaixo do mínimo de R$ 5,00 para pagamento.", e a
  compra dele é recusada com `400`.
- O valor cobrado é **gravado na compra**: mudar a cotação depois não altera as compras feitas.

| Pacote | Custo (US$) | Preço (US$) | Preço com R$ 5,50 | Situação |
|---|---|---|---|---|
| 1 milhão | 0,30 | 0,90 | R$ 4,95 | **indisponível** (abaixo do mínimo) |
| 5 milhões | 1,50 | 4,50 | R$ 24,75 | disponível |
| 10 milhões | 3,00 | 9,00 | R$ 49,50 | disponível |

O pacote de 1 milhão volta a ficar disponível quando a cotação ou os pacotes mudarem e o preço passar
de R$ 5,00. No diálogo, o resumo mostra o valor em R$ e a conta, por exemplo "US$ 4,50 × cotação
R$ 5,50".

Os tokens comprados valem **30 dias a partir da confirmação do pagamento**
(`PurchasedTokenValidityHours`, padrão 720 horas). Na confirmação, o pacote vira um lote com essa
validade, em vez de somar a um saldo avulso (veja [PLANS.md](PLANS.md#tokens-comprados)).

O preço dos **planos** continua o do catálogo (`Plans`): `MonthlyPrice` no mensal e o total anual com
desconto no anual. Desde a feature 033: Pro R$ 199, Business R$ 399, Business + BI R$ 990 (Basic R$
120 e Max R$ 2.500 não mudaram). Veja [PLANS.md](PLANS.md#catálogo-e-preços).

---

## Situação da compra

Cada compra do histórico (`avabot_agent_purchases`) tem uma situação de pagamento:

| Valor | Chave | Na tela | Significado |
|---|---|---|---|
| 1 | `not_charged` | Sem cobrança | compras antigas (feature 031), downgrade e cancelamento |
| 2 | `pending` | Aguardando pagamento | cobrança criada, sem confirmação |
| 3 | `paid` | Paga | confirmada e aplicada (tokens creditados ou plano trocado) |
| 4 | `refused` | Recusada | cartão recusado ou recusado pela análise de risco |
| 5 | `expired` | Expirada | PIX ou boleto vencido sem pagamento |
| 6 | `canceled` | Cancelada | cancelada pelo dono ou apagada no Asaas |
| 7 | `refunded` | Estornada | estorno ou chargeback depois do crédito |
| 8 | `review` | Em revisão | valor pago diferente do cobrado; precisa de revisão manual |

```mermaid
stateDiagram-v2
    state "Aguardando pagamento (pending)" as Pending
    state "Paga (paid)" as Paid
    state "Recusada (refused)" as Refused
    state "Expirada (expired)" as Expired
    state "Cancelada (canceled)" as Canceled
    state "Em revisão (review)" as Review
    state "Estornada (refunded)" as Refunded
    state "Sem cobrança (not_charged)" as NotCharged

    [*] --> Pending: cobrança criada no Asaas
    [*] --> Paid: cartão aprovado na hora
    [*] --> Refused: cartão recusado na hora (invalid_creditCard)
    [*] --> Canceled: Asaas recusou os dados ou ficou indisponível
    [*] --> NotCharged: compra antiga, downgrade ou cancelamento
    Pending --> Paid: confirmação conferida no Asaas
    Pending --> Refused: captura recusada ou análise de risco
    Pending --> Expired: venceu sem pagamento
    Pending --> Canceled: dono cancela ou cobrança apagada
    Pending --> Review: valor pago diferente do cobrado
    Paid --> Refunded: estorno ou chargeback
    Paid --> [*]
    Refused --> [*]
    Expired --> [*]
    Canceled --> [*]
    Review --> [*]
    Refunded --> [*]
    NotCharged --> [*]
```

- Uma compra `paid` tem sempre `applied_at` preenchido: é ele que garante que o crédito ou o plano é
  aplicado **uma única vez**, mesmo com avisos repetidos.
- **Estorno de tokens**: o que resta do lote do pacote é retirado, e o lote aparece como "Estornado".
  O que já foi consumido não é cobrado de volta.
- **Estorno de plano**: os lotes do plano daquela compra, ativos ou a liberar, são retirados
  ("Estornado"). A assinatura é apagada no Asaas e cancelada com `ends_at = plan_renews_at`.
  Nessa data, a rotina diária passa o agente para o Gratuito, com as configurações guardadas, e envia
  o email `plan-expired`.
- **Cancelar uma compra pendente** (`POST purchases/{id}/cancel`, só o dono): apaga a cobrança no
  Asaas e marca "Cancelada". Se for a primeira cobrança de uma assinatura pendente, a assinatura vira
  `Failed`. Uma compra que não está pendente responde `400` "Só é possível cancelar um pagamento
  pendente.", e uma **renovação** responde `400` "A cobrança de renovação é cancelada pela
  assinatura." (para não pagar a renovação, cancele a assinatura).
- No histórico, as linhas pendentes de PIX ou boleto têm "Ver PIX" ou "Ver boleto", que reabre o
  diálogo, e "Cancelar" (só o dono). A coluna "Forma" mostra "PIX", "Boleto", "Cartão •••• 1234" ou
  "—".

---

## Assinatura dos planos

Cada agente tem **no máximo uma assinatura ativa ou em atraso** (`avabot_agent_subscriptions`, índice
único parcial). No Asaas, ela é criada com `externalReference = "agent-subscription:{id}"`, `cycle`
`MONTHLY` ou `YEARLY` e `billingType` `PIX`, `BOLETO` ou `CREDIT_CARD`.

### Ciclo de vida

| Valor | Situação | Quando |
|---|---|---|
| 1 | `Pending` | assinatura criada, esperando o primeiro pagamento |
| 2 | `Active` | primeiro pagamento confirmado; renova a cada período |
| 3 | `Overdue` | renovação vencida sem pagamento; desde a feature 033, o agente fica congelado |
| 4 | `Canceled` | cancelada pelo dono, troca para o Gratuito ou estorno |
| 5 | `Replaced` | substituída por uma assinatura nova (upgrade ou troca de mensal para anual) |
| 6 | `Failed` | o primeiro pagamento foi recusado, expirou ou foi cancelado, a criação no Asaas falhou, ou o dono cancelou a assinatura ainda pendente |

`GET agents/{id}/subscription` mostra a assinatura atual (ativa, em atraso ou cancelada ainda no
período pago) ou, sem ela, a pendente; sem nenhuma, `status = "none"`. A resposta traz plano, ciclo,
valor, forma, `card { brand, last4 }`, `nextDueDate` (vencimento do período em vigor e data da
próxima cobrança), `endsAt`, a troca agendada (`scheduledPlanKey`, `scheduledPlanName`,
`scheduledBillingCycle`), o `pendingPurchaseId` (primeira cobrança de um upgrade em andamento ou
renovação em aberto), `frozen` (feature 033) e, só em atraso, `overdueSince`. O campo `graceEndsAt`
**foi removido** na feature 033, junto com a tolerância.

```mermaid
stateDiagram-v2
    [*] --> Pending: dono assina (upgrade, troca para anual ou primeira assinatura)
    Pending --> Active: primeiro pagamento confirmado, período de 30 dias e lotes do plano
    Pending --> Failed: recusa, expiração ou cancelamento da primeira cobrança, ou falha no Asaas
    Active --> Active: renovação paga até o vencimento (período colado ao anterior)
    Active --> Overdue: vencimento sem pagamento (agente congelado)
    Overdue --> Active: pagamento confirmado (período a partir da confirmação)
    Overdue --> Canceled: dono cancela ou troca para o Gratuito (Gratuito na hora)
    Active --> Canceled: dono cancela ou troca para o Gratuito
    Active --> Replaced: nova assinatura confirmada (upgrade)
    Overdue --> Replaced: nova assinatura confirmada (upgrade)
    Canceled --> [*]
    Replaced --> [*]
    Failed --> [*]
```

### Primeira cobrança e ativação

- `POST agents/{id}/subscription` (só o dono) aceita só plano pago e ativo; o Gratuito responde `400`
  "Escolha um plano pago. Para o Gratuito, cancele a assinatura.", e o mesmo plano e ciclo da
  assinatura atual, `400` "O agente já tem a assinatura deste plano e ciclo.".
- O vencimento da primeira cobrança, em data de Brasília, é **hoje** no PIX e no cartão, e **hoje +
  3 dias** (`BoletoDueDays`) no boleto.
- A API grava a assinatura `Pending` e a compra "Aguardando pagamento", cria a assinatura no Asaas e
  lê a primeira cobrança. Se o Asaas ainda não a tiver gerado, a resposta traz "A cobrança está sendo
  gerada. Esta tela atualiza sozinha." e o aviso `PAYMENT_CREATED` associa a cobrança depois. No
  cartão, se a cobrança já vier confirmada, o plano é aplicado na mesma requisição.
- **Recusa do cartão**: só o código `invalid_creditCard` do Asaas conta como recusa. A resposta é
  `402` `payment_refused` ("Pagamento recusado pelo emissor do cartão."), a compra fica "Recusada" e
  a assinatura `Failed`. Outro `400` do Asaas responde `400` com mensagem fixa ("Não foi possível
  processar o cartão. Confira os dados." ou "Não foi possível gerar a cobrança. Confira o CPF ou CNPJ
  e os dados do pagador."); demais erros respondem `503`. Nos dois casos, a compra fica "Cancelada" e
  a assinatura `Failed`.
- **O plano muda só na confirmação**, pela mesma rotina da feature 031 (agente e histórico, numa
  transação). Desde a feature 033, a confirmação abre o período de 30 dias (anual: 12 períodos), cria
  os lotes do plano e reposiciona a próxima cobrança (veja
  [Período de 30 dias e próxima cobrança](#período-de-30-dias-e-próxima-cobrança)). O email
  `plan-changed` sai com a `paymentNote` e o vencimento.
- Recursos em uso que seriam desligados seguem a regra da feature 028: sem `confirm: true`, `409`
  `plan_change_confirmation_required` com `{ pendingPurchaseId: null, lostFeatures }`.

### Upgrade e troca de mensal para anual

- Cria uma **assinatura nova** em `Pending`, com o valor cheio do novo período, **sem proporcional**.
- No 1º pagamento confirmado: a nova fica `Active`, o plano muda, e a antiga é apagada no Asaas e
  marcada `Replaced`. Os lotes do plano anterior, ativos ou a liberar, são encerrados ("Substituído"),
  e o período novo começa na confirmação, com a cota cheia do plano novo. Os lotes comprados não
  mudam.
- Sem pagamento, a antiga segue intacta e o agente continua no plano atual.
- Pela troca de plano (`PUT agents/{id}/plan`), upgrade, troca de mensal para anual e plano pago sem
  assinatura respondem **`402` `payment_required`** ("Esta troca precisa de pagamento. Assine o plano
  escolhido.") com `{ requiresPayment: true, planKey, billingCycle }`, e o painel abre
  `POST agents/{id}/subscription` com esses valores.
- Com uma cobrança de upgrade pendente, uma nova assinatura responde **`409` `subscription_pending`**
  ("Já existe uma assinatura aguardando pagamento para este agente.") com
  `{ pendingPurchaseId, lostFeatures: [] }`; o painel avisa e oferece cancelar o pagamento pendente
  antes. Antes de recusar, a API relê a cobrança no Asaas: se ela já foi paga, recusada ou expirou, a
  assinatura pendente é encerrada e o pedido segue.

### Downgrade e troca de anual para mensal

- A troca é **agendada para a renovação**: o plano e o ciclo novos ficam em `scheduled_plan_key` e
  `scheduled_billing_cycle`, e o valor da assinatura no Asaas é atualizado
  (`PUT subscriptions/{id}` com `updatePendingPayments=false`).
- `PUT agents/{id}/plan` responde `200` com o `AgentPlanInfo`, que traz
  `scheduled = { planKey, planName, billingCycle, effectiveAt }` (`effectiveAt` = `plan_renews_at`).
  O plano atual continua até o fim do período já pago. Na tela: "Muda para Pro na renovação de
  08/01/2027".
- Escolher de novo o plano e o ciclo atuais desfaz o agendamento.
- Agendar não grava compra nem envia email. A troca agendada é aplicada na **próxima renovação
  paga**, que entra no histórico como Renovação e envia o email de renovação.

### Cancelamento e troca para o Gratuito

- Apaga a assinatura no Asaas, que remove as cobranças pendentes, e marca `canceled_at` e
  `ends_at = plan_renews_at`.
- **Nada é cobrado de novo**, e o plano pago **vale até o fim do período** já pago ("Cancelada — vale
  até 08/01/2027").
- O dono recebe o email `plan-changed` (para o Gratuito) com a `paymentNote` "Assinatura cancelada. O
  plano Business continua até 08/01/2027; depois o agente passa para o Gratuito. Nenhuma nova cobrança
  será feita.".
- Em `ends_at`, a rotina diária passa o agente para o Gratuito (configurações guardadas) e envia o
  email `plan-expired`. Uma assinatura nova confirmada antes disso anula essa volta ao Gratuito.
- O lote do plano em vigor continua até a própria expiração. Não entra lote novo do plano.
- **Com a conta congelada**, a cobertura já acabou: cancelar (ou trocar para o Gratuito) leva o agente
  **na hora** ao Gratuito, as compras pendentes da assinatura ficam "Canceladas" e sai o email
  `plan-expired`.
- `DELETE agents/{id}/subscription` sem assinatura atual cancela a assinatura **pendente** (upgrade em
  andamento), que vira `Failed`; sem nenhuma, responde `400` "O agente não tem assinatura para
  cancelar.".
- Trocar para o Gratuito num agente sem assinatura vale na hora, como na feature 031.

### Renovação

- Cada cobrança de renovação gerada pelo Asaas vira uma compra "Aguardando pagamento" do tipo
  `renewal`, ao chegar o aviso `PAYMENT_CREATED` ou na rotina diária (cobranças da assinatura ainda
  sem compra).
- **Cartão**: o Asaas cobra sozinho no vencimento. Não sai email de cobrança pendente.
- **PIX e boleto**: o Asaas gera a cobrança do período antes do vencimento, e o AvaBot envia o email
  `payment-pending`, com link para a página de plano do painel (`/admin/plan`), onde o QR Code e a
  linha digitável aparecem. O email nunca leva a uma página do Asaas.
- **Renovação paga**: abre o período seguinte pela regra de 30 dias (paga até o vencimento, começa no
  dia do vencimento; paga com atraso, começa na confirmação), cria os lotes do plano, aplica a troca
  agendada, reposiciona a próxima cobrança, tira a assinatura do atraso, marca a compra **Renovação**
  como "Paga" e envia o email `plan-changed` com o rótulo "Renovação do plano", a `paymentNote` e o
  vencimento.
- **Valor da renovação**: se o valor cobrado bater com o do plano agendado, a renovação aplica o
  agendamento; se bater com o do plano atual (cobrança gerada antes do agendamento), mantém o plano
  atual; se não bater com nenhum, a compra fica "Em revisão".
- A compra de renovação não pode ser cancelada por `POST purchases/{id}/cancel` (`400`); quem não
  quer renovar cancela a assinatura.

### Período de 30 dias e próxima cobrança

Feature 033 (research R2 e R3). O Asaas não tem ciclo de 30 dias, então a assinatura continua
`MONTHLY` ou `YEARLY`, e a API reposiciona a próxima cobrança a cada pagamento confirmado.

- **Período**: começa na data da confirmação (Brasília) e vence 30 dias depois
  (`PlanPeriodDays`). O plano vale até o fim do dia do vencimento. Exemplos: pago em 09/12 → vence
  08/01; pago atrasado em 12/01 → vence 11/02.
- **Renovação em dia**: paga até o vencimento, o período seguinte começa no dia do vencimento (08/01 →
  vence 07/02), sem perder dias. O lote novo do plano libera quando o anterior expira.
- **Upgrade e troca de mensal para anual**: o período começa na confirmação, mesmo antes do fim do
  anterior.
- **Anual**: um pagamento cobre 12 períodos (`AnnualPeriods`, 360 dias), com um lote do plano a cada
  30 dias. A próxima cobrança anual vence no fim do 12º período.
- **`nextDueDate`**: a cada confirmação, a API chama `UpdateSubscriptionAsync` com
  `nextDueDate` = vencimento do período novo (o último dia coberto, não o dia seguinte) e
  `updatePendingPayments: true`, para a cobrança já gerada também mudar. Sem esse ajuste, o ciclo
  `MONTHLY` iria para o mesmo dia do mês seguinte (08/01 → 08/02, 31 dias).
- **Falha no reposicionamento**: não desfaz a confirmação. Ela é só logada, e a rotina diária da
  conciliação confere o vencimento no Asaas das assinaturas ativas e o reaplica se divergir.
- `avabot_agents.plan_renews_at` é o fim da cobertura paga (00:00 de Brasília do dia seguinte ao
  vencimento), e `avabot_agent_subscriptions.next_due_date` é o vencimento do período em vigor.

A função pura `PlanPeriod.Compute` (`backend/AvaBot.Application/Services/Plans/PlanPeriod.cs`)
concentra a regra, e o `TokenLotService` cria os lotes de cada subperíodo.

### Atraso: conta congelada

Desde a feature 033, o atraso **não leva mais ao Gratuito**. Um plano pago vencido sem pagamento
**congela** o agente: ele para em todos os canais (site, widget, chat do painel, Telegram, WhatsApp e
MCP), e o painel mostra o aviso com **"Pagar agora"** (só o dono). O congelamento é derivado da data
(`plan_renews_at` passado, plano pago e assinatura não cancelada), sem job. Regras completas em
[PLANS.md](PLANS.md#conta-congelada).

| Momento | O que acontece |
|---|---|
| Fim do dia do vencimento | o agente fica **congelado**, na hora; nenhum lote novo do plano entra |
| Aviso `PAYMENT_OVERDUE` (ou conciliação da compra pendente) | assinatura `Overdue`, `overdue_since` preenchido, email `payment-overdue` ("agente congelado"); **não** muda o plano |
| Congelado há `OverdueSecondNoticeDays` dias (padrão 3) | lembrete `payment-overdue`, pela rotina diária |
| Pagamento confirmado | período novo de 30 dias a partir da confirmação, lote novo do plano, próxima cobrança reposicionada; a assinatura volta a `Active` e os avisos são zerados |
| Dono cancela ou troca para o Gratuito | Gratuito **na hora**, compras pendentes "Canceladas", email `plan-expired` |

- Os dias contam pela data de Brasília.
- Cada aviso sai uma única vez: `overdue_notices` guarda quantos já foram (0, 1 ou 2).
- Configuração, base de conhecimento, integrações e tokens comprados ficam guardados. Os lotes
  comprados continuam vencendo nas próprias datas.
- O cartão recusado na renovação segue a mesma regra.
- A tolerância de 7 dias (`OverdueGraceDays`) e a queda automática para o Gratuito da feature 032
  **foram removidas**.

### Agentes antigos sem assinatura

Os agentes que já estavam num plano pago antes desta feature (trocas da feature 031, criação na
feature 028 e a migração para o Max) **mantêm o plano até a data de renovação atual**:

- **Faltando exatamente 7 dias para `plan_renews_at`** (`SubscriptionInviteDays`, data de Brasília):
  email `subscription-required` ("Assine para manter o plano do agente ..."). Na página de plano: "Seu
  plano vale até 08/01/2027. Assine para manter.", com o botão "Assinar".
- **Em `plan_renews_at`**, sem assinatura: o agente volta para o Gratuito, com as configurações
  guardadas, e o dono recebe o email `plan-expired`.

### Criação de agente

A criação aceita só o Gratuito. Um plano pago no pedido vira Gratuito, e a resposta (`AgentInfo`)
traz `requiresPayment = { requiresPayment: true, planKey, billingCycle }` com o plano e o ciclo
escolhidos (nulo no Gratuito). O painel segue para a página de plano com o diálogo de assinatura desse
plano aberto. O MCP não tem função de plano nem de compra.

---

## Avisos do Asaas (webhook)

### `POST /api/webhooks/asaas`

- **Rota anônima**, autenticada pelo header **`asaas-access-token`**, comparado em tempo constante com
  `Asaas:WebhookToken`. Ausente ou errado (ou sem `WebhookToken` configurado, como no pagamento
  desligado): `401`, sem ler o corpo.
- O corpo tem limite de 256 KB. Um corpo inválido é ignorado com `200`.
- **Idempotência**: cada aviso é registrado em `avabot_payment_events` (`outcome = received`) antes de
  ser processado, com índice único em `asaas_event_id`. Um evento repetido responde `200` e não faz
  nada (`outcome = duplicate`). No fim, o resultado substitui o `received`.
- Só eventos `PAYMENT_*` com id de cobrança são processados; os demais ficam `ignored`. A compra é
  achada pelo `asaas_payment_id`, pelo `externalReference` (`purchase:{id}`, se a gravação do id foi
  interrompida) ou, numa cobrança de assinatura, pela assinatura (`agent-subscription:{id}`).
- **Conferência antes de aplicar**: antes de liberar qualquer coisa, a API consulta a cobrança no
  Asaas (`GET payments/{id}`) e confere a situação e o valor. O corpo do aviso nunca é usado sozinho
  para creditar.
- **Divergência de valor**: um valor pago diferente do cobrado marca a compra **"Em revisão"**
  (`review`, `outcome = amount_mismatch`) e não libera nada.
- **Resposta**: sempre `200` para evento repetido, ignorado, de cobrança desconhecida ou de outro
  ambiente, e para erro de negócio. O corpo do aviso **não é logado nem gravado**, porque traz nome,
  CPF e email do pagador.

A ação depende da situação da cobrança **relida no Asaas**, não só do nome do evento:

| Evento típico | Situação no Asaas | Ação |
|---|---|---|
| `PAYMENT_CREATED` | pendente, cobrança de assinatura sem compra | grava a compra (primeira cobrança ou renovação "Aguardando pagamento") e, na renovação por PIX ou boleto, envia `payment-pending` |
| `PAYMENT_CONFIRMED` / `PAYMENT_RECEIVED` | `CONFIRMED` / `RECEIVED` | libera: cria o lote de tokens comprados, ou aplica o plano ou renova (período de 30 dias, lotes do plano e `nextDueDate` reposicionado) |
| `PAYMENT_OVERDUE` | `OVERDUE` | PIX ou boleto avulso: "Expirada". Renovação: assinatura "Em atraso" e email `payment-overdue` (agente congelado); o plano não muda |
| `PAYMENT_DELETED` | apagada ou não encontrada | "Cancelada" |
| `PAYMENT_REFUNDED` / `PAYMENT_CHARGEBACK_REQUESTED` | estornada | "Estornada" e reversão |
| `PAYMENT_CREDIT_CARD_CAPTURE_REFUSED` / `PAYMENT_REPROVED_BY_RISK_ANALYSIS` | (a recusa só chega pelo evento) | "Recusada" |

Os resultados possíveis em `avabot_payment_events.outcome` são `received` (em processamento),
`applied`, `ignored`, `duplicate`, `unknown_payment`, `amount_mismatch` e `error`. Uma cobrança
desconhecida ou de outro ambiente fica `unknown_payment`.

### Fluxo do PIX

```mermaid
sequenceDiagram
    actor Dono
    participant Painel
    participant API as API AvaBot
    participant DB as PostgreSQL
    participant Asaas
    participant Fila as Fila de email

    Dono->>Painel: escolhe 5 milhões de tokens e PIX
    Painel->>API: POST agents/{id}/token-packs (tokens, payment.method = pix)
    API->>Asaas: busca ou cria o cliente (CPF ou CNPJ)
    API->>Asaas: POST payments (billingType PIX, R$ 24,75)
    Asaas-->>API: pay_... (PENDING)
    API->>DB: compra "Aguardando pagamento" com asaas_payment_id
    API->>Asaas: GET payments/{id}/pixQrCode
    API-->>Painel: 201 PaymentCheckoutInfo (QR Code, copia e cola, validade)
    loop a cada 3 s, por até 30 min
        Painel->>API: GET purchases/{id}/payment
        API-->>Painel: status pending
    end
    Dono->>Asaas: paga o PIX no aplicativo do banco
    Asaas->>API: POST /api/webhooks/asaas (asaas-access-token, PAYMENT_RECEIVED)
    API->>API: confere o token em tempo constante
    API->>DB: grava o evento em avabot_payment_events (índice único)
    API->>Asaas: GET payments/{id} (confere situação e valor)
    API->>DB: cria o lote de 30 dias, applied_at, compra "Paga" (uma transação)
    API->>Fila: tokens-purchased com a paymentNote e a validade
    API-->>Asaas: 200
    Painel->>API: GET purchases/{id}/payment
    API-->>Painel: status paid
    Painel-->>Dono: "Pagamento confirmado" e o lote em Tokens de IA
```

### Conciliação

Um `BackgroundService` (`PaymentReconciliationService`) cobre os avisos perdidos e os prazos. A
primeira rodada é 1 minuto depois da subida da API; depois, uma a cada 10 minutos.

- **A cada 10 minutos**: as compras "Aguardando pagamento" com mais de 5 minutos (até 200 por rodada)
  são consultadas no Asaas (`GET payments/{id}`) e passam pela mesma rotina dos avisos. Um aviso
  perdido é recuperado em até 30 minutos.
- **Uma vez por dia, na primeira rodada a partir das 06:00 UTC**:
  - cobranças das assinaturas ativas ou em atraso que ainda não têm compra (renovações sem aviso) e,
    nas ativas, o `nextDueDate` no Asaas, reaplicado se divergir do vencimento esperado (feature 033);
  - assinaturas em atraso: aviso de agente congelado (se o do `PAYMENT_OVERDUE` não saiu) e lembrete
    com 3 dias congelado; sem volta ao Gratuito;
  - assinaturas canceladas com `ends_at` passado: Gratuito e email `plan-expired`;
  - agentes em plano pago sem assinatura: convite 7 dias antes de `plan_renews_at` e Gratuito na data.
- Cada item roda no próprio escopo e é tratado isoladamente: um erro não para os outros.
- **Sem `Asaas:ApiKey`**, só rodam as partes que não falam com o Asaas: fim das assinaturas canceladas
  e agentes sem assinatura.

Além disso, `GET purchases/{id}/payment` consulta o Asaas quando a compra está pendente há mais de 1
minuto, no máximo uma vez a cada 30 segundos por compra (`status_checked_at`).

---

## Dados sensíveis

### O que é guardado

| Dado | Onde | Observação |
|---|---|---|
| Bandeira e 4 últimos dígitos do cartão | `avabot_agent_purchases.card_brand` / `card_last4`, `avabot_agent_subscriptions.card_brand` / `card_last4` | devolvidos pelo Asaas; aparecem só no histórico e na assinatura |
| CPF ou CNPJ do pagador | `avabot_users.cpf_cnpj` (só dígitos) | sempre devolvido e logado mascarado |
| Id do cliente no Asaas | `avabot_users.asaas_customer_id` | `cus_...`; limpo se o Asaas responder 404 |
| Ids da cobrança e da assinatura | `asaas_payment_id`, `asaas_subscription_id` | `pay_...`, `sub_...` |
| Avisos recebidos | `avabot_payment_events` | só id, tipo, id da cobrança, resultado e data |

### O que nunca é guardado

- **Número do cartão, CVV e validade**: nem em banco, arquivo, cache, fila, exceção, log ou resposta da
  API.
- **Token do cartão** (`creditCardToken`): nas assinaturas, o próprio Asaas guarda o cartão para as
  renovações; nos pacotes de tokens, não há cartão salvo para compras futuras.
- **CEP, número do endereço e telefone do titular**: vão ao Asaas em cada pagamento com cartão e são
  descartados.
- **Corpo dos avisos do Asaas**, a chave de API e o token do webhook.

### Como isso é garantido

- Os dados do cartão vão do formulário à API por HTTPS, na mesma requisição do pagamento. A API os
  repassa ao Asaas (`creditCard`, `creditCardHolderInfo` e `remoteIp`) e descarta tudo.
- Os DTOs do cartão sobrescrevem `ToString()` com `"***"`, e os validadores não repetem o valor
  enviado ("Número do cartão inválido.", "Validade do cartão vencida.").
- Não há middleware que logue o corpo das requisições.
- Os erros do Asaas viram mensagens fixas por código; a mensagem original não é repassada. Cartão
  recusado: "Pagamento recusado pelo emissor do cartão.".
- **Logs só com ids** (`pay_`, `sub_`, `cus_`, `evt_`), situação e valor, com o CPF ou CNPJ mascarado.
- **No frontend**, os campos do cartão ficam no estado local do componente, nunca no Zustand, no
  localStorage, em cookie ou no console, e são apagados depois do envio ou ao fechar o diálogo.
- O teste de vazamento em `AvaBot.Tests` roda o checkout com o cartão de teste e procura o número e o
  CVV nos logs capturados, nas entidades gravadas e nas respostas serializadas.

---

## Rotas

| Método | Rota | Quem | Descrição |
|---|---|---|---|
| GET | `plans` | anônimo | catálogo, com `tokenPackPrices` (preço em US$ e R$, `available`, motivo) e `payments` (`enabled`, `methods`, `minimumChargeBrl`) |
| GET / PUT | `me/billing-profile` | autenticado | CPF ou CNPJ do pagador, mascarado |
| POST | `agents/{id}/token-packs` | dono | compra de tokens com pagamento; `201` com `PaymentCheckoutInfo` |
| GET | `agents/{id}/subscription` | membros | assinatura do agente |
| POST | `agents/{id}/subscription` | dono | upgrade, troca para anual ou primeira assinatura |
| DELETE | `agents/{id}/subscription` | dono | cancela; o plano vale até `endsAt` |
| PUT | `agents/{id}/subscription/card` | dono | troca o cartão das próximas cobranças |
| PUT | `agents/{id}/plan` | dono | downgrade agendado (`scheduled`) ou Gratuito; upgrade responde `402` `payment_required` |
| GET | `purchases/{purchaseId}/payment` | membros | situação atualizada, PIX ou boleto lidos do Asaas |
| POST | `purchases/{purchaseId}/cancel` | dono | cancela uma compra pendente (renovações não: `400`) |
| POST | `webhooks/asaas` | Asaas (`asaas-access-token`) | avisos de cobrança |

Respostas de erro (envelope `Result`, código em `erros`):

| HTTP | Código | Quando | `dados` |
|---|---|---|---|
| 400 | — | dado inválido, pacote abaixo do mínimo, plano gratuito no `POST subscription`, renovação no cancelamento; mensagens fixas, sem eco dos valores | — |
| 402 | `payment_refused` | cartão recusado (só o código `invalid_creditCard` do Asaas) | `PaymentCheckoutInfo` da compra recusada (nulo na troca de cartão) |
| 402 | `payment_required` | `PUT agents/{id}/plan` com upgrade, mensal → anual ou plano pago sem assinatura | `{ requiresPayment, planKey, billingCycle }` |
| 403 | — | não é o dono | — |
| 404 | — | agente ou compra fora do alcance do usuário | — |
| 409 | `payment_pending` | já existe compra pendente do mesmo pacote | `PaymentCheckoutInfo` dela |
| 409 | `subscription_pending` | já existe assinatura pendente | `{ pendingPurchaseId, lostFeatures }` |
| 409 | `plan_change_confirmation_required` | recursos em uso seriam desligados, sem `confirm` | `{ pendingPurchaseId, lostFeatures }` (no `PUT plan`, o formato da feature 028) |
| 503 | `payment_unavailable` | pagamento desligado ou erro do Asaas ("Pagamento indisponível no momento.") | — |

Um erro inesperado responde `500` "Não foi possível concluir o pagamento agora. Tente de novo em
instantes.". Contrato completo em
[`specs/032-asaas-payments/contracts/api.md`](../specs/032-asaas-payments/contracts/api.md).

---

## Configuração

### Seção `Asaas`

| Chave | Variável de ambiente | Padrão | Descrição |
|---|---|---|---|
| `Asaas:Environment` | `Asaas__Environment` | `Sandbox` (`Production` no `appsettings.Production.json`) | ambiente do Asaas |
| `Asaas:ApiKey` | `Asaas__ApiKey` | vazio | chave de API. **Secreta.** Vazia desliga o pagamento. |
| `Asaas:WebhookToken` | `Asaas__WebhookToken` | vazio | token esperado no header `asaas-access-token`. **Secreto.** Obrigatório com a chave. |
| `Asaas:ApiUrl` | `Asaas__ApiUrl` | vazio | vazio usa a URL padrão do ambiente; precisa ser HTTPS |
| `Asaas:UserAgent` | `Asaas__UserAgent` | `AvaBot` | |
| `Asaas:TimeoutSeconds` | `Asaas__TimeoutSeconds` | `30` | prazo de cada chamada |

### Seção `Payments`

| Chave | Variável de ambiente | Padrão | Descrição |
|---|---|---|---|
| `Payments:TokenCostUsdPerMillion` | `Payments__TokenCostUsdPerMillion` | `0.30` | custo por milhão de tokens (US$ 6 por 20 milhões) |
| `Payments:TokenMarkup` | `Payments__TokenMarkup` | `3` | multiplicador do preço de venda |
| `Payments:UsdBrlRate` | `Payments__UsdBrlRate` | `5.50` | cotação fixa do dólar, ajustada à mão |
| `Payments:MinimumChargeBrl` | `Payments__MinimumChargeBrl` | `5.00` | mínimo do Asaas por cobrança |
| `Payments:PixExpirationHours` | `Payments__PixExpirationHours` | `24` | validade do PIX avulso |
| `Payments:BoletoDueDays` | `Payments__BoletoDueDays` | `3` | vencimento do boleto, em dias corridos |
| `Payments:OverdueSecondNoticeDays` | `Payments__OverdueSecondNoticeDays` | `3` | dias congelado até o lembrete `payment-overdue` |
| `Payments:SubscriptionInviteDays` | `Payments__SubscriptionInviteDays` | `7` | antecedência do convite aos agentes antigos sem assinatura |
| `Payments:PlanPeriodDays` | `Payments__PlanPeriodDays` | `30` | duração de cada período do plano, em dias (feature 033) |
| `Payments:AnnualPeriods` | `Payments__AnnualPeriods` | `12` | períodos cobertos por um pagamento anual (feature 033) |
| `Payments:PurchasedTokenValidityHours` | `Payments__PurchasedTokenValidityHours` | `720` | validade dos tokens comprados, a partir da confirmação (feature 033) |

- `Payments:OverdueGraceDays` **foi removida** na feature 033: o atraso congela o agente em vez de
  levá-lo ao Gratuito. Se ainda estiver em algum `appsettings` ou variável de ambiente, é ignorada.
- A cotação só muda por deploy. As compras já feitas mantêm o valor gravado.

### Validação na subida e pagamento desligado

- **Sem `Asaas:ApiKey`**, a API sobe com o pagamento **desligado**:
  - as rotas que iniciam pagamento respondem **`503`** "Pagamento indisponível no momento.";
  - o upgrade e a compra de tokens ficam bloqueados, para não liberar nada de graça;
  - downgrade, cancelamento e leitura continuam funcionando;
  - no painel, os botões de compra ficam desabilitados com a mesma dica.
- **Com a chave**, a validação roda na subida, e a API não sobe se algo estiver errado:
  - `$aact_hmlg_...` só com `Sandbox`, e `$aact_prod_...` só com `Production`;
  - `WebhookToken` obrigatório;
  - URL HTTPS;
  - as mensagens de erro nunca contêm o valor da chave.

### Secrets por ambiente

| Ambiente | `Asaas:Environment` | Secrets (GitHub) | Viram |
|---|---|---|---|
| Produção | `Production` | `AVABOT_ASAAS_API_KEY`, `AVABOT_ASAAS_WEBHOOK_TOKEN` (environment `production`) | `Asaas__ApiKey`, `Asaas__WebhookToken` |
| Homologação | `Sandbox` | `AVABOT_HOMOLOG_ASAAS_API_KEY`, `AVABOT_HOMOLOG_ASAAS_WEBHOOK_TOKEN` (environment `homolog`) | `Asaas__ApiKey`, `Asaas__WebhookToken` |
| Development / Docker | `Sandbox` | nenhum (opcional, no terminal ou no `.env`) | — |

- Os secrets são **opcionais**: sem eles, a pipeline passa e o pagamento fica desligado.
- A pipeline de produção recusa uma chave que não comece com `$aact_prod_`; a de homologação recusa
  uma chave `$aact_prod_` e valores iguais aos de produção.
- O webhook é cadastrado no painel do Asaas de cada ambiente (Integrações → Webhooks), com a URL
  `https://{host}/api/webhooks/asaas`, o token igual ao secret, API v3 e os eventos de cobrança.
- Criar os secrets e cadastrar o webhook exige a confirmação do responsável pela conta. Detalhes do
  deploy em [`deploy/k8s/README.md`](../deploy/k8s/README.md).

---

## Testes no Sandbox

Resumo do [`quickstart.md`](../specs/032-asaas-payments/quickstart.md), em homologação
(`https://homolog.avabot.net`).

**Pré-requisitos**: conta no Sandbox (`https://sandbox.asaas.com`) com chave `$aact_hmlg_...`; os
secrets `AVABOT_HOMOLOG_ASAAS_*` no environment `homolog`; o webhook cadastrado com a URL
`https://homolog.avabot.net/api/webhooks/asaas`; e o deploy em homologação.

| # | Cenário | Resultado esperado |
|---|---|---|
| 1 | Preços | 5 milhões a R$ 24,75 e 10 milhões a R$ 49,50; 1 milhão indisponível (R$ 4,95) |
| 2 | Tokens com PIX | QR Code e código; confirmar no Sandbox; em até 10 s "Pagamento confirmado", lote "Compra" de 5 milhões em Tokens de IA com validade de 30 dias, "Paga · PIX" e email |
| 3 | Aviso repetido | reenviar o aviso pelo Sandbox não muda o saldo |
| 4 | Cartão aprovado | crédito na hora, sem página do Asaas, "Cartão •••• final" no histórico |
| 5 | Cartão recusado | mensagem de recusa, nada creditado, compra "Recusada" |
| 6 | Boleto | linha digitável e PDF; confirmar no Sandbox libera o crédito |
| 7 | Assinatura com cartão | Business mensal num agente Basic: plano muda na hora, assinatura "Ativa" |
| 8 | Assinatura com PIX | Pro com PIX: o plano só muda depois da confirmação |
| 9 | Downgrade | Business → Pro: "Muda para Pro na renovação de ...", plano continua Business |
| 10 | Cancelamento | "Cancelada — vale até ...", sem cobranças pendentes no Sandbox |
| 11 | Atraso | depois do vencimento, agente congelado em todos os canais, aviso "Pagar agora" e email `payment-overdue`; pagar reativa com um período novo a partir da confirmação (cenários da feature 033 em [`quickstart.md`](../specs/033-plan-prices-token-expiry/quickstart.md)) |
| 12 | Webhook sem token | `POST /api/webhooks/asaas` sem o header responde `401` |
| 13 | Dados sensíveis | o número e o CVV do cartão de teste não aparecem nos logs nem no banco; só bandeira e final |
| 14 | Membro | vê assinatura e histórico, sem botões de pagar ou cancelar |
| 15 | Pagamento desligado | sem os secrets, "Pagamento indisponível no momento."; downgrade e cancelamento funcionam |

Busca de vazamento depois dos testes com cartão (cenário 13), trocando pelo número do cartão de teste
usado:

```bash
kubectl -n avabot-homolog logs deploy/avabot-api | grep -E "5162306219378829|ccv|creditCard"
```

```sql
SELECT agent_purchase_id, payment_method, payment_status, card_brand, card_last4
FROM avabot_agent_purchases
WHERE card_last4 IS NOT NULL
ORDER BY created_at DESC
LIMIT 20;
```

Avisos recebidos e o resultado de cada um:

```sql
SELECT received_at, event, asaas_payment_id, outcome
FROM avabot_payment_events
ORDER BY received_at DESC
LIMIT 50;
```

---

## Limitações conhecidas

- **Trava de compra por processo.** A proteção contra o clique duplo (uma compra de tokens ou uma
  assinatura de cada vez por agente) é um semáforo em memória. Com várias réplicas da API, dois
  pedidos simultâneos que caiam em réplicas diferentes podem gerar duas cobranças; a verificação de
  compra ou assinatura pendente no banco reduz, mas não elimina, essa janela.
- **Rotina diária sem marca persistente.** A marca "já rodou hoje" fica na memória do processo. Se a
  API reiniciar depois das 06:00 UTC, ou se houver mais de uma réplica, a rotina diária roda de novo
  no mesmo dia. Os avisos de congelamento, os fins de assinatura e a volta ao Gratuito são protegidos pelo banco
  (`overdue_notices`, situação da assinatura), mas o email **`subscription-required` pode sair
  repetido** nesse dia.
- **Estorno de plano**: o agente vai para o Gratuito em `plan_renews_at`, e não para o plano anterior,
  porque não há histórico de assinaturas por plano.
- **Cotação manual**: `UsdBrlRate` só muda por deploy.

---

## Referências

- Especificação: [`specs/032-asaas-payments/spec.md`](../specs/032-asaas-payments/spec.md)
- Decisões técnicas: [`research.md`](../specs/032-asaas-payments/research.md)
- Modelo de dados: [`data-model.md`](../specs/032-asaas-payments/data-model.md)
- Contratos: [API](../specs/032-asaas-payments/contracts/api.md) e [UI](../specs/032-asaas-payments/contracts/ui.md)
- Validação: [`quickstart.md`](../specs/032-asaas-payments/quickstart.md)
- Período de 30 dias, conta congelada e lotes de tokens:
  [`specs/033-plan-prices-token-expiry/spec.md`](../specs/033-plan-prices-token-expiry/spec.md)
  ([`research.md`](../specs/033-plan-prices-token-expiry/research.md),
  [`contracts/api.md`](../specs/033-plan-prices-token-expiry/contracts/api.md))
- Planos e histórico de compras: [PLANS.md](PLANS.md)
- Emails: [EMAILS.md](EMAILS.md)
