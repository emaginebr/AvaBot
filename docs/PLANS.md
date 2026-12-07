# Planos dos agentes

> Catálogo de planos, o que cada plano libera, troca de plano, tokens mensais e avulsos, imagem do
> agente e como ajustar o catálogo na configuração (feature 028).

**Created:** 2026-12-07
**Last Updated:** 2026-12-07

---

## Visão geral

Cada agente tem um **plano**. O plano define o que o agente pode fazer:
- personalizar o nome e a imagem;
- receber tokens mensais dos modelos da AvaBot;
- usar as integrações (Telegram, WhatsApp, Power BI e MCP).

O plano é **por agente**, não por conta. Uma conta pode ter agentes em planos diferentes, e não há
limite de agentes no Gratuito.

> **Não há cobrança nesta fase.** Os preços aparecem no painel para quando a cobrança existir, mas
> escolher ou trocar o plano vale na hora, sem pagamento, nota fiscal nem bloqueio por falta de
> pagamento. Os pacotes de tokens avulsos também são creditados na hora, sem preço.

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
  o ciclo. Nesta fase ela é só informativa.

### O que cada plano inclui

| Recurso | Gratuito | Basic | Pro | Business | Business + BI | Max |
|---|---|---|---|---|---|---|
| Nome e imagem próprios | — ("Ava" e imagem padrão) | ✓ | ✓ | ✓ | ✓ | ✓ |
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
| `CustomBranding` (nome e imagem) | Basic |
| `Telegram` | Pro |
| `Whatsapp` | Business |
| `Mcp` | Business |
| `PowerBI` | Business + BI |

---

## Escolha do plano no cadastro

Ao criar um agente (`/admin/agents/new`), o primeiro cartão é **Plano**:
- alternância "Mensal" / "Anual (20% de desconto)";
- um cartão por plano ativo, com preço, tokens do mês e o que inclui;
- nenhum plano pré-selecionado. Salvar sem escolher mostra "Escolha um plano.";
- aviso fixo: "Nesta fase não há cobrança: o plano vale assim que você salvar."

No **Gratuito**, o campo Nome fica desabilitado com "Ava" e o envio de imagem some. O nome enviado
é ignorado e o agente nasce "Ava". O endereço público continua único (`ava`, `ava-2`...).

Um agente com tokens mensais no plano já nasce com o saldo do mês igual à cota do plano.

Pela API, `POST /agents` exige `planKey` (plano ativo) e `billingCycle` (`monthly` ou `annual`).
Pelo MCP, `criar_agente` exige `plano` e aceita `ciclo` (`mensal` ou `anual`, padrão `mensal`).

---

## Regras por recurso

As regras valem igualmente no painel, na API, no MCP e nos webhooks. Um único serviço
(`IAgentPlanPolicy`) decide, e a mensagem de recusa é sempre a mesma:

> O plano {atual} não inclui {recurso}. Disponível a partir do plano {mínimo}.

Exceção: no Gratuito, alterar nome ou imagem responde "O plano Gratuito não permite alterar o nome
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
mostra o plano atual, o ciclo, a data de renovação e o histórico (Data, De, Para, Ciclo, Por).

- **Só o dono** troca o plano. Os membros veem o plano atual e a nota "Só o dono do agente pode
  trocar o plano."; pela API, recebem 403 "Só o dono do agente pode fazer isso.".
- **Vale na hora**, sem pagamento. As travas do painel mudam assim que a troca termina.
- **Subir de plano** libera os recursos e muda a cota do mês para a do plano novo.
- **Descer de plano** exige **confirmação**. Antes de trocar, o painel consulta o que será
  desligado (`GET agents/{id}/plan/preview`) e mostra, por exemplo: "Serão desligados: Telegram,
  Power BI, MCP. As configurações ficam guardadas e voltam se você mudar de plano de novo.". Pela
  API, `PUT agents/{id}/plan` sem `confirm: true` responde **409** com `dados.lostFeatures`.
- Só entram na lista os recursos que o agente usa de fato: Telegram com token, WhatsApp com sessão,
  Power BI ligado, nome ou imagem próprios, e o MCP sempre que o plano atual o inclui.
- **A configuração fica guardada.** Tokens do Telegram, sessão do WhatsApp, conexão do Power BI,
  nome e imagem continuam no banco. Ao voltar a um plano que inclua o recurso, tudo volta a funcionar
  sem ser refeito.
- **Para o Gratuito**: o agente passa a aparecer como "Ava", com a imagem padrão. O nome e a imagem
  escolhidos não são apagados e voltam quando ele sai do Gratuito. O endereço público (slug) não
  muda.
- **Só o ciclo** (mensal ↔ anual, mesmo plano): muda o ciclo e recomeça a contagem da renovação.
- Toda escolha ou troca fica no histórico (`avabot_agent_plan_changes`): plano anterior, plano novo,
  ciclo, quem trocou e quando.
- Um plano retirado do catálogo não aparece para troca. O agente que já está nele mostra o selo
  "Plano retirado" e continua com as mesmas regras.

| Método | Rota | Quem | Descrição |
|---|---|---|---|
| GET | `plans` | anônimo | catálogo de planos ativos e pacotes de tokens |
| GET | `agents/{id}/plan` | membros | plano atual, ciclo, datas, `canChange`, `planActive` e histórico |
| GET | `agents/{id}/plan/preview?planKey=&billingCycle=` | dono | o que a troca faria, sem trocar |
| PUT | `agents/{id}/plan` | dono | troca (`planKey`, `billingCycle`, `confirm`) |

Contrato completo em [`specs/028-agent-plans/contracts/api.md`](../specs/028-agent-plans/contracts/api.md).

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
- O crédito é imediato e vale já na mensagem seguinte. Nesta fase não há cobrança.
- O saldo avulso fica no agente (`avabot_agents.extra_token_balance`) e **não expira** na virada do
  mês.
- Cada pacote fica no histórico (`avabot_agent_token_packs`): tokens, quem adicionou e quando.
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
| POST | `agents/{id}/token-packs` | dono | `{ "tokens": 5000000 }`; fora da lista → 400 "Escolha um pacote da lista." |

---

## Imagem do agente

- Nos planos com nome e imagem próprios (Basic em diante), o dono envia uma imagem no cartão de
  identidade do agente: **PNG, JPG ou WebP, até 2 MB**. O tipo é conferido pelos bytes do arquivo,
  não pela extensão.
- Recusas: "Envie uma imagem PNG, JPG ou WebP." e "A imagem deve ter até 2 MB.".
- A imagem aparece no chat do site, no widget, no chat do dashboard e nas listas de agentes. Sem
  imagem, ou no Gratuito, aparece a imagem padrão da Ava (`/images/ava-default.png`).
- A imagem fica no PostgreSQL (`avabot_agent_images`, uma por agente).
- `AgentInfo` e `chat-config` trazem `displayName` (o nome exibido: "Ava" no Gratuito) e `imageUrl`
  (nulo = imagem padrão). O `chat-config` público nunca mostra o plano.

| Método | Rota | Quem | Descrição |
|---|---|---|---|
| PUT | `agents/{id}/image` | dono | envia a imagem (`multipart/form-data`, campo `file`) |
| DELETE | `agents/{id}/image` | dono | remove a imagem e volta à padrão |
| GET | `agents/{slug}/image` | anônimo | bytes da imagem, com `ETag` e cache de 5 minutos; 404 sem imagem, com agente suspenso ou no Gratuito |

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

- **Mudar preço ou desconto**: edite `MonthlyPrice` ou `AnnualDiscountPercent`. Nesta fase não muda
  nada nos agentes existentes, porque não há cobrança; só os valores exibidos.
- **Mudar tokens mensais**: edite `MonthlyTokens`. Vale para a linha de cada mês quando ela nasce; o
  mês corrente de quem já tem linha só muda numa troca de plano.
- **Mudar recursos**: ligue ou desligue os booleanos. A regra vale na próxima requisição depois do
  reinício. Desligar um recurso tem o mesmo efeito de descer de plano: para de funcionar, mas a
  configuração dos agentes fica guardada.
- **Retirar um plano**: use `"Active": false`. **Nunca remova o item** da lista: os agentes que já
  estão nele dependem da chave para manter as regras. O plano retirado some do cadastro e da troca,
  e quem já está nele continua com as mesmas regras e vê o selo "Plano retirado". `free` e `max` não
  podem ser retirados.
- **Mudar pacotes avulsos**: edite `TokenPacks`. Os pacotes já creditados não mudam.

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

---

## Referências

- Especificação: [`specs/028-agent-plans/spec.md`](../specs/028-agent-plans/spec.md)
- Decisões técnicas: [`research.md`](../specs/028-agent-plans/research.md)
- Modelo de dados: [`data-model.md`](../specs/028-agent-plans/data-model.md)
- Contratos: [API](../specs/028-agent-plans/contracts/api.md) e [UI](../specs/028-agent-plans/contracts/ui.md)
- Modelos de IA e cota: [AI_MODELS.md](AI_MODELS.md)
- Consumo de tokens: [TOKEN_USAGE.md](TOKEN_USAGE.md)
- MCP: [MCP_SETUP.md](MCP_SETUP.md)
