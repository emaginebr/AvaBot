# Contrato da API: Planos dos agentes

Todas as respostas usam o envelope `Result` (`sucesso`, `mensagem`, `erros`, `dados`) e JSON em
camelCase. Rotas autenticadas por JWT, salvo indicação.

## Erro comum: recurso fora do plano

**403**

```json
{
  "sucesso": false,
  "mensagem": "O plano Basic não inclui o Telegram. Disponível a partir do plano Pro.",
  "erros": [ "plan_feature_unavailable" ],
  "dados": { "feature": "telegram", "currentPlan": "basic", "requiredPlan": "pro" }
}
```

`feature`: `customBranding` | `telegram` | `whatsapp` | `powerBI` | `mcp`. Nomes dos recursos na
mensagem: "a personalização de nome e imagem", "o Telegram", "o WhatsApp", "o Power BI", "o MCP".
Exceção: no Gratuito, nome e imagem usam "O plano Gratuito não permite alterar o nome nem a imagem do
agente.".

Ações exclusivas do dono, pedidas por um membro: **403** "Só o dono do agente pode fazer isso.".

## `GET /plans` (anônimo)

Catálogo de planos **ativos**, na ordem de exibição.

```json
{
  "sucesso": true,
  "dados": {
    "plans": [
      {
        "key": "pro",
        "name": "Pro",
        "monthlyPrice": 490.00,
        "annualDiscountPercent": 20,
        "annualMonthlyPrice": 392.00,
        "annualTotalPrice": 4704.00,
        "monthlyTokens": 1000000,
        "customBranding": true,
        "telegram": true,
        "whatsapp": false,
        "powerBI": false,
        "mcp": false
      }
    ],
    "tokenPacks": [ 1000000, 5000000, 10000000 ]
  }
}
```

## `POST /agents` (alterado)

Corpo atual mais:

| Campo | Tipo | Regra |
|---|---|---|
| `planKey` | string | obrigatório; plano ativo — "Escolha um plano." |
| `billingCycle` | `monthly` \| `annual` | obrigatório — "Escolha mensal ou anual." |

No Gratuito, `name` é ignorado e o agente nasce "Ava".

## `PUT /agents/{id}` (alterado)

No Gratuito, mudar `name` → 403 (`customBranding`). Os campos de Telegram (`telegramBotName`,
`telegramBotToken`) só são aceitos com plano que inclui Telegram; sem ele, enviar valor diferente do
atual → 403 (`telegram`).

## `AgentInfo` e `GET /agents/{slug}/chat-config` (alterados)

Campos novos:

```json
{
  "planKey": "max",
  "planName": "Max",
  "billingCycle": "monthly",
  "displayName": "Ava",
  "imageUrl": "/agents/abipesca/image?v=3f2a9c",
  "features": { "customBranding": true, "telegram": true, "whatsapp": true, "powerBI": true, "mcp": true }
}
```

- `displayName`: "Ava" quando o plano não tem `customBranding`; senão, o `name`.
- `imageUrl`: nulo quando não há imagem ou o plano não tem `customBranding` (o cliente usa a padrão).
  O `v` é o início do sha256, para o cache trocar quando a imagem muda.
- `chat-config` (público) traz só `displayName` e `imageUrl`, nunca o plano.

## `GET /agents/{id}/plan`

Membros do agente.

```json
{
  "sucesso": true,
  "dados": {
    "planKey": "business",
    "planName": "Business",
    "billingCycle": "annual",
    "startedAt": "2026-12-07T13:00:00Z",
    "renewsAt": "2027-12-07T13:00:00Z",
    "canChange": true,
    "planActive": true,
    "history": [
      { "fromPlanKey": "basic", "toPlanKey": "business", "billingCycle": "annual", "reason": "changed", "changedBy": "Rodrigo", "createdAt": "2026-12-07T13:00:00Z" }
    ]
  }
}
```

`canChange` = o usuário é o dono. `planActive` = falso se o plano atual foi retirado do catálogo.
`plan` = o mesmo objeto de `GET /plans` para o plano atual, inclusive quando foi retirado (o catálogo
público só lista os ativos); nulo só se a chave não existir mais na configuração.

## `GET /agents/{id}/plan/preview?planKey=basic&billingCycle=monthly`

Dono. O que a troca faria, sem trocar.

```json
{
  "sucesso": true,
  "dados": {
    "lostFeatures": [ "telegram", "powerBI", "mcp" ],
    "newMonthlyTokens": 0,
    "monthlyRemainingAfter": 0,
    "isDowngrade": true
  }
}
```

## `PUT /agents/{id}/plan`

Dono.

```json
{ "planKey": "basic", "billingCycle": "monthly", "confirm": true }
```

- Plano inexistente ou retirado → 400 "Escolha um plano.".
- `lostFeatures` não vazio e `confirm` falso → **409** "Confirme a troca: {lista} serão desligados."
  com `dados.lostFeatures`.
- Sucesso → 200 com o mesmo corpo de `GET /agents/{id}/plan`.

## `GET /agents/{id}/token-quota` (alterado)

`quota` ganha:

```json
{
  "monthlyQuotaTokens": 3000000,
  "monthlyUsedTokens": 3000000,
  "monthlyRemainingTokens": 0,
  "extraTokens": 4200000,
  "remainingTokens": 4200000,
  "status": "ok"
}
```

`remainingTokens` = mensal restante + avulso. `quotaTokens`/`usedTokens` continuam (iguais aos
mensais) para o frontend atual. `status`: `exhausted` quando `remainingTokens` ≤ 0; `low` abaixo de
10% da cota mensal sem avulso.

## `GET /agents/{id}/token-packs`

Membros. `{ "packs": [ { "tokens": 5000000, "addedBy": "Rodrigo", "createdAt": "..." } ] }`, mais
recentes primeiro, até 50.

## `POST /agents/{id}/token-packs`

Dono. `{ "tokens": 5000000 }` — fora da lista → 400 "Escolha um pacote da lista.". Resposta: o
`quota` atualizado.

## `PUT /agents/{id}/image`

Dono; plano com `customBranding`. `multipart/form-data`, campo `file`.

- Tipo diferente de PNG, JPEG, WebP (conferido pelos bytes) → 400 "Envie uma imagem PNG, JPG ou
  WebP.".
- Maior que 2 MB → 400 "A imagem deve ter até 2 MB.".
- Sucesso → 200 com `imageUrl`.

## `DELETE /agents/{id}/image`

Dono. Remove a imagem (volta à padrão). 200 mesmo sem imagem.

## `GET /agents/{slug}/image` (anônimo)

Bytes da imagem com `Content-Type`, `ETag` e `Cache-Control: public, max-age=300`; `If-None-Match`
igual → 304. Sem imagem, agente suspenso ou plano sem `customBranding` → 404.

## Integrações (pontos de entrada existentes)

| Rotas | Recurso exigido |
|---|---|
| `telegram/*` de configuração (`setup`, `webhook`, `regenerate-secret`) | `telegram` |
| `whatsapp/*` de configuração e `whatsapp-access/*` | `whatsapp` |
| `powerbi/*` de configuração | `powerBI` |

Webhooks (Telegram e WhatsApp) com plano sem o recurso: respondem 200 e não processam a mensagem.

## MCP

- Toda ferramenta que recebe `agentId`, exceto as listadas abaixo, exige plano com `mcp`; sem ele,
  erro com a mensagem padrão.
- Exceções: `quem_sou_eu`, `listar_agentes` e `criar_agente`.
- `listar_agentes` ganha `plano` (`key`, `nome`) e `mcp`
  (`true`/`false`) por agente. `quem_sou_eu` não muda.
- `criar_agente` ganha `plano` (obrigatório) e `ciclo` (`mensal` | `anual`, padrão `mensal`); se o
  plano não inclui MCP, a resposta diz: "Agente criado no plano {nome}, que não inclui o MCP: gerencie
  pelo painel."
- Ferramentas de Telegram, WhatsApp e Power BI exigem também o recurso correspondente.
- Nenhuma ferramenta troca plano nem adiciona tokens avulsos.

## Correção de segurança (encontrada durante a 028)

- `GET /agents/{slug}` (anônimo) devolvia o `AgentInfo` completo, inclusive `telegramBotToken`,
  `telegramWebhookSecret` e `whatsappToken`. Passa a devolver o mesmo corpo público de `chat-config`
  (`slug`, `name` = nome exibido, `description`, coleta, `displayName`, `imageUrl`).
- `AgentInfo` (rotas autenticadas) troca `telegramBotToken`, `telegramWebhookSecret` e `whatsappToken`
  por `hasTelegramBotToken`, `hasTelegramWebhookSecret` e `hasWhatsappToken`.
- `PUT /agents/{id}`: `telegramBotToken` vazio mantém o token salvo; `removeTelegramBotToken: true` o
  apaga; um valor novo o substitui.
