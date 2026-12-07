# Contratos da API: modelos de IA, cota e chat no painel (027)

Todas as respostas usam o envelope `Result<T>` (`sucesso`, `mensagem`, `erros`, `dados`) e JSON em
camelCase. As rotas de agente exigem JWT e que o usuário seja membro do agente. Para um não-membro,
a resposta é 404, como nas rotas atuais (feature 023). Nenhuma resposta devolve chave de API.

## `GET /ai/catalog`

Catálogo para montar a tela. `[Authorize]`.

```json
{
  "providers": [
    { "provider": "openai", "label": "OpenAI (ChatGPT)", "models": ["gpt-5.4", "gpt-5.4-mini"],
      "requiresApiFormat": false },
    { "provider": "qwen", "label": "Qwen", "models": ["qwen-plus", "qwen3-max", "qwen-flash"],
      "requiresApiFormat": true,
      "defaultUrls": { "openai": "https://dashscope-intl.aliyuncs.com/compatible-mode/v1",
                       "anthropic": "https://dashscope-intl.aliyuncs.com/apps/anthropic" } },
    { "provider": "claude", "label": "Claude", "models": ["claude-sonnet-5-5", "claude-opus-5-5"],
      "requiresApiFormat": false }
  ],
  "avabot": { "provider": "qwen", "model": "qwen-plus", "configured": true },
  "defaultSystemPrompt": "Você é ..."
}
```

`avabot.configured` é `false` quando falta `AvaBotModels:ApiKey`. O valor da chave nunca é exposto.

## `GET /agents/{id}/ai-config`

```json
{
  "agentId": 12,
  "systemPrompt": "…",
  "mode": "avabot",
  "provider": null,
  "model": null,
  "apiFormat": null,
  "baseUrl": null,
  "hasApiKey": false,
  "quota": {
    "appliesToAgent": true,
    "periodStart": "2026-12-01",
    "renewsAt": "2027-01-01",
    "quotaTokens": 1000000,
    "usedTokens": 312400,
    "remainingTokens": 687600,
    "blockedMessages": 0,
    "status": "ok"
  }
}
```

- `mode`: `avabot` | `own`. `provider`: `openai` | `qwen` | `claude`. `apiFormat`: `openai` |
  `anthropic`.
- `quota.status` é `ok`, `low` (abaixo de 10% da cota) ou `exhausted`.
- No modo `own`, `quota.appliesToAgent` é `false` e os números do mês continuam informativos.

## `PUT /agents/{id}/ai-config`

```json
{
  "systemPrompt": "…",
  "mode": "own",
  "provider": "qwen",
  "model": "qwen-plus",
  "apiFormat": "anthropic",
  "baseUrl": "https://dashscope-intl.aliyuncs.com/apps/anthropic",
  "apiKey": "sk-…",
  "removeApiKey": false
}
```

Validação (FluentValidation, 400 com `erros`):

| Regra | Mensagem |
|---|---|
| `systemPrompt` vazio ou com mais de 20.000 caracteres | "Informe o prompt de sistema (até 20.000 caracteres)." |
| `mode = own` sem `provider` | "Escolha o provedor." |
| `model` fora da lista do provedor, exceto se for o modelo atual do agente | "Escolha um modelo da lista." |
| `provider = qwen` sem `apiFormat` | "Escolha o tipo de URL do Qwen." |
| `baseUrl` informada e não `https://` absoluta | "Informe uma URL https válida." |
| `mode = own` sem chave nova e sem chave salva do mesmo provedor | "Informe a chave de API." |

Efeitos:
- Uma `apiKey` informada é cifrada e substitui a anterior.
- `removeApiKey` apaga a chave salva.
- Trocar o provedor sem `apiKey` apaga a chave salva. Pelas regras acima, isso só passa se o modo
  for `avabot`.
- A resposta é igual à do `GET`.

## `POST /agents/{id}/ai-config/test`

Testa a conexão sem consumir a cota (FR-010). O corpo é o mesmo do `PUT`, sem `systemPrompt`. Sem
`apiKey`, usa a chave salva, se for do mesmo provedor. No modo `avabot`, testa a configuração do
sistema.

```json
{ "success": true, "message": "Conexão bem-sucedida com qwen-plus." }
```

- Faz uma chamada mínima (`max_tokens` 1) ao modelo e registra o usage com o tipo `AgentTest`, sem
  débito.
- Em erro, devolve `success: false` com mensagem amigável: "Chave recusada pelo provedor.",
  "Modelo não encontrado.", "URL inacessível." ou "Este modelo não suporta ferramentas." (quando o
  Power BI está ativo).
- Substitui `POST /agents/{id}/openai/diagnose`, que é removido.

## `GET /agents/{id}/token-quota`

Devolve só o bloco `quota` do `ai-config`, para o dashboard.

## Mudanças em rotas existentes

- **`POST /agents` e `PUT /agents/{id}`** (`AgentInsertInfo`): saem `systemPrompt`, `chatModel`,
  `openAIApiKey` e `removeOpenAIApiKey`.
  - Na criação, o agente nasce em `ai_mode = avabot` com o prompt padrão.
  - Campos antigos enviados por clientes velhos são ignorados.
- **`AgentInfo`**: saem `systemPrompt`, `chatModel` e `hasOpenAIApiKey`; entram `aiMode`,
  `aiProvider` e `aiModel` (efetivos; no modo AvaBot, os do sistema).
- **`POST /agents/{id}/test`**: sem saldo, devolve 503 com `mensagem` "Sistema não disponível no
  momento. Tente novamente mais tarde." e `erros: ["token_quota_exhausted"]`. Configuração da
  AvaBot ausente dá `["avabot_models_not_configured"]`.
- **`POST /sessions/agents/{slug}`**: aceita `channel: "panel"` quando chamado com JWT de membro do
  agente. Nesse caso, nome e email vêm da conta e a coleta é dispensada.
- **`GET /sessions/agents/{agentId}`**: cada sessão traz `channel` (`web`, `widget`, `telegram`,
  `whatsapp`, `panel` ou `null`).

## WebSocket `/ws/chat`

- O parâmetro `channel` aceita `panel`, além de `widget`. Sem o parâmetro, o canal é `web`.
- Sem saldo ou sem configuração da AvaBot, o servidor envia a mensagem de erro já usada hoje
  (`type: "error"`) com o texto "Sistema não disponível no momento. Tente novamente mais tarde." e
  encerra a resposta. A conexão continua aberta.

## MCP

- `criar_agente`: perde `chatModel`, mantém `systemPrompt` opcional (vazio = padrão) e cria no modo
  AvaBot.
- `atualizar_agente`: perde `chatModel` e `systemPrompt`.
- `obter_modelos_ia` (nova): devolve o mesmo que `GET ai-config`, com `hasApiKey` e sem a chave.
- `atualizar_modelos_ia` (nova): `systemPrompt`, `mode`, `provider`, `model`, `apiFormat` e
  `baseUrl`, **sem chave**. Mudar para `own` sem chave salva do provedor é recusado com
  "Informe a chave de API no painel, em Modelos de IA."
- `testar_agente`: sem saldo, devolve o texto de sistema não disponível.
