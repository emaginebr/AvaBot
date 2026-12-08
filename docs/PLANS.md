# Planos dos agentes

> Catálogo de planos, o que cada plano libera, troca de plano, tokens mensais e avulsos, histórico de
> compras com os emails de aviso, imagem do agente (imagem própria ou pronta), cobrança por assinatura
> e preço dos tokens, e como ajustar o catálogo na configuração (features 028, 030, 031 e 032).

**Created:** 2026-12-07
**Last Updated:** 2026-12-08

---

## Visão geral

Cada agente tem um **plano**. O plano define o que o agente pode fazer:
- personalizar o nome e a imagem (uma personagem pronta, como Ava ou Bia, ou um arquivo próprio);
- receber tokens mensais dos modelos da AvaBot;
- usar as integrações (Telegram, WhatsApp, Power BI e MCP).

O plano é **por agente**, não por conta. Uma conta pode ter agentes em planos diferentes, e não há
limite de agentes no Gratuito.

> **Cobrança ativa desde a feature 032.** Os planos pagos são cobrados por **assinatura recorrente**
> (mensal ou anual) pelo Asaas, com PIX, boleto ou cartão de crédito, e o plano só muda depois do
> primeiro pagamento confirmado. Os pacotes de tokens avulsos têm preço em reais e só são creditados
> na confirmação. Formas de pagamento, assinatura, avisos e configuração em
> [PAYMENTS.md](PAYMENTS.md).

---

## Catálogo e preços

| Plano | Chave | Mensal | Anual (por mês) | Anual (total) | Tokens da AvaBot por mês |
|---|---|---|---|---|---|
| Gratuito | `free` | R$ 0 | R$ 0 | R$ 0 | 0 |
| Basic | `basic` | R$ 120 | R$ 96 | R$ 1.152 | 0 |
| Pro | `pro` | R$ 490 | R$ 392 | R$ 4.704 | 1.000.000 |
| Business | `business` | R$ 990 | R$ 792 | R$ 9.504 | 3.000.000 |
| Business + BI | `business_bi` | R$ 1.990 | R$ 1.592 | R$ 19.104 | 5.000.000 |
| Max | `max` | R$ 2.500 | R$ 2.000 | R$ 24.000 | 10.000.000 |

- **Desconto anual**: 20% em todos os planos pagos. Preço anual por mês = `MonthlyPrice × (1 −
  AnnualDiscountPercent / 100)`, arredondado a 2 casas; total do ano = 12 × esse valor.
- **Business + BI**: é o Business com a integração Power BI, que soma R$ 1.000 ao preço mensal.
- **Renovação**: cada agente tem uma data de renovação, um mês ou um ano depois da ativação, conforme
  o ciclo. Desde a feature 032, é a data da próxima cobrança da assinatura; sem renovação paga, o
  agente volta para o Gratuito (veja [PAYMENTS.md](PAYMENTS.md#assinatura-dos-planos)).

### O que cada plano inclui

| Recurso | Gratuito | Basic | Pro | Business | Business + BI | Max |
|---|---|---|---|---|---|---|
| Nome e imagem (pronta ou própria) | — ("Ava" e imagem padrão) | ✓ | ✓ | ✓ | ✓ | ✓ |
| Tokens mensais da AvaBot | — | — | 1 milhão | 3 milhões | 5 milhões | 10 milhões |
| Telegram | — | — | ✓ | ✓ | ✓ | ✓ |
| WhatsApp | — | — | — | ✓ | ✓ | ✓ |
| MCP | — | — | — | ✓ | ✓ | ✓ |
| Power BI | — | — | — | — | ✓ | ✓ |
| Modelos próprios (chave do usuário) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| Tokens avulsos | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |

Não dependem do plano: a descrição do agente, o prompt de sistema, a base de conhecimento, a coleta
de dados do visitante, os membros e convites, e o chat do site, do widget e do dashboard.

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

Um agente com tokens mensais no plano recebe o saldo do mês igual à cota do plano quando a
assinatura é confirmada.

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
- Nenhuma ferramenta troca o plano nem adiciona tokens avulsos: são ações do dono no painel.
- Uma chave MCP de um usuário com agentes em planos diferentes opera só os agentes cujo plano inclui
  o MCP.

### Webhooks e chat

Com o plano sem o recurso, a configuração fica guardada, mas o recurso para de funcionar:
- **Telegram**: o webhook responde 200 ao Telegram e não processa a mensagem; o bot não responde.
- **WhatsApp**: o webhook responde 200 e ignora a mensagem.
- **Power BI**: o chat não oferece as ferramentas de Power BI. Uma conversa em andamento segue sem
  elas a partir da próxima mensagem.

---

## Troca de plano

A troca fica na página **Plano** (`/admin/plan`, no menu quando há um agente selecionado). A página
mostra o plano atual, o ciclo, a data de renovação e o cartão **"Histórico de compras"** do agente
(trocas de plano e tokens avulsos, com valor; veja [Histórico de compras](#histórico-de-compras)). Desde
a feature 031, esse cartão substitui o antigo cartão "Histórico" (Data, De, Para, Ciclo, Por).

- **Só o dono** troca o plano. Os membros veem o plano atual e a nota "Só o dono do agente pode
  trocar o plano."; pela API, recebem 403 "Só o dono do agente pode fazer isso.".
- **Subir de plano** (ou trocar de mensal para anual) cria uma **assinatura nova**, com o valor cheio
  do novo período e sem proporcional. O plano muda só no **primeiro pagamento confirmado**; no cartão
  aprovado, na hora. Nesse momento, os recursos são liberados, a cota do mês passa a ser a do plano
  novo e a assinatura anterior é substituída. Pela API, `PUT agents/{id}/plan` responde **402** com o
  código `payment_required` e `dados = { requiresPayment: true, planKey, billingCycle }`, e o painel
  usa `POST agents/{id}/subscription`. Uma assinatura já pendente responde **409**
  `subscription_pending` com `{ pendingPurchaseId, lostFeatures }`.
- **Descer para outro plano pago** (ou trocar de anual para mensal) é **agendado para a renovação**:
  o plano atual continua até o fim do período já pago, e a renovação seguinte cobra o valor do plano
  menor ("Muda para Pro na renovação de 08/01/2027"). A resposta traz
  `scheduled = { planKey, planName, billingCycle, effectiveAt }`. Escolher de novo o plano atual
  desfaz o agendamento.
- **Trocar para o Gratuito** cancela a assinatura: nada é cobrado de novo, e o plano pago vale até o
  fim do período já pago. Sem assinatura, a troca para o Gratuito vale na hora.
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
  pagamento; anual → mensal é agendado para a renovação. Ao ser aplicada, a troca recomeça a contagem
  da renovação.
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
| GET | `agents/{id}/plan` | membros | plano atual, ciclo, datas, `canChange`, `planActive` e histórico de trocas (o painel usa `agents/{id}/purchases`) |
| GET | `agents/{id}/plan/preview?planKey=&billingCycle=` | dono | o que a troca faria, sem trocar |
| PUT | `agents/{id}/plan` | dono | troca (`planKey`, `billingCycle`, `confirm`): downgrade agendado (`scheduled`) ou Gratuito; upgrade, mensal → anual ou plano pago sem assinatura → 402 `payment_required` |
| GET | `agents/{id}/subscription` | membros | assinatura do agente (situação, forma, próxima cobrança, troca agendada, `pendingPurchaseId` e, em atraso, `overdueSince` e `graceEndsAt`) |
| POST | `agents/{id}/subscription` | dono | assina o plano (upgrade, mensal → anual ou primeira assinatura), com pagamento |
| DELETE | `agents/{id}/subscription` | dono | cancela; o plano vale até o fim do período pago |
| PUT | `agents/{id}/subscription/card` | dono | troca o cartão das próximas cobranças |

Contrato completo em [`specs/028-agent-plans/contracts/api.md`](../specs/028-agent-plans/contracts/api.md)
e, para a assinatura, em [`specs/032-asaas-payments/contracts/api.md`](../specs/032-asaas-payments/contracts/api.md).

---

## Tokens

Os tokens valem **só para os modelos da AvaBot**. Agentes com modelos próprios (chave do usuário)
não consomem tokens e o plano não limita o uso deles. Veja [AI_MODELS.md](AI_MODELS.md).

### Tokens mensais do plano

- A cota mensal de cada agente vem do plano (`MonthlyTokens`): 0 no Gratuito e no Basic, 1 milhão no
  Pro, 3 milhões no Business, 5 milhões no Business + BI e 10 milhões no Max.
- A configuração `AvaBotModels:MonthlyTokenQuota` da feature 027 **foi removida**.
- A renovação continua a da feature 027: dia 1 de cada mês, no horário de Brasília. O saldo mensal
  não acumula.
- **Troca no meio do mês**: a cota do mês corrente passa a ser a do plano novo, e o consumo do mês
  fica. Saldo mensal = max(0, cota nova − consumo do mês). Descer de plano não devolve nem cobra
  nada.

### Tokens avulsos

- O dono adiciona um pacote de **1 milhão**, **5 milhões** ou **10 milhões** de tokens, em qualquer
  plano, no cartão **Tokens avulsos** de **Modelos de IA** (modo AvaBot).
- **Preço**: US$ 0,90 por milhão de tokens (custo de US$ 0,30 por milhão × 3), convertido pela
  cotação fixa da configuração (padrão R$ 5,50) e arredondado para o centavo: **R$ 24,75** (5
  milhões) e **R$ 49,50** (10 milhões). O pacote de 1 milhão (R$ 4,95) fica **indisponível**, porque o
  Asaas não aceita cobranças abaixo de R$ 5,00. Fórmula e configuração em
  [PAYMENTS.md](PAYMENTS.md#preço-dos-pacotes-de-tokens).
- O pagamento é por PIX, boleto ou cartão de crédito. O crédito entra **só na confirmação** (no
  cartão aprovado, na hora) e vale já na mensagem seguinte.
- O saldo avulso fica no agente (`avabot_agents.extra_token_balance`) e **não expira** na virada do
  mês.
- Cada pacote fica no registro `avabot_agent_token_packs` (tokens, quem adicionou e quando) e no
  histórico de compras, com o valor cobrado. O dono recebe o email `tokens-purchased` na confirmação.
- No Gratuito e no Basic, que não recebem tokens mensais, os pacotes avulsos são o único jeito de
  usar os modelos da AvaBot. Sem saldo, o painel avisa: "Este plano não inclui tokens. Adicione
  tokens avulsos ou use modelos próprios.".

### Ordem de consumo

O consumo sai **primeiro do saldo mensal** e, quando ele acaba, **do saldo avulso**:

```mermaid
flowchart TD
    msg([Mensagem a um agente no modo AvaBot]) --> check{Saldo mensal ou saldo avulso maior que zero?}
    check -->|Não| unavailable([Sistema não disponível no momento. Tente novamente mais tarde.])
    check -->|Sim| call[Chamada ao provedor]
    call --> monthly[Soma os tokens da rodada ao consumo do mês]
    monthly --> excess{Consumo do mês passou da cota mensal?}
    excess -->|Não| done([Resposta entregue])
    excess -->|Sim| extra[Desconta o excedente do saldo avulso]
    extra --> done
```

- Uma resposta que começou com saldo termina inteira (regra da feature 027). O saldo avulso pode
  ficar negativo por essa margem, e o próximo pacote cobre.
- Sem saldo mensal nem avulso, todos os canais respondem a mensagem de indisponível da feature 027.

### Onde o saldo aparece

- **Modelos de IA** e **Dashboard**: "Tokens do plano: 1.200.000 de 3.000.000 restantes" e "Tokens
  avulsos: 4.200.000". A barra mostra só o saldo mensal.
- `GET agents/{id}/token-quota` traz `monthlyQuotaTokens`, `monthlyUsedTokens`,
  `monthlyRemainingTokens`, `extraTokens` e `remainingTokens` (mensal restante + avulso). `status` é
  `exhausted` quando `remainingTokens` ≤ 0, e `low` abaixo de 10% da cota mensal sem saldo avulso.

| Método | Rota | Quem | Descrição |
|---|---|---|---|
| GET | `agents/{id}/token-packs` | membros | últimos 50 pacotes, mais recentes primeiro |
| POST | `agents/{id}/token-packs` | dono | `{ "tokens": 5000000, "payment": { ... } }`; fora da lista ou abaixo do mínimo → 400; cria a compra e a cobrança e responde 201 com `PaymentCheckoutInfo`; credita e envia o email `tokens-purchased` só na confirmação |

---

## Histórico de compras

Feature 031. Cada troca de plano e cada compra de tokens avulsos vira uma **compra**, ligada ao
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
usam o `plan-changed` com o rótulo "Renovação do plano". Os dois levam a `/admin/plan` e `/admin/purchases`. Uma falha no email não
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
    { "Key": "free",        "Name": "Gratuito",      "MonthlyPrice": 0,    "AnnualDiscountPercent": 0,  "MonthlyTokens": 0,        "CustomBranding": false, "Telegram": false, "Whatsapp": false, "PowerBI": false, "Mcp": false, "Active": true, "Order": 1 },
    { "Key": "basic",       "Name": "Basic",         "MonthlyPrice": 120,  "AnnualDiscountPercent": 20, "MonthlyTokens": 0,        "CustomBranding": true,  "Telegram": false, "Whatsapp": false, "PowerBI": false, "Mcp": false, "Active": true, "Order": 2 },
    { "Key": "pro",         "Name": "Pro",           "MonthlyPrice": 490,  "AnnualDiscountPercent": 20, "MonthlyTokens": 1000000,  "CustomBranding": true,  "Telegram": true,  "Whatsapp": false, "PowerBI": false, "Mcp": false, "Active": true, "Order": 3 },
    { "Key": "business",    "Name": "Business",      "MonthlyPrice": 990,  "AnnualDiscountPercent": 20, "MonthlyTokens": 3000000,  "CustomBranding": true,  "Telegram": true,  "Whatsapp": true,  "PowerBI": false, "Mcp": true,  "Active": true, "Order": 4 },
    { "Key": "business_bi", "Name": "Business + BI", "MonthlyPrice": 1990, "AnnualDiscountPercent": 20, "MonthlyTokens": 5000000,  "CustomBranding": true,  "Telegram": true,  "Whatsapp": true,  "PowerBI": true,  "Mcp": true,  "Active": true, "Order": 5 },
    { "Key": "max",         "Name": "Max",           "MonthlyPrice": 2500, "AnnualDiscountPercent": 20, "MonthlyTokens": 10000000, "CustomBranding": true,  "Telegram": true,  "Whatsapp": true,  "PowerBI": true,  "Mcp": true,  "Active": true, "Order": 6 }
  ]
}
```

| Campo | Conteúdo |
|---|---|
| `TokenPacks` | tamanhos dos pacotes de tokens avulsos aceitos |
| `Key` | chave estável gravada no agente (`plan_key`); nunca mude a chave de um plano em uso |
| `Name` | nome exibido no painel e nas mensagens de recusa |
| `MonthlyPrice` | preço mensal em reais (BRL), ≥ 0 |
| `AnnualDiscountPercent` | desconto do ciclo anual, de 0 a 100 |
| `MonthlyTokens` | cota mensal dos modelos da AvaBot, ≥ 0 |
| `CustomBranding`, `Telegram`, `Whatsapp`, `PowerBI`, `Mcp` | recursos liberados |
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
- **Mudar tokens mensais**: edite `MonthlyTokens`. Vale para a linha de cada mês quando ela nasce; o
  mês corrente de quem já tem linha só muda numa troca de plano.
- **Mudar recursos**: ligue ou desligue os booleanos. A regra vale na próxima requisição depois do
  reinício. Desligar um recurso tem o mesmo efeito de descer de plano: para de funcionar, mas a
  configuração dos agentes fica guardada.
- **Retirar um plano**: use `"Active": false`. **Nunca remova o item** da lista: os agentes que já
  estão nele dependem da chave para manter as regras. O plano retirado some do cadastro e da troca,
  e quem já está nele continua com as mesmas regras e vê o selo "Plano retirado". `free` e `max` não
  podem ser retirados.
- **Mudar pacotes avulsos**: edite `TokenPacks`. Os pacotes já creditados não mudam. O preço de cada
  pacote vem da seção `Payments` (custo, multiplicador e cotação), descrita em
  [PAYMENTS.md](PAYMENTS.md#configuração).

Para sobrescrever só num ambiente, use o `appsettings.<Ambiente>.json` ou variáveis no formato
`Plans__Items__2__MonthlyPrice=500` (índice da lista, a partir de 0).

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

Saldo mensal e avulso do mês corrente por agente:

```sql
SELECT a.agent_id, a.name, a.plan_key,
       b.quota_tokens, b.used_tokens,
       GREATEST(0, b.quota_tokens - b.used_tokens) AS saldo_mensal,
       a.extra_token_balance AS saldo_avulso
FROM avabot_agents a
LEFT JOIN avabot_agent_token_balances b
       ON b.agent_id = a.agent_id
      AND b.period_start = date_trunc('month', now() at time zone 'utc' - interval '3 hours')::date
ORDER BY a.agent_id;
```

Pacotes avulsos adicionados:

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
- Emails transacionais: [EMAILS.md](EMAILS.md)
- Modelos de IA e cota: [AI_MODELS.md](AI_MODELS.md)
- Consumo de tokens: [TOKEN_USAGE.md](TOKEN_USAGE.md)
- MCP: [MCP_SETUP.md](MCP_SETUP.md)
