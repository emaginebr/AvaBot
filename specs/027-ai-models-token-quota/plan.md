# Implementation Plan: Modelos de IA, cota mensal de tokens e chat no painel

**Branch**: `027-ai-models-token-quota` | **Date**: 2026-12-07 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `/specs/027-ai-models-token-quota/spec.md`

## Summary

O agente passa a ter uma configuração de IA própria: prompt de sistema e modo.
- **Modelos da AvaBot**: provedor, modelo e chave vêm da configuração do ambiente (inicialmente
  Qwen).
- **Modelos próprios**: OpenAI, Qwen (por URL compatível com OpenAI ou com Claude) ou Claude, com a
  chave do usuário cifrada.

O serviço de IA atual vira um roteador:
- monta a conexão a cada chamada e delega a um de dois adaptadores de protocolo;
- **OpenAI-compatible** usa o OpenAI SDK, que já existe no projeto;
- **Anthropic-compatible** usa o SDK oficial `Anthropic`, que é dependência nova.

No modo AvaBot:
- cada chamada verifica e debita uma cota mensal por agente, numa tabela de saldo com uma linha
  por mês e `UPDATE` atômico;
- sem saldo, todos os canais respondem "Sistema não disponível".

Mudanças na interface:
- a configuração de IA sai do cadastro do agente para a página nova "Modelos de IA";
- o dashboard ganha o chat do agente (canal `panel`) e o saldo do mês.

A geração de embeddings, sem uso desde a feature 021, é desligada, para a ingestão não depender
de chave OpenAI.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); TypeScript 6.x + React 19 (frontend)

**Primary Dependencies**:
- Já no projeto: ASP.NET Core 9, EF Core 9 + Npgsql, OpenAI SDK 2.10 (agora também para Qwen via
  `Endpoint`), FluentValidation, AutoMapper, `ISecretProtector`, `IOptions`.
- **Nova**: `Anthropic` 13.17.0 (SDK oficial da Anthropic para C#), em `AvaBot.Infra`.
- Frontend: React Router 7, Zustand 5, Tailwind 4, sonner 2; nada novo.

**Storage**: PostgreSQL. Migração `AddAiModelsAndTokenQuota`:
- 4 colunas novas e 1 renomeada em `avabot_agents`;
- tabela nova `avabot_agent_token_balances`;
- coluna `channel` em `avabot_chat_sessions`;
- coluna `ai_mode` em `avabot_ai_usage`.

**Testing**:
- xUnit + Moq em `AvaBot.Tests`: roteador, adaptadores com o protocolo simulado, cota, validação e
  migração da conexão;
- `AvaBot.Tests.API`: rotas novas, que precisam de banco;
- frontend: `npm run lint` e `tsc`.

**Target Platform**: API Linux em contêiner no cluster `do-nyc2-emagine-k8s` (produção e
homologação).

**Project Type**: web (backend + frontend).

**Performance Goals**:
- A verificação de saldo acrescenta 1 consulta por chamada sujeita à cota, e o débito 1 `UPDATE`
  por rodada. Os dois usam chave primária e devem levar menos de 5 ms cada.
- O streaming continua token a token nos dois protocolos.

**Constraints**:
- Nenhuma chave em resposta, log ou MCP.
- Só a chave da AvaBot vira secret nova.
- Excesso de cota limitado às respostas já em andamento.
- Nenhum agente existente pode parar de responder.

**Scale/Scope**:
- ~40 arquivos de backend e ~12 de frontend;
- 4 rotas novas, 2 ferramentas MCP novas e 1 página nova.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Regra | Situação |
|---|---|
| Clean Architecture (DTO → Domain → Infra.Interfaces → Infra → Application → API) | ✅ Enums em `AvaBot.DTO` (padrão da 026); interfaces em `Infra.Interfaces`; adaptadores em `Infra`; cota e validação em `Application` |
| EF Core único ORM, migração por `dotnet ef`, nomes `avabot_*` / `avabot_fk_*` / `ix_avabot_*` | ✅ |
| FluentValidation nos DTOs de entrada | ✅ `AgentAiConfigUpdateInfoValidator` |
| Envelope `Result<T>` (`sucesso`, `mensagem`, `erros`, `dados`) | ✅ |
| Credenciais cifradas com `ISecretProtector`, nunca devolvidas nem logadas | ✅ A chave do provedor segue o padrão da chave OpenAI de hoje |
| Secrets só em secrets (GitHub `AVABOT_*` → k8s → env), nunca no Git | ✅ `AvaBotModels__ApiKey`; mexer no cluster e nos secrets exige confirmação explícita |
| Frontend: fetch só em `Services/`, `interface`, arrow functions, Tailwind, pt-BR | ✅ |
| Commits `fix:` | ✅ |
| Stack fechada (tabela "Stack Tecnológica") | ⚠️ **Dependência nova** `Anthropic` 13.x. Justificada em Complexity Tracking; exige emenda MINOR da constitution via `/speckit.constitution` antes da implementação |

**Re-check pós-design**: sem novas violações. O gate passa com a emenda da stack, que fica como
pré-requisito da fase de implementação (tarefa T001).

## Project Structure

### Documentation (this feature)

```text
specs/027-ai-models-token-quota/
├── plan.md
├── research.md          # R1–R10
├── data-model.md
├── quickstart.md
├── contracts/
│   ├── api.md           # REST, WebSocket e MCP
│   └── ui.md            # página Modelos de IA, cadastro, dashboard, sessões
├── checklists/requirements.md
└── tasks.md             # /speckit.tasks
```

### Source Code

```text
backend/
├── AvaBot.DTO/
│   ├── AiModelEnums.cs                      # AiMode, AiProvider, AiApiFormat (novo)
│   ├── AiConfigDTOs.cs                      # AgentAiConfigInfo/UpdateInfo, TokenQuotaInfo, AiCatalogInfo, AiConnectionTestInfo (novo)
│   ├── AgentDTOs.cs                         # sai systemPrompt/chatModel/openAIApiKey do InsertInfo; AgentInfo com aiMode/aiProvider/aiModel
│   └── ChatSessionDTOs.cs                   # channel
├── AvaBot.Domain/Models/
│   ├── Agent.cs                             # AiMode, AiProvider, AiApiFormat, AiBaseUrl, AiApiKeyEncrypted
│   ├── AgentTokenBalance.cs                 # novo
│   ├── ChatSession.cs                       # Channel
│   └── AiUsageRecord.cs                     # AiMode
├── AvaBot.Infra.Interfaces/
│   ├── AppServices/IAiService.cs            # renomeado de IOpenAIService; mesmos métodos, sem embeddings; TestConnectionAsync
│   ├── AppServices/AiConnection.cs          # novo
│   ├── AppServices/IAiProtocolClient.cs     # novo (OpenAI-compatible / Anthropic-compatible)
│   ├── AppServices/TokenQuotaExceededException.cs, AvaBotModelsNotConfiguredException.cs
│   └── Repository/IAgentTokenBalanceRepository.cs
├── AvaBot.Infra/
│   ├── AppServices/AiService.cs             # roteador: resolve conexão, cota, usage (substitui OpenAIService)
│   ├── AppServices/OpenAICompatibleClient.cs   # extraído do OpenAIService atual
│   ├── AppServices/AnthropicCompatibleClient.cs # novo, SDK Anthropic
│   ├── AppServices/AiConnectionResolver.cs  # agente + settings → AiConnection
│   ├── AppServices/AiUsageMapper.cs         # renomeado de OpenAIUsageMapper; mapeia os dois usages
│   ├── Repository/AgentTokenBalanceRepository.cs
│   ├── Context/AvaBotContext.cs
│   └── Migrations/*_AddAiModelsAndTokenQuota.cs
├── AvaBot.Application/
│   ├── Settings/AiModelsSettings.cs, AvaBotModelsSettings.cs
│   ├── Prompts/DefaultSystemPrompt.md       # recurso embutido
│   ├── Services/AiConfig/AgentAiConfigService.cs
│   ├── Services/AiConfig/TokenQuotaService.cs
│   ├── Validators/AgentAiConfigUpdateInfoValidator.cs
│   ├── Services/ChatService.cs, IngestionService.cs (sem embeddings), AgentService.cs (criação com padrão)
│   ├── Services/TelegramService.cs, WhatsappService.cs  # mensagem de indisponível
│   └── DependencyInjection.cs
├── AvaBot.API/
│   ├── Controllers/AiConfigController.cs    # ai/catalog, agents/{id}/ai-config(+test), agents/{id}/token-quota
│   ├── Controllers/AgentController.cs       # remove openai/diagnose; 503 no teste
│   ├── Controllers/SessionController.cs     # channel=panel
│   ├── WebSocket/ChatWebSocketHandler.cs    # channel=panel; mensagem de indisponível
│   ├── Mcp/Tools/AgentTools.cs, AiModelTools.cs (novo), ConversationTools.cs
│   └── appsettings*.json                    # AiModels, AvaBotModels (devops-engineer)
├── AvaBot.Calibration/Program.cs            # IAiService
└── AvaBot.Tests/, AvaBot.Tests.API/

frontend/src/
├── types/aiConfig.ts
├── Services/AiConfigService.ts
├── hooks/useAiConfig.ts, useTokenQuota.ts
├── pages/admin/AiModelsPage.tsx             # nova
├── components/admin/ai/                     # ModeSelector, ProviderFields, ApiKeyField, QuotaCard, SystemPromptCard
├── components/admin/AgentForm.tsx           # sem prompt/modelo/chave
├── components/admin/dashboard/AgentChatCard.tsx, QuotaSummary.tsx
├── components/admin/layout/adminNav.ts      # item Modelos de IA
├── hooks/useChat.ts                         # aceita channel e sessão do painel
├── pages/admin/DashboardPage.tsx, SessionListPage.tsx
└── App.tsx                                  # rota /admin/ai-models

deploy/k8s/avabot*/ e .github/workflows/deploy-*.yml   # secret AVABOT_(HOMOLOG_)AI_API_KEY (devops-engineer, com confirmação)
docs/AI_MODELS.md, README.md
```

**Structure Decision**: mantém o layout `backend/` + `frontend/` da constitution. A troca de
provedor fica toda em `AvaBot.Infra/AppServices`, atrás de `IAiService`, e os chamadores
(`ChatService`, controllers, MCP) só mudam o nome da interface e o tratamento das exceções novas.

### Ordem de entrega

1. **Fundação**:
   - emenda da constitution (stack);
   - enums, entidade e migração;
   - settings e catálogo;
   - `IAiService` com o roteador e o adaptador OpenAI-compatible (comportamento atual preservado).
2. **US1 + US3**: modo AvaBot com Qwen, cota (verificação, débito e bloqueio) e mensagem de
   indisponível em todos os canais.
3. **US2**: adaptador Anthropic-compatible (Claude e Qwen/Claude), rotas `ai-config`, página
   "Modelos de IA" e limpeza do cadastro.
4. **US4**: saldo na página e no dashboard.
5. **US5**: chat no dashboard e canal nas sessões.
6. **Fechamento**:
   - MCP;
   - embeddings desligados;
   - docs;
   - secret nos ambientes, com confirmação.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|---|---|---|
| Dependência nova `Anthropic` 13.x | Claude, e o Qwen no modo "compatível com Claude", usam a Messages API: SSE próprio, blocos de `thinking` que precisam voltar intactos no loop de ferramentas, `stop_reason` de recusa e usage com cache. O SDK oficial trata tudo isso, e a constitution já prefere SDK oficial a pacote de comunidade. | `HttpClient` à mão reimplementaria SSE, uniões de blocos e erros tipados, com mais código e mais risco. A camada OpenAI-compatible do Claude perde recursos e o usage detalhado. `Microsoft.Extensions.AI` exigiria outro pacote e esconderia o usage por rodada da 026. |
