# Contrato: API HTTP

## `POST sessions/agents/{slug}` (existente)

- Novo: acima de 20 sessões/hora da mesma origem no agente → `429`
  `Result.Failure("Muitas conversas iniciadas. Tente novamente mais tarde.")`.
- Grava `client_ip`, `user_agent`, `origin_site` na sessão (canal público).
- Resposta inalterada (`resumeToken` já vem no corpo).

## `POST whatsapp/{slug}/webhook?token={secret}` (existente)

- Sem `token` ou com token diferente de `whatsapp_webhook_secret` (comparação em tempo constante) → `401`, sem
  processar nem logar o payload. Agente sem segredo gravado → `401`.
- Com token correto → como hoje.
- `POST whatsapp/{slug}/...` que registra a sessão WPP passa a gerar o segredo e montar a URL com `?token=`.

## `GET agents/{id}/chat-protection` (novo, membro do agente)

```json
{
  "dailyCapPercent": 10,
  "isDefaultCap": true,
  "dailyCapTokens": 200000,
  "todayPublicTokens": 15320,
  "capReachedToday": false
}
```

## `PUT agents/{id}/chat-protection` (novo, só dono)

```json
{ "dailyCapPercent": 25 }      // 1..100, ou null para voltar ao padrão
```
- Fora de 1–100 → `400` (FluentValidation). Não dono → `403`. Vale na próxima pergunta.

## `GET agents/{id}/chat-blocks?days=30` (novo, membro do agente)

```json
{
  "today": { "total": 12, "byReason": { "rate": 10, "size": 2 }, "byChannel": { "widget": 12 } },
  "last30Days": { "total": 340, "byReason": { "...": 0 }, "byChannel": { "...": 0 } }
}
```

## MCP

Sem ferramenta nova. `obter_agente` passa a trazer `dailyCapPercent` (leitura); alterar fica no painel.
