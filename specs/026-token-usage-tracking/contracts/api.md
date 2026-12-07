# Contrato da API: resumo de consumo de tokens (026)

## `GET /usage/summary?days={7|14|30}`

- **Auth**: `[Authorize]` (JWT do painel). Não há acesso anônimo (FR-018).
- **Escopo**: soma os agentes de que o usuário logado (`User.GetUserId()`) é membro (FR-017).
- **Controller**: `UsageController` (novo); serviço: `AiUsageQueryService`.

### Parâmetros

| Nome | Onde | Regra |
|---|---|---|
| `days` | query | obrigatório; só `7`, `14` ou `30`; outro valor → 400 |

### Janela

- O período atual vai de `hoje − (days − 1)` até `hoje`, em dias de America/Sao_Paulo (UTC−3),
  e inclui o dia de hoje até o momento da consulta.
- O período anterior é formado pelos `days` dias imediatamente antes.

### 200 OK

```json
{
  "sucesso": true,
  "mensagem": null,
  "dados": {
    "days": 14,
    "from": "2026-11-24",
    "to": "2026-12-07",
    "total": {
      "inputTokens": 1250340,
      "outputTokens": 182004,
      "totalTokens": 1432344,
      "requests": 3120
    },
    "previousTotalTokens": 1279000,
    "changeRatio": 0.1199,
    "daily": [
      { "date": "2026-11-24", "inputTokens": 80211, "outputTokens": 11020, "totalTokens": 91231, "requests": 201 }
    ],
    "byAgent": [
      { "agentId": 3, "agentName": "Atendimento", "totalTokens": 900000, "share": 0.6283 }
    ],
    "byType": [
      { "type": "chat", "totalTokens": 1100000, "share": 0.768 },
      { "type": "searchRewrite", "totalTokens": 60000, "share": 0.0419 },
      { "type": "agentTest", "totalTokens": 200000, "share": 0.1396 },
      { "type": "knowledgeIngestion", "totalTokens": 72344, "share": 0.0505 }
    ]
  }
}
```

### Regras dos campos

**`daily`**
- Tem sempre `days` itens, em ordem crescente de data.
- Os dias sem consumo vêm zerados (FR-011).

**`changeRatio`**
- Calculado como `(total − anterior) / anterior`.
- É `null` quando `previousTotalTokens` = 0 (FR-010).

**`byAgent`**
- Vem em ordem decrescente de `totalTokens` e só inclui agentes com consumo no período.
- Inclui agentes suspensos que tiveram consumo.

**`byType`**
- Usa os nomes camelCase dos valores de `AiUsageType`.
- Só inclui tipos com consumo no período.

**Totais de tokens**
- `totalTokens` = `inputTokens` + `outputTokens`.
- Registros com tokens nulos entram só em `requests`.

**Formato**
- Os números são inteiros (`long`).
- `share` e `changeRatio` são frações.
- As datas seguem `yyyy-MM-dd`.

### Erros

| Status | Quando | Corpo |
|---|---|---|
| 400 | `days` ausente ou fora de 7/14/30 | `{ "sucesso": false, "mensagem": "Período inválido. Use 7, 14 ou 30 dias.", "dados": null }` |
| 401 | sem token ou token inválido | padrão do JwtBearer |
| 500 | falha inesperada | padrão do projeto (`StatusCode(500, ex.Message)`) |

### DTOs (`AvaBot.DTO`, `[JsonPropertyName]` em camelCase)

```text
TokenUsageSummaryInfo   { Days, From, To, Total, PreviousTotalTokens, ChangeRatio, Daily, ByAgent, ByType }
TokenUsageTotalInfo     { InputTokens, OutputTokens, TotalTokens, Requests }
TokenUsageDayInfo       { Date, InputTokens, OutputTokens, TotalTokens, Requests }
TokenUsageAgentInfo     { AgentId, AgentName, TotalTokens, Share }
TokenUsageTypeInfo      { Type, TotalTokens, Share }
```

Os types TypeScript espelham os DTOs em `frontend/src/types/tokenUsage.ts`.

## Mudança no WebSocket do chat (canal)

`/ws/chat/{slug}` aceita o parâmetro opcional `channel=widget`. A ausência do parâmetro (ou qualquer
outro valor) vale `Web`. O valor só rotula o registro de consumo (research R6).
