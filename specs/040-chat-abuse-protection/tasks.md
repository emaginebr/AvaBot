---
description: "Tarefas da feature 040: proteção das conversas contra abuso e esgotamento de tokens"
---

# Tasks: Proteção das conversas contra abuso e esgotamento de tokens

**Input**: `specs/040-chat-abuse-protection/` (plan.md, spec.md, research.md, data-model.md, contracts/, quickstart.md)

**Tests**: incluídos. É uma feature de segurança: cada história tem testes unitários (`backend/AvaBot.Tests`,
rodados de dentro de `backend/`) e, onde há HTTP, testes de API (`backend/AvaBot.Tests.API`, que precisam de
ambiente com banco).

**Entregas** (spec, Clarifications): **A = Fase 3 (US1)**, sem migração, publicada sozinha em homologação e
produção. **B = Fases 2, 4 a 9**, com a migração `ChatAbuseProtection`.

**Agentes** (constitution): backend → `dotnet-developer`; `frontend/` → `react-developer`; testes →
`qa-developer`; `deploy/` e ingress → `devops-engineer`; `docs/` → `analyst`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec (US1 a US6)

---

## Phase 1: Setup

**Purpose**: nada a instalar (nenhuma dependência nova). Só confirmar a base.

- [X] T001 Confirmar que `dotnet build backend/AvaBot.sln` e `npm run build` (em `frontend/`) passam na branch `040-chat-abuse-protection` antes de qualquer mudança, e anotar o resultado em `specs/040-chat-abuse-protection/quickstart.md` (seção "Testes automatizados") se algo já falhar

---

## Phase 3: User Story 1 — Conversa só acessível ao visitante dono (Priority: P1) 🎯 Entrega A

**Goal**: sessão pública só abre com `resumeToken` correto e pelo agente dono; uma conexão por sessão. Sem migração.

**Independent Test**: quickstart, seção 1 (404 com outro agente, sem token e com token errado; recarregar continua; segunda aba fecha a primeira).

> A Fase 2 (fundação da entrega B) **não** é pré-requisito desta fase.

### Tests for User Story 1

- [X] T002 [P] [US1] Testes unitários do handler em `backend/AvaBot.Tests/API/WebSocket/ChatWebSocketSessionAuthTest.cs`: sessão pública com token certo aceita; sem token, token errado, e sessão de outro agente → mesmo resultado de recusa (404) antes do upgrade; sessão do painel de outro agente → 404. Extrair a decisão para um método testável (ver T004)
- [X] T003 [P] [US1] Testes do registro de conexões em `backend/AvaBot.Tests/API/WebSocket/ChatConnectionRegistryTest.cs`: registrar a 2ª conexão da mesma sessão fecha a 1ª (close 1008); remover a conexão ao sair não remove uma conexão mais nova da mesma sessão

### Implementation for User Story 1

- [X] T004 [US1] Em `backend/AvaBot.API/WebSocket/ChatWebSocketHandler.cs`, extrair a validação da sessão informada para `internal static SessionAccess AuthorizeSession(ChatSession? session, Agent agent, string? resumeToken, HttpContext ctx)` e aplicar antes do upgrade: sessão pública exige `session.AgentId == agent.AgentId` e `resumeToken` igual ao `session.ResumeToken` comparado com `CryptographicOperations.FixedTimeEquals` sobre os bytes UTF-8; qualquer falha → `404` (mesma resposta). Sessão do painel: manter o JWT da feature 029 e também exigir o mesmo agente. Ler `resumeToken` da query
- [X] T005 [US1] Criar `backend/AvaBot.API/WebSocket/ChatConnectionRegistry.cs` (singleton): `ConcurrentDictionary<long, (System.Net.WebSockets.WebSocket Socket, Guid ConnectionId)>`; `Register(sessionId, socket)` devolve um `Guid` e fecha a conexão anterior com `WebSocketCloseStatus.PolicyViolation` e motivo "conversa aberta em outra aba"; `Unregister(sessionId, connectionId)` só remove se o id bater. Registrar no DI em `backend/AvaBot.API/Program.cs`
- [X] T006 [US1] Usar o registro em `backend/AvaBot.API/WebSocket/ChatWebSocketHandler.cs`: registrar logo após o upgrade (e após criar a sessão no caminho `identify`) e remover no `finally`
- [ ] T007 [US1] **Dispensada (decisão de implementação)**: `ended_at` é gravado em toda desconexão, inclusive em recarga de página, e a retomada da conversa depende de a sessão continuar aceitando conexão. Recusar sessão "encerrada" quebraria a retomada, então FR-003 não tem critério próprio: a recusa de sessão alheia (T004) e o código de retomada já impedem o uso indevido. Rever FR-003 na spec
- [X] T008 [P] [US1] Em `frontend/src/hooks/useChatWidget.ts`, acrescentar `&resumeToken=${encodeURIComponent(token)}` nos três pontos que montam a URL do WebSocket (nova sessão, retomada e nova conversa), usando o `resumeToken` devolvido por `startSession`/`resumeSession`
- [X] T009 [P] [US1] Em `frontend/src/hooks/useChatWidget.ts` e `frontend/src/hooks/useChat.ts`, tratar o close `1008`: mostrar o aviso "Esta conversa foi aberta em outra aba." e não reconectar sozinho
- [X] T010 [US1] Teste de API em `backend/AvaBot.Tests.API/Controllers/ChatWebSocketIsolationTest.cs`: criar sessão no agente A e tentar o WebSocket pelo agente B, sem token e com token errado → 404 (handshake falha)
- [ ] T011 [US1] Validar: `dotnet test AvaBot.Tests` (2840 aprovados), `npm run lint` e `npm run build` passam (feito). Falta: publicar em homologação e rodar o quickstart, seção 1. **Checkpoint: entrega A pronta para produção** (`avabot-deploy`)

---

## Phase 2: Foundational (pré-requisito da entrega B: US2 a US6)

**Purpose**: migração, configuração, origem real e o esqueleto do guard.

**⚠️ CRITICAL**: nenhuma história de US2 a US6 começa antes desta fase.

- [X] T012 [P] Criar `backend/AvaBot.DTO/Settings/ChatLimitsSettings.cs` com as chaves e os padrões de `data-model.md` (`QuestionsPerMinutePerSession`=10, `QuestionsPerSession`=100, `SessionsPerHourPerOrigin`=20, `MessagesPerMinutePerContact`=10, `ConnectionsPerOrigin`=5, `MaxQuestionChars`=2000, `MaxFrameBytes`=16384, `DefaultDailyCapPercent`=10; 0 desliga o limite) e a seção `ChatLimits` em `backend/AvaBot.API/appsettings.json`; registrar `Configure<ChatLimitsSettings>` em `backend/AvaBot.Application/DependencyInjection.cs`
- [X] T013 [P] Criar o enum `backend/AvaBot.Domain/Enums/ChatRefusalReason.cs` (`Rate`, `SessionTotal`, `Size`, `DailyCap`, `Balance`, `SessionsPerOrigin`, `Connections`) com a extensão `ToKey()` → `rate`, `session_total`, `size`, `daily_cap`, `balance`, `sessions_per_origin`, `connections`
- [X] T014 [P] Criar `backend/AvaBot.Application/Services/Chat/ChatRefusedException.cs` (`Reason`, `UserMessage`) com os textos fixos de `contracts/websocket-chat.md`
- [X] T015 Modelos: `backend/AvaBot.Domain/Models/Agent.cs` (+`DailyPublicCapPercent short?`, +`WhatsappWebhookSecret string?`), `backend/AvaBot.Domain/Models/ChatSession.cs` (+`ClientIp`, `UserAgent`, `OriginSite`), novos `backend/AvaBot.Domain/Models/AgentDailyUsage.cs` e `backend/AvaBot.Domain/Models/ChatBlock.cs` conforme `data-model.md`
- [X] T016 Mapear no `backend/AvaBot.Infra/Context/AvaBotContext.cs` (nomes snake_case, tamanhos, PKs compostas, FKs com cascade) e gerar a migração de dentro de `backend/`: `dotnet ef migrations add ChatAbuseProtection --project AvaBot.Infra --startup-project AvaBot.API`. Conferir o SQL gerado (só colunas e tabelas novas, sem cópia de dados)
- [X] T017 [P] Interfaces `backend/AvaBot.Infra.Interfaces/Repository/IAgentDailyUsageRepository.cs` (`AddPublicTokensAsync(agentId, day, n)` com upsert atômico, `GetAsync(agentId, day)`, `TryMarkNotifiedAsync(agentId, day, kind)` → `bool`) e `IChatBlockRepository.cs` (`IncrementAsync(agentId, day, channel, reason)`, `SummaryAsync(agentId, fromDay, toDay)`)
- [X] T018 Implementar `backend/AvaBot.Infra/Repository/AgentDailyUsageRepository.cs` e `backend/AvaBot.Infra/Repository/ChatBlockRepository.cs` com `INSERT ... ON CONFLICT ... DO UPDATE` via `ExecuteSqlInterpolatedAsync`, e `TryMarkNotifiedAsync` como `UPDATE ... SET x_notified_at = now() WHERE ... AND x_notified_at IS NULL` (true se afetou 1 linha, criando a linha do dia antes). Registrar no DI
- [X] T019 [P] Criar `backend/AvaBot.Application/Services/Chat/BrasiliaDay.cs` (`Today(DateTime utcNow)` → `DateOnly` com o fuso `America/Sao_Paulo`, e `NextMidnightUtc`), reaproveitando o offset de `AiUsageRepository.BrasiliaOffsetHours` se ele for o padrão do projeto
- [X] T020 [P] Criar `backend/AvaBot.API/Http/ClientOrigin.cs`: `Ip` = `CF-Connecting-IP` válido, senão `HttpContext.Connection.RemoteIpAddress`; IPv6 reduzido ao prefixo /64 para a chave dos limites; `UserAgent` (máx. 300) e `Site` (`Origin` ou host do `Referer`, máx. 200)
- [X] T021 Criar `backend/AvaBot.Application/Services/Chat/ChatBlockService.cs` (`RecordAsync(agentId, channel, reason)`, que nunca lança, e `GetSummaryAsync(agentId, days)`) e `backend/AvaBot.Application/Services/Chat/ChatGuard.cs` com `CheckAsync(Agent, ChatSession, AiUsageChannel, string content)` ainda vazio (só o encadeamento das verificações, preenchidas por história) e chamada em `ChatService.ProcessMessageAsync` **antes** de gravar a pergunta e de chamar a IA; canal `Panel` pula as verificações públicas. Na recusa: registrar o bloqueio e lançar `ChatRefusedException`
- [X] T022 Tratar `ChatRefusedException` nos três canais: `backend/AvaBot.API/WebSocket/ChatWebSocketHandler.cs` envia `{type:"refused", reason, message}` e mantém a conexão; `backend/AvaBot.Application/Services/TelegramService.cs` e `backend/AvaBot.Application/Services/WhatsappService.cs` enviam `UserMessage` ao contato (o aviso único por janela entra na US3)
- [X] T023 [P] Testes de fundação: `backend/AvaBot.Tests/Application/Services/Chat/BrasiliaDayTest.cs` (virada às 03:00 UTC) e `backend/AvaBot.Tests/API/Http/ClientOriginTest.cs` (prefere `CF-Connecting-IP`, ignora valor inválido, /64 em IPv6, cortes de tamanho)

**Checkpoint**: migração aplicada, guard ligado sem regras e build verde.

---

## Phase 4: User Story 2 — Webhook do WhatsApp autenticado (Priority: P1)

**Goal**: só chamadas com o segredo do agente processam mensagens.

**Independent Test**: quickstart, seção 2.

### Tests for User Story 2

- [X] T024 [P] [US2] `backend/AvaBot.Tests/API/Controllers/WhatsappWebhookAuthTest.cs`: sem token, token errado e agente sem segredo → 401 sem chamar `ProcessWebhookAsync`; token certo → processa
- [X] T025 [P] [US2] Em `backend/AvaBot.Tests/Application/Services/WhatsappServiceTest.cs`: `StartSessionAsync` gera o segredo (32 bytes, base64url), grava no agente e registra a URL com `?token=`; reiniciar a sessão gera um segredo novo

### Implementation for User Story 2

- [X] T026 [US2] Em `backend/AvaBot.Application/Services/WhatsappService.cs` (`StartSessionAsync`, linha ~103): gerar o segredo com `RandomNumberGenerator.GetBytes(32)` em base64url, gravar em `agent.WhatsappWebhookSecret` e montar `webhookUrl` com `?token=`. O segredo nunca vai para log, DTO nem MCP
- [X] T027 [US2] Em `backend/AvaBot.API/Controllers/WhatsappController.cs` (`Webhook`): ler `[FromQuery] string? token`, buscar o agente pelo slug e comparar com `CryptographicOperations.FixedTimeEquals`; falha → `401` e log `Warning` só com o slug, sem payload
- [X] T028 [US2] Conferir que `WhatsappInfo`/AutoMapper e as ferramentas MCP de WhatsApp (`backend/AvaBot.API/Mcp/`) não expõem `WhatsappWebhookSecret` (ignorar explicitamente no mapeamento)

---

## Phase 5: User Story 3 — Limites de ritmo por visitante (Priority: P1)

**Goal**: rajadas de uma origem/sessão/contato são recusadas antes da IA, sem afetar os demais.

**Independent Test**: quickstart, seção 3 (passos 1, 2 e 4).

### Tests for User Story 3

- [X] T029 [P] [US3] `backend/AvaBot.Tests/Application/Services/Chat/ChatRateLimiterTest.cs`: a 11ª pergunta da sessão em 1 min é recusada e outra sessão segue livre; a 21ª sessão da mesma origem no agente é recusada e outra origem segue livre; limite 0 desliga
- [X] T030 [P] [US3] `backend/AvaBot.Tests/Application/Services/Chat/ChatGuardRateTest.cs`: recusa por ritmo e por total de 100 perguntas não chama a IA, não debita tokens e registra o bloqueio com o motivo e o canal certos
- [X] T031 [P] [US3] Em `backend/AvaBot.Tests/Application/Services/TelegramServiceTest.cs` e `WhatsappServiceTest.cs`: a 11ª mensagem do mesmo chat/número em 1 min não aciona a IA, e o aviso "aguarde" sai uma vez só por janela

### Implementation for User Story 3

- [X] T032 [US3] Criar `backend/AvaBot.Application/Services/Chat/ChatRateLimiter.cs` (singleton) com `System.Threading.RateLimiting`: `PartitionedRateLimiter` por chave (`session:{id}`, `start:{agentId}:{ip}`, `tg:{agentId}:{chatId}`, `wa:{agentId}:{número}`) usando `SlidingWindowRateLimiter` (6 segmentos) para os limites por minuto e `FixedWindowRateLimiter` para sessões por hora, `QueueLimit = 0`; métodos `TryAcquire*` que devolvem `bool`. Valores de `IOptions<ChatLimitsSettings>`; valor 0 sempre libera
- [X] T033 [US3] No `backend/AvaBot.Application/Services/Chat/ChatGuard.cs`: verificação do total da sessão (`ChatMessageRepository.CountBySessionIdAsync` só das mensagens do visitante ≥ `QuestionsPerSession` → `SessionTotal`) e do ritmo (`Rate`): por sessão no Widget/Web, por chat no Telegram e por número no WhatsApp
- [X] T034 [US3] Limitar sessões novas por origem em `backend/AvaBot.API/Controllers/SessionController.cs` (`StartSession`, só canais públicos): acima do limite → `429` com `Result.Failure("Muitas conversas iniciadas. Tente novamente mais tarde.")` e bloqueio `sessions_per_origin`. Mesmo limite no caminho `identify` de `ChatWebSocketHandler.cs` (envia `refused` e fecha)
- [X] T035 [US3] Aviso único por janela no Telegram e no WhatsApp: em `TelegramService.cs`/`WhatsappService.cs`, ao capturar `ChatRefusedException` por `Rate`, enviar `UserMessage` só se não houver a entrada `refused:{canal}:{agentId}:{contato}` no `IMemoryCache` (duração de 1 min); senão, ignorar em silêncio. O modo restrito do WhatsApp continua com a frase por hora atual
- [X] T036 [P] [US3] Frontend: em `frontend/src/hooks/useChatWidget.ts` e `frontend/src/hooks/useChat.ts`, tratar a mensagem `{type:"refused"}` como aviso do sistema (sem bolha da IA, sem marcar streaming); `session_total` e `daily_cap` desabilitam o envio com o texto do aviso; os demais mantêm o campo liberado. Renderizar o aviso em `frontend/src/components/chat/ChatWindow.tsx`
- [X] T037 [US3] Teste de API em `backend/AvaBot.Tests.API/Controllers/SessionRateLimitTest.cs`: 21 `POST sessions/agents/{slug}` seguidos → o 21º responde 429 (usar configuração de teste com limite baixo se o ambiente permitir) — *escrito; a rota responde 201. Compila, mas precisa de ambiente com banco para rodar. Validado à mão em homologação (ver T064).*

---

## Phase 6: User Story 4 — Teto diário público e aviso ao dono (Priority: P2)

**Goal**: o canal público para ao atingir o teto do dia; o dono configura o teto (1–100%) e recebe e-mails únicos por dia.

**Independent Test**: quickstart, seção 4.

### Tests for User Story 4

- [X] T038 [P] [US4] `backend/AvaBot.Tests/Application/Services/Chat/DailyCapServiceTest.cs`: teto = `MonthlyTokens × percent / 100` (padrão 10 com `null`); consumo ≥ teto → recusa `DailyCap`; painel nunca é bloqueado; vale no modo de chave própria; plano com 0 tokens → teto 0; mudar o percentual vale na próxima pergunta
- [X] T039 [P] [US4] `backend/AvaBot.Tests/Application/Services/AiConfig/TokenQuotaNotificationTest.cs`: saldo abaixo de 10% depois de um débito, saldo esgotado e teto atingido enfileiram um e-mail só para o dono, uma vez por dia (segunda ocorrência no mesmo dia não envia)
- [X] T040 [P] [US4] `backend/AvaBot.Tests/API/Controllers/ChatProtectionControllerTest.cs`: `GET` para membro; `PUT` só dono (403 para membro); 0, 101 → 400; `null` volta ao padrão

### Implementation for User Story 4

- [X] T041 [US4] Somar o consumo público em `backend/AvaBot.Infra/AppServices/AiService.cs` (`PrepareAsync` → `OnRound`): para canais `Web`, `Widget`, `Telegram` e `Whatsapp`, em **qualquer** modo (AvaBot ou chave própria), chamar `IAgentDailyUsageRepository.AddPublicTokensAsync(agentId, BrasiliaDay.Today, tokens)`, sem nunca lançar (mesmo padrão do `DebitAsync`)
- [X] T042 [US4] Criar `backend/AvaBot.Application/Services/Chat/DailyCapService.cs`: `GetCapTokensAsync(agent)` (plano via `PlanPolicy`, percentual do agente ou `DefaultDailyCapPercent`), `IsReachedAsync(agent)` e `GetStatusAsync(agent)` (para o painel). Ligar a verificação `DailyCap` no `ChatGuard.cs` (só canais públicos)
- [X] T043 [US4] E-mails: em `backend/AvaBot.Application/Services/Email/EmailTemplate.cs` adicionar `TokenBalanceLow`, `TokenBalanceExhausted` e `DailyCapReached`; criar os modelos `backend/AvaBot.Application/EmailTemplates/{token-balance-low,token-balance-exhausted,daily-cap-reached}/` (html + txt, no padrão de `_layout`) com as variáveis de `contracts/ui-and-emails.md`; em `backend/AvaBot.Application/Services/Email/EmailNotificationService.cs` criar `NotifyTokenBalanceLowAsync`, `NotifyTokenBalanceExhaustedAsync` e `NotifyDailyCapReachedAsync`, que enviam só ao dono (`agent.OwnerUserId`) e só se `TryMarkNotifiedAsync` devolver `true`. Os links usam os helpers de URL existentes (página Modelos de IA e Planos)
- [X] T044 [US4] Disparar os e-mails: `backend/AvaBot.Application/Services/AiConfig/TokenQuotaService.cs` (`EnsureAvailableAsync` sem saldo → esgotado; `DebitAsync` quando o disponível cruza 10% da cota → saldo baixo, só se o status passou de `ok` para `low`) e `DailyCapService` ao recusar por teto. Falha no envio nunca derruba a conversa. Registrar também o bloqueio `balance` no `ChatBlockService` quando o saldo bloqueia
- [X] T045 [US4] DTOs `backend/AvaBot.DTO/ChatProtectionInfo.cs` e `backend/AvaBot.DTO/ChatProtectionUpdateInfo.cs` (`contracts/http-api.md`), validador `backend/AvaBot.API/Validators/ChatProtectionUpdateValidator.cs` (null ou 1..100) e `backend/AvaBot.API/Controllers/ChatProtectionController.cs` com `GET agents/{id}/chat-protection` (membro) e `PUT` (só dono, usuário do JWT)
- [X] T046 [US4] Expor `dailyCapPercent` (só leitura) no `obter_agente` do MCP em `backend/AvaBot.API/Mcp/`
- [X] T047 [P] [US4] Frontend: tipos em `frontend/src/types/agent.ts`, métodos `getChatProtection`/`updateChatProtection` em `frontend/src/Services/AgentService.ts` e o card `frontend/src/components/admin/tokens/ChatProtectionCard.tsx` (percentual 1–100, equivalente em tokens, consumo de hoje, "Voltar ao padrão (10%)", só o dono edita, toasts com sonner) exibido em `frontend/src/pages/admin/AiTokensPage.tsx`

---

## Phase 7: User Story 5 — Limites de tamanho e de conexões (Priority: P2)

**Goal**: perguntas acima de 2.000 caracteres, frames enormes e conexões em massa não inflam custo nem derrubam o serviço.

**Independent Test**: quickstart, seção 3 (passos 3 e 5).

### Tests for User Story 5

- [X] T048 [P] [US5] `backend/AvaBot.Tests/Application/Services/Chat/ChatGuardSizeTest.cs`: 2.000 caracteres passam, 2.001 são recusados com `Size` em todos os canais, inclusive no painel
- [X] T049 [P] [US5] `backend/AvaBot.Tests/API/WebSocket/ChatWebSocketFrameTest.cs`: mensagem em vários frames é remontada; acima de `MaxFrameBytes` ou JSON inválido → `{type:"error"}` sem fechar a conexão
- [X] T050 [P] [US5] `backend/AvaBot.Tests/Infra/AppServices/AiOutputLimitTest.cs`: as opções do cliente OpenAI-compatible (com e sem ferramentas) têm `MaxOutputTokenCount = AiLimits.MaxOutputTokens`, e o Anthropic usa a mesma constante

### Implementation for User Story 5

- [X] T051 [US5] Verificação de tamanho no `backend/AvaBot.Application/Services/Chat/ChatGuard.cs` (primeira da ordem, vale também para o painel, conforme o edge case da spec)
- [X] T052 [US5] Em `backend/AvaBot.API/WebSocket/ChatWebSocketHandler.cs`: ler a mensagem até `EndOfMessage`, juntando os pedaços até `MaxFrameBytes`; acima disso, descartar o resto da mensagem e enviar `{type:"error", message:"Mensagem inválida."}`; capturar `JsonException` da mesma forma, sem fechar a conexão
- [X] T053 [US5] Conexões simultâneas por origem: `ConcurrencyLimiter` por IP (`ClientOrigin.Ip`) em `backend/AvaBot.API/WebSocket/ChatConnectionRegistry.cs` (ou no `ChatRateLimiter`), adquirido antes do upgrade e liberado no `finally`; acima de `ConnectionsPerOrigin` → `429`. O canal `panel` não conta
- [X] T054 [US5] Criar `backend/AvaBot.Infra/AppServices/AiLimits.cs` com `MaxOutputTokens = 4096`; usar em `backend/AvaBot.Infra/AppServices/AnthropicCompatibleClient.cs` (no lugar da constante local) e definir `MaxOutputTokenCount` em `backend/AvaBot.Infra/AppServices/OpenAICompatibleClient.cs` (linhas ~181 e ~329). A reescrita da busca continua com 64
- [X] T055 [P] [US5] Frontend: `maxLength={2000}` no campo de `frontend/src/components/chat/ChatWindow.tsx`, com contador visível a partir de 1.800 caracteres

---

## Phase 8: User Story 6 — Rastro de abuso (Priority: P3)

**Goal**: origem guardada na sessão, bloqueios visíveis no painel e logs sem conteúdo.

**Independent Test**: quickstart, seções 0 e 5.

### Tests for User Story 6

- [X] T056 [P] [US6] `backend/AvaBot.Tests/Application/Services/Chat/ChatBlockServiceTest.cs`: resumo de hoje e de 30 dias por motivo e canal
- [X] T057 [P] [US6] Em `backend/AvaBot.Tests/Application/Services/ChatServiceTest.cs`: o log da requisição não contém o texto da pergunta, o prompt nem o e-mail/telefone da sessão
- [X] T058 [P] [US6] Teste de mapeamento: `ChatSessionInfo` não expõe `ClientIp`, `UserAgent` nem `OriginSite` (em `backend/AvaBot.Tests/Application/Services/SessionQueryServiceTest.cs` ou no teste de AutoMapper existente)

### Implementation for User Story 6

- [X] T059 [US6] Gravar a origem: `ChatService.CreateSessionAsync` aceita `ClientOrigin` opcional; `SessionController.StartSession` (canais públicos) e o `identify` do WebSocket passam `ClientOrigin.From(HttpContext)`. Ignorar os campos no AutoMapper de `ChatSessionInfo`
- [X] T060 [US6] `GET agents/{id}/chat-blocks?days=30` (membro do agente) em `backend/AvaBot.API/Controllers/ChatProtectionController.cs`, com `backend/AvaBot.DTO/ChatBlocksSummaryInfo.cs` no formato de `contracts/http-api.md` (`days` limitado a 1..90)
- [X] T061 [US6] Logs sem conteúdo (FR-024): `backend/AvaBot.Application/Services/ChatService.cs` (`LogRequest`, ~linha 420) passa a registrar só contagens e tamanhos; `backend/AvaBot.Application/Services/WhatsappService.cs` (linhas ~203, ~226, ~357) deixa de logar `body` e o payload, e mascara o número (`+55 11 ****-1234`); revisar `TelegramService.cs` e `ChatWebSocketHandler.cs` pelo mesmo critério
- [X] T062 [P] [US6] Frontend: bloco "Perguntas bloqueadas" (hoje e 30 dias, por motivo e por canal, com rótulos em português) em `frontend/src/components/admin/tokens/ChatProtectionCard.tsx`, com `getChatBlocks` em `frontend/src/Services/AgentService.ts`

---

## Phase 9: Polish & Cross-Cutting Concerns

- [X] T063 [P] Documentação para o cliente (agente `analyst`): limites, teto diário e e-mails em `docs/WIDGET.md` e `docs/base-conhecimento/05-canais-de-atendimento.md` / `06-agente-e-base-de-conhecimento.md`, sem citar o provedor de pagamento
- [X] T064 [P] Infra (agente `devops-engineer`): confirmar em homologação que o `CF-Connecting-IP` chega à API (quickstart, seção 0); se não chegar, ajustar o ingress-nginx em `deploy/k8s/` (`use-forwarded-headers`/`proxy-real-ip-cidr`) e documentar em `deploy/k8s/README.md` — *confirmado em 2026-12-14 sem mudar o ingress: o controlador já usa `forwarded-for-header: CF-Connecting-IP` com `enable-real-ip`. De dentro do cluster, pelo ingress, 20 conversas com o IP 203.0.113.7 deram 201 e a 21ª deu 429; o IP 203.0.113.8 seguiu com 201. Os logs do ingress de produção mostram o IP real dos visitantes.*
- [ ] T065 Rodar `dotnet test AvaBot.Tests` (de `backend/`), `npm run lint` e `npm run build` (em `frontend/`); publicar a entrega B em homologação e executar o quickstart inteiro (seções 0 a 5)
- [X] T066 Revisão de segurança final (`/security-review`) do diff da feature e conferência de que nenhum segredo, prompt ou dado pessoal aparece em logs ou DTOs — *feito. Riscos que ficam: (1) o log de acesso do ingress grava a URL inteira, então o `resumeToken` do WebSocket e o `?token=` do webhook do WhatsApp aparecem nele (quem lê esse log já é administrador do cluster; para resolver, mandar o token na 1ª mensagem do WebSocket ou mudar o `log-format` do ingress, que é compartilhado); (2) requisições simultâneas podem passar um pouco do teto diário (no máximo as que já estavam em andamento); (3) redes com NAT dividem o limite de 20 conversas por hora (configurável).*

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Fase 1)**: sem dependências.
- **US1 (Fase 3, entrega A)**: depende só do Setup. Não depende da Fase 2. Vai para produção sozinha.
- **Foundational (Fase 2)**: depende do Setup; bloqueia US2 a US6. Pode começar em paralelo à US1, mas a entrega A é publicada antes.
- **US2 (Fase 4)**: depende da Fase 2 (coluna `whatsapp_webhook_secret`). Independente das outras.
- **US3 (Fase 5)**: depende da Fase 2 (guard, `ClientOrigin`, bloqueios).
- **US4 (Fase 6)**: depende da Fase 2 (tabela diária, guard). O card do frontend (T047) é reaproveitado pela US6 (T062).
- **US5 (Fase 7)**: depende da Fase 2; T053 usa o registro de conexões da US1 (T005).
- **US6 (Fase 8)**: depende da Fase 2; T062 depende de T047.
- **Polish (Fase 9)**: depois das histórias desejadas.

### Within Each User Story

- Testes primeiro (devem falhar antes da implementação).
- Domain/DTO → repositório → serviço → controller/handler → frontend.
- Arquivos compartilhados (`ChatGuard.cs`, `ChatWebSocketHandler.cs`, `ChatService.cs`, `WhatsappService.cs`) não são editados em paralelo por histórias diferentes.

### Parallel Opportunities

- US1: T002, T003, T008 e T009 em paralelo; T004 → T006.
- Fase 2: T012, T013, T014, T017, T019, T020 e T023 em paralelo; T015 → T016 → T018 → T021 → T022.
- Depois da Fase 2: US2 e US4 podem andar em paralelo (arquivos diferentes); US3 e US5 tocam no `ChatGuard.cs` e no handler, então vão em sequência.
- Testes marcados [P] de cada história, juntos.

---

## Parallel Example: User Story 1

```text
Task: "T002 Testes de autorização da sessão em backend/AvaBot.Tests/API/WebSocket/ChatWebSocketSessionAuthTest.cs"
Task: "T003 Testes do registro em backend/AvaBot.Tests/API/WebSocket/ChatConnectionRegistryTest.cs"
Task: "T008 resumeToken na URL em frontend/src/hooks/useChatWidget.ts"
```

## Parallel Example: User Story 4

```text
Task: "T038 DailyCapServiceTest.cs"
Task: "T039 TokenQuotaNotificationTest.cs"
Task: "T040 ChatProtectionControllerTest.cs"
Task: "T047 ChatProtectionCard.tsx + AgentService.ts + agent.ts"
```

---

## Implementation Strategy

### MVP (entrega A = US1)

1. Fase 1 → Fase 3 (US1).
2. **Parar e validar**: quickstart, seção 1, em homologação.
3. Publicar em produção (`avabot-deploy`). Fecha o vazamento de conversas.

### Entrega B, incremental

1. Fase 2 (migração e guard vazio) → homologação: o comportamento não muda.
2. US3 (ritmo) → responde à pergunta original "o ataque drena os tokens?".
3. US4 (teto diário + e-mails) → freio global, inclusive contra ataque distribuído.
4. US5 (tamanho e conexões) e US2 (WhatsApp, antes de religar o provedor).
5. US6 (rastro e logs) e Polish.
6. Quickstart completo em homologação → produção.

---

## Notes

- [P] = arquivos diferentes, sem dependência pendente.
- Commits com prefixo `fix:` (constitution).
- Migração só na entrega B; a entrega A não toca no banco.
- Os limites por origem (`SessionsPerHourPerOrigin`, `ConnectionsPerOrigin`) só devem ser ligados em produção depois do passo 0 do quickstart.
