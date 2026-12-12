# Contrato de API — Feature 039

Envelope `Result<T>` (`sucesso`, `mensagem`, `dados`, `erros`) como no resto da API.

## `PUT agents/{id}` (existente)

Corpo `AgentInsertInfo` ganha campos opcionais:

```json
{
  "widgetColor": "#0f766e",
  "widgetAvatarStyle": 3,
  "widgetAllowClose": true,
  "widgetGreeting": "Oi! Quer ajuda com seu pedido?"
}
```

- Ausentes no corpo: mantêm o valor atual (clientes antigos, como o MCP, não apagam a aparência).
- `widgetColor` / `widgetGreeting` vazios: voltam ao padrão (`null`).
- Erros de validação: `400` com as mensagens do `data-model.md`.
- Permissão: a mesma de editar o agente. Sem regra de plano.

## `GET agents` (lista do painel, existente)

Cada `AgentInfo` da lista traz `widgetColor` (`string|null`), `widgetAvatarStyle` (1–3), `widgetAllowClose`,
`widgetGreeting` (`string|null`).

## `GET agents/{slug}/chat-config` (anônima, existente)

`AgentChatConfigInfo` ganha campos já resolvidos com os padrões:

```json
{
  "slug": "ava",
  "displayName": "Ava",
  "imageUrl": "/agents/ava/image?v=…",
  "collectName": true,
  "collectEmail": false,
  "collectPhone": false,
  "color": "#3668fc",
  "avatarStyle": "large",
  "allowClose": false,
  "greeting": "Olá! Como posso ajudar?"
}
```

- Header `Cache-Control: public, max-age=60`.
- Agente suspenso ou congelado: resposta atual (`sucesso: false`), sem campos de aparência.
- Nunca traz plano, dono, membros ou credenciais (FR-015).

## Código de instalação (`widget.js`)

```html
<script src="https://avabot.net/widget.js" data-agent="SLUG" async></script>
```

- Inicializa sozinho com `document.currentScript.dataset.agent`.
- API: `${origem do script}/api`; WebSocket: mesma origem com `wss:`.
- `window.Avabot.init(options)` (código antigo): usa `slug`, `apiUrl` e `wsUrl`; ignora `greeting`,
  `color`, `agentAvatar` e `avatarImage`.
- Uma instância por página: se `#avabot-widget-host` já existe, a segunda chamada é ignorada.
- `window.Avabot.destroy()` continua existindo.
