# Planos dos agentes

> Catálogo de planos, o que cada plano libera, período de 30 dias e conta congelada, troca de plano,
> tokens com validade (lotes do plano e comprados), histórico de compras com os emails de aviso, imagem
> do agente (imagem própria ou pronta), cobrança por assinatura e preço dos tokens, e como ajustar o
> catálogo na configuração (features 028, 030, 031, 032 e 033).

**Created:** 2026-12-07
**Last Updated:** 2026-12-09

---

## Visão geral

Cada agente tem um **plano**. O plano define o que o agente pode fazer:
- personalizar o nome e a imagem (uma personagem pronta, como Ava ou Bia, ou um arquivo próprio);
- receber tokens dos modelos da AvaBot a cada período de 30 dias;
- usar as integrações (Telegram, WhatsApp, Power BI e MCP).

O plano é **por agente**, não por conta. Uma conta pode ter agentes em planos diferentes, e não há
limite de agentes no Gratuito.

> **Cobrança ativa desde a feature 032.** Os planos pagos são cobrados por **assinatura recorrente**
> (mensal ou anual) pelo Asaas, com PIX, boleto ou cartão de crédito, e o plano só muda depois do
> primeiro pagamento confirmado. Os pacotes de tokens têm preço em reais e só são creditados
> na confirmação. Formas de pagamento, assinatura, avisos e configuração em
> [PAYMENTS.md](PAYMENTS.md).

> **Feature 033.** Preços novos (Pro R$ 199, Business R$ 399, Business + BI R$ 990), o item
> "Consultoria personalizada" no Max, o plano pago em **períodos de 30 dias** a partir da confirmação
> do pagamento, a **conta congelada** no lugar da queda para o Gratuito, e os **tokens em lotes com
> validade** (o saldo avulso sem validade deixou de existir), com a página **"Tokens de IA"**. Não há
> migração de saldos nem regra de transição: ainda não havia clientes em produção.

---

## Catálogo e preços

| Plano | Chave | Mensal | Anual (por mês) | Anual (total) | Tokens da AvaBot a cada 30 dias |
|---|---|---|---|---|---|
| Gratuito | `free` | R$ 0 | R$ 0 | R$ 0 | 0 |
| Basic | `basic` | R$ 120 | R$ 96 | R$ 1.152 | 0 |
| Pro | `pro` | R$ 199 | R$ 159,20 | R$ 1.910,40 | 1.000.000 |
| Business | `business` | R$ 399 | R$ 319,20 | R$ 3.830,40 | 3.000.000 |
| Business + BI | `business_bi` | R$ 990 | R$ 792 | R$ 9.504 | 5.000.000 |
| Max | `max` | R$ 2.500 | R$ 2.000 | R$ 24.000 | 10.000.000 |

- **Preços da feature 033**: Pro (antes R$ 490), Business (antes R$ 990) e Business + BI (antes
  R$ 1.990) ficaram mais baratos. Gratuito, Basic e Max não mudaram. Os preços vêm de `GET plans`, sem
  valor fixo no frontend.
- **Desconto anual**: 20% em todos os planos pagos. Preço anual por mês = `MonthlyPrice × (1 −
  AnnualDiscountPercent / 100)`, arredondado a 2 casas; total do ano = 12 × esse valor.
- **Business + BI**: é o Business com a integração Power BI.
- **Tokens**: na tela, a cota aparece como "tokens a cada 30 dias" (o campo `MonthlyTokens` manteve o
  nome). Cada período pago credita um lote com essa quantidade (veja [Tokens](#tokens)).
- **Vencimento**: o plano pago vale por períodos de 30 dias a partir da confirmação do pagamento.
  Sem pagamento até o vencimento, a conta fica congelada (veja
  [Período do plano e conta congelada](#período-do-plano-e-conta-congelada)).

### O que cada plano inclui

| Recurso | Gratuito | Basic | Pro | Business | Business + BI | Max |
|---|---|---|---|---|---|---|
| Nome e imagem (pronta ou própria) | — ("Ava" e imagem padrão) | ✓ | ✓ | ✓ | ✓ | ✓ |
| Tokens da AvaBot a cada 30 dias | — | — | 1 milhão | 3 milhões | 5 milhões | 10 milhões |
| Telegram | — | — | ✓ | ✓ | ✓ | ✓ |
| WhatsApp | — | — | — | ✓ | ✓ | ✓ |
| MCP | — | — | — | ✓ | ✓ | ✓ |
| Power BI | — | — | — | — | ✓ | ✓ |
| Consultoria personalizada | — | — | — | — | — | ✓ |
| Modelos próprios (chave do usuário) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Compra de tokens (válidos por 30 dias) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |

Não dependem do plano: a descrição do agente, o prompt de sistema, a base de conhecimento, a coleta
de dados do visitante, os membros e convites, e o chat do site, do widget e do dashboard.

### Consultoria personalizada (só no Max)

- Feature 033. O cartão do Max mostra o item **"Consultoria personalizada"** com um ícone de ajuda
  (`InfoTooltip`). Onde falta espaço (resumo compacto do checkout), o rótulo é **"Personalizável"**, com
  a mesma dica.
- A dica diz: "Um consultor da AvaBot acompanha a sua conta e adapta o agente às necessidades do seu
  negócio: configuração, base de conhecimento, integrações e ajustes ao longo do uso."
- A dica abre no mouse, no foco do teclado e no toque, fecha com Esc, ao tirar o foco ou ao tocar fora,
  e é anunciada por leitores de tela (`aria-describedby`).
- O item é **informativo**: vem do campo `Consulting` do catálogo (`consulting` em `GET plans`), não é
  um `PlanFeature`, não libera nem bloqueia nada e não entra em `lostFeatures` nem em
  `plan_feature_unavailable`. A contratação e o agendamento com o consultor acontecem fora do sistema.

### Plano mínimo de cada recurso

O plano mínimo é o primeiro plano **ativo**, na ordem de exibição (`Order`), que inclui o recurso.
Com o catálogo inicial:

| Recurso (`PlanFeature`) | Plano mínimo |
|---|---|
| `CustomBranding` (nome e imagem, pronta ou própria) | Basic |
| `Telegram` | Pro |
| `Whatsapp` | Business |
| `Mcp` | Business |
| `PowerBI` | Business + BI |

---

## Escolha do plano no cadastro

Ao criar um agente (`/admin/agents/new`), o primeiro cartão é **Plano**:
- alternância "Mensal" / "Anual (20% de desconto)";
- um cartão por plano ativo, com preço, tokens do mês e o que inclui;
- nenhum plano pré-selecionado. Salvar sem escolher mostra "Escolha um plano.".

Desde a feature 032, **o agente sempre nasce no Gratuito**. Com um plano pago escolhido, a resposta
traz `requiresPayment = { requiresPayment: true, planKey, billingCycle }` (nulo no Gratuito), e o
painel segue para a página de plano com o diálogo de assinatura do plano
escolhido aberto. O plano pago vale só depois do primeiro pagamento confirmado.

No **Gratuito**, o campo Nome fica desabilitado com "Ava" e a imagem não pode ser trocada: nem por
uma imagem pronta, nem por um arquivo próprio. O nome enviado é ignorado e o agente nasce "Ava". O endereço público continua único (`ava`, `ava-2`...).

Quando a assinatura é confirmada, um plano com tokens credita o lote do primeiro período de 30 dias,
com a cota do plano e o mesmo vencimento do plano.

Pela API, `POST /agents` exige `planKey` (plano ativo) e `billingCycle` (`monthly` ou `annual`); um
plano pago vira Gratuito com `requiresPayment`.
Pelo MCP, `criar_agente` exige `plano` e aceita `ciclo` (`mensal` ou `anual`, padrão `mensal`).

---

## Regras por recurso

As regras valem igualmente no painel, na API, no MCP e nos webhooks. Um único serviço
(`IAgentPlanPolicy`) decide, e a mensagem de recusa é sempre a mesma:

> O plano {atual} não inclui {recurso}. Disponível a partir do plano {mínimo}.

Exceção: no Gratuito, alterar nome ou imagem (enviar arquivo ou escolher imagem pronta) responde "O plano Gratuito não permite alterar o nome
nem a imagem do agente.".

### Painel

- Nas páginas de **Telegram**, **WhatsApp**, **Power BI** e **Chaves MCP**, um recurso fora do plano
  aparece bloqueado (`PlanLock`): cadeado, a mensagem acima e o botão "Trocar plano", que leva a
  `/admin/plan`. Para membros que não são o dono, o botão some e aparece "Peça ao dono do agente para
  trocar o plano.".
- No menu, os itens fora do plano ganham um pequeno cadeado, mas continuam clicáveis.
- A página **Chaves MCP** separa "Agentes que o MCP pode operar" e "Fora do plano".

### API

Um recurso fora do plano responde **403** no envelope `Result`, com o código
`plan_feature_unavailable`:

```json
{
  "sucesso": false,
  "mensagem": "O plano Basic não inclui o Telegram. Disponível a partir do plano Pro.",
  "erros": [ "plan_feature_unavailable" ],
  "dados": { "feature": "telegram", "currentPlan": "basic", "requiredPlan": "pro" }
}
```

| Rotas | Recurso exigido |
|---|---|
| `PUT agents/{id}` alterando o nome, no Gratuito | `customBranding` |
| `PUT agents/{id}/image` | `customBranding` |
| `PUT agents/{id}/image/preset` | `customBranding` |
| `PUT agents/{id}` alterando `telegramBotName` ou `telegramBotToken` | `telegram` |
| `telegram/*` de configuração (`setup`, `webhook`, `regenerate-secret`) | `telegram` |
| `whatsapp/*` de configuração e `whatsapp-access/*` | `whatsapp` |
| `powerbi/*` de configuração | `powerBI` |

### MCP

- Toda ferramenta que recebe um agente exige um plano com MCP. Sem ele, a ferramenta responde com a
  mensagem padrão.
- Ficam fora dessa regra: `quem_sou_eu`, `listar_agentes` e `criar_agente`.
- `listar_agentes` mostra todos os agentes da conta, com o plano (`key`, `nome`) e se o MCP pode
  operá-lo (`mcp`).
- `criar_agente` cria o agente mesmo num plano sem MCP, e avisa: "Agente criado no plano {nome}, que
  não inclui o MCP: gerencie pelo painel."
- As ferramentas de Telegram, WhatsApp e Power BI exigem também o recurso correspondente.
- Nenhuma ferramenta troca o plano nem compra tokens: são ações do dono no painel.
- Com a conta congelada, as ferramentas do token do agente respondem "O plano do agente venceu em
  {dd/MM/yyyy}. O dono precisa pagar para reativar." (veja [Conta congelada](#conta-congelada)).
- Uma chave MCP de um usuário com agentes em planos diferentes opera só os agentes cujo plano inclui
  o MCP.

### Webhooks e chat

Com o plano sem o recurso, a configuração fica guardada, mas o recurso para de funcionar:
- **Telegram**: o webhook responde 200 ao Telegram e não processa a mensagem; o bot não responde.
- **WhatsApp**: o webhook responde 200 e ignora a mensagem.
- **Power BI**: o chat não oferece as ferramentas de Power BI. Uma conversa em andamento segue sem
  elas a partir da próxima mensagem.

---

## Período do plano e conta congelada

Feature 033. Não há mais virada mensal pelo calendário nem pelo dia do mês. O plano pago e os tokens
do plano seguem **períodos de 30 dias** contados em dias de Brasília. A regra fica na função pura
`PlanPeriod.Compute` (`backend/AvaBot.Application/Services/Plans/PlanPeriod.cs`).

### Como o período conta

- **Início**: a data da confirmação do pagamento, em Brasília.
- **Vencimento** = início + 30 dias (`Payments:PlanPeriodDays`). O plano vale **até o fim do dia do
  vencimento**, qualquer que seja o tamanho do mês.
- `avabot_agents.plan_renews_at` passou a ser o **fim da cobertura paga**: 00:00 de Brasília do dia
  seguinte ao vencimento, em UTC. A tela mostra "Vence em" com a data anterior a esse instante
  (`expiresOn`).
- **Renovação em dia** (paga até o vencimento): o período seguinte começa **no dia do vencimento**,
  sem perder dias. O lote novo do plano só libera quando o anterior expira.
- **Pagamento atrasado**: o período novo começa na data da confirmação.
- **Upgrade e troca de mensal para anual**: o período começa sempre na confirmação, mesmo antes do fim
  do período anterior.

| Situação | Início | Vencimento |
|---|---|---|
| Plano contratado e pago em 09/12/2026 | 09/12 | 08/01/2027 |
| Renovação paga até 08/01 | 08/01 | 07/02 |
| Sem pagamento até 08/01, pago em 12/01 | 12/01 | 11/02 |

### Plano anual

- Um pagamento cobre **12 períodos de 30 dias** (360 dias, `Payments:AnnualPeriods`), com o desconto
  anual de 20%.
- Os 12 lotes do plano são criados de uma vez na confirmação. Cada um libera quando o anterior expira
  e vence com o próprio período, sem nova cobrança. O próximo aparece como "Próximo crédito do plano".
- A próxima cobrança anual vence no fim do 12º período.

### Próxima cobrança no Asaas

A cada pagamento confirmado, a API reposiciona a próxima cobrança da assinatura para o vencimento do
período novo (`nextDueDate`, com `updatePendingPayments: true`). Pagar até essa data mantém o plano sem
interrupção, e um pagamento atrasado desloca as cobranças seguintes. Detalhes em
[PAYMENTS.md](PAYMENTS.md#período-de-30-dias-e-próxima-cobrança).

### Conta congelada

Um plano pago vencido sem pagamento **congela** o agente. O congelamento é **derivado**, sem coluna
nova (`IAgentPlanPolicy.IsFrozen`, consultado pelo `AgentFreezeService`): o agente está congelado
quando está num plano pago, `plan_renews_at` já passou e a assinatura não está cancelada.

- O agente **para em todos os canais**: site, widget, chat do painel, Telegram, WhatsApp e MCP.
  - Visitante do site e do widget: a mesma resposta do agente suspenso.
  - Chat do painel: "O plano deste agente venceu em {dd/MM/yyyy}. Pague para reativar." (código
    `plan_expired`).
  - Telegram e WhatsApp: o webhook responde 200 sem processar.
  - MCP: "O plano do agente venceu em {dd/MM/yyyy}. O dono precisa pagar para reativar."
- O **painel continua acessível**. No topo das páginas do agente aparece o aviso (`FrozenPlanBanner`):
  "O plano {plano} venceu em {data}. O agente está pausado e não responde em nenhum canal. Pague para
  reativar: configuração, base de conhecimento e tokens comprados continuam guardados."
  - O dono vê o botão **"Pagar agora"**, que abre o checkout da cobrança em aberto
    (`pendingPurchaseId`) ou, sem ela, a página de plano.
  - Os outros membros veem "Peça ao dono do agente para pagar o plano."
- Configuração, base de conhecimento, integrações e tokens comprados ficam guardados. Os lotes
  comprados continuam vencendo nas próprias datas, e nenhum lote novo do plano entra.
- **Pagamento confirmado**: o agente volta na hora, com um período novo de 30 dias a partir da
  confirmação e um lote novo do plano.
- **Cancelar a assinatura (ou trocar para o Gratuito) com a conta congelada** leva o agente **na hora**
  ao Gratuito, porque a cobertura já acabou. O agente sai do congelamento e funciona como Gratuito.
- O congelamento **substitui** a tolerância de 7 dias e a queda automática para o Gratuito da feature
  032 (`Payments:OverdueGraceDays` foi removida).

```mermaid
stateDiagram-v2
    [*] --> Ativo: pagamento confirmado (período de 30 dias e lote do plano)
    Ativo --> Ativo: renovação paga até o vencimento (período colado e lote novo)
    Ativo --> Congelado: vencimento sem pagamento
    Congelado --> Ativo: pagamento confirmado (período a partir da confirmação)
    Ativo --> Gratuito: assinatura cancelada e cobertura encerrada
    Congelado --> Gratuito: cancelamento ou troca para o Gratuito (na hora)
```

---

## Troca de plano

A troca fica na página **Plano** (`/admin/plan`, no menu quando há um agente selecionado). A página
mostra o plano atual, o ciclo, o vencimento ("Vence em {data}", com a nota "A próxima cobrança vence
em {data}. Pagando até essa data, o plano continua sem interrupção.") e o cartão **"Histórico de compras"** do agente
(trocas de plano e tokens avulsos, com valor; veja [Histórico de compras](#histórico-de-compras)). Desde
a feature 031, esse cartão substitui o antigo cartão "Histórico" (Data, De, Para, Ciclo, Por).

- **Só o dono** troca o plano. Os membros veem o plano atual e a nota "Só o dono do agente pode
  trocar o plano."; pela API, recebem 403 "Só o dono do agente pode fazer isso.".
- **Subir de plano** (ou trocar de mensal para anual) cria uma **assinatura nova**, com o valor cheio
  do novo período e sem proporcional. O plano muda só no **primeiro pagamento confirmado**; no cartão
  aprovado, na hora. Nesse momento, os recursos são liberados, a assinatura anterior é substituída, o
  lote do plano anterior é encerrado (situação "Substituído") e começa um período novo de 30 dias, com
  um lote da cota cheia do plano novo. Os tokens comprados não mudam. Pela API, `PUT agents/{id}/plan` responde **402** com o
  código `payment_required` e `dados = { requiresPayment: true, planKey, billingCycle }`, e o painel
  usa `POST agents/{id}/subscription`. Uma assinatura já pendente responde **409**
  `subscription_pending` com `{ pendingPurchaseId, lostFeatures }`.
- **Descer para outro plano pago** (ou trocar de anual para mensal) é **agendado para a renovação**:
  o plano atual continua até o fim do período já pago, e a renovação seguinte cobra o valor do plano
  menor ("Muda para Pro na renovação de 08/01/2027"). A resposta traz
  `scheduled = { planKey, planName, billingCycle, effectiveAt }`. Escolher de novo o plano atual
  desfaz o agendamento.
- **Trocar para o Gratuito** cancela a assinatura: nada é cobrado de novo, e o plano pago vale até o
  fim do período já pago. Sem assinatura, ou com a conta congelada, a troca para o Gratuito vale na
  hora.
- No downgrade agendado, no cancelamento e na troca para o Gratuito, o lote do plano em vigor continua
  até a própria expiração. Não entra lote novo do plano sem período pago.
- As travas do painel mudam assim que a troca é aplicada. Ciclo de vida da assinatura, atraso e
  agentes antigos sem assinatura em [PAYMENTS.md](PAYMENTS.md#assinatura-dos-planos).
- **Descer de plano** exige **confirmação**. Antes de trocar, o painel consulta o que será
  desligado (`GET agents/{id}/plan/preview`) e mostra, por exemplo: "Serão desligados: Telegram,
  Power BI, MCP. As configurações ficam guardadas e voltam se você mudar de plano de novo.". Pela
  API, `PUT agents/{id}/plan` (ou `POST agents/{id}/subscription`) sem `confirm: true` responde
  **409** `plan_change_confirmation_required` com `dados.lostFeatures`.
- Só entram na lista os recursos que o agente usa de fato: Telegram com token, WhatsApp com sessão,
  Power BI ligado, nome ou imagem personalizados (pronta ou própria), e o MCP sempre que o plano atual
  o inclui.
- **A configuração fica guardada.** Tokens do Telegram, sessão do WhatsApp, conexão do Power BI,
  nome, imagem própria e a escolha de imagem pronta continuam no banco. Ao voltar a um plano que inclua o recurso, tudo volta a funcionar
  sem ser refeito.
- **Para o Gratuito**: o agente passa a aparecer como "Ava", com a imagem padrão. O nome e a imagem
  escolhidos (pronta ou própria) não são apagados e voltam quando ele sai do Gratuito. O endereço público (slug) não
  muda.
- **Só o ciclo** (mensal ↔ anual, mesmo plano): mensal → anual é uma assinatura nova, aplicada no
  pagamento; anual → mensal é agendado para a renovação. Ao ser aplicada, a troca abre um período
  novo (30 dias no mensal, 12 períodos no anual).
- Toda escolha ou troca fica no registro interno `avabot_agent_plan_changes` (plano anterior, plano
  novo, ciclo, quem trocou e quando), que inclui a criação e a migração. Na tela, as trocas aparecem
  no histórico de compras (`avabot_agent_purchases`), com o valor da época.
- O dono recebe o email `plan-changed`: no upgrade e na troca para anual, na confirmação do
  pagamento; no cancelamento (ou troca para o Gratuito), na hora, com a data até a qual o plano vale;
  em cada renovação paga, com o rótulo "Renovação do plano". O downgrade agendado não envia email ao
  ser agendado; ele aparece na renovação.
- Um plano retirado do catálogo não aparece para troca. O agente que já está nele mostra o selo
  "Plano retirado" e continua com as mesmas regras.

| Método | Rota | Quem | Descrição |
|---|---|---|---|
| GET | `plans` | anônimo | catálogo de planos ativos e pacotes de tokens |
| GET | `agents/{id}/plan` | membros | plano atual, ciclo, datas, `canChange`, `planActive` e histórico de trocas (o painel usa `agents/{id}/purchases`); desde a feature 033, `expiresOn` (vencimento, `yyyy-MM-dd` em Brasília; nulo no Gratuito), `frozen` e `pendingPurchaseId` (cobrança em aberto para "Pagar agora") |
| GET | `agents/{id}/plan/preview?planKey=&billingCycle=` | dono | o que a troca faria, sem trocar |
| PUT | `agents/{id}/plan` | dono | troca (`planKey`, `billingCycle`, `confirm`): downgrade agendado (`scheduled`) ou Gratuito; upgrade, mensal → anual ou plano pago sem assinatura → 402 `payment_required` |
| GET | `agents/{id}/subscription` | membros | assinatura do agente (situação, forma, próxima cobrança `nextDueDate` = vencimento do período, troca agendada, `pendingPurchaseId`, `frozen` e, em atraso, `overdueSince`); `graceEndsAt` foi removido na feature 033 |
| POST | `agents/{id}/subscription` | dono | assina o plano (upgrade, mensal → anual ou primeira assinatura), com pagamento |
| DELETE | `agents/{id}/subscription` | dono | cancela; o plano vale até o fim do período pago |
| PUT | `agents/{id}/subscription/card` | dono | troca o cartão das próximas cobranças |

Contrato completo em [`specs/028-agent-plans/contracts/api.md`](../specs/028-agent-plans/contracts/api.md)
e, para a assinatura, em [`specs/032-asaas-payments/contracts/api.md`](../specs/032-asaas-payments/contracts/api.md).
Mudanças da feature 033 em
[`specs/033-plan-prices-token-expiry/contracts/api.md`](../specs/033-plan-prices-token-expiry/contracts/api.md).

---

## Tokens

Os tokens valem **só para os modelos da AvaBot**. Agentes com modelos próprios (chave do usuário)
não consomem tokens e o plano não limita o uso deles. Veja [AI_MODELS.md](AI_MODELS.md).

Desde a feature 033, todo token entra como um **lote com validade** (tabela
`avabot_agent_token_lots`, serviço `TokenLotService`). O saldo disponível é a soma do que resta nos
lotes ativos. Não há mais renovação no dia 1 do mês nem saldo avulso sem validade: a coluna
`avabot_agents.extra_token_balance` foi removida.

### Lotes do plano

- Cada período pago de 30 dias credita um lote com a cota do plano (`MonthlyTokens`): 0 no Gratuito e
  no Basic, 1 milhão no Pro, 3 milhões no Business, 5 milhões no Business + BI e 10 milhões no Max.
  Plano sem tokens não cria lote.
- O lote do plano **vence junto com o período**. Exemplo: Business pago em 09/12/2026 gera um lote
  "Plano Business" de 3.000.000 que vence em 08/01/2027, o mesmo vencimento do plano.
- Na renovação em dia, o lote novo libera quando o anterior expira. No anual, os 12 lotes são criados
  de uma vez e liberam um a cada 30 dias.
- **Upgrade e troca de mensal para anual**: o lote do plano anterior é encerrado ("Substituído") e
  entra o lote da cota cheia do plano novo.
- **Conta congelada**: nenhum lote novo do plano entra até o pagamento.
- O lote guarda o nome do plano da época. Um plano retirado do catálogo continua creditando a cota
  gravada.

### Tokens comprados

- O dono compra um pacote de **1 milhão**, **5 milhões** ou **10 milhões** de tokens, em qualquer
  plano, na página **Tokens de IA** (`/admin/tokens`).
- **Preço**: US$ 0,90 por milhão de tokens (custo de US$ 0,30 por milhão × 3), convertido pela
  cotação fixa da configuração (padrão R$ 5,50) e arredondado para o centavo: **R$ 24,75** (5
  milhões) e **R$ 49,50** (10 milhões). O pacote de 1 milhão (R$ 4,95) fica **indisponível**, porque o
  Asaas não aceita cobranças abaixo de R$ 5,00. Os preços não mudaram na feature 033. Fórmula e
  configuração em [PAYMENTS.md](PAYMENTS.md#preço-dos-pacotes-de-tokens).
- O pagamento é por PIX, boleto ou cartão de crédito. O lote entra **só na confirmação** (no cartão
  aprovado, na hora) e vale já na mensagem seguinte.
- **Validade**: 30 dias (720 horas, `Payments:PurchasedTokenValidityHours`) a partir da confirmação
  do pagamento. Exemplo: compra confirmada em 10/01 às 14h vence em 09/02 às 14h.
- **Estorno**: o que resta do lote é retirado e ele aparece como "Estornado". O que já foi consumido
  não é cobrado de volta.
- Cada pacote continua no registro `avabot_agent_token_packs` e no histórico de compras, com o valor
  cobrado. O dono recebe o email `tokens-purchased` na confirmação, com a validade.
- No Gratuito e no Basic, que não recebem tokens do plano, a compra é o único jeito de usar os
  modelos da AvaBot. A página avisa: "Este plano não inclui tokens. Compre tokens ou use modelos
  próprios."

### Ordem de consumo

O consumo sai sempre do **lote ativo que expira primeiro**. Na mesma data de expiração, o lote do
plano vem antes do comprado. O débito (`TokenQuotaService.DebitAsync`) trava os lotes do agente com
`FOR UPDATE` e os percorre em `ORDER BY expires_at, source, lot_id`:

```mermaid
flowchart TD
    msg([Mensagem a um agente no modo AvaBot]) --> frozen{Conta congelada?}
    frozen -->|Sim| paused([Agente pausado: não responde em nenhum canal])
    frozen -->|Não| check{Soma do restante dos lotes ativos maior que zero?}
    check -->|Não| unavailable([Sistema não disponível no momento. Tente novamente mais tarde.])
    check -->|Sim| call[Chamada ao provedor]
    call --> lots[Lotes ativos: liberados, não vencidos, não revogados e com saldo]
    lots --> order[Ordena por expiração; na mesma data, plano antes da compra]
    order --> debit[Debita a rodada lote a lote até cobrir os tokens]
    debit --> rest{Sobrou tokens sem lote para debitar?}
    rest -->|Não| done([Resposta entregue])
    rest -->|Sim| forgive[Excedente perdoado: saldo fica em zero, nunca negativo]
    forgive --> done
```

- Um lote cuja data de expiração já passou não é consumido nem conta no saldo, mesmo que a expiração
  ainda não tenha sido registrada. O que restava fica como expirado.
- Uma resposta que começou com saldo termina inteira (regra da feature 027). O excedente sai dos
  próximos lotes ativos; sem lotes, é **perdoado** (só um aviso no log), e o saldo **nunca fica
  negativo**.
- Sem saldo válido, todos os canais respondem a mensagem de indisponível da feature 027.
- A tabela `avabot_agent_token_balances` ficou só como **estatística do mês do calendário**: consumo
  do mês (`used_tokens`) e mensagens bloqueadas (`blocked_messages`). `quota_tokens` é gravado como 0
  e não é lido.

### Situação de cada lote

A situação é derivada na leitura; só a revogação é gravada (`revoked_at`, `revoke_reason`).

| Situação | Na tela | Quando |
|---|---|---|
| `active` | Ativo | liberado, não vencido, com saldo |
| `exhausted` | Esgotado | usados = recebidos |
| `expired` | Expirado | passou de `expires_at` com saldo; o restante aparece como expirado |
| `refunded` | Estornado | estorno do pacote (motivo 1) ou do pagamento do plano (motivo 3) |
| `replaced` | Substituído | lote do plano encerrado por upgrade (motivo 2) |

Os lotes a liberar (`starts_at` no futuro, no anual) não entram na tabela; o próximo aparece como
"Próximo crédito do plano".

### Onde o saldo aparece

- **Tokens de IA** (`/admin/tokens`): item do menu do agente logo **abaixo de "Modelos de IA"**,
  visível para todos os membros, sem cadeado de plano. A página tem:
  - o resumo (`TokenBalanceSummary`): "{n} tokens disponíveis", "Do plano" e "Comprados", a próxima
    expiração, o próximo crédito do plano (anual), o consumo do mês, as mensagens bloqueadas e os
    selos "Saldo baixo" e "Sem saldo";
  - a compra de pacotes (`TokenPacksCard`), só para o dono, com a nota "Válidos por 30 dias a partir
    da confirmação do pagamento."; os outros membros veem "Só o dono do agente pode comprar tokens.";
  - o cartão "Tokens recebidos" (`TokenLotsTable`): Origem ("Plano {nome}" ou "Compra"), Recebidos,
    Usados, Restantes (ou "{n} expirados"), Recebido em, Expira em e Situação. Os lotes ativos que
    vencem em até 7 dias ganham o destaque "Expira em breve". Paginação de 20 linhas; no celular, a
    tabela vira cartões.
  - Com modelos próprios, a nota "Este agente usa modelos próprios e não consome estes tokens."; o
    saldo e a compra continuam disponíveis.
- **Modelos de IA** não mostra mais saldo nem compra. No modo AvaBot, tem o link para "Tokens de IA".
- **Dashboard**: o saldo disponível e a próxima expiração, com o link "Ver tokens" para
  `/admin/tokens`.
- `GET agents/{id}/token-quota` mudou de formato: `appliesToAgent`, `availableTokens`, `planTokens`,
  `purchasedTokens`, `nextExpiration { expiresAt, tokens }`, `nextPlanCredit { startsAt, tokens }`,
  `planPeriodTokens`, `frozen`, `status`, `monthUsedTokens` e `blockedMessages`. Os campos mensais e o
  avulso (`periodStart`, `renewsAt`, `quotaTokens`, `usedTokens`, `monthlyQuotaTokens`,
  `monthlyUsedTokens`, `monthlyRemainingTokens`, `extraTokens`) saíram.
- `status`: `exhausted` com `availableTokens` ≤ 0; `low` quando o plano tem tokens e o disponível está
  abaixo de 10% de `planPeriodTokens`; senão `ok`.

| Método | Rota | Quem | Descrição |
|---|---|---|---|
| GET | `agents/{id}/token-quota` | membros | resumo do saldo por lotes (formato acima) |
| GET | `agents/{id}/token-lots?page=1&pageSize=20` | membros | lotes do agente, exceto os a liberar, do mais recente para o mais antigo (`pageSize` de 1 a 50); cada item tem `lotId`, `source` (`plan` ou `purchase`), `planName`, `tokensGranted`, `tokensUsed`, `tokensRemaining`, `tokensExpired`, `tokensRevoked`, `startsAt`, `expiresAt`, `status`, `expiringSoon` e `agentPurchaseId`; quem não é membro recebe 404 |
| GET | `agents/{id}/token-packs` | membros | últimos 50 pacotes, mais recentes primeiro |
| POST | `agents/{id}/token-packs` | dono | `{ "tokens": 5000000, "payment": { ... } }`; fora da lista ou abaixo do mínimo → 400; cria a compra e a cobrança e responde 201 com `PaymentCheckoutInfo`; na confirmação, cria o lote de 30 dias e envia o email `tokens-purchased` |

Em cada lote, `tokensGranted = tokensUsed + tokensRemaining + tokensExpired + tokensRevoked`.

---

## Histórico de compras

Feature 031. Cada troca de plano e cada compra de tokens (rótulo "Tokens avulsos" no histórico) vira uma **compra**, ligada ao
**agente** (não à conta). O histórico junta as duas, da mais recente para a mais antiga, com o valor
que valia no momento.

> **Situação do pagamento (feature 032).** As compras cobradas mostram a situação real: Aguardando
> pagamento, Paga, Recusada, Expirada, Cancelada, Estornada ou Em revisão. As compras antigas (feature
> 031), os downgrades e os cancelamentos continuam "Sem cobrança". Estados e transições em
> [PAYMENTS.md](PAYMENTS.md#situação-da-compra).

### Tabela `avabot_agent_purchases`

Uma linha por troca de plano ou pacote de tokens, ligada ao agente pela FK `fk_agent_purchase_agent`
(e ao autor por `fk_agent_purchase_user`). Índice `ix_agent_purchases_agent_created` em
`(agent_id, created_at DESC)`.

| Coluna | Conteúdo |
|---|---|
| `agent_id` | agente da compra |
| `type` | 1 `upgrade`, 2 `downgrade`, 3 `cycle_change`, 4 `token_pack`, 5 `renewal` (feature 032) |
| `from_plan_key`, `from_plan_name`, `to_plan_key`, `to_plan_name` | planos de origem e destino, com o nome da época; nulos nos tokens |
| `billing_cycle` | ciclo do plano novo; nulo nos tokens |
| `tokens` | quantidade, só nos tokens |
| `amount`, `currency` | valor da época em `BRL`; nulo = "—" |
| `payment_status` | 1 `not_charged`, 2 `pending`, 3 `paid`, 4 `refused`, 5 `expired`, 6 `canceled`, 7 `refunded`, 8 `review` |
| `user_id`, `created_at` | quem fez e quando (UTC) |
| `payment_method`, `asaas_payment_id`, `agent_subscription_id`, `due_date`, `paid_at`, `card_brand`, `card_last4`, `applied_at` | dados do pagamento (feature 032); do cartão, só a bandeira e os 4 últimos dígitos |

As tabelas `avabot_agent_plan_changes` e `avabot_agent_token_packs` continuam como estão e seguem
sendo gravadas.

### Tipos e valores

| Tipo | Quando | Valor gravado |
|---|---|---|
| Upgrade | plano de ordem maior (`Order`) | preço do ciclo escolhido: `MonthlyPrice` no mensal, total anual com desconto no anual |
| Downgrade | plano de ordem menor | idem; o **Gratuito aparece como R$ 0,00** |
| Troca de ciclo | mesmo plano, outro ciclo | idem |
| Tokens avulsos | compra de pacote | preço em reais do pacote (feature 032); nulo ("—") nas compras antigas |
| Renovação | renovação paga da assinatura | valor do período cobrado |

- O valor é o **da época**: mudar o preço no catálogo não altera as linhas antigas. Um plano retirado
  mantém o nome e o valor gravados.
- Trocar para o mesmo plano e ciclo não grava nada e não envia email.
- A criação do agente e a migração para o Max não são compras e não entram.

### Carga inicial

A migração `AddAgentPurchases` copia o passado para o histórico:
- as trocas de `avabot_agent_plan_changes` com `reason = 2` (troca), com o tipo calculado pela ordem
  dos planos (`free` 1 … `max` 6) e os nomes do catálogo;
- os pacotes de `avabot_agent_token_packs`.

Nas linhas copiadas, o valor fica nulo ("—"), porque não foi guardado na época, e a situação é "Sem
cobrança". Criação (`reason = 1`) e migração (`reason = 3`) ficam de fora.

### Rotas

| Método | Rota | Quem | Descrição |
|---|---|---|---|
| GET | `agents/{id}/purchases?page=1&pageSize=20` | membros | compras do agente; quem não é membro recebe 404 "Agente nao encontrado" |
| GET | `me/purchases?agentId=&page=1&pageSize=20` | autenticado | compras de todos os agentes de que o usuário é membro **hoje**, com `agentName`; `agentId` opcional filtra (agente alheio → lista vazia, não 404) |

Paginação de 20 por padrão (`pageSize` de 1 a 50), mais recentes primeiro. A resposta traz
`{ items, page, pageSize, total }`; cada item tem `type`, `fromPlan`, `toPlan`, `billingCycle`,
`tokens`, `amount` (número ou nulo), `currency`, `paymentStatus`, `createdBy` e `createdAt`. Não há
exigência de plano. Contrato completo em
[`specs/031-plan-purchase-emails/contracts/api.md`](../specs/031-plan-purchase-emails/contracts/api.md).

Quem deixa de ser membro de um agente deixa de ver as compras dele em `me/purchases`; as compras
continuam no agente.

### Telas

- **Página de plano** (`/admin/plan`): cartão **"Histórico de compras"**, com o subtítulo "Trocas de
  plano e tokens avulsos deste agente.", e o link "Ver todas as compras". Membros que não são o dono
  veem as mesmas linhas, só para leitura.
- **Página "Compras"** (`/admin/purchases`): item "Compras" no grupo da conta, ao lado de "Minha
  conta", sem exigir agente selecionado. Junta as compras de todos os agentes do usuário, com a coluna
  Agente e o filtro "Agente" ("Todos os agentes" ou um agente, guardado na URL em `?agentId=`).

Colunas: Data, Agente (só na página da conta), Tipo (Upgrade, Downgrade, Troca de ciclo, Tokens
avulsos, Renovação), Descrição (ex.: "Basic → Business, mensal", "Pro, mensal → anual", "5.000.000
tokens"), Valor (`R$ 990,00`, `R$ 0,00` ou "—"), Por, Pagamento (badge da situação) e Forma ("PIX",
"Boleto", "Cartão •••• 1234" ou "—"). Nas linhas pendentes, "Ver PIX" ou "Ver boleto" reabre o
pagamento, e "Cancelar" (só o dono) cancela a cobrança. Abaixo da tabela, a nota "Pagamentos
processados pelo Asaas. Os dados do cartão não ficam guardados no AvaBot.".

### Emails

Cada troca de plano e cada compra de tokens envia um email **só ao dono** do agente: `plan-changed`
(upgrade, downgrade ou troca de ciclo) e `tokens-purchased`. Desde a feature 032, numa compra paga
eles saem **só na confirmação do pagamento**, e o campo `paymentNote` diz como foi pago ("Pagamento
confirmado por PIX em 08/12/2026 15:30."). No cancelamento da assinatura, a `paymentNote` diz até
quando o plano vale; numa troca sem cobrança, "Nenhuma cobrança foi feita.". As renovações pagas
usam o `plan-changed` com o rótulo "Renovação do plano". Desde a feature 033, o `plan-changed` cita
o vencimento do período e dos tokens do plano, e o `tokens-purchased` cita a validade do lote comprado
e o saldo disponível. Os dois levam a `/admin/plan` e `/admin/purchases`. Uma falha no email não
desfaz a ação. Detalhes em [EMAILS.md](EMAILS.md#troca-de-plano-e-compra-de-tokens).

```mermaid
sequenceDiagram
    actor Dono
    participant API
    participant Asaas
    participant DB as PostgreSQL
    participant Fila as Fila de email
    Dono->>API: POST agents/{id}/subscription ou POST agents/{id}/token-packs
    API->>Asaas: cria a assinatura ou a cobrança
    API->>DB: compra "Aguardando pagamento" em avabot_agent_purchases
    API-->>Dono: 201 PaymentCheckoutInfo (PIX, boleto ou cartão)
    Asaas->>API: aviso de pagamento confirmado (webhook ou conciliação)
    API->>DB: aplica o plano ou credita os tokens e marca a compra "Paga"
    API->>Fila: plan-changed ou tokens-purchased com a paymentNote (nunca falha a ação)
    Fila-->>Dono: email com "Pagamento confirmado"
```

---

## Imagem do agente

O agente usa, no máximo, uma imagem: a **padrão**, uma **imagem pronta** (personagem do catálogo da
AvaBot) ou uma **imagem própria** (arquivo enviado). As duas formas de personalizar exigem
`customBranding` (Basic em diante), e só o dono troca a imagem.

### Imagens prontas (feature 030)

- No cartão "Imagem do agente", o dono escolhe uma personagem da galeria com um clique. O catálogo
  começa com **Ava** e **Bia** e é mantido pela equipe da AvaBot; novas personagens entram sem mudar
  o fluxo.
- Escolher uma imagem pronta **descarta a imagem própria**, depois de confirmação ("Trocar pela imagem
  da Bia? A imagem que você enviou será descartada.").
- Uma personagem retirada do catálogo continua valendo para os agentes que já a usam.
- Membros que não são o dono veem a prévia, a opção em uso ("Ava", "Bia", "Imagem própria" ou "Imagem
  padrão") e a nota "Só o dono do agente troca a imagem.".
- Sem `customBranding`, a galeria aparece esmaecida com o `PlanLock` e o chat usa a imagem padrão.

### Imagem própria

- O dono envia uma imagem: **PNG, JPG ou WebP, até 2 MB**. O tipo é conferido pelos bytes do arquivo,
  não pela extensão.
- Recusas: "Envie uma imagem PNG, JPG ou WebP." e "A imagem deve ter até 2 MB.".
- Enviar um arquivo **desmarca a imagem pronta**.
- A imagem fica no PostgreSQL (`avabot_agent_images`, uma por agente).

### Regras comuns

- **"Remover"** volta à imagem padrão, tanto com imagem pronta quanto com imagem própria.
- A imagem aparece no chat do site, no widget, no chat do dashboard e nas listas de agentes. Sem
  imagem, ou sem `customBranding`, aparece a imagem padrão da Ava (`/images/ava-default.png`).
- **Rebaixamento de plano**: a escolha (pronta ou própria) fica guardada e volta a valer quando o plano
  recuperar o `customBranding`.
- `AgentInfo` e `chat-config` trazem `displayName` (o nome exibido: "Ava" no Gratuito) e `imageUrl`
  (a imagem efetiva; nulo = imagem padrão). O `AgentInfo` traz também `imagePreset` (chave da imagem
  pronta em uso, ou nulo). O `chat-config` público nunca mostra o plano nem a escolha.

| Método | Rota | Quem | Descrição |
|---|---|---|---|
| GET | `agent-image-presets` | autenticado | personagens ativas, na ordem da galeria (`key`, `name`, `imageUrl`) |
| GET | `agent-image-presets/{key}/image` | anônimo | bytes da personagem (inclusive retirada), com `ETag` e cache de 5 minutos; 404 com chave desconhecida |
| PUT | `agents/{id}/image/preset` | dono | escolhe a imagem pronta (`{ "preset": "bia" }`) e apaga a própria; 400 "Imagem não encontrada." com chave vazia, desconhecida ou retirada |
| PUT | `agents/{id}/image` | dono | envia a imagem própria (`multipart/form-data`, campo `file`) e limpa `imagePreset` |
| DELETE | `agents/{id}/image` | dono | remove a imagem própria e a escolha de imagem pronta, e volta à padrão |
| GET | `agents/{slug}/image` | anônimo | bytes da imagem efetiva (pronta ou própria), com `ETag` e cache de 5 minutos; 404 sem imagem, com agente suspenso ou sem `customBranding` |

Contrato completo em
[`specs/030-agent-preset-images/contracts/api.md`](../specs/030-agent-preset-images/contracts/api.md).

---

## Agentes existentes: migração para o Max

A migração `AddAgentPlans` põe **todos os agentes existentes no plano Max**, para que nenhum perca
uma integração em uso no dia da implantação:
- ciclo mensal, início na data da migração e renovação um mês depois;
- uma linha de histórico com o motivo "migração" (sem usuário);
- a cota do mês corrente passa a 10.000.000 tokens. O consumo do mês até ali é mantido, então o saldo
  mensal fica em 10 milhões menos o já consumido;
- saldo avulso zero.

Depois da implantação, o dono de cada agente pode descer o plano na página **Plano**.

> A feature 033 não tem migração de saldos: a cota do mês e o saldo avulso dessa época não viraram
> lotes. O que precisar em homologação é ajustado à mão.

---

## Configuração: seção `Plans`

O catálogo fica na seção `Plans` do `backend/AvaBot.API/appsettings.json`, lida por
`IOptions<PlansSettings>`. Não há tabela de planos nem tela de administração: ajustar o catálogo é
editar a configuração do ambiente e reiniciar a API, sem migração. Os arquivos de ambiente
(`appsettings.*.json`) são do `devops-engineer`.

```json
"Plans": {
  "TokenPacks": [ 1000000, 5000000, 10000000 ],
  "Items": [
    { "Key": "free",        "Name": "Gratuito",      "MonthlyPrice": 0,    "AnnualDiscountPercent": 0,  "MonthlyTokens": 0,        "CustomBranding": false, "Telegram": false, "Whatsapp": false, "PowerBI": false, "Mcp": false, "Consulting": false, "Active": true, "Order": 1 },
    { "Key": "basic",       "Name": "Basic",         "MonthlyPrice": 120,  "AnnualDiscountPercent": 20, "MonthlyTokens": 0,        "CustomBranding": true,  "Telegram": false, "Whatsapp": false, "PowerBI": false, "Mcp": false, "Consulting": false, "Active": true, "Order": 2 },
    { "Key": "pro",         "Name": "Pro",           "MonthlyPrice": 199,  "AnnualDiscountPercent": 20, "MonthlyTokens": 1000000,  "CustomBranding": true,  "Telegram": true,  "Whatsapp": false, "PowerBI": false, "Mcp": false, "Consulting": false, "Active": true, "Order": 3 },
    { "Key": "business",    "Name": "Business",      "MonthlyPrice": 399,  "AnnualDiscountPercent": 20, "MonthlyTokens": 3000000,  "CustomBranding": true,  "Telegram": true,  "Whatsapp": true,  "PowerBI": false, "Mcp": true,  "Consulting": false, "Active": true, "Order": 4 },
    { "Key": "business_bi", "Name": "Business + BI", "MonthlyPrice": 990,  "AnnualDiscountPercent": 20, "MonthlyTokens": 5000000,  "CustomBranding": true,  "Telegram": true,  "Whatsapp": true,  "PowerBI": true,  "Mcp": true,  "Consulting": false, "Active": true, "Order": 5 },
    { "Key": "max",         "Name": "Max",           "MonthlyPrice": 2500, "AnnualDiscountPercent": 20, "MonthlyTokens": 10000000, "CustomBranding": true,  "Telegram": true,  "Whatsapp": true,  "PowerBI": true,  "Mcp": true,  "Consulting": true,  "Active": true, "Order": 6 }
  ]
}
```

| Campo | Conteúdo |
|---|---|
| `TokenPacks` | tamanhos dos pacotes de tokens aceitos na compra |
| `Key` | chave estável gravada no agente (`plan_key`); nunca mude a chave de um plano em uso |
| `Name` | nome exibido no painel e nas mensagens de recusa |
| `MonthlyPrice` | preço mensal em reais (BRL), ≥ 0 |
| `AnnualDiscountPercent` | desconto do ciclo anual, de 0 a 100 |
| `MonthlyTokens` | tokens dos modelos da AvaBot creditados a cada período de 30 dias, ≥ 0 |
| `CustomBranding`, `Telegram`, `Whatsapp`, `PowerBI`, `Mcp` | recursos liberados |
| `Consulting` | mostra o item informativo "Consultoria personalizada" (feature 033; `true` só no Max); não é um recurso do `IAgentPlanPolicy` |
| `Active` | `false` retira o plano do catálogo |
| `Order` | ordem de exibição; também decide o "plano mínimo" de cada recurso |

### Validação na subida

A API valida a seção ao iniciar (`ValidateOnStart`) e não sobe se ela estiver errada:
- chaves únicas e conhecidas (`free`, `basic`, `pro`, `business`, `business_bi`, `max`);
- `free` e `max` presentes e ativos;
- preços e tokens ≥ 0; desconto entre 0 e 100.

Se o banco tiver um agente com uma chave que não está na configuração, as regras o tratam como
Gratuito e gravam um erro no log, para nunca liberar mais do que o devido.

### Ajustes comuns

- **Mudar preço ou desconto**: edite `MonthlyPrice` ou `AnnualDiscountPercent`. Vale para as
  assinaturas novas; as assinaturas existentes no Asaas mantêm o valor com que foram criadas, e as
  compras já feitas mantêm o valor gravado.
- **Mudar os tokens do plano**: edite `MonthlyTokens`. Vale para os lotes criados nos próximos
  pagamentos confirmados; os lotes já criados (inclusive os a liberar do anual) não mudam.
- **Mudar o período ou a validade**: as chaves `Payments:PlanPeriodDays`, `Payments:AnnualPeriods` e
  `Payments:PurchasedTokenValidityHours` ficam na seção `Payments` (veja
  [PAYMENTS.md](PAYMENTS.md#configuração)).
- **Mudar recursos**: ligue ou desligue os booleanos. A regra vale na próxima requisição depois do
  reinício. Desligar um recurso tem o mesmo efeito de descer de plano: para de funcionar, mas a
  configuração dos agentes fica guardada.
- **Retirar um plano**: use `"Active": false`. **Nunca remova o item** da lista: os agentes que já
  estão nele dependem da chave para manter as regras. O plano retirado some do cadastro e da troca,
  e quem já está nele continua com as mesmas regras e vê o selo "Plano retirado". `free` e `max` não
  podem ser retirados.
- **Mudar os pacotes de tokens**: edite `TokenPacks`. Os lotes já creditados não mudam. O preço de cada
  pacote vem da seção `Payments` (custo, multiplicador e cotação), descrita em
  [PAYMENTS.md](PAYMENTS.md#configuração).

Para sobrescrever só num ambiente, use o `appsettings.<Ambiente>.json` ou variáveis no formato
`Plans__Items__2__MonthlyPrice=250` (índice da lista, a partir de 0).

---

## Consultas SQL úteis

Distribuição dos agentes por plano e ciclo (`billing_cycle`: 1 mensal, 2 anual):

```sql
SELECT plan_key, billing_cycle, count(*)
FROM avabot_agents
GROUP BY 1, 2
ORDER BY 1, 2;
```

Histórico de planos de um agente (`reason`: 1 criação, 2 troca, 3 migração):

```sql
SELECT created_at, from_plan_key, to_plan_key, billing_cycle, reason, changed_by_user_id
FROM avabot_agent_plan_changes
WHERE agent_id = :id
ORDER BY created_at DESC;
```

Saldo disponível por agente, separado em plano e compra (`source`: 1 plano, 2 compra):

```sql
SELECT a.agent_id, a.name, a.plan_key,
       COALESCE(SUM(l.tokens_granted - l.tokens_used) FILTER (WHERE l.source = 1), 0) AS do_plano,
       COALESCE(SUM(l.tokens_granted - l.tokens_used) FILTER (WHERE l.source = 2), 0) AS comprados,
       MIN(l.expires_at) AS proxima_expiracao
FROM avabot_agents a
LEFT JOIN avabot_agent_token_lots l
       ON l.agent_id = a.agent_id
      AND l.revoked_at IS NULL
      AND l.starts_at <= now() at time zone 'utc'
      AND l.expires_at > now() at time zone 'utc'
      AND l.tokens_used < l.tokens_granted
GROUP BY a.agent_id, a.name, a.plan_key
ORDER BY a.agent_id;
```

Lotes de um agente, do mais recente para o mais antigo:

```sql
SELECT lot_id, source, plan_name, tokens_granted, tokens_used, starts_at, expires_at,
       revoked_at, revoke_reason, agent_purchase_id
FROM avabot_agent_token_lots
WHERE agent_id = :id
ORDER BY starts_at DESC, lot_id DESC;
```

Agentes congelados (plano pago vencido, sem assinatura cancelada à espera do fim do período; aproxima
a regra de `IAgentPlanPolicy.IsFrozen`; `status` 4 = `Canceled`):

```sql
SELECT a.agent_id, a.name, a.plan_key, a.plan_renews_at
FROM avabot_agents a
WHERE a.plan_key <> 'free'
  AND a.plan_renews_at <= now() at time zone 'utc'
  AND NOT EXISTS (
        SELECT 1 FROM avabot_agent_subscriptions s
        WHERE s.agent_id = a.agent_id AND s.status = 4 AND s.ends_at IS NOT NULL)
ORDER BY a.plan_renews_at;
```

Pacotes de tokens comprados:

```sql
SELECT p.created_at, p.agent_id, a.name, p.tokens, p.added_by_user_id
FROM avabot_agent_token_packs p
JOIN avabot_agents a ON a.agent_id = p.agent_id
ORDER BY p.created_at DESC
LIMIT 50;
```

Histórico de compras de um agente (`type`: 1 upgrade, 2 downgrade, 3 troca de ciclo, 4 tokens,
5 renovação):

```sql
SELECT created_at, type, from_plan_name, to_plan_name, billing_cycle, tokens, amount,
       payment_status, payment_method, paid_at, user_id
FROM avabot_agent_purchases
WHERE agent_id = :id
ORDER BY created_at DESC, agent_purchase_id DESC;
```

---

## Referências

- Especificação: [`specs/028-agent-plans/spec.md`](../specs/028-agent-plans/spec.md)
- Decisões técnicas: [`research.md`](../specs/028-agent-plans/research.md)
- Modelo de dados: [`data-model.md`](../specs/028-agent-plans/data-model.md)
- Contratos: [API](../specs/028-agent-plans/contracts/api.md) e [UI](../specs/028-agent-plans/contracts/ui.md)
- Imagens prontas: [`specs/030-agent-preset-images/spec.md`](../specs/030-agent-preset-images/spec.md)
  (contratos de [API](../specs/030-agent-preset-images/contracts/api.md) e
  [UI](../specs/030-agent-preset-images/contracts/ui.md))
- Histórico de compras e emails: [`specs/031-plan-purchase-emails/spec.md`](../specs/031-plan-purchase-emails/spec.md)
  (contratos de [API](../specs/031-plan-purchase-emails/contracts/api.md) e
  [UI](../specs/031-plan-purchase-emails/contracts/ui.md))
- Pagamentos (Asaas): [PAYMENTS.md](PAYMENTS.md) e [`specs/032-asaas-payments/spec.md`](../specs/032-asaas-payments/spec.md)
- Preços, consultoria, período de 30 dias, conta congelada e lotes de tokens:
  [`specs/033-plan-prices-token-expiry/spec.md`](../specs/033-plan-prices-token-expiry/spec.md)
  ([`research.md`](../specs/033-plan-prices-token-expiry/research.md),
  [`data-model.md`](../specs/033-plan-prices-token-expiry/data-model.md), contratos de
  [API](../specs/033-plan-prices-token-expiry/contracts/api.md) e
  [UI](../specs/033-plan-prices-token-expiry/contracts/ui.md))
- Emails transacionais: [EMAILS.md](EMAILS.md)
- Modelos de IA e cota: [AI_MODELS.md](AI_MODELS.md)
- Consumo de tokens: [TOKEN_USAGE.md](TOKEN_USAGE.md)
- MCP: [MCP_SETUP.md](MCP_SETUP.md)
