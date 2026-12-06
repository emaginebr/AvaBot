# Contrato: configuração por ambiente

## Backend (`backend/AvaBot.API`)

| Chave | appsettings.json (padrão) | Homolog | Production |
|---|---|---|---|
| `Telegram:WebhookBaseUrl` (**nova**) | `https://avabot.net/api/telegram` | `https://homolog.avabot.net/api/telegram` | padrão |
| `WppConnect:BaseUrl` | — | `http://wppconnect-indisponivel.invalid:21465` (ConfigMap da base) | igual |
| Swagger / CORS `AllowAnyOrigin` | — | desligados | desligados |

- O `TelegramService` registra o webhook em `{Telegram:WebhookBaseUrl}/{slug}` e não usa mais
  constante. A URL final em produção continua a mesma de hoje.
- Na subida, a API registra `Ambiente: {EnvironmentName}`.

## Frontend (`frontend/`, variáveis de build)

| Variável | Produção | Homolog | Efeito |
|---|---|---|---|
| `VITE_API_URL` | `https://avabot.net/api` | `https://homolog.avabot.net/api` | chamadas do painel e padrão do widget |
| `VITE_WS_URL` | `wss://avabot.net/api` | `wss://homolog.avabot.net/api` | chat e padrão do widget |
| `VITE_APP_ENV` (**nova**) | vazia | `homolog` | faixa "Homologação"; `noindex` + `robots.txt` |

- O widget usa `apiUrl`/`wsUrl` passados por quem embute. Na falta deles, usa `VITE_API_URL` e
  `VITE_WS_URL`, e só depois `https://avabot.net/api`.
- Com `VITE_APP_ENV` vazia, o `index.html` e o DOM saem iguais aos de hoje.
