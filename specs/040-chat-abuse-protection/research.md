# Research: Proteção das conversas contra abuso e esgotamento de tokens

Levantamento do código em 2026-12-13 (branch `040-chat-abuse-protection`). Cada decisão traz o
motivo e as alternativas descartadas.

## R1 — Isolamento da sessão na conversa em tempo real (US1)

**Situação**: `ChatWebSocketHandler.cs:57-69` aceita `sessionId` da query e só confere o JWT quando a
sessão é do painel. Não confere `session.AgentId == agent.AgentId` nem o `ResumeToken`. IDs são
sequenciais.

**Decisão**: sessão pública existente só com `sessionId` **e** `resumeToken` na query, comparados em
tempo constante (`CryptographicOperations.FixedTimeEquals`), e com `session.AgentId == agent.AgentId`
e `EndedAt == null`. Qualquer falha responde **404 antes do upgrade** (mesma resposta para "não
existe", "outro agente" e "token errado", para não confirmar a existência da sessão). O widget já
recebe o `resumeToken` em `POST sessions/agents/{slug}` e em `GET sessions/resume/{slug}`; basta
acrescentá-lo à URL do WebSocket (`useChatWidget.ts`, 3 pontos). Sessões do painel seguem pelo JWT
(feature 029) e também passam a conferir o agente.

**Uma conexão por sessão (FR-004)**: registro em memória `ConcurrentDictionary<long, ActiveConnection>`
(singleton `ChatConnectionRegistry` na API). A nova conexão registra-se e fecha a anterior com
`ClosePolicyViolation` ("conversa aberta em outra aba"). Basta a memória: a API roda com 1 réplica
(`deploy/k8s/avabot/api-deployment.yaml`).

**Caminho legado `identify`** (sessão criada pelo próprio WebSocket, sem `sessionId`): mantido, mas
passa pelo mesmo limite de sessões novas por origem (R3).

**Compatibilidade**: o `widget.js` é servido com `Cache-Control: no-cache` (`frontend/nginx.k8s.conf`),
então os sites passam a usar o widget novo no próximo carregamento. Uma aba aberta antes da publicação
perde a reconexão e é orientada a recarregar. Por isso, API e frontend são publicados juntos.

**Alternativas**: assinar o `sessionId` com HMAC (mais um segredo, sem ganho sobre o `ResumeToken`,
que já é um Guid aleatório); trocar os IDs por Guid (migração grande, e continuaria faltando a
checagem do agente).

## R2 — Autenticidade do webhook do WhatsApp (US2)

**Situação**: `POST whatsapp/{slug}/webhook` sem nenhuma credencial. O webhook é registrado pelo próprio
AvaBot no WPP Connect (`WppConnectService.StartSessionAsync(session, webhookUrl)`).

**Decisão**: segredo por agente, `whatsapp_webhook_secret` (32 bytes aleatórios em base64url), criado
quando o AvaBot registra o webhook, incluído na URL registrada (`.../whatsapp/{slug}/webhook?token=...`)
e conferido em tempo constante. Sem token, ou com token errado: `401`, nada é processado, e o descarte
é logado sem payload. Mesmo padrão do `TelegramWebhookSecret` (feature 003).

**Por que na URL**: o WPP Connect não assina o payload nem permite um header personalizado; a URL do
webhook é o único canal combinado entre as partes. A URL só trafega entre o provedor e o AvaBot, por
HTTPS.

**Religar o WhatsApp**: agentes existentes precisam registrar o webhook de novo (a sessão WPP é
reiniciada), o que gera o segredo. Como o WhatsApp está desligado em produção, não há impacto hoje.

## R3 — Limites de ritmo (US3, US5)

**Decisão**: `System.Threading.RateLimiting` (do runtime do .NET, sem pacote novo), num singleton
`ChatRateLimiter` com `PartitionedRateLimiter` por chave:

| Limite | Chave | Algoritmo | Padrão |
|---|---|---|---|
| Perguntas por sessão | `session:{id}` | `SlidingWindowRateLimiter` (6 segmentos) | 10/min |
| Sessões novas por origem e agente | `start:{agentId}:{ip}` | `FixedWindowRateLimiter` | 20/h |
| Mensagens por chat do Telegram | `tg:{agentId}:{chatId}` | `SlidingWindowRateLimiter` | 10/min |
| Mensagens por número do WhatsApp | `wa:{agentId}:{número}` | `SlidingWindowRateLimiter` | 10/min |
| Conexões simultâneas por origem | `ws:{ip}` | `ConcurrencyLimiter` | 5 |

O **total de 100 perguntas por sessão** não usa memória: conta as mensagens do visitante gravadas no
banco (`ChatMessageRepository.CountBySessionIdAsync`, já existente), para sobreviver a reinícios.

**Onde aplicar**: um ponto só, `ChatService.ProcessMessageAsync`, por onde passam WebSocket, Telegram e
WhatsApp. Antes de gravar a pergunta e de chamar a IA, um `ChatGuard` verifica, nesta ordem:
tamanho → total da sessão → ritmo → teto diário (R4). A recusa lança `ChatRefusedException(reason)`,
mesmo padrão do `TokenQuotaExceededException` que os três canais já tratam. Sessões novas são limitadas
em `SessionController.StartSession` e no `identify` do WebSocket; conexões simultâneas, no handler do
WebSocket, antes do upgrade (`429`).

**Avisos nos canais de mensagem (FR-012)**: no Telegram e no WhatsApp, o aviso "aguarde" sai no máximo
uma vez por janela por contato (entrada no `IMemoryCache` com a duração da janela).

**Configuração (FR-013)**: seção `ChatLimits` no `appsettings.json` (`IOptions<ChatLimitsSettings>`),
mudável por variável de ambiente no ConfigMap, sem nova versão.

**Alternativas**: middleware `AddRateLimiter` do ASP.NET (só vê requisições HTTP, não as mensagens
dentro do WebSocket nem o chat/número dentro do payload dos webhooks); Redis (dependência nova; com
1 réplica não há ganho; a spec aceita contagem por instância); limitar no ingress-nginx (`limit-rps`:
não vê sessões nem mensagens do WebSocket, e o IP no ingress é o do túnel, ver R5).

## R4 — Teto diário público e avisos ao dono (US4)

**Decisão**:
- Coluna `daily_public_cap_percent smallint null` em `avabot_agents` (null = padrão 10). Validação 1–100.
- Tabela `avabot_agent_daily_usage (agent_id, day, public_tokens, low_balance_notified_at,
  exhausted_notified_at, daily_cap_notified_at)`, chave `(agent_id, day)`; `day` = data de Brasília.
- **Teto em tokens** = `plan.MonthlyTokens × percent / 100`. Vale também no modo de chave própria
  (FR-020). Plano com `MonthlyTokens = 0`: o teto é 0 e o canal público fica fechado, coerente com o
  plano sem tokens.
- **Soma**: no `OnRound` do `AiService`, para canais públicos (`Web`, `Widget`, `Telegram`, `Whatsapp`),
  em **qualquer modo** (AvaBot ou chave própria), `UPDATE ... SET public_tokens = public_tokens + n`
  (upsert atômico), sem esperar a gravação em lote do `avabot_ai_usage` (feature 026), que tem atraso.
- **Verificação**: no `ChatGuard` (R3), antes de chamar a IA. O painel e o MCP não passam por ela.
- **E-mails (FR-021)**: ao detectar cada evento (saldo abaixo de 10% depois do débito, saldo esgotado no
  `EnsureAvailableAsync`, teto atingido no guard), um `UPDATE ... SET x_notified_at = now() WHERE
  x_notified_at IS NULL` decide quem envia (só uma linha afetada envia, sem e-mail duplicado com
  requisições simultâneas). O envio usa a fila de e-mails existente (feature 025), com 3 modelos novos,
  só para o dono (`agent.OwnerUserId`). A fila envia em segundos, dentro do SC-006 (5 min).

**Alternativas**: somar o `avabot_ai_usage` do dia a cada pergunta (gravação em lote atrasada e um
`SUM` por pergunta); guardar o consumo em memória (perde-se a cada reinício e a cada publicação, e o
teto é o freio final).

## R5 — Origem real do visitante (US3, US6)

**Situação**: `Program.cs:171-178` confia no `X-Forwarded-For` vindo de qualquer rede. O caminho real é
Cloudflare → `cloudflared` → ingress-nginx → API (Service ClusterIP). O ingress-nginx, sem
`use-forwarded-headers`, **substitui** o `X-Forwarded-For` pelo IP do pod do `cloudflared`, então todos
os visitantes chegariam com o mesmo IP, e o limite por origem bloquearia todo mundo junto.

**Decisão**: a origem é o `CF-Connecting-IP`, que a Cloudflare sempre sobrescreve (o visitante não
consegue forjá-lo, porque a API só é alcançável pelo túnel). Sem esse cabeçalho (desenvolvimento,
Docker), usa-se `HttpContext.Connection.RemoteIpAddress`. Um helper só (`ClientOrigin.From(HttpContext)`)
para os limites e para o registro da sessão. **Validar em homologação** que o cabeçalho chega à API
(quickstart, passo 1). Se não chegar, a alternativa é `use-forwarded-headers: "true"` com
`proxy-real-ip-cidr` no ConfigMap do ingress, tarefa do `devops-engineer`.

IPv6: a chave usa o prefixo /64, para um mesmo cliente não escapar dos limites trocando de endereço.

## R6 — Tamanho da pergunta, da resposta e do frame (US5)

- **Pergunta**: até 2.000 caracteres (`ChatLimits:MaxQuestionChars`), conferido no `ChatGuard` para
  os três canais.
- **Frame do WebSocket**: hoje o buffer de 4 KB ignora `EndOfMessage`, e um frame maior derruba a conexão
  (`JsonException` não é capturada). Passa a juntar os pedaços até 16 KB (folga para 2.000 caracteres
  em UTF-8 mais o JSON); acima disso, ou com JSON inválido, a conexão recebe `{type:"error"}` e
  continua aberta (FR-016).
- **Resposta**: `MaxOutputTokens = 4096` sai do `AnthropicCompatibleClient` para uma constante
  compartilhada (`AiLimits.MaxOutputTokens`), aplicada também no `OpenAICompatibleClient`
  (`ChatCompletionOptions.MaxOutputTokenCount`, inclusive nas opções com ferramentas). A reescrita da
  busca continua com 64.

## R7 — Rastro e logs (US6)

- **Sessão**: colunas `client_ip varchar(45)`, `user_agent varchar(300)` e `origin_site varchar(200)`
  em `avabot_chat_sessions`, preenchidas só em sessões públicas do site (`StartSession` e `identify`).
  Não aparecem no DTO público nem no painel do dono, só no banco (a operação consulta por SQL). Os
  valores são cortados no limite da coluna.
- **Bloqueios**: tabela `avabot_chat_blocks (agent_id, day, channel, reason, blocked_count)`, chave
  `(agent_id, day, channel, reason)`, incrementada com upsert. Motivos: `rate`, `session_total`,
  `size`, `daily_cap`, `balance`, `sessions_per_origin`, `connections`. O `BlockedMessages` de
  `avabot_agent_token_balances` continua como está (feature 027); o motivo `balance` também entra na
  tabela nova.
- **Painel**: `GET agents/{id}/chat-blocks?days=30`, resumo exibido no card de saldo do dashboard.
- **Logs (FR-024)**: `ChatService.LogRequest` passa a registrar só contagens e tamanhos (nada de
  prompt, trechos da base nem mensagens); o webhook do WhatsApp deixa de logar `body` e mascara o
  número (`+55 11 ****-1234`).

## R8 — Ordem de entrega

1. **Entrega A (US1)**: R1 + frontend (`resumeToken` na URL). Sem migração. Vai sozinha para homologação
   e produção.
2. **Entrega B (US2 a US6)**: uma migração (`ChatAbuseProtection`), o restante.
