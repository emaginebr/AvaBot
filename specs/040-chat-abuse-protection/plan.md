# Implementation Plan: Proteção das conversas contra abuso e esgotamento de tokens

**Branch**: `040-chat-abuse-protection` | **Date**: 2026-12-13 | **Spec**: [spec.md](./spec.md)
**Input**: Feature specification from `/specs/040-chat-abuse-protection/spec.md`

## Summary

O chat público não tem limite de ritmo, de sessões, de tamanho nem teto diário; um robô esgota o saldo
do mês (ou a conta do dono, com chave própria). Há ainda duas falhas: a conversa em tempo real aceita
qualquer `sessionId` público sem o código de retomada, e o webhook do WhatsApp não tem credencial.

Abordagem, em duas entregas:
- **A (US1, sem migração)**: o WebSocket exige `resumeToken` + agente correto para sessões públicas,
  com uma conexão por sessão; o widget passa o `resumeToken` na URL. Publicada sozinha.
- **B (US2–US6, migração `ChatAbuseProtection`)**: um `ChatGuard` único em
  `ChatService.ProcessMessageAsync` (tamanho → total da sessão → ritmo → teto diário), limites em
  memória com `System.Threading.RateLimiting`, teto diário público com consumo somado a cada rodada,
  e-mails únicos por dia ao dono, segredo do webhook do WhatsApp, origem real pelo `CF-Connecting-IP`,
  contagem de bloqueios e logs sem conteúdo.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend, widget em Vite 8 lib)
**Primary Dependencies**: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `System.Threading.RateLimiting` (runtime do .NET), `IMemoryCache`, emails da feature 025 (fila + modelos embutidos), OpenAI SDK 2.10 / Anthropic 13.x (teto de saída). **Nenhuma dependência nova.**
**Storage**: PostgreSQL. Migração `ChatAbuseProtection`: 2 colunas em `avabot_agents`, 3 em `avabot_chat_sessions`, tabelas `avabot_agent_daily_usage` e `avabot_chat_blocks`.
**Testing**: xUnit (`AvaBot.Tests`, unitários); `AvaBot.Tests.API` (Flurl) para 401/404/429 em ambiente com banco.
**Target Platform**: Linux container no Kubernetes (`avabot` / `avabot-homolog`), atrás de Cloudflare Tunnel + ingress-nginx; **1 réplica da API**.
**Project Type**: webapp (backend + frontend).
**Performance Goals**: verificação do guard < 5 ms por pergunta (memória + 1 leitura do consumo diário); visitante legítimo não percebe mudança (SC-008).
**Constraints**: limites contados em memória (aceito pela spec com 1 réplica); teto diário no banco (freio global); nenhuma chamada à IA para recusas.
**Scale/Scope**: ~15 arquivos de backend, ~6 de frontend, 3 modelos de e-mail, 1 migração.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra da constitution | Situação |
|---|---|
| Stack fixa (.NET 9, EF Core 9, React 19, Tailwind 4, Zustand, sonner) sem dependência nova sem justificativa | ✅ Nenhuma dependência nova; `System.Threading.RateLimiting` é do runtime. |
| Clean Architecture (DTO → Domain → Infra.Interfaces → Infra → Application → API) | ✅ Guard e regras no Application; repositórios no Infra; WebSocket/controllers só orquestram. |
| Secrets nunca no Git, em logs ou no código | ✅ `whatsapp_webhook_secret` gerado em runtime, nunca logado nem exposto em DTO/MCP; logs deixam de gravar conteúdo e dados pessoais (FR-024). |
| Usuário logado por `User.GetUserId()`, nunca do body | ✅ Endpoints novos de proteção usam o usuário do JWT; só dono altera. |
| Validação com FluentValidation | ✅ `ChatProtectionUpdateValidator` (1–100 ou null). |
| Migração EF por feature, rodada de dentro de `backend/` | ✅ `ChatAbuseProtection` (entrega B). |
| Frontend: sonner para alertas, Tailwind | ✅ Avisos `refused` no chat; toasts no painel. |
| Neutralidade de provedor de pagamento (feature 038) | ✅ Não toca em pagamentos. |
| Agentes por pasta (dotnet-developer, react-developer, qa-developer, devops-engineer, analyst) | ✅ Respeitado na divisão de tarefas. |
| Deploy só manual; homologação antes de produção | ✅ Entrega A e B passam por homologação (quickstart). |

**Resultado**: passa, sem violações.

## Project Structure

### Documentation (this feature)

```text
specs/040-chat-abuse-protection/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── websocket-chat.md
│   ├── http-api.md
│   └── ui-and-emails.md
└── tasks.md             # /speckit.tasks
```

### Source Code (repository root)

```text
backend/
├── AvaBot.DTO/
│   ├── ChatProtectionInfo.cs, ChatProtectionUpdateInfo.cs, ChatBlocksSummaryInfo.cs   # novos
├── AvaBot.Domain/
│   ├── Enums/ChatRefusalReason.cs                                                   # novo
│   └── Models/Agent.cs (+DailyPublicCapPercent, +WhatsappWebhookSecret),
│       ChatSession.cs (+ClientIp, UserAgent, OriginSite),
│       AgentDailyUsage.cs, ChatBlock.cs                                              # novos
├── AvaBot.Infra.Interfaces/Repository/IAgentDailyUsageRepository.cs, IChatBlockRepository.cs
├── AvaBot.Infra/
│   ├── Context/AvaBotContext.cs, Migrations/*_ChatAbuseProtection.cs
│   ├── Repository/AgentDailyUsageRepository.cs, ChatBlockRepository.cs
│   └── AppServices/AiService.cs (soma pública no OnRound), AiLimits.cs (novo),
│       OpenAICompatibleClient.cs (MaxOutputTokenCount), AnthropicCompatibleClient.cs
├── AvaBot.Application/
│   ├── Settings/ChatLimitsSettings.cs                                                # novo
│   ├── Services/Chat/ChatGuard.cs, ChatRateLimiter.cs, ChatRefusedException.cs,
│   │   DailyCapService.cs, ChatBlockService.cs                                        # novos
│   ├── Services/ChatService.cs (guard em ProcessMessageAsync, LogRequest sem conteúdo)
│   ├── Services/AiConfig/TokenQuotaService.cs (e-mails de saldo)
│   ├── Services/TelegramService.cs, WhatsappService.cs (limite por contato, aviso único, logs)
│   ├── Services/Email/EmailNotificationService.cs + EmailTemplates/{token-balance-low,token-balance-exhausted,daily-cap-reached}/
│   └── Startup (DI)
├── AvaBot.API/
│   ├── WebSocket/ChatWebSocketHandler.cs, ChatConnectionRegistry.cs (novo)
│   ├── Http/ClientOrigin.cs                                                          # novo
│   ├── Controllers/SessionController.cs, WhatsappController.cs, ChatProtectionController.cs (novo)
│   ├── Validators/ChatProtectionUpdateValidator.cs
│   └── appsettings.json (seção ChatLimits)
├── AvaBot.Tests/ (Application/Services/Chat/*, API/WebSocket/*)
└── AvaBot.Tests.API/ (ChatProtection, Sessions 429, Whatsapp 401, WebSocket 404)

frontend/src/
├── hooks/useChatWidget.ts, hooks/useChat.ts          # resumeToken na URL; mensagem refused; close 1008
├── components/chat/ChatWindow.tsx                     # maxLength 2000 + contador; aviso do sistema
├── Services/AgentService.ts, types/agent.ts           # chat-protection e chat-blocks
└── components/admin/tokens/ChatProtectionCard.tsx      # teto diário + bloqueios (novo)

docs/WIDGET.md, docs/base-conhecimento/*                # limites e teto explicados ao cliente
```

**Structure Decision**: webapp existente (backend/ + frontend/). Nada de projeto novo. O guard fica no
Application, onde já mora `ProcessMessageAsync`, ponto único dos três canais públicos.

## Entregas

| Entrega | Histórias | Migração | Publicação |
|---|---|---|---|
| A | US1 | não | Homologação → produção, antes de B |
| B | US2, US3, US4, US5, US6 | `ChatAbuseProtection` | Homologação (com o passo 0 do quickstart) → produção |

## Riscos

- **IP real**: se o `CF-Connecting-IP` não chegar à API, todo visitante teria o mesmo IP e os limites por
  origem bloqueariam todos. Mitigação: passo 0 do quickstart antes de ativar; os limites por origem
  ficam desligáveis por configuração (`SessionsPerHourPerOrigin`/`ConnectionsPerOrigin = 0`).
- **Abas abertas na publicação da entrega A**: perdem a reconexão até recarregar. Aceito.
- **Reinício da API zera os limites em memória**: aceito; o teto diário e o total por sessão ficam no banco.

## Complexity Tracking

Sem violações da constitution a justificar.
