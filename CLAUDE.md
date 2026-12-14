# AvaBot Development Guidelines

Auto-generated from all feature plans. Last updated: 2026-12-14 (unified 2026-12-14)

## Constitution

A constitution do projeto está em [`.specify/memory/constitution.md`](.specify/memory/constitution.md)
e é **inegociável**: leia-a antes de planejar ou implementar qualquer mudança e siga suas regras de
stack, convenções, estrutura de pastas e responsabilidades dos agentes.

- Componentes: backend (`backend/`, comandos .NET rodam de dentro dele) + frontend (`frontend/`)
- Agentes: `analyst` → `docs/`, `specs/`, `README.md`; `ux-designer` → design; `dotnet-developer` → backend; `react-developer` → `frontend/`; `qa-developer` → `backend/AvaBot.Tests`/`backend/AvaBot.Tests.API`; `devops-engineer` → `deploy/`, `.github/workflows/`, Dockerfiles, `appsettings.*.json`
- Alterações na constitution só via `/speckit.constitution` (ou `/generate-constitution`).
- Commits com prefixo `fix:` por padrão (GitVersion); outro prefixo (`feat:`, `major:`...) só quando o
  usuário pedir.

## Active Technologies
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, OpenAI SDK 2.10 (já instalado; usa `ChatTool`/`ToolChatMessage`), `HttpClient` nativo (Entra ID + Power BI REST), `IMemoryCache` (cache de token), `System.Security.Cryptography.AesGcm`, AutoMapper; frontend com React Router 7, Zustand 5, Tailwind 4 e sonner 2. **Nenhuma dependência nova.** (011-powerbi-agent-tools)
- PostgreSQL. Uma coluna nova em `avabot_agents` e três tabelas novas, com o schema em `jsonb`. O Elasticsearch não é afetado. (011-powerbi-agent-tools)
- C# / .NET 9.0 (backend e testes); PowerShell 7 (script de execução) + ASP.NET Core 9, OpenAI SDK 2.10 (`ChatCompletion.Usage`), xUnit 2.9 + Flurl.Http 4 (já no `AvaBot.Tests.API`). **Nenhuma dependência nova.** (015-question-calibration-report)
- N/A. Sem tabelas nem migração; o rastreamento vive só durante a requisição. As consultas BI continuam indo para `avabot_powerbi_query_logs`, como no teste de agente atual. (015-question-calibration-report)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9 + `Microsoft.AspNetCore.Authentication.JwtBearer` (já na API), EF Core 9 + Npgsql, FluentValidation (já na API), `System.Security.Cryptography` (PBKDF2, BCL), `IMemoryCache` (já registrado), AutoMapper; frontend com React Router 7, Zustand 5, Tailwind 4, sonner 2. **Nenhuma dependência nova.** (016-user-accounts-auth)
- PostgreSQL. Uma tabela nova (`avabot_users`) e uma coluna nova em `avabot_agents` (`owner_user_id`). Elasticsearch não é afetado. (016-user-accounts-auth)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation (já na API), AutoMapper, `System.Security.Cryptography` (SHA-256, `RandomNumberGenerator`, BCL), `Microsoft.AspNetCore.Authentication` (handler próprio, já na API via JwtBearer). **Dependência nova**: `ModelContextProtocol.AspNetCore` **2.2.0** na API (transitivamente `ModelContextProtocol`, `ModelContextProtocol.Core`, `Microsoft.Extensions.AI.Abstractions` 10.8.3) e `ModelContextProtocol` 2.2.0 só em `AvaBot.Tests.API` (cliente para os testes). Todos já no cache NuGet local. Frontend: React Router 7, Zustand 5, Tailwind 4, sonner 2; nada novo. (017-mcp-agent-management)
- PostgreSQL. Uma tabela nova (`avabot_mcp_access_keys`). Nenhuma coluna nova em tabelas existentes. Elasticsearch não é afetado (os documentos adicionados pelo MCP seguem a ingestão atual). (017-mcp-agent-management)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation (já na API), AutoMapper, `IMemoryCache` (já registrado), `HttpClient` do `WppConnectService` existente, `ModelContextProtocol.AspNetCore` 2.2.0 (já na API, feature 017); frontend com React Router 7, Zustand 5, Tailwind 4 e sonner 2. **Nenhuma dependência nova.** (018-whatsapp-allowed-numbers)
- PostgreSQL. 5 colunas novas em `avabot_agents` (`whatsapp_access_mode` + 4 frases) e 3 tabelas novas. Uma migração (`AddWhatsappAccessControl`). Elasticsearch não é afetado. (018-whatsapp-allowed-numbers)
- C# / .NET 9.0 + ASP.NET Core 9, EF Core 9 + Npgsql (já na Infra). **Remove** `Elastic.Clients.Elasticsearch` 8.17. **Nenhuma dependência nova.** (021-postgres-knowledge-search)
- PostgreSQL. Uma tabela nova (`avabot_knowledge_chunks`, com `tsvector` gerado + GIN) substitui o índice do Elasticsearch, que sai do projeto. Uma migração (`AddKnowledgeChunks`). (021-postgres-knowledge-search)
- C# / .NET 9.0 (backend); YAML (GitHub Actions, compose); Markdown (docs) + nenhuma nova; Docker Buildx (`docker/build-push-action@v6`) na pipeline (022-backend-folder-layout)
- PostgreSQL — não afetado (sem migração) (022-backend-folder-layout)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `ISecretProtector` (já existe). **Nenhuma dependência nova.** (023-agent-members-invites)
- PostgreSQL. Duas tabelas novas (`avabot_agent_members`, `avabot_agent_invites`), com carga inicial dos membros a partir de `owner_user_id`. Migração `AddAgentMembersAndInvites`. (023-agent-members-invites)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 / Vite 8 (frontend); YAML (Kustomize, GitHub Actions) + Bash. Kustomize (no `kubectl`), `docker/build-push-action@v6`, `azure/setup-kubectl@v4`. **Nenhuma dependência nova.** (024-homolog-environment)
- PostgreSQL: banco novo `avabot_homolog` (criado pelo admin), sem migração nova. Ambiente Homolog no namespace `avabot-homolog`, em `https://homolog.avabot.net`. (024-homolog-environment)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, `IHttpClientFactory` (MailerSend REST v1, skill `dotnet-mailersend`), `System.Threading.Channels` (fila de envio em memória), `IOptions`. **Nenhuma dependência nova.** (025-transactional-emails)
- PostgreSQL. Uma tabela nova (`avabot_password_resets`, só o hash do token). Migração `AddPasswordResets`. Modelos de email como recurso embutido em `backend/AvaBot.Application/EmailTemplates/`. (025-transactional-emails)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, OpenAI SDK 2.10 (usage por rodada, inclusive em streaming e embeddings), `System.Threading.Channels` + `BackgroundService` (gravação em lote), `ChannelChart` existente no dashboard. **Nenhuma dependência nova.** (026-token-usage-tracking)
- PostgreSQL. Uma tabela nova (`avabot_ai_usage`) com o índice `(agent_id, created_at)`. (026-token-usage-tracking)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + OpenAI SDK 2.10 (OpenAI e Qwen por endpoint compatível), **dependência nova** `Anthropic` 13.x (SDK oficial: Claude e Qwen compatível com Claude), `IOptions` (catálogo `AiModels` e modelos da AvaBot `AvaBotModels`). (027-ai-models-token-quota)
- PostgreSQL. Migração `AddAiModelsAndTokenQuota`: colunas de IA em `avabot_agents`, tabela `avabot_agent_token_balances` (saldo por agente e mês), `channel` em `avabot_chat_sessions` e `ai_mode` em `avabot_ai_usage`. (027-ai-models-token-quota)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, `IOptions` (catálogo `Plans`). **Nenhuma dependência nova.** (028-agent-plans)
- PostgreSQL. Migração `AddAgentPlans`: plano, ciclo, datas e saldo avulso em `avabot_agents`; tabelas `avabot_agent_plan_changes`, `avabot_agent_token_packs` e `avabot_agent_images`. (028-agent-plans)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `ModelContextProtocol.AspNetCore` 2.2.0 (já na API; `WithTools(IEnumerable<McpServerTool>)`), `IMemoryCache`, `BackgroundService`. **Nenhuma dependência nova.** (029-agent-scoped-mcp)
- PostgreSQL. Migração `AgentScopedMcp`: tabelas `avabot_agent_mcp_tokens` e `avabot_agent_function_logs`, coluna `panel_user_id` em `avabot_chat_sessions`, remoção de `avabot_mcp_access_keys`. (029-agent-scoped-mcp)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, recurso embutido (imagens prontas em `backend/AvaBot.Application/AgentImagePresets/`). **Nenhuma dependência nova.** (030-agent-preset-images)
- PostgreSQL. Migração `AddAgentImagePreset`: coluna `image_preset varchar(40)` nula em `avabot_agents`. (030-agent-preset-images)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, AutoMapper, emails transacionais da feature 025 (MailerSend, modelos embutidos). **Nenhuma dependência nova.** (031-plan-purchase-emails)
- PostgreSQL. Migração `AddAgentPurchases`: tabela `avabot_agent_purchases` (ligada ao agente, índice `(agent_id, created_at desc)`) com carga inicial das trocas de plano e dos pacotes de tokens. (031-plan-purchase-emails)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `IHttpClientFactory` (Asaas REST v3, skill `dotnet-asaas`: PIX, boleto, cartão de crédito sem redirecionar e assinaturas), `BackgroundService` (conciliação), emails da feature 025. **Nenhuma dependência nova.** (032-asaas-payments)
- PostgreSQL. Migração `AddAsaasPayments`: colunas de pagamento em `avabot_agent_purchases` e de pagador em `avabot_users`, tabelas `avabot_agent_subscriptions` e `avabot_payment_events`. Nenhum dado de cartão é gravado. (032-asaas-payments)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, Asaas REST v3 já integrado (`nextDueDate` reposicionado a cada pagamento), `BackgroundService` de conciliação. **Nenhuma dependência nova.** (033-plan-prices-token-expiry)
- PostgreSQL. Migração `PlanPeriodsAndTokenLots`: tabela `avabot_agent_token_lots` (lotes de tokens com início e expiração) e remoção de `avabot_agents.extra_token_balance`, sem conversão de dados. (033-plan-prices-token-expiry)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + Asaas REST v3 (tokenização `creditCard/tokenizeCreditCard` e `creditCardToken`), `ISecretProtector` para o token. **Nenhuma dependência nova.** (034-saved-card-checkout)
- PostgreSQL. Migração `AddUserSavedCards`: tabela `avabot_user_saved_cards` (um cartão por usuário, token cifrado, bandeira e final) e `paid_with_saved_card` em `avabot_agent_purchases`. (034-saved-card-checkout)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + Asaas REST v3 já integrado (valor da assinatura ajustado depois da 1ª cobrança), conciliação existente. **Nenhuma dependência nova.** (035-plan-change-proration)
- PostgreSQL. Migração `PlanChangeProration`: `list_amount`, `proration_credit` e `apply_at` em `avabot_agent_purchases`. (035-plan-change-proration)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9 (requisito de autorização `EmailVerifiedRequirement` na policy padrão), `IMemoryCache`, `RandomNumberGenerator`/SHA-256, emails da feature 025 (modelo `email-verification`). **Nenhuma dependência nova.** (036-landing-pricing-signup-wizard)
- PostgreSQL. Migração `AddEmailVerification`: `email_verified_at` em `avabot_users` (contas existentes confirmadas) e tabela `avabot_email_verification_codes` (só o hash do código). (036-landing-pricing-signup-wizard)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend); YAML + Bash (GitHub Actions); Node (script `.mjs` do lint) + ASP.NET Core 9, EF Core 9 + Npgsql, `IHttpClientFactory` (cliente `Asaas` existente, da skill `dotnet-asaas`), FluentValidation; frontend com Fetch API, sonner. **Nenhuma dependência nova.** (038-payment-provider-neutrality)
- PostgreSQL. Migração `NeutralPaymentGatewayNames`: renomeia 6 colunas e 2 índices, sem tabela nem coluna nova e sem cópia de dados. (038-payment-provider-neutrality)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend, widget em Vite 8 lib) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper; frontend com React Router 7, Zustand 5, Tailwind 4, sonner 2, Clipboard API. **Nenhuma dependência nova.** (039-widget-appearance-embed)
- PostgreSQL. Migração `AddAgentWidgetAppearance`: 4 colunas em `avabot_agents` com padrões, sem cópia de dados. (039-widget-appearance-embed)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend, widget em Vite 8 lib) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `System.Threading.RateLimiting` (runtime do .NET), `IMemoryCache`, emails da feature 025 (fila + modelos embutidos), OpenAI SDK 2.10 / Anthropic 13.x (teto de saída). **Nenhuma dependência nova.** (040-chat-abuse-protection)
- PostgreSQL. Migração `ChatAbuseProtection`: 2 colunas em `avabot_agents`, 3 em `avabot_chat_sessions`, tabelas `avabot_agent_daily_usage` e `avabot_chat_blocks`. (040-chat-abuse-protection)
- C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `System.Threading.RateLimiting` (já em uso, feature 040); frontend com React Router 7, Tailwind 4, sonner 2. **Nenhuma dependência nova.** (041-agent-security-settings)
- PostgreSQL. Migração `AgentSecuritySettings`: 5 colunas nulas em `avabot_agents` e a tabela `avabot_agent_security_changes`. (041-agent-security-settings)

### Backend (repo root)
- C# / .NET 9.0 + ASP.NET Core, Entity Framework Core 9.x (001-knowledge-agent-chatbot)
- C# / .NET 9.0 + ASP.NET Core 9.0, Entity Framework Core 9.x, Telegram.Bot (NuGet), OpenAI SDK 2.10, Elasticsearch.Net 8.17 (002-session-resume-telegram-bot)
- PostgreSQL 17 (relacional), Elasticsearch 8.17 (busca vetorial) (002-session-resume-telegram-bot)
- C# / .NET 9.0 + ASP.NET Core 9.0 + Entity Framework Core 9.x, Telegram.Bot 22.x, AutoMapper, NAuth (003-telegram-per-agent-config)
- PostgreSQL (via EF Core), Elasticsearch 8.17 (busca vetorial - nao impactado) (003-telegram-per-agent-config)
- C# / .NET 9.0 + ASP.NET Core 9.0 + Entity Framework Core 9.x, HttpClient (nativo), AutoMapper, NAuth (004-whatsapp-wpp-integration)

### Frontend (frontend/)
- TypeScript 6.0.2 + React 19.x, React Router 7.x, Tailwind CSS 4.x (005-landing-chat-widget)
- N/A (estado em memoria) (006-chat-start-session)
- TypeScript 6.0.2 + React 19.x + React Router 7.x, Zustand 5.x, Tailwind CSS 4.x, react-markdown 10.x, react-dropzone 15.x (007-admin-auth-panel)
- localStorage (JWT token) (007-admin-auth-panel)
- TypeScript 6.0.2 + React 19.x + React Router 7.x, Zustand 5.x, Tailwind CSS 4.x, react-markdown 10.x, Vite 8.x (008-session-resume-cookies)
- Cookies (dados de sessão por agente), localStorage (auth token admin) (008-session-resume-cookies)
- TypeScript 6.x + React 19.x + React Router 7.x, Zustand 5.x, Tailwind CSS 4.x, sonner 2.x (009-telegram-bot-admin)
- N/A (dados persistidos via API backend existente) (009-telegram-bot-admin)
- TypeScript 6.x + React 19.x + React Router 7.x, Zustand 5.x, Tailwind CSS 4.x, sonner 2.x (010-whatsapp-admin)

## Project Structure

```text
backend/                     # Backend .NET (rode dotnet build/test/run/ef daqui)
├── AvaBot.sln
├── AvaBot.API/              # REST API + WebSocket
├── AvaBot.Application/
├── AvaBot.Domain/
├── AvaBot.DTO/
├── AvaBot.Infra/
├── AvaBot.Infra.Interfaces/
├── AvaBot.Console/
├── AvaBot.Calibration/
├── AvaBot.Tests/
├── AvaBot.Tests.API/
├── calibration/  scripts/  avabot.sql
└── Dockerfile
frontend/                    # Frontend React/Vite
├── src/
└── ...
specs/                       # Specs compartilhadas (backend 001-004, frontend 005-010)
```

## Deploy de produção

**Sempre** que o usuário pedir para subir/publicar/fazer deploy, rollback, reiniciar ou ver logs do AvaBot em produção, use a skill `avabot-deploy`. API e frontend rodam no cluster Kubernetes `do-nyc2-emagine-k8s` (namespace `avabot`), publicados pela pipeline `.github/workflows/deploy-prod.yml`, disparada só à mão (merge na `main` não publica sozinho). Detalhes em `deploy/k8s/README.md`.

- O `emagine-deploy` não publica mais o AvaBot (o build do frontend e o vhost de `avabot.net` saíram de lá).
- Não há Elasticsearch: a base de conhecimento fica no PostgreSQL (feature 021).
- WhatsApp desligado: não há provedor de WhatsApp na infraestrutura (o WPP Connect foi retirado).
- **Homologação**: `https://homolog.avabot.net`, namespace `avabot-homolog`. A pipeline `.github/workflows/deploy-homolog.yml` roda **só sob demanda** (`gh workflow run deploy-homolog.yml --ref env/homolog -f ref=<ref>`; o `--ref env/homolog` é obrigatório, porque a versão da `main` não tem o disparo manual; push em `env/homolog` não publica) e nunca toca em produção. Produção também é só manual.

## Commands

Backend (raiz do repositório): # Add commands for C# / .NET 9.0

Frontend (dentro de `frontend/`): `npm test; npm run lint`

## Code Style

C# / .NET 9.0: Follow standard conventions
TypeScript 6.0.2 (frontend/): Follow standard conventions

## Recent Changes
- 041-agent-security-settings: Added C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `System.Threading.RateLimiting` (já em uso, feature 040); frontend com React Router 7, Tailwind 4, sonner 2. **Nenhuma dependência nova.**
- 040-chat-abuse-protection: Added C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend, widget em Vite 8 lib) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `System.Threading.RateLimiting` (runtime do .NET), `IMemoryCache`, emails da feature 025 (fila + modelos embutidos), OpenAI SDK 2.10 / Anthropic 13.x (teto de saída). **Nenhuma dependência nova.**
- 039-widget-appearance-embed: Added C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend, widget em Vite 8 lib) + ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper; frontend com React Router 7, Zustand 5, Tailwind 4, sonner 2, Clipboard API. **Nenhuma dependência nova.**


<!-- MANUAL ADDITIONS START -->
<!-- MANUAL ADDITIONS END -->
