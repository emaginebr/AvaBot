# Research: Pacote mínimo, upgrade proporcional e downgrade no fim do período

**Feature**: 035-plan-change-proration | **Date**: 2026-12-09

## R1. Pacotes de tokens

**Decision**: o catálogo `Plans:TokenPacks` passa a `[2000000, 5000000, 10000000]`. A mudança vale para o
padrão em `PlansSettings` e para `appsettings.json`; o `devops-engineer` revisa os `appsettings.*.json`
de ambiente. O pacote de 1 milhão é recusado pela validação atual ("pacote fora do catálogo"), agora com
a mensagem da spec. `TokenPricing.IsAvailable` e `MinimumChargeBrl` (R$ 5,00) continuam como segunda
proteção.

**Rationale**: US$ 0,90 por milhão convertido fica abaixo de R$ 5,00 em 1 milhão. Com 2 milhões, o
valor passa do mínimo.

## R2. Crédito do upgrade (dias restantes)

**Decision**: crédito = `valorPago × diasRestantes ÷ diasDoPeriodo`, truncado no centavo.
- **valorPago**: o `Amount` da compra que pagou o período em vigor: upgrade, primeira assinatura,
  renovação ou troca de ciclo, aplicada e paga. Encontrada pelo lote do plano em vigor
  (`avabot_agent_token_lots`, origem plano), que referencia a compra (feature 033).
- **Período**: no mensal, 30 dias; no anual, 360. O início vem do primeiro lote daquela compra, e o fim
  é `agents.plan_renews_at`.
- **diasRestantes**: dias inteiros, em datas de Brasília (BRT), sem contagem parcial. O dia do início e
  o dia da troca contam como usados por inteiro, mesmo com poucos minutos de uso:
  - `usados = hoje − início + 1`;
  - `diasRestantes = diasDoPeriodo − usados`, limitado ao último dia coberto e ao intervalo
    `[0, diasDoPeriodo − 1]`, então o máximo é 29 de 30 no mensal e 359 de 360 no anual;
  - período que ainda não começou (início depois de hoje): `diasRestantes = diasDoPeriodo`, porque a
    compra futura entra inteira;
  - período já vencido: 0.

  Ex.: Pro de R$ 199,00 no 10º dia do período (10 de 30 usados) → 20 restantes, crédito de R$ 132,66;
  troca no mesmo dia da contratação → 29 restantes, crédito de R$ 192,36.
- **Crédito zero**: sem compra paga em vigor (Gratuito, congelado ou agente antigo sem assinatura).
- **Total**: `max(preçoNovo − crédito, MinimumChargeBrl)`.
- **Renovação paga aguardando `apply_at`** (R5): se o agente tem uma compra paga com `apply_at`
  preenchido e `applied_at` nulo (downgrade pago antes do vencimento), o valor **integral** dela
  (`amount`) é somado ao crédito, porque o período dela ainda não começou. Crédito = proporcional do
  período em vigor + soma dessas compras; `paidAmount` e `prorationCredit` da prévia refletem a soma.
  Na confirmação do upgrade, essas compras são fechadas sem aplicar (`applied_at` = agora, sem lotes e
  sem trocar o plano), com uma nota no log indicando a compra do upgrade que as abateu.

- **Compra paga cujo período ainda não começou** (renovação do mesmo plano paga antes do vencimento: o
  lote dela fica agendado para o fim do período atual e não tem `apply_at`): o `amount` **integral** dela
  também é somado ao crédito. São as compras de plano pagas e aplicadas cujo primeiro lote do plano tem
  `starts_at` > agora. A compra do período em vigor (a do lote ativo; no anual, os 12 lotes são dela) já
  entra pelo proporcional e não é contada de novo; as compras aguardando `apply_at` não têm lote e entram
  pela regra acima. Na confirmação do upgrade, o `ReplacePlanLotsAsync` revoga (`replaced`) os lotes
  ativos **e os agendados** do plano (`expires_at` > agora), então os lotes dessa compra saem. O crédito
  futuro é registrado no log do checkout. Ex.: Business de R$ 990,00 vencendo em 09/12, renovação paga
  em 08/12 e upgrade em 08/12: crédito = 0,00 (08/12 é o 30º dia do período, usado por inteiro) +
  990,00.
- **Plano sem tokens** (Basic, sem lote): o período é o do agente. Com uma renovação paga antes do
  vencimento, o período do agente já é o novo, e o crédito é o valor integral dela; o dia restante do
  período anterior não entra.

**Limitação**: o crédito pode passar do preço do plano novo (por exemplo, com uma renovação inteira
aguardando). Nesse caso o total fica no mínimo de cobrança (R$ 5,00) e o excedente
(`crédito − (preçoNovo − mínimo)`) **se perde**: não vira saldo nem é devolvido. O checkout registra o
excedente no log (aviso). Uma renovação paga depois da criação da cobrança do upgrade não entra na
cotação; se ela ainda estiver aguardando na confirmação, é fechada do mesmo jeito e registrada no log
como não abatida.

A função pura fica em `PlanProration` (Application), com testes de borda: primeiro dia, último dia,
anual e arredondamento.

**Alternatives considered**: guardar o início do período no agente. Não é necessário, porque o lote já
guarda.

## R3. Cobrar o desconto só na primeira cobrança

**Decision**: a assinatura nova do upgrade é criada no Asaas com `value` = total com desconto, e a
primeira cobrança sai com esse valor em qualquer forma de pagamento. Na confirmação, o
`AfterSubscriptionPurchasePaidAsync` já atualiza a assinatura (`nextDueDate`, feature 033). A mesma
chamada passa a enviar `value` = preço cheio do ciclo, com `updatePendingPayments = true`. A
`AgentSubscription.Value` fica com o preço cheio. A conciliação diária (`ReconcileValueAsync`) reaplica,
também com `true`, se a chamada falhar.

**Por que `true`**: é a chamada que já reposiciona o `nextDueDate` desde a feature 033, e ela usa `true`
para mover também a cobrança já gerada. A primeira cobrança, com o desconto, já está paga nesse momento
e não é afetada (o `updatePendingPayments` só mexe nas pendentes). Se o Asaas já tiver gerado a próxima
cobrança com o valor com desconto, só o `true` a corrige para o preço cheio (FR-007); com `false`, ela
ficaria com o desconto e com o vencimento antigo.

**Rationale**: o Asaas cobra o cartão na criação da assinatura, então não dá para mudar o valor da
primeira cobrança depois. Criar já com o valor da primeira cobrança e corrigir para as próximas usa uma
chamada que o sistema já faz.

**Alternatives considered**:
- campo `discount` da assinatura: vale para todas as cobranças;
- cobrança avulsa + assinatura depois: exigiria guardar o cartão para criar a assinatura.

## R4. Registro na compra

**Decision**: `avabot_agent_purchases` ganha `list_amount numeric(12,2) null` (preço cheio) e
`proration_credit numeric(12,2) null` (crédito aplicado). `amount` continua sendo o valor cobrado. O
histórico mostra "R$ 66,34 (crédito de R$ 132,66)".

## R5. Downgrade só no fim do período e só depois de pago

**Decision**:
- **Comportamento de hoje**: o `OnRenewalPaidAsync` aplica o plano da renovação na confirmação. Se a
  renovação com downgrade for paga **antes** do vencimento (o Asaas gera a cobrança dias antes), o plano
  menor entra na hora e os benefícios somem antes do fim do período.
- **Correção**: renovação paga com `target.Order < atual.Order` (ou anual → mensal), confirmada antes de
  `plan_renews_at`:
  - fica paga e não aplicada (`applied_at` nulo);
  - ganha `apply_at` = `plan_renews_at` (coluna nova `apply_at timestamp null`).
- **Aplicação**:
  - a conciliação (`PaymentReconciliationService`) aplica as compras pagas com `apply_at ≤ now` e
    `applied_at` nulo;
  - o `AgentFreezeService` não congela o agente que tem uma dessas compras e aplica na hora, de forma
    preguiçosa, para não haver janela entre o vencimento e a próxima rodada da conciliação.
- **No momento da aplicação**:
  - `PlanChangeApplier` desliga os recursos;
  - `ReplacePlanLotsAsync` encerra o lote do plano anterior, que expira no mesmo instante;
  - entra o lote do plano novo.
- **Pagamento depois do vencimento**: a renovação é aplicada na confirmação, como hoje (a conta estava
  congelada).
- **Mesmo plano**: a renovação de mesmo plano continua como hoje, com o lote novo começando no fim do
  anterior.

**Rationale**: atende FR-009 e FR-010 sem mudar a cobrança. O idempotente `applied_at`, que já existe
na 032, evita aplicação dupla.

## R6. Prévia e wizard

**Decision**: `GET agents/{id}/plan/preview?planKey&billingCycle` (já existe) passa a devolver:
- `changeKind`: `upgrade`, `downgrade`, `to_annual`, `to_monthly`, `cancel` ou `current`;
- `chargeNow`;
- `listAmount`, `prorationCredit`, `prorationDays` e `prorationPeriodDays`;
- `totalAmount`, `minimumApplied` e `effectiveAt`;
- `nextChargeAmount` e `nextChargeDate`;
- os campos atuais: `lostFeatures`, `isDowngrade` etc.

A criação da assinatura (`POST agents/{id}/subscription`) recalcula o crédito no servidor. Não confia no
valor da prévia. O wizard (`CheckoutPage`, `OrderSummary`, `CheckoutPlanStep`) usa a prévia para o selo,
os textos da US4 e o resumo. O downgrade sai do caminho de pagamento e confirma por
`PUT agents/{id}/plan` (agendamento atual).

**Rationale**: um só cálculo no servidor, mostrado igual na tela.

## R7. Upgrade com downgrade agendado

**Decision**: o upgrade limpa `ScheduledPlanKey`/`ScheduledBillingCycle` da assinatura anterior, que já
é substituída na confirmação. O crédito é calculado sobre o plano em vigor.
