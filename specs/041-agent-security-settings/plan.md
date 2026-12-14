# Implementation Plan: Segurança configurável por agente

**Branch**: `041-agent-security-settings` | **Date**: 2026-12-14 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/041-agent-security-settings/spec.md`

## Summary

Os cinco limites de ritmo da feature 040 (perguntas por minuto, perguntas por conversa, conversas novas por hora por
origem, conexões simultâneas por origem e mensagens por minuto por contato) ganham valor próprio, opcional, em cada
agente: cinco colunas nulas em `avabot_agents`, em que nulo significa "usar o padrão de `ChatLimits`". Um resolvedor
único (`AgentChatLimits`) devolve os valores efetivos do agente, e `ChatRateLimiter`, `ChatGuard`, `SessionController`
e `ChatWebSocketHandler` passam a usá-lo. A chave de cada partição do limitador leva o agente e o valor do limite, de
modo que um valor novo vale na ação seguinte sem reiniciar nada. Toda alteração (limites e teto diário) é gravada numa
tabela de registro. O endpoint `agents/{id}/chat-protection` da feature 040 passa a trazer e receber os limites. No
painel, uma página nova "Segurança" (item de menu depois de "Aparência") reúne os limites, o teto diário e as perguntas
bloqueadas, que saem da página "Tokens". O MCP `obter_agente` passa a mostrar os limites em uso, só para leitura.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend)
**Primary Dependencies**: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper, `System.Threading.RateLimiting` (já em uso, feature 040); frontend com React Router 7, Tailwind 4, sonner 2. **Nenhuma dependência nova.**
**Storage**: PostgreSQL. Migração `AgentSecuritySettings`: 5 colunas nulas em `avabot_agents` e a tabela `avabot_agent_security_changes`.
**Testing**: xUnit + Moq (`AvaBot.Tests`); xUnit + Flurl (`AvaBot.Tests.API`, precisa de banco); `npm run lint` e `npm run build`.
**Target Platform**: API em Kubernetes (1 réplica); SPA no navegador.
**Project Type**: Web (backend + frontend).
**Performance Goals**: sem custo extra por pergunta: os limites vêm do agente, que já é carregado em cada ação.
**Constraints**: limites só por agente e dentro das faixas da spec (FR-004); só o dono altera (FR-006); nenhuma alteração do comportamento de quem fica no padrão (SC-005).
**Scale/Scope**: 5 configurações por agente; 1 página nova; 1 tabela de registro.

## Constitution Check

| Regra | Situação |
|---|---|
| Clean Architecture (DTO → Domain → Infra.Interfaces → Infra → Application → API) | OK: colunas no `Agent`, repositório do registro em Infra, regras em `Application/Services/Chat`, endpoint no controller existente |
| FluentValidation nos DTOs de entrada | OK: o validador da feature 040 ganha as faixas dos limites |
| Secrets fora do Git e dos logs | OK: nenhuma credencial nova |
| Frontend com Fetch nos `Services/`, Tailwind, sonner | OK |
| Agentes por área (dotnet-developer, frontend-react-developer, qa-developer, analyst) | OK |
| Sem dependência nova | OK |
| Commits `fix:` e só quando pedido | OK |

Nenhuma violação; a seção Complexity Tracking não se aplica.

## Project Structure

### Documentation (this feature)

```text
specs/041-agent-security-settings/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── http-api.md
│   └── ui.md
└── tasks.md
```

### Source Code (repository root)

```text
backend/
├── AvaBot.Domain/Models/Agent.cs                          # 5 colunas novas
├── AvaBot.Domain/Models/AgentSecurityChange.cs            # novo (registro)
├── AvaBot.DTO/ChatProtectionDTOs.cs                       # ChatLimitInfo + campos novos
├── AvaBot.Infra.Interfaces/Repository/IAgentSecurityChangeRepository.cs   # novo
├── AvaBot.Infra/Context/AvaBotContext.cs                  # mapeamento
├── AvaBot.Infra/Repository/AgentSecurityChangeRepository.cs               # novo
├── AvaBot.Infra/Migrations/*_AgentSecuritySettings.cs     # migração
├── AvaBot.Application/Services/Chat/AgentChatLimits.cs    # novo: valores efetivos + faixas
├── AvaBot.Application/Services/Chat/ChatRateLimiter.cs    # limites por chamada
├── AvaBot.Application/Services/Chat/ChatGuard.cs          # usa AgentChatLimits
├── AvaBot.Application/Services/Chat/ChatProtectionService.cs  # lê/grava limites + registro
├── AvaBot.Application/Services/AgentFunctions/Functions/AgentFunctions.cs # obter_agente mostra os limites
├── AvaBot.API/Controllers/SessionController.cs            # limite de conversas do agente
├── AvaBot.API/WebSocket/ChatWebSocketHandler.cs           # limite de conexões do agente
├── AvaBot.API/Validators/ChatProtectionUpdateInfoValidator.cs
└── AvaBot.Tests/...                                       # testes

frontend/src/
├── components/admin/layout/adminNav.ts                    # item "Segurança"
├── pages/admin/AgentSecurityPage.tsx                      # nova página
├── components/admin/security/ChatLimitsCard.tsx           # limites
├── components/admin/security/DailyCapCard.tsx             # teto (sai do ChatProtectionCard)
├── components/admin/security/ChatBlocksCard.tsx           # bloqueios (sai do ChatProtectionCard)
├── pages/admin/AiTokensPage.tsx                           # remove o cartão, põe atalho
├── Services/AiConfigService.ts / types/aiConfig.ts        # tipos e chamada
└── App/rotas                                              # rota /admin/security
```

**Structure Decision**: web app existente (backend + frontend). O endpoint `chat-protection` da feature 040 é estendido em vez de criar outro, porque já tem a regra de dono/membro e o mesmo recurso.

## Complexity Tracking

Não se aplica.
