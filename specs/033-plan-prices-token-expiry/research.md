# Research: Novos preços, consultoria no Max e tokens de IA com validade

**Feature**: 033-plan-prices-token-expiry | **Date**: 2026-12-09

---

## R1. Preços e o item "Consultoria personalizada" no catálogo

**Decision**: mudar só os valores de `MonthlyPrice` no catálogo `Plans` (`appsettings.json`): Pro 199,
Business 399 e Business + BI 990. Criar o campo booleano `Consulting` em `PlanDefinition`, `true` só no
Max, exposto como `consulting` em `PlanInfo` (`GET plans`).
- O texto do item e da dica fica no frontend (`planFormat.ts`), como os rótulos dos outros recursos.
- `Consulting` **não** é um `PlanFeature`: não entra em `IAgentPlanPolicy.Has`, em `MinimumPlanFor` nem
  em `RemovedFeatures` e `lostFeatures` (FR-004).
- `CreateDefault()` recebe os mesmos valores.

**Rationale**: o catálogo já é configurável. O item é informativo e não precisa de regra de negócio,
só de um sinal por plano para a tela.

**Alternatives considered**:
- Lista de "destaques" livres por plano na configuração: mais flexível, mas não há outro caso hoje.
- Texto fixo no frontend comparando `key === 'max'`: acopla a tela a uma chave e quebra se o
  catálogo mudar.

## R2. Período do plano de 30 dias (substitui o mês do calendário)

**Decision**: `avabot_agents.plan_renews_at` passa a ser o **fim da cobertura paga**: o instante em que
o período vence, à 00:00 (horário de Brasília) do dia seguinte ao vencimento. A tela mostra como
"Vence em" a data anterior a esse instante.
- **Início do período**: a data da confirmação do pagamento (horário de Brasília). Se o pagamento for
  antecipado ou em dia (confirmado antes de `plan_renews_at`), o início é a data de vencimento do
  período atual, e o lote novo do plano só libera em `plan_renews_at` (sem sobreposição de lotes).
- **Vencimento** = início + 30 dias. O plano vale até o fim do dia do vencimento: `plan_renews_at` =
  00:00 de Brasília do dia seguinte. Exemplos:
  - 09/12 → vence 08/01;
  - renovação em dia → vence 07/02;
  - pagamento atrasado em 12/01 → vence 11/02.
- **Anual**: um pagamento cobre 12 períodos seguidos: vencimento = início + 360 dias; os subperíodos vencem a cada 30 dias.
- **Upgrade e troca de mensal para anual**: o início é a data da confirmação, mesmo antes do fim do
  período anterior (a assinatura nova substitui a anterior, como na feature 032).
- Uma função pura `PlanPeriod.Compute(confirmedAtUtc, currentPaidUntilUtc, cycle, isReplacement)`
  devolve `(StartUtc, EndUtc, SubPeriods[])` e concentra a regra para os testes.

**Rationale**: o pedido é "vale 30 dias a partir do pagamento", com o exemplo 09/12 → 08/01 e o
pagamento atrasado em 12/01 → 30 dias a partir de 12/01. Contar em dias de Brasília evita
vencimento no meio do dia e combina com a data de vencimento das cobranças do Asaas, que não tem
hora.

**Alternatives considered**:
- 720 horas a partir do instante da confirmação: venceria no meio do dia, com horário diferente a
  cada período e fora do vencimento do Asaas.
- Uma coluna nova `plan_paid_until`: duplicaria `plan_renews_at`, que já representa a próxima
  renovação.

## R3. Assinatura no Asaas com períodos de 30 dias

**Decision**: manter a **assinatura do Asaas** (ciclo `MONTHLY` no mensal e `YEARLY` no anual), mas
reposicionar a próxima cobrança a cada pagamento confirmado.
- A cada confirmação, `UpdateSubscriptionAsync(id, { nextDueDate = vencimento do período novo,
  updatePendingPayments = true })`. Isso vale também para a primeira assinatura e para a troca agendada
  na renovação.
- O vencimento da próxima cobrança é o **último dia do período** (08/01 no exemplo), e não o dia
  seguinte. Assim o pagamento "até 08/01" mantém a conta ativa (FR-017a) e cria o período seguinte
  colado ao anterior (R2).
- Quando a cobrança vence sem pagamento, o Asaas a mantém em aberto (`OVERDUE`). Pagar depois
  (12/01) confirma essa cobrança, abre o período de 12/01 e reposiciona a próxima para 11/02.
- Falha ao reposicionar não desfaz a confirmação: é logada (sem dados sensíveis), e a conciliação
  (`PaymentReconciliationService`, a cada 10 min) refaz o ajuste para assinaturas cujo `nextDueDate`
  no Asaas difere do esperado.
- O ciclo `MONTHLY` do Asaas daria 08/01 → 08/02 (31 dias) se nada fosse feito. O reposicionamento
  depois de cada pagamento corrige para 07/02 (30 dias). O quickstart valida esse comportamento no
  Sandbox, incluindo a cobrança que o Asaas já tenha gerado antecipadamente
  (`updatePendingPayments`).

**Rationale**: reaproveita a feature 032 inteira:
- cartão salvo no Asaas, cobrança automática, troca de cartão;
- avisos de webhook `PAYMENT_*` com `subscription`;
- `ResolveSubscriptionPurchaseAsync`, histórico e emails.

O Asaas não tem ciclo de 30 dias, mas aceita mudar `nextDueDate` com `updatePendingPayments`.

**Alternatives considered**:
- **Cobranças avulsas geradas pelo AvaBot a cada período**: controle total do calendário, mas exige
  guardar o token do cartão (`creditCardToken`) para cobrar sozinho. A feature 032 evitou guardar
  qualquer coisa do cartão. Também exigiria um agendador de cobranças e refazer a troca de cartão.
- **Ciclo `MONTHLY` sem ajuste**: o vencimento iria para o mesmo dia do mês seguinte (28 a 31 dias) e
  não acompanharia o pagamento atrasado. Viola FR-016 e FR-017a.

## R4. Conta congelada

**Decision**: o congelamento é **derivado**, sem coluna nova. Um agente está congelado quando:
- está num plano pago (`plan_key` ≠ `free`);
- `plan_renews_at` ≤ agora;
- a assinatura **não** está cancelada (situação `Active` ou `Overdue`, ou sem assinatura com plano
  pago).

O cálculo fica num só lugar, `IAgentPlanPolicy.IsFrozen(agent, nowUtc)`, e todos os canais o
consultam junto com a checagem de suspensão (`agent.Status == 0`) que já existe:
- `SessionController` (início e retomada de sessão do site e do widget);
- `ChatWebSocketHandler` (chat público e chat do painel; no painel, o aviso de conta congelada no lugar
  da resposta);
- `TelegramService` e `TelegramController`;
- `WhatsappService`;
- MCP: o handler do token do agente recusa com "O plano do agente venceu em {data}. O dono precisa
  pagar para reativar.".

**Comportamento**:
- O visitante recebe a mensagem de indisponível de hoje. O painel continua acessível e mostra o
  aviso.
- **Sai do congelamento**: com o pagamento confirmado (período novo, R2) ou com cancelamento ou troca
  para o Gratuito.
- **Cancelar congelado**: o agente vai **na hora** para o Gratuito. A cobertura já acabou, então
  `ProcessCanceledEndingAsync` aplica o Gratuito imediatamente.
- **Sai da feature 032**: a tolerância `Payments:OverdueGraceDays` e a queda automática para o
  Gratuito por atraso (`ProcessOverdueAsync`) são removidas, junto com o email `plan-expired` com
  motivo "atraso".
- **Avisos por email**: `payment-overdue` (reescrito como "agente congelado") é enviado ao congelar.
  Um lembrete sai depois de `Payments:OverdueSecondNoticeDays` (padrão 3).

**Rationale**: derivar da data dispensa job para congelar e reage na hora (SC-004 vale também
aqui). Reusar o ponto da suspensão cobre todos os canais com pouca mudança.

**Alternatives considered**:
- Coluna `frozen_at` atualizada por job: atraso de até um ciclo do job e mais um estado para manter
  coerente.
- Suspender o agente (`status = 0`): misturaria uma ação do dono com uma situação de cobrança, e a
  reativação manual reabriria um agente não pago.

## R5. Lotes de tokens

**Decision**: tabela nova `avabot_agent_token_lots`. Um lote por compra de pacote e um por período de
30 dias do plano.
- O lote tem `starts_at` e `expires_at`. Os 12 lotes de um plano anual são criados de uma vez no
  pagamento, cada um com o seu período, e ficam "a liberar" até o `starts_at`. Não é preciso job para
  creditar.
- O saldo disponível é a soma de `tokens_granted − tokens_used` dos lotes com `starts_at ≤ agora <
  expires_at`, sem `revoked_at`.
- Expirado, esgotado e a liberar são **derivados** na leitura. Só a revogação é gravada
  (`revoked_at`, `revoke_reason`: 1 estorno do pacote, 2 substituído por upgrade, 3 estorno do plano).
- **Compra de pacote**: na confirmação, cria um lote com `starts_at` = confirmação e `expires_at` =
  confirmação + 720 h (FR-015).
- **Pagamento do plano**: na confirmação (R2), cria os lotes dos subperíodos, com `tokens_granted` =
  `MonthlyTokens` do plano gravado no período (inclusive plano retirado). Plano sem tokens não cria
  lote.
- **Upgrade e troca para anual**: revoga (motivo 2) o restante dos lotes do plano ainda válidos ou a
  liberar antes de criar os novos (FR-022).
- **Downgrade agendado e cancelamento**: os lotes já criados ficam, porque foram pagos.
- **Estorno**: do pacote, revoga o lote (motivo 1, FR-023); do plano, revoga os lotes do plano
  ainda válidos ou a liberar (motivo 3).
- Índice `ix_agent_token_lots_agent_expires` em `(agent_id, expires_at)`.

**Rationale**: o lote com data é o que o pedido descreve ("cada compra… data de expiração"), dá a
tabela da tela sem cálculo e torna a ordem de consumo uma simples ordenação.

**Alternatives considered**:
- **Só um saldo por origem com uma data**: não representa duas compras com validades diferentes.
- **Job que cria o lote no início de cada subperíodo do anual**: mais uma parte móvel. Os lotes
  futuros dão o mesmo resultado e já mostram o "próximo crédito".

## R6. Consumo pela expiração mais próxima

**Decision**: `TokenQuotaService.DebitAsync(agentId, tokens)` numa transação:
1. `SELECT … FROM avabot_agent_token_lots WHERE agent_id = @a AND revoked_at IS NULL AND starts_at <=
   now AND expires_at > now AND tokens_used < tokens_granted ORDER BY expires_at, source, lot_id FOR
   UPDATE` (o plano, `source = 1`, vem antes da compra na mesma data; FR-019).
2. Debita em memória, lote a lote, até cobrir os tokens.
3. Grava com `UPDATE` por lote.
4. Se faltar saldo, o restante é **perdoado** (FR-020): é logado como aviso, sem saldo negativo.

Detalhes:
- `FOR UPDATE` serializa débitos simultâneos do mesmo agente, inclusive entre réplicas.
- `EnsureAvailableAsync` passa a ser `SUM(restante) > 0` nos lotes válidos. Sem saldo, o fluxo de hoje
  continua: `TokenQuotaExceededException`, contador de bloqueios e mensagem de indisponível.
- O débito continua sem derrubar a resposta: uma falha é logada e o uso continua em `avabot_ai_usage`.

**Rationale**: o Postgres não permite `FOR UPDATE` com funções de janela, então o rateio entre lotes
em um único `UPDATE` não trava as linhas. Os lotes ativos de um agente são poucos (dezenas), e a
transação é curta.

**Alternatives considered**:
- **`UPDATE` com CTE e soma acumulada, sem trava**: dois débitos simultâneos poderiam passar do saldo
  do mesmo lote.
- **Advisory lock por agente**: equivale ao `FOR UPDATE`, mas é menos explícito.

## R7. O que sai do modelo atual de saldo

**Decision**:
- **Saldo avulso**: a coluna `avabot_agents.extra_token_balance` é removida, junto com os métodos
  `AddExtraAsync`, `DebitExtraAsync` e `GetAgentQuotaStateAsync`.
- **Tabela `avabot_agent_token_balances`**: fica só como **estatística do mês do calendário**, com o
  consumo do mês (`used_tokens`) e as mensagens bloqueadas (`blocked_messages`), exibidos no Dashboard.
  - `quota_tokens` deixa de ser usado e é gravado como 0.
  - `SetQuotaAsync` é removido, e `PlanChangeApplier` não mexe mais na cota.
- **Transição**: nenhuma (spec FR-006). A migração não converte saldos antigos. Em homologação, o
  ajuste é manual, se for preciso.

**Rationale**: sem clientes em produção, o mais simples é trocar o modelo de saldo de uma vez, sem
manter os dois. As estatísticas do mês continuam úteis e já existem.

**Alternatives considered**:
- **Converter `extra_token_balance` em lote**: descartado pelo usuário (sem transição).
- **Remover a tabela de saldo do mês**: perderia o contador de mensagens bloqueadas, que o painel
  mostra.

## R8. API do saldo e dos lotes

**Decision**:
- `GET agents/{id}/token-quota` muda de forma: saldo disponível, do plano, comprado, próxima expiração,
  próximo crédito do plano, `frozen`, `status` e as estatísticas do mês.
- Rota nova `GET agents/{id}/token-lots?page&pageSize` (membros) para a tabela. Os lotes a liberar não
  entram na tabela; o próximo aparece como "Próximo crédito do plano" no resumo.
- Sem rota de escrita nova: a compra continua em `POST agents/{id}/token-packs` (feature 032).
- `GET agents/{id}/plan` ganha `frozen` e `expiresOn`.

Contratos em `contracts/api.md`.

**Rationale**: a compra e o checkout já existem. Só a leitura muda.

## R9. Frontend

**Decision**:
- **Página `/admin/tokens` ("Tokens de IA")**: item no menu do agente logo abaixo de "Modelos de IA".
  - Componentes novos `TokenBalanceSummary` (resumo) e `TokenLotsTable` (tabela paginada, com cartões
    no celular, no padrão do `PurchaseHistoryTable`).
  - Reaproveita o `TokenPacksCard`: compra só para o dono, pelo checkout `/admin/plan/checkout?tipo=tokens`
    da feature 032.
- **"Modelos de IA"**: sai o `QuotaCard` com os tokens avulsos e o `TokenPacksCard`. Entra um link
  "Ver saldo e comprar tokens" quando o modo é AvaBot.
- **Dashboard**: mostra o saldo disponível e leva a `/admin/tokens`.
- **Dica acessível**: componente `ui/InfoTooltip.tsx` (botão com `aria-describedby`, abre no hover, no
  foco e no toque, fecha com Esc). Usado no item "Consultoria personalizada" em `PlanCard` e no resumo
  do checkout.
- **Aviso de conta congelada** (`FrozenPlanBanner`): no layout do admin para o agente selecionado, com
  "Pagar agora" (só o dono), que leva ao checkout da cobrança pendente (`compra=<id>`).
- O `ux-designer` especifica a página nova, a tabela, a dica e o aviso antes da implementação.

**Rationale**: segue a regra de colaboração da constitution e reusa os componentes da feature 032.

## R10. Emails

**Decision**:
- `payment-overdue` passa a dizer que o agente está congelado desde o vencimento e volta no pagamento.
  As variáveis `graceEndsAt` e a linha do prazo saem.
- `plan-expired` fica só para o fim de um plano cancelado.
- `plan-changed`, `tokens-purchased` e `payment-pending` passam a citar o vencimento (`expiresOn`) do
  período e a validade dos tokens: "válidos até {data}".
- Nenhum email novo. O aviso de expiração de tokens fica fora do escopo (spec, Assumptions).

## R11. Configuração (devops-engineer)

**Decision**:
- `appsettings.json`:
  - preços novos e `"Consulting": true` só no Max, na seção `Plans`;
  - `Payments:OverdueGraceDays` sai.
- Novas chaves em `Payments`:
  - `PurchasedTokenValidityHours` (padrão 720);
  - `PlanPeriodDays` (padrão 30);
  - `AnnualPeriods` (padrão 12).
- `PaymentsSettings` é validado na subida: valores maiores que zero.

**Rationale**: os números da regra ficam ajustáveis sem deploy de código, como o resto do catálogo.
