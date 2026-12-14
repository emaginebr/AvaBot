# Contrato HTTP: `agents/{id}/chat-protection` (estendido)

Autenticação JWT. Membro lê; só o dono grava (403 para membro, 404 para quem não é membro).

## GET `agents/{id}/chat-protection` → 200

```json
{
  "sucesso": true,
  "dados": {
    "dailyCapPercent": 10, "isDefaultCap": true, "defaultCapPercent": 10,
    "dailyCapTokens": 100000, "todayPublicTokens": 1234, "capReachedToday": false, "canEdit": true,
    "limits": [
      { "key": "questions_per_minute", "value": 10, "isDefault": true, "defaultValue": 10, "min": 1, "max": 60 },
      { "key": "questions_per_session", "value": 100, "isDefault": true, "defaultValue": 100, "min": 10, "max": 1000 },
      { "key": "sessions_per_hour_per_origin", "value": 50, "isDefault": false, "defaultValue": 20, "min": 1, "max": 500 },
      { "key": "connections_per_origin", "value": 5, "isDefault": true, "defaultValue": 5, "min": 1, "max": 50 },
      { "key": "messages_per_minute_per_contact", "value": 10, "isDefault": true, "defaultValue": 10, "min": 1, "max": 60 }
    ]
  }
}
```

## PUT `agents/{id}/chat-protection` → 200 (mesmo corpo do GET)

Estado completo; nulo = padrão.

```json
{
  "dailyCapPercent": null,
  "questionsPerMinute": null,
  "questionsPerSession": null,
  "sessionsPerHourPerOrigin": 50,
  "connectionsPerOrigin": null,
  "messagesPerMinutePerContact": null
}
```

- 400: valor fora da faixa (mensagem com a faixa do campo).
- 403: membro que não é dono.
- 404: agente de outra conta.
- Cada campo que mudou gera uma linha em `avabot_agent_security_changes`.

## GET `agents/{id}/chat-blocks?days=30`

Sem mudança (feature 040).

## MCP `obter_agente`

`AgentMcpInfo` ganha `chatLimits`: lista igual a `limits` acima (só leitura). `dailyCapPercent` continua.
