# Implementation Plan: MCP por agente

**Branch**: `029-agent-scoped-mcp` | **Date**: 2026-12-07 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/029-agent-scoped-mcp/spec.md`

## Summary

O acesso MCP deixa de ser da conta e passa a ser do agente: cada agente tem tokens próprios (até 10
ativos), e um token só opera o seu agente. As chaves por conta param na implantação (Q3 = A).

As 38 ferramentas do MCP viram um **catálogo único de funções do agente** na camada Application
(research R1), usado por dois adaptadores:
- o servidor MCP (uma `McpServerTool` por função, sem `agentId`);
- o chat do painel, onde o próprio agente executa as funções sobre si mesmo, com as permissões da
  pessoa logada, só em planos com MCP (Q1 = A) e com confirmação, imposta no servidor, antes de
  alterações irreversíveis (Q2 = A, research R6).

O WebSocket do chat passa a autenticar as sessões do painel com o JWT (research R5), para que ninguém
administre um agente só conhecendo um `sessionId`. Cada função executada vai para um registro de uso
consultável na nova página MCP do agente.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend)

**Primary Dependencies**: ASP.NET Core 9, EF Core 9 + Npgsql, FluentValidation, AutoMapper,
`ModelContextProtocol.AspNetCore` 2.2.0 (já na API; `WithTools(IEnumerable<McpServerTool>)`),
`IMemoryCache`, `BackgroundService`; frontend com React Router 7, Zustand 5, Tailwind 4, sonner 2.
**Nenhuma dependência nova.**

**Storage**: PostgreSQL. Migração `AgentScopedMcp`: tabelas `avabot_agent_mcp_tokens` e
`avabot_agent_function_logs`, coluna `panel_user_id` em `avabot_chat_sessions`, remoção de
`avabot_mcp_access_keys`.

**Testing**:
- xUnit + Moq em `AvaBot.Tests`: catálogo (todas as funções sem `agentId`; exclusões por origem),
  runner (plano, dono, recurso, log, guarda de credenciais), confirmação (rodada seguinte, uso único,
  argumentos diferentes, expiração), autenticação por token (válido, revogado, prefixo antigo),
  `AgentMcpTokenService` (limite, revogação, outro agente), WebSocket do painel (sem/errado
  `access_token`), toolset do chat (sem plano, não membro, canal público);
- adaptar os testes atuais das ferramentas MCP ao catálogo;
- `AvaBot.Tests.API`: rotas de tokens e log, MCP com token de agente (compilam; sem banco local);
- frontend: `tsc`, `npm run lint`, build.

**Target Platform**: API Linux em contêiner no cluster `do-nyc2-emagine-k8s` (produção e homologação).

**Project Type**: web (backend + frontend).

**Performance Goals**: autenticação por token = 1 consulta indexada por hash (como hoje);
`last_used_at` gravado no máximo 1×/min por token; log de uso em 1 `INSERT` por função.

**Constraints**:
- Nenhum token devolvido depois da criação; nunca logar token (constitution).
- Nenhuma credencial de integração exposta pelo MCP nem pelo chat (filtro atual de segredos mantido).
- Conversas públicas nunca recebem as funções (SC-004).

**Scale/Scope**: ~25 arquivos de backend (8 de ferramentas refeitos como catálogo) e ~10 de frontend;
4 rotas novas, 3 removidas; 1 página nova.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Situação |
|---|---|
| Clean Architecture | ✅ Catálogo e runner em `Application`; adaptadores MCP e WebSocket na `API`; entidades em `Domain`; repositórios em `Infra` |
| EF Core, tabelas `avabot_*` snake_case, FKs `fk_*` ClientSetNull, timestamps sem timezone | ✅ data-model.md |
| FluentValidation nos DTOs de entrada | ✅ `AgentMcpTokenInsertInfoValidator` |
| Envelope `Result` | ✅ |
| Isolamento por membro; ações sensíveis só do dono | ✅ rotas de token para membros; `definir_agente_ativo` fora do token e só para o dono no chat |
| Nenhuma credencial devolvida pela API ou MCP; nunca logar token | ✅ hash SHA-256; valor só na criação |
| Stack fechada | ✅ nenhuma dependência nova |
| Autenticação — linha "MCP" (constitution 2.5.0: token do agente, `avabot_agent_mcp_tokens`, um único agente; funções no chat do painel só para membros autenticados) | ✅ emenda aplicada |
| Commits `fix:` | ✅ |

**Re-check pós-design**: sem violações. A linha MCP da tabela de autenticação foi emendada na
constitution 2.5.0 (2026-12-07).

## Project Structure

### Documentation (this feature)

```text
specs/029-agent-scoped-mcp/
├── plan.md
├── research.md          # R1–R9
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md           # tokens, log, WebSocket, MCP, chat do painel
│   └── ui.md            # página MCP, Minha conta, chat
├── checklists/requirements.md
└── tasks.md             # /speckit.tasks
```

### Source Code

```text
backend/
├── AvaBot.DTO/
│   ├── AgentMcpTokenDTOs.cs                 # novo (info, insert, created, lista, log)
│   ├── AgentFunctionEnums.cs                # AgentFunctionSource (novo)
│   └── McpAccessKeyDTOs.cs                  # removido
├── AvaBot.Domain/Models/
│   ├── AgentMcpToken.cs, AgentFunctionLog.cs   # novos
│   ├── ChatSession.cs                       # PanelUserId
│   └── McpAccessKey.cs                      # removido
├── AvaBot.Infra.Interfaces/Repository/
│   ├── IAgentMcpTokenRepository.cs, IAgentFunctionLogRepository.cs   # novos
│   └── IMcpAccessKeyRepository.cs          # removido
├── AvaBot.Infra/
│   ├── Repository/AgentMcpTokenRepository.cs, AgentFunctionLogRepository.cs
│   ├── Context/AvaBotContext.cs
│   └── Migrations/*_AgentScopedMcp.cs
├── AvaBot.Application/
│   ├── Services/AgentFunctions/
│   │   ├── IAgentFunction.cs, AgentFunctionContext.cs, AgentFunctionCatalog.cs
│   │   ├── AgentFunctionRunner.cs           # plano, dono, recurso, log, erros, guarda de segredos
│   │   ├── AgentFunctionConfirmations.cs    # R6
│   │   ├── AgentFunctionToolset.cs          # ChatToolDefinition para o ChatService
│   │   └── Functions/*.cs                   # Agent, AiModel, Channel, Conversation, Knowledge, PowerBI, WhatsappAccess
│   ├── Services/AgentMcpTokenService.cs     # criar, listar, revogar, autenticar, last_used
│   ├── Services/AgentFunctionLogCleanupService.cs   # BackgroundService (90 dias)
│   ├── Services/ChatService.cs              # combina toolset do agente + Power BI no canal painel
│   └── Services/McpAccessKeyService.cs      # removido
├── AvaBot.API/
│   ├── Auth/AgentMcpTokenAuthenticationHandler.cs   # substitui McpAccessKeyAuthenticationHandler
│   ├── Mcp/AgentFunctionMcpTool.cs          # McpServerTool por função
│   ├── Mcp/Tools/*                          # removidos (viram Functions/*)
│   ├── Mcp/McpCaller.cs, McpAgentAccess.cs, McpServerInstructions.cs   # ajustados ao token
│   ├── Controllers/AgentMcpTokenController.cs   # tokens e log (novo)
│   ├── Controllers/McpAccessKeyController.cs    # removido
│   ├── Controllers/SessionController.cs     # panel_user_id
│   ├── WebSocket/ChatWebSocketHandler.cs    # access_token nas sessões do painel; eventos "function"
│   └── Program.cs
├── AvaBot.Tests/, AvaBot.Tests.API/

frontend/src/
├── types/mcpToken.ts, Services/AgentMcpTokenService.ts, hooks/useAgentMcpTokens.ts
├── pages/admin/McpPage.tsx                  # nova (/admin/mcp)
├── pages/admin/AccountPage.tsx              # aviso no lugar das chaves
├── components/admin/mcp/*                   # McpConnectCard, McpTokenList, McpUsageLog
├── components/admin/layout/adminNav.ts      # item MCP no agente; sai "Chaves MCP"
├── hooks/useChat.ts / AgentChatWidget        # access_token e eventos "function"
└── App.tsx                                  # rota /admin/mcp

docs/MCP_SETUP.md, README.md                 # analyst
```

**Structure Decision**: web app existente (`backend/` + `frontend/`). Responsáveis: `dotnet-developer`
(backend), `frontend-react-developer` (frontend), `qa-developer` (testes), `analyst` (docs). Nenhum
arquivo de ambiente muda (`AgentFunctions:MaxCallsPerMessage` tem padrão no código).

## Complexity Tracking

| Violação | Por que é necessária | Alternativa mais simples rejeitada porque |
|---|---|---|
| Linha "MCP" da tabela de autenticação da constitution | O pedido do usuário é justamente trocar a chave por conta pelo token por agente | Manter a chave por conta contradiz a spec e a decisão Q3 = A |

Resolvido: emenda aplicada via `/speckit.constitution` (MINOR, 2.4.0 → 2.5.0):
"MCP: esquema próprio por token do agente (`AgentMcpTokenAuthenticationHandler`, tabela
`avabot_agent_mcp_tokens`, hash SHA-256) e policy dedicada; o token opera um único agente, age com as
permissões de membro do dono e não executa ações exclusivas do dono. O próprio agente executa as funções
do MCP no chat do painel, só para membros autenticados e com o plano que inclui MCP.".
