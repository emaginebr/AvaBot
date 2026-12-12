# AvaBot - Knowledge Agent Chatbot Platform

![.NET](https://img.shields.io/badge/.NET-9.0-512BD4)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-336791)
![OpenAI](https://img.shields.io/badge/OpenAI-gpt--4o-412991)
![License](https://img.shields.io/badge/License-MIT-green)

## Overview

**Avachat** is a platform for creating AI-powered chatbot agents with custom knowledge bases. Each agent has its own personality (system prompt), knowledge documents, and can engage in real-time conversations via WebSocket using RAG (Retrieval-Augmented Generation) with full-text search over the knowledge chunks stored in PostgreSQL.

Built with **ASP.NET Core 9**, **Entity Framework Core**, **PostgreSQL full-text search** for the knowledge base, and **OpenAI, Qwen or Claude** for chat completion (AvaBot models or the agent's own key). Follows **Clean Architecture** with separated Domain, Application, Infrastructure, and API layers.

---

## 🗂️ Monorepo Structure

This repository now unifies both the backend (.NET, at the repo root) and the frontend (React/Vite, under [`frontend/`](frontend/README.md)). See [`frontend/README.md`](frontend/README.md) for frontend-specific setup, scripts, and architecture. Shared feature specs for both live under [`specs/`](specs/).

---

## 🚀 Features

- 🤖 **Multi-Agent Support** - Create unlimited agents with custom system prompts and knowledge bases
- 👥 **Shared Agents** - Invite other users to an agent by e-mail or with a copyable link; every member has full access, only the owner suspends the agent (agents are never deleted)
- ✉️ **Transactional E-mails** - E-mail confirmation code, password recovery, invites, welcome, access notices and plan change / token purchase receipts sent through MailerSend, from editable templates (see [docs/EMAILS.md](docs/EMAILS.md))
- 📚 **RAG Pipeline** - Upload `.md` documents, auto-chunked and indexed with PostgreSQL full-text search for retrieval
- 🔍 **Text Search** - PostgreSQL full-text search (Portuguese stemming, accent-insensitive), with no embedding call at query time
- 💬 **Real-Time Chat** - WebSocket streaming with token-by-token response delivery
- 🧩 **Site Widget** - One-line install code (`<script src="https://avabot.net/widget.js" data-agent="SLUG" async></script>`) copied from the agent edit page; color, avatar style, close button and greeting are set in the panel, never in the site HTML (see [docs/WIDGET.md](docs/WIDGET.md))
- 🔄 **Auto Slug Generation** - Agent slugs generated from name with accent handling and uniqueness
- 📋 **Session Management** - REST endpoint to start sessions with user data collection
- 🛠️ **CLI Agent Loader** - Console app to create/sync agents from local files
- 📊 **Chat History** - Paginated sessions and messages with user context in AI prompts
- 🔢 **Token Usage** - Every AI call (chat, search rewrite, agent test) records its token count; the dashboard shows the total per period with a daily chart and a breakdown by agent and usage type (see [docs/TOKEN_USAGE.md](docs/TOKEN_USAGE.md))
- 🧠 **AI Models & Token Quota** - Each agent answers through the AvaBot models (Qwen by default, provider set per environment) or its own OpenAI, Qwen or Claude key, configured in the "Modelos de IA" page; AvaBot models spend token lots with an expiry date (plan lots every 30-day period plus purchased packs valid for 30 days, consumed nearest-expiry first), shown and bought in the "Tokens de IA" page, and the dashboard has a chat with the selected agent (see [docs/AI_MODELS.md](docs/AI_MODELS.md))
- 💳 **Agent Plans** - Every agent has a plan (Gratuito R$ 0, Basic R$ 120, Pro R$ 199, Business R$ 399, Business + BI R$ 990 or Max R$ 2.500 per month, or annual with 20% off; Max adds an informative "Personalizado" item) that sets custom name and image (a ready-made character, Ava or Bia, or an uploaded file), AvaBot tokens every 30-day period and the Telegram, WhatsApp, Power BI and MCP integrations. Paid plans run in 30-day periods from the payment confirmation; an unpaid expired plan freezes the agent on every channel until it is paid. Purchased token packs are valid for 30 days (see [docs/PLANS.md](docs/PLANS.md))
- 💰 **Payments (Asaas)** - PIX, boleto and credit card paid inside the panel (no redirect to the provider; debit card not supported yet), recurring plan subscriptions (upgrade and switch to annual on confirmation with a prorated credit for the unused days of the paid period on the first charge only, R$ 5,00 minimum; downgrade and switch to monthly applied only at the end of the paid period, even when the renewal is paid early; next charge moved to the end of each 30-day period, agent frozen while overdue), token packs of 2, 5 and 10 million at US$ 0.90 per million converted by a fixed USD/BRL rate (R$ 9,90 for 2M, R$ 24,75 for 5M), idempotent webhook plus reconciliation; optional saved credit card with consent (only the Asaas card token, encrypted, plus brand and last 4 digits, one per account) to pay without retyping; card number, CVV and expiry are never stored or logged (see [docs/PAYMENTS.md](docs/PAYMENTS.md))
- 🐳 **Docker Ready** - Development and production compose files with health checks

---

## 🛠️ Technologies Used

### Core Framework
- **ASP.NET Core 9.0** - Web API with Controllers and WebSocket middleware
- **Entity Framework Core 9.x** - ORM with Npgsql provider for PostgreSQL

### Database & Search
- **PostgreSQL 17** - Primary relational database
- **PostgreSQL full-text search** - `tsvector` + GIN index over the knowledge chunks (`avabot_knowledge_chunks`)

### AI
- **AI providers** - OpenAI, Qwen (OpenAI- or Claude-compatible URL) and Claude, via the OpenAI SDK and the official `Anthropic` SDK (see [docs/AI_MODELS.md](docs/AI_MODELS.md))

### Libraries
- **AutoMapper 16.x** - Object mapping between layers
- **FluentValidation** - Request validation
- **MediatR** - Mediator pattern
- **Flurl.Http** - HTTP client for Console app and integration tests
- **Swashbuckle** - Swagger/OpenAPI documentation

### Testing
- **xUnit** - Test framework
- **Moq** - Mocking library
- **FluentAssertions** - Fluent assertion library

---

## 📁 Project Structure

```
Avachat/
├── backend/                      # .NET backend (run dotnet commands from here)
│   ├── AvaBot.sln
│   ├── AvaBot.API/               # REST API + WebSocket handler
│   │   ├── Controllers/          # AgentController, ChatSessionController, KnowledgeFileController
│   │   ├── Mcp/                  # MCP server for AI assistants: one tool per agent function, filters, token identity
│   │   ├── Validators/           # FluentValidation validators
│   │   └── WebSocket/            # ChatWebSocketHandler
│   ├── AvaBot.Application/       # Business logic layer
│   │   ├── Profiles/             # AutoMapper profiles
│   │   └── Services/             # AgentService, ChatService, IngestionService, SearchService
│   ├── AvaBot.Domain/            # Domain models and enums
│   │   ├── Models/               # Agent, ChatSession, ChatMessage, KnowledgeFile
│   │   └── Enums/                # ProcessingStatus, SenderType
│   ├── AvaBot.DTO/               # Data Transfer Objects
│   ├── AvaBot.Infra/             # Infrastructure implementation
│   │   ├── AppServices/          # AiService (OpenAI/Anthropic-compatible clients), WppConnectService, PowerBIClient
│   │   ├── Context/              # AvaBotContext (EF Core DbContext)
│   │   └── Repository/           # Repositories (incl. KnowledgeChunkRepository: knowledge base search)
│   ├── AvaBot.Infra.Interfaces/  # Generic repository and service interfaces
│   ├── AvaBot.Console/           # CLI for creating/syncing agents from files
│   ├── AvaBot.Tests/             # Unit tests (xUnit + Moq)
│   ├── AvaBot.Tests.API/         # Integration tests (Flurl + FluentAssertions + WebSocket)
│   ├── AvaBot.Calibration/       # Question calibration report (console)
│   ├── calibration/              # Calibration inputs (schemas/ is git-ignored)
│   ├── scripts/                  # Manual SQL scripts (pre-migration databases)
│   ├── Dockerfile                # Multi-stage .NET build (context: backend/)
│   └── avabot.sql                # Database schema
├── agent_input/                  # Agent configuration input directory
│   ├── system_prompt.md          # Agent system prompt
│   ├── description.md            # Agent description
│   └── docs/                     # Knowledge base documents (.md)
├── bruno/                        # Bruno API collection
├── docker-compose.yml            # Development environment
├── docker-compose-prod.yml       # Production environment
├── frontend/                     # React/Vite frontend (see frontend/README.md)
└── .github/workflows/            # CI/CD pipelines
```

---

## 🏗️ System Design

![System Design](docs/system-design.png)

The platform follows a layered architecture where the API layer handles HTTP/WebSocket requests, delegates to Application services for business logic, which in turn use Infrastructure services for data access, search, and AI integration.

**RAG Flow:** User message → Rewrite into a search query → Full-text search over the agent's chunks in PostgreSQL → Build prompt with context → Stream response from the agent's AI model → Save to database.

> 📄 **Source:** The editable Mermaid source is available at [`docs/system-design.mmd`](docs/system-design.mmd).

---

## ⚙️ Environment Configuration

### 1. Copy the environment template

```bash
cp .env.example .env
```

### 2. Edit the `.env` file

```bash
# Database
POSTGRES_USER=postgres
POSTGRES_PASSWORD=your_password_here
POSTGRES_DB=avabot
CONNECTION_STRING=Host=db;Database=avabot;Username=postgres;Password=your_password_here

# App
APP_PORT=5000
```

⚠️ **IMPORTANT**:
- Never commit the `.env` file with real credentials
- Only `.env.example` and `.env.prod.example` are version controlled
- By default agents use the AvaBot models (Qwen), whose key is the only AI secret of the
  environment: `AVABOT_MODELS_API_KEY` (mapped to `AvaBotModels__ApiKey`). Without it, agents in
  AvaBot mode answer "Sistema não disponível". An agent may instead use its own OpenAI, Qwen or
  Claude key, set in the "Modelos de IA" page and stored encrypted in the database
  (`POWERBI_SECRET_ENCRYPTION_KEY` protects it). See [docs/AI_MODELS.md](docs/AI_MODELS.md).
- Payments are optional per environment. Without `Asaas__ApiKey` the API starts with payments
  **disabled**: starting a payment answers `503` "Pagamento indisponível no momento." (upgrades and
  token purchases are blocked; downgrades, cancellations and reads keep working). See
  [Payments configuration](#payments-configuration-asaas).

### Payments configuration (Asaas)

| Variable | Default | Description |
|---|---|---|
| `Asaas__Environment` | `Sandbox` (`Production` in `appsettings.Production.json`) | Asaas environment |
| `Asaas__ApiKey` | empty | API key. **Secret.** `$aact_hmlg_...` only with `Sandbox`, `$aact_prod_...` only with `Production`; empty disables payments |
| `Asaas__WebhookToken` | empty | Expected value of the `asaas-access-token` header on `POST /api/webhooks/payments`. **Secret.** Required when the key is set |
| `Asaas__ApiUrl` | empty | Empty uses the environment's default URL; must be HTTPS |
| `Asaas__UserAgent` / `Asaas__TimeoutSeconds` | `AvaBot` / `30` | |
| `Payments__TokenCostUsdPerMillion` | `0.30` | Token cost per million (US$ 6 per 20 million) |
| `Payments__TokenMarkup` | `3` | Sale price multiplier |
| `Payments__UsdBrlRate` | `5.50` | Fixed USD/BRL rate, adjusted by hand |
| `Payments__MinimumChargeBrl` | `5.00` | Asaas minimum charge; cheaper packs are shown as unavailable |
| `Payments__PixExpirationHours` / `Payments__BoletoDueDays` | `24` / `3` | PIX validity and boleto due date |
| `Payments__OverdueSecondNoticeDays` | `3` | Days frozen before the `payment-overdue` reminder |
| `Payments__SubscriptionInviteDays` | `7` | Notice to legacy paid agents without a subscription |
| `Payments__PlanPeriodDays` / `Payments__AnnualPeriods` | `30` / `12` | Plan period length in days and periods covered by an annual payment |
| `Payments__PurchasedTokenValidityHours` | `720` | Validity of purchased tokens, from the payment confirmation |

`Payments__OverdueGraceDays` was removed (feature 033): an overdue plan freezes the agent instead of
falling back to Gratuito.

Secrets: `AVABOT_PAYMENT_API_KEY` and `AVABOT_PAYMENT_WEBHOOK_TOKEN` (environment `production`),
`AVABOT_HOMOLOG_PAYMENT_API_KEY` and `AVABOT_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` (environment `homolog`,
Asaas Sandbox key). Both pairs are optional and map to `Asaas__ApiKey` / `Asaas__WebhookToken`. The
old `AVABOT_*ASAAS_*` names were retired in feature 038: the pipelines fail if only the old names
exist. Pricing,
subscription lifecycle, webhook, reconciliation, sensitive data and Sandbox tests:
[docs/PAYMENTS.md](docs/PAYMENTS.md).

### 3. Accounts and authentication

The admin panel uses **user accounts stored in the database** (`avabot_users`). Anyone can
create an account at `/register` (name, e-mail, password with at least 8 characters). Since
feature 036 the e-mail must be **confirmed with a 6-digit code** sent by e-mail (valid for 15
minutes, 5 wrong attempts, resend after 60 s with at most 5 sends per hour, e-mail can be changed
before confirming); until then the panel and its API answer `403` with `codigo: "email_not_verified"`.
The welcome e-mail is sent only on confirmation. Accounts created before the
`AddEmailVerification` migration are treated as confirmed. A confirmed account with no agent lands
on the **"Crie seu agente"** wizard (basic data → plan → payment). Details:
[docs/AUTH.md](docs/AUTH.md). **Forgot your password?** on the login page sends a one-time link valid for 1 hour
(`/esqueci-senha` → `/redefinir-senha`); the answer is always the same whether the account exists
or not, and at most 3 links per account per hour are sent. Every agent has an **owner** and a set of
**members** (feature 023; the owner is always a member): the panel only reaches the agents the
logged-in user is a member of (an MCP token only reaches its own agent), and any attempt to reach another agent answers
`404 "Agente nao encontrado"`, exactly like a non-existent one. Public channels (chat page,
widget, Telegram and WhatsApp webhooks) keep working without login.

**Members, invites and suspension (feature 023):**

- Any member invites someone in **Agentes › Membros** by typing the e-mail: the invite is sent by
  e-mail (feature 025) and the panel also shows the link (`/convite/<token>`) to copy and send by
  any channel; if the e-mail cannot be sent, the panel says so and the link still works. The link is
  valid for 7 days, works once and only for an account with the invited e-mail (people without
  an account create one from the invite page and come back to it).
- Every member has full access (settings, documents, conversations, channels, Power BI, invites).
  Only the **owner** suspends/reactivates the agent and removes members; other members can leave.
- **Agents are never deleted.** Suspending stops the agent on every channel (site, widget,
  Telegram, WhatsApp) and keeps all its data and members; the owner can reactivate it any time.
  Every member receives an e-mail notice when the agent is suspended or reactivated.
- The `AddAgentMembersAndInvites` migration makes the current owner of each existing agent its
  only member, so nobody gains or loses access.

Login issues a JWT (HS256, `AVABOT_JWT_SECRET`) valid for **30 days**
(`Auth__TokenExpirationMinutes`, default `43200`). After five failed logins for the same e-mail,
new attempts are refused for 15 minutes.

**There is no built-in administrator account.** Every account, including the first one on an
empty database, is created through `/register`; nothing is created from environment variables.

**API contract change:** `POST /auth/login` now takes `{ "email", "password" }` and answers the
standard envelope `{ "sucesso", "mensagem", "dados": { "token", "expiresAt", "user" } }` instead
of `{ "sucesso", "token" }`. The frontend, `AvaBot.Tests.API` and the Bruno collection were updated.

### 4. Database migrations

Starting with the users table (`AddUsersAndAgentOwner`), **the API applies pending EF Core
migrations on startup**, before anything else touches the database
(`backend/AvaBot.API/Database/StartupMigrator.cs`). The log shows which migrations were applied, or
`Banco de dados atualizado; nenhuma migracao pendente`. New schema changes only need
`dotnet ef migrations add <Name> --project AvaBot.Infra --startup-project AvaBot.API` (from `backend/`) and a deploy;
no manual SQL script.

Databases created before this version got their schema from `backend/avabot.sql` plus the scripts in
`backend/scripts/` and have no `__EFMigrationsHistory` table. The API refuses to start on such a database
(`Nenhuma migracao registrada em __EFMigrationsHistory...`) instead of re-applying every migration
from the beginning. Run the baseline **once**:

```bash
docker exec -i avabot-db psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" < backend/scripts/seed-ef-migrations-history.sql
```

The script checks that each earlier migration is really present (and names the missing script if
not), records them as applied, and records `AddUsersAndAgentOwner` only if
`backend/scripts/add-users-and-agent-owner.sql` was already run by hand. It is idempotent.

- **Empty database**: run `backend/avabot.sql`, then the baseline script, then start the API.
- `Database__MigrateOnStartup=false` starts the API without touching the schema (the log warns).
- Do not run `dotnet ef database update` against production anymore; the API does it.

---

## 🐳 Docker Setup

### Quick Start

```bash
# 1. Configure environment
cp .env.example .env
# Edit .env with the AvaBot models key (AVABOT_MODELS_API_KEY)

# 2. Build and start
docker compose up -d --build

# 3. Verify
docker compose ps
```

### Accessing Services

| Service | URL |
|---------|-----|
| **API** | http://localhost:5000 |
| **Swagger** | http://localhost:5000/swagger |
| **WebSocket Chat** | ws://localhost:5000/ws/chat/{slug} |
| **Kibana** | http://localhost:5601 |
| **PostgreSQL** | localhost:5432 |

### Docker Commands

| Action | Command |
|--------|---------|
| Start services | `docker compose up -d` |
| Start with rebuild | `docker compose up -d --build` |
| Stop services | `docker compose stop` |
| View logs | `docker compose logs -f api` |
| Remove all | `docker compose down` |
| Remove with data (⚠️) | `docker compose down -v` |

---

## 🔧 Manual Setup (Without Docker)

### Prerequisites

- .NET 9.0 SDK
- PostgreSQL 17
- An API key for the AvaBot models (Qwen by default) or an agent's own OpenAI/Qwen/Claude key

### Setup Steps

#### 1. Create the database

```bash
psql -U postgres -c "CREATE DATABASE avabot;"
psql -U postgres -d avabot -f backend/avabot.sql
```

#### 2. Configure appsettings

Edit `backend/AvaBot.API/appsettings.Development.json` with your local connection strings and OpenAI key.

#### 3. Run the API

```bash
cd backend
dotnet run --project AvaBot.API
```

The API will be available at `http://localhost:5030`.

---

## 🧪 Testing

### Unit Tests

```bash
cd backend
dotnet test AvaBot.Tests
```

### Integration Tests (requires API running)

Copy `backend/AvaBot.Tests.API/appsettings.Example.json` to `appsettings.json` (git-ignored) and fill
`ApiSettings.Email` / `Password` with an account of the panel.

```bash
# Terminal 1: start the API
docker compose up -d

# Terminal 2: run integration tests (from backend/)
cd backend
dotnet test AvaBot.Tests.API
```

### Question Calibration Report (console)

`AvaBot.Calibration` runs a question (or a set of conversations) straight against OpenAI and Power BI — no API or database; the knowledge base is read from a local folder — and prints a markdown report with the full flow: knowledge base, Power BI schema, every model round with the DAX and its result, tokens, final prompt and answer, for an AI to analyze. Configure `backend/AvaBot.Calibration/appsettings.json` (git-ignored; copy from `appsettings.Example.json`). See [docs/CALIBRATION.md](docs/CALIBRATION.md).

```powershell
cd backend
dotnet run --project AvaBot.Calibration -- -q "Qual foi o volume de exportação da tilápia em 2024?"
```

### Test Structure

```
backend/AvaBot.Tests/            # 71 unit tests
├── Application/Services/         # AgentService, ChatService, IngestionService, SearchService
└── API/
    ├── Controllers/              # AgentController, ChatSessionController, KnowledgeFileController
    └── Validators/               # AgentInsertInfoValidator

backend/AvaBot.Tests.API/        # Integration tests (HTTP + WebSocket)
└── Controllers/                  # Agent, ChatSession, KnowledgeFile, ChatWebSocket
```

---

## 📚 API Documentation

### Endpoints

| Method | Endpoint | Description |
|--------|----------|-------------|
| POST | `/api/auth/register` | Create an account (e-mail not confirmed), send the 6-digit code and get a token (public) |
| POST | `/api/auth/login` | Login with e-mail and password (public) |
| GET | `/api/auth/email-verification` | Confirmation status (pending accounts allowed) |
| POST | `/api/auth/email-verification/confirm` | Confirm the e-mail with the 6-digit code |
| POST | `/api/auth/email-verification/resend` | Resend the code (60 s cooldown, 5 per hour) |
| PUT | `/api/auth/email-verification/email` | Change the e-mail before confirming and send a new code |
| GET | `/api/auth/me` | Current account |
| PUT | `/api/auth/me` | Change the account name |
| PUT | `/api/auth/me/password` | Change the password (requires the current one) |
| POST | `/api/auth/password/forgot` | Request a password reset link (public; always the same answer) |
| POST | `/api/auth/password/reset` | Set a new password with the link token (public) |
| GET | `/api/agents` | List the agents the logged-in user is a member of (`isOwner`, `ownerName`) |
| GET | `/api/agents/{slug}` | Get agent by slug |
| GET | `/api/agents/{slug}/chat-config` | Get chat configuration |
| POST | `/api/agents` | Create agent (slug auto-generated) |
| PUT | `/api/agents/{id}` | Update agent |
| POST | `/api/agents/{id}/suspend` | Suspend the agent (owner only; data is kept) |
| POST | `/api/agents/{id}/reactivate` | Reactivate the agent (owner only) |
| GET | `/api/agents/{id}/members` | List the members of the agent |
| DELETE | `/api/agents/{id}/members/{userId}` | Remove a member (owner only) |
| DELETE | `/api/agents/{id}/members/me` | Leave the agent (members other than the owner) |
| GET | `/api/agents/{id}/invites` | List pending invites (with the link token) |
| POST | `/api/agents/{id}/invites` | Create an invite and e-mail it (`emailStatus`: `sent`, `failed` or `disabled`) |
| DELETE | `/api/agents/{id}/invites/{inviteId}` | Cancel a pending invite |
| GET | `/api/invites/{token}` | Invite summary (public; any invalid invite answers the same 404) |
| POST | `/api/invites/{token}/accept` | Accept the invite with the invited e-mail's account |
| POST | `/api/agents/{slug}/sessions` | Start chat session |
| GET | `/api/agents/{agentId}/sessions` | List sessions (paginated) |
| GET | `/api/sessions/{sessionId}/messages` | List messages (paginated) |
| GET | `/api/agents/{agentId}/files` | List knowledge files |
| POST | `/api/agents/{agentId}/files` | Upload `.md` file (multipart, max 10MB) |
| DELETE | `/api/agents/{agentId}/files/{fileId}` | Delete knowledge file |
| POST | `/api/agents/{agentId}/files/{fileId}/reprocess` | Reprocess file |
| WS | `/ws/chat/{slug}?sessionId={id}` | WebSocket chat connection |
| GET | `/api/agents/{id}/mcp-tokens` | List the agent's MCP tokens (members; plan with MCP) |
| POST | `/api/agents/{id}/mcp-tokens` | Create an agent MCP token (the value and `serverUrl` are returned once; max 10 active) |
| DELETE | `/api/agents/{id}/mcp-tokens/{tokenId}` | Revoke an agent MCP token |
| GET | `/api/agents/{id}/mcp-logs` | Agent function usage log (token and panel chat; last 90 days, paginated) |
| POST | `/api/mcp` | MCP server (Streamable HTTP, `Authorization: Bearer avabot_agt_...`; operates only the token's agent) |
| POST | `/api/agents/{id}/token-packs` | Buy a token pack with PIX, boleto or credit card, typed or saved (owner; a 30-day lot is created on confirmation) |
| GET | `/api/agents/{id}/token-quota` | Available tokens (plan and purchased), next expiration, frozen flag and month stats (members) |
| GET | `/api/agents/{id}/token-lots` | Token lots with received, used, remaining, expiry and status (members; paginated) |
| GET / POST / DELETE | `/api/agents/{id}/subscription` | Read, create (upgrade with payment) or cancel the plan subscription |
| PUT | `/api/agents/{id}/subscription/card` | Replace the subscription's credit card (owner; accepts `saveCard` / `useSavedCard`) |
| GET / DELETE | `/api/me/saved-card` | Read (brand, last 4, date; never the token) or remove the account's saved credit card |
| GET | `/api/purchases/{purchaseId}/payment` | Payment status, PIX QR Code or boleto line (members) |
| POST | `/api/purchases/{purchaseId}/cancel` | Cancel a pending payment (owner) |
| GET | `/api/purchases/{purchaseId}/boleto` | Boleto PDF served by the API (members; `503` `boleto_unavailable` when it cannot be fetched) |
| POST | `/api/webhooks/payments` | Payment provider webhook (`asaas-access-token` header; idempotent) |

### WebSocket Protocol

```
1. Connect: ws://localhost:5000/ws/chat/{slug}?sessionId={id}
2. Receive: {"type":"ready"}
3. Send:    {"type":"message","content":"Hello"}
4. Receive: {"type":"chunk","content":"H"}
            {"type":"chunk","content":"ello"}
            {"type":"done"}
```

### Bruno Collection

Import the collection from `bruno/AvaBot API/` in [Bruno](https://www.usebruno.com/) for interactive API testing. Fill the `email` and `password` variables in `collection.bru` (never commit real values); `Auth/Login` stores the token in the `token` variable for the other requests.

---

## 🔌 MCP para assistentes de IA

O AvaBot expõe um servidor **MCP** (Model Context Protocol) em `/api/mcp`. Desde a feature 029 o acesso é **por agente**: um membro cria um **token do agente** na página **MCP** do agente (`avabot_agt_...`, exibido uma única vez, até 10 ativos por agente, revogável a qualquer momento por qualquer membro). Um assistente compatível (Claude Code, Claude Desktop via `mcp-remote`, Cursor, VS Code) conectado com esse token opera **só aquele agente**: as 36 ferramentas não recebem `agentId` e ajustam prompt e modelo de IA, leem conversas e logs de consulta Power BI, fazem perguntas de teste, configuram Power BI, Telegram e o acesso do WhatsApp e mantêm a base de conhecimento. `listar_agentes`, `criar_agente` e `definir_agente_ativo` saíram do token. As chaves antigas da conta (`avabot_mcp_...`) **deixaram de funcionar** e recebem `401` com a orientação de criar um token no agente.

O **próprio agente** usa as mesmas funções no chat flutuante do painel (canal Painel): só para membros logados (WebSocket com o JWT em `access_token`), sem `testar_agente`, com `definir_agente_ativo` só para o dono e com **confirmação na conversa** antes das alterações irreversíveis (`remover_documento`, `remover_contato_whatsapp`, `rejeitar_solicitacao_whatsapp`, `desvincular_dataset_powerbi`). Conversas públicas nunca têm essas funções.

Regras, por construção: MCP só em planos com o recurso (Business, Business + BI e Max), tanto pelo token quanto pelo chat do painel; **agentes não são excluídos**; **nenhuma função lê ou grava credenciais** (chave de API do modelo, Directory ID, App ID e segredo do Power BI, tokens do Telegram e do WhatsApp), e uma chamada com um desses campos é recusada inteira. Toda função executada fica no **registro de uso** da página MCP (origem, autor, resultado; 90 dias). Em produção o proxy precisa repassar `/api/mcp` sem buffer e com timeout de leitura de 120 s. Passo a passo, lista das ferramentas e depuração em [docs/MCP_SETUP.md](docs/MCP_SETUP.md); fluxo em [docs/agent-mcp-flow.mmd](docs/agent-mcp-flow.mmd).

---

## 🤖 CLI Agent Loader

Create and sync agents from local files:

```bash
# Structure
agent_input/
├── system_prompt.md    # Agent personality (required)
├── description.md      # Agent description (optional)
└── docs/               # Knowledge base (.md files)
    ├── doc1.md
    └── doc2.md

# Run from backend/ (reads ../agent_input)
cd backend
dotnet run --project AvaBot.Console -- "Agent Name"
```

The CLI will:
- Create the agent if it doesn't exist, or update it if it does
- Sync all `.md` files from `docs/` (upload new, replace changed, remove orphans)

---

## 🚀 Deployment

### Environments

| Environment | `ASPNETCORE_ENVIRONMENT` | Where | Settings / secrets | How it is published |
|---|---|---|---|---|
| Development | `Development` | local machine | `appsettings.Development.json` | — |
| Docker | `Docker` | local `docker compose` | `appsettings.Docker.json` + `.env` | — |
| **Homolog** | `Homolog` | cluster, namespace `avabot-homolog`, **https://homolog.avabot.net** | `appsettings.Homolog.json` + GitHub environment `homolog` (`AVABOT_HOMOLOG_*`, see `.env.homolog.example`) | **manually only** (`deploy-homolog.yml`, usually with `ref=env/homolog`) |
| Production | `Production` | cluster, namespace `avabot`, https://avabot.net | `appsettings.Production.json` + GitHub secrets `AVABOT_*` | manual only (`deploy-prod.yml`) |

Homolog has its own database, JWT secret and encryption key; the pipeline refuses values equal to
production's. Its frontend is built with `VITE_APP_ENV=homolog` (a "Homologação" banner and
`noindex`), and the Telegram webhook goes to `Telegram__WebhookBaseUrl`
(`https://homolog.avabot.net/api/telegram`). Bootstrap, secrets and operations:
[`deploy/k8s/README.md`](deploy/k8s/README.md#homologação-avabot-homolog).

### Production

Production runs on the shared DigitalOcean Kubernetes cluster (`do-nyc2-emagine-k8s`, namespace `avabot`), behind Cloudflare Tunnel and ingress-nginx. Deploys are manual only (merging to `main` does not publish): Actions → **Deploy Production** (`ref`, `skip_tests`) runs `.github/workflows/deploy-prod.yml`, which tests, publishes the `avabot-api` and `avabot-web` images to GHCR and applies `deploy/k8s/avabot`. See [`deploy/k8s/README.md`](deploy/k8s/README.md) for architecture, bootstrap, rollback and operations.

**Required secrets (environment `production`):** `KUBECONFIG` (deployer ServiceAccount, never the admin one), `AVABOT_CONNECTION_STRING`, `AVABOT_JWT_SECRET`, `POWERBI_SECRET_ENCRYPTION_KEY`, `GHCR_PULL_TOKEN` (+ variable `GHCR_PULL_USER`).

**Optional payment secrets:** `AVABOT_PAYMENT_API_KEY` (must start with `$aact_prod_`) and `AVABOT_PAYMENT_WEBHOOK_TOKEN`; without them payments stay disabled, and the pipeline fails if only the old `AVABOT_ASAAS_*` names exist. The webhook is registered in the Asaas panel with `https://avabot.net/api/webhooks/payments` (see [docs/PAYMENTS.md](docs/PAYMENTS.md#configuração)).

`POWERBI_SECRET_ENCRYPTION_KEY` is required: it is the AES-256 key that protects each
agent's stored credentials (OpenAI API key and Power BI client secret). Use a fresh
32-byte base64 value (`openssl rand -base64 32`), different from the one used in
development — rotating it afterwards makes every already-saved credential unreadable.

---

## 💾 Database

### Schema

The database uses `avabot_` prefix on all tables:

| Table | Description |
|-------|-------------|
| `avabot_agents` | Agent configurations |
| `avabot_knowledge_files` | Uploaded knowledge documents |
| `avabot_chat_sessions` | Chat sessions with user data |
| `avabot_chat_messages` | Individual chat messages |

### Initialize

```bash
psql -U postgres -d avabot -f backend/avabot.sql
```

### Backup

```bash
docker compose exec postgres pg_dump -U postgres avabot > backup.sql
```

### Restore

```bash
docker compose exec -T postgres psql -U postgres avabot < backup.sql
```

---

## 👨‍💻 Author

Developed by **[Rodrigo Landim](https://github.com/emaginebr)**

---

## 📄 License

This project is licensed under the **MIT License** - see the [LICENSE](LICENSE) file for details.

---

**⭐ If you find this project useful, please consider giving it a star!**
