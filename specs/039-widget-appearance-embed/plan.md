# Implementation Plan: Aparência do agente configurada no painel e código de instalação

**Branch**: `039-widget-appearance-embed` | **Date**: 2026-12-12 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/039-widget-appearance-embed/spec.md`

## Summary

A aparência do agente no site (cor, estilo do avatar, botão de fechar e mensagem do balão) passa a
ser guardada no agente (4 colunas em `avabot_agents`) e entregue pela rota pública `chat-config`. O
`widget.js` ganha inicialização automática por `<script … data-agent="SLUG">`, derivando a API da
origem do script; `Avabot.init` continua para o código antigo, ignorando os parâmetros de aparência. A
página de edição do agente ganha a seção "Aparência e instalação", com o código para copiar, as
opções e uma prévia feita com o mesmo `AvatarBubble` do widget.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend, widget em Vite 8 lib)
**Primary Dependencies**: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper; frontend com React Router 7, Zustand 5, Tailwind 4, sonner 2, Clipboard API. **Nenhuma dependência nova.**
**Storage**: PostgreSQL. Migração `AddAgentWidgetAppearance`: 4 colunas em `avabot_agents` com padrões, sem cópia de dados.
**Testing**: xUnit (`AvaBot.Tests`: validador, mapeamento do `chat-config`, controller); `AvaBot.Tests.API` (rota pública e `PUT`); frontend: `npm run lint` + `npm run build`.
**Target Platform**: API no cluster k8s; `widget.js` embutido em sites de terceiros (Shadow DOM).
**Project Type**: webapp (backend + frontend).
**Performance Goals**: aparência nova visível em ≤ 5 min (cache de 60 s na rota pública).
**Constraints**: código de instalação sem nenhuma opção; compatibilidade com `Avabot.init`; contraste ≥ 4,5:1; uma instância por página.
**Scale/Scope**: 1 migração, ~6 arquivos de backend, ~8 de frontend.

## Constitution Check

| Regra | Situação |
|---|---|
| Clean Architecture (DTO → Domain → Infra → Application → API) | ✅ campos seguem as camadas do `Agent` |
| DTOs com `[JsonPropertyName]` camelCase | ✅ |
| Tabelas/colunas snake_case com prefixo `avabot_` | ✅ colunas `widget_*` em `avabot_agents` |
| FluentValidation para entrada | ✅ `AgentInsertInfoValidator` |
| Rotas anônimas só com dados públicos | ✅ `chat-config` ganha só dados de exibição |
| Frontend: Tailwind, sonner, sem dependência nova | ✅ |
| Responsabilidade dos agentes | backend → `dotnet-developer`; testes → `qa-developer`; `frontend/` → `frontend-react-developer`; docs → `analyst` |
| Commits `fix:` | ✅ |

Sem violações. Reavaliado após o desenho: sem mudanças.

## Project Structure

### Documentation (this feature)

```text
specs/039-widget-appearance-embed/
├── plan.md
├── research.md
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md
│   └── ui.md
└── checklists/requirements.md
```

### Source Code (repository root)

```text
backend/
├── AvaBot.Domain/Models/Agent.cs                      # 4 propriedades + enum AgentWidgetAvatarStyle
├── AvaBot.DTO/AgentDTOs.cs                            # AgentInfo, AgentInsertInfo, AgentChatConfigInfo
├── AvaBot.Infra/Context/AvaBotContext.cs              # mapeamento widget_*
├── AvaBot.Infra/Migrations/*_AddAgentWidgetAppearance # migração
├── AvaBot.Application/Services/AgentService.cs        # gravação (ausente = mantém; vazio = padrão)
├── AvaBot.API/Validators/AgentInsertInfoValidator.cs  # regras
└── AvaBot.API/Controllers/AgentController.cs          # chat-config com aparência + Cache-Control

frontend/src/
├── widget/entry.tsx                                   # auto-init por data-agent, trava, compat
├── components/chat/ChatWidget.tsx                     # aparência vinda do chat-config, fechar
├── components/chat/AvatarBubble.tsx                   # variant large/small/round, botão ×
├── components/chat/ChatWindow.tsx (+ filhos)          # cor por variáveis CSS
├── pages/chat/ChatPage.tsx                            # cor do agente
├── utils/widgetColor.ts                               # contraste e variáveis CSS
├── components/admin/AgentAppearanceSection.tsx        # código, opções, prévia
├── pages/admin/AgentFormPage.tsx                      # inclui a seção
└── types/agent.ts                                     # campos novos
```

**Structure Decision**: webapp existente; nenhuma pasta nova além do componente da seção e do util
de cor.

## Complexity Tracking

Nenhuma violação a justificar.
