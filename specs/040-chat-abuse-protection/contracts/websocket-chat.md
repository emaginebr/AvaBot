# Contrato: conversa em tempo real `/ws/chat/{slug}`

## Conexão

```
GET /ws/chat/{slug}?channel=widget[&sessionId={id}&resumeToken={guid}]
GET /ws/chat/{slug}?channel=panel&sessionId={id}&access_token={jwt}      (painel, feature 029)
```

| Situação | Resposta (antes do upgrade) |
|---|---|
| Agente não existe | `404` (como hoje) |
| `sessionId` público sem `resumeToken`, com token errado, de outro agente ou encerrado | **`404`** (mesma resposta em todos os casos) — entrega A |
| Sessão do painel sem JWT da pessoa que a abriu, ou de outro agente | `401` / `404` |
| Origem com 5 conexões abertas | **`429`** — entrega B |
| Sessão já com conexão aberta | aceita; a conexão antiga recebe close `1008` ("conversa aberta em outra aba") — entrega A |

## Mensagens do servidor (novas)

Recusas não fecham a conexão e não consomem tokens:

```json
{ "type": "refused", "reason": "rate", "message": "Você enviou muitas perguntas seguidas. Aguarde um minuto e tente de novo." }
{ "type": "refused", "reason": "session_total", "message": "Esta conversa atingiu o limite de perguntas. Inicie uma nova conversa mais tarde." }
{ "type": "refused", "reason": "size", "message": "Sua pergunta passou de 2.000 caracteres. Resuma e envie de novo." }
{ "type": "refused", "reason": "daily_cap", "message": "O atendimento está indisponível no momento. Tente novamente mais tarde." }
{ "type": "error", "message": "Mensagem inválida." }
```

- `refused` é novo; o widget e o chat do painel mostram `message` como aviso do sistema, sem bolha da IA.
- Saldo esgotado continua com o comportamento atual (`TokenQuotaExceededException` → mensagem de indisponibilidade).
- Frame acima de `MaxFrameBytes` ou JSON inválido → `error`, conexão continua aberta.

## `identify` (caminho legado, sem `sessionId`)

Continua criando sessão, sujeito ao limite de sessões por origem; acima do limite: `refused`
`sessions_per_origin` e a conexão é fechada.
