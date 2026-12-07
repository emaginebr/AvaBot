# Tasks: Modelos de IA, cota mensal de tokens e chat no painel

**Input**: Design documents from `/specs/027-ai-models-token-quota/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui.md, quickstart.md

**Tests**: incluídos. Seguem o padrão do projeto: unitários em `backend/AvaBot.Tests` (o
`qa-developer` é o responsável) e de API em `backend/AvaBot.Tests.API`, que precisam de banco.

**Organization**: por user story da spec (US1–US5). Caminhos relativos à raiz do repositório.
Comandos .NET rodam de dentro de `backend/`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1–US5 da spec

---

## Phase 1: Setup

**Objetivo**: liberar a dependência nova e preparar a configuração.

- [X] T001 Emendar a constitution para 2.4.0 (MINOR) via `/speckit.constitution`. Na tabela
  "Stack Tecnológica", acrescentar a linha "Anthropic SDK | 13.x | Chat e tool calling com Claude e
  endpoints compatíveis com Claude" e trocar a finalidade do OpenAI SDK para "Chat e tool calling em
  endpoints compatíveis com OpenAI (OpenAI, Qwen)", em `.specify/memory/constitution.md`.
  **Precisa da aprovação do usuário para a dependência nova.**
- [X] T002 Adicionar o pacote `Anthropic` 13.17.0 em `backend/AvaBot.Infra/AvaBot.Infra.csproj`
  (`dotnet add AvaBot.Infra package Anthropic --version 13.17.0`) e conferir `dotnet build`.
- [X] T003 [P] Acrescentar as seções `AiModels` e `AvaBotModels` (research R6) em:
  - `backend/AvaBot.API/appsettings.json`: catálogo completo e Qwen `qwen-plus`
    OpenAI-compatible, com `ApiKey` vazia e `MonthlyTokenQuota` 1000000;
  - `appsettings.Development.json`, `appsettings.Docker.json`, `appsettings.Homolog.json` e
    `appsettings.Production.json` do mesmo diretório: só o que difere.
  Sem nenhuma chave. Responsável: `devops-engineer`.
- [X] T004 [P] Documentar `AvaBotModels__ApiKey` em `.env.example`, `.env.prod.example` e
  `.env.homolog.example` (raiz do repositório), com valor vazio.

---

## Phase 2: Foundational (bloqueia todas as stories)

**Objetivo**: modelo de dados, configuração e serviço de IA roteado, com o comportamento atual
preservado (OpenAI com a chave do agente).

- [X] T005 [P] Criar `AiMode`, `AiProvider` e `AiApiFormat` (data-model) em
  `backend/AvaBot.DTO/AiModelEnums.cs`.
- [X] T006 [P] Criar `AiModelsSettings` (por provedor: `BaseUrl`, `OpenAICompatibleUrl`,
  `AnthropicCompatibleUrl`, `Models`) e `AvaBotModelsSettings` (`Provider`, `Model`, `ApiFormat`,
  `BaseUrl`, `ApiKey`, `MonthlyTokenQuota`, `DefaultSystemPrompt`) com validação na subida.
  - A lista de modelos não pode ser vazia e a cota tem de ser maior que 0.
  - `ApiKey` vazia é permitida.
  - Arquivos: `backend/AvaBot.Application/Settings/AiModelsSettings.cs` e
    `backend/AvaBot.Application/Settings/AvaBotModelsSettings.cs`.
- [X] T007 [P] Criar o recurso embutido do prompt padrão (research R7) em
  `backend/AvaBot.Application/Prompts/DefaultSystemPrompt.md`. Texto em pt-BR: assistente cordial,
  responde com base na base de conhecimento e admite quando não sabe. Registrar como
  `EmbeddedResource` em `backend/AvaBot.Application/AvaBot.Application.csproj`.
- [X] T008 Atualizar as entidades:
  - `backend/AvaBot.Domain/Models/Agent.cs`: `AiMode`, `AiProvider?`, `AiApiFormat?` e
    `AiBaseUrl?`; renomear `OpenAIApiKeyEncrypted` para `AiApiKeyEncrypted`;
  - `backend/AvaBot.Domain/Models/ChatSession.cs`: `Channel` (`AiUsageChannel?`);
  - `backend/AvaBot.Domain/Models/AiUsageRecord.cs`: `AiMode`;
  - novo `backend/AvaBot.Domain/Models/AgentTokenBalance.cs`: `AgentId`, `PeriodStart`
    (`DateOnly`), `QuotaTokens`, `UsedTokens`, `BlockedMessages`, `UpdatedAt` e a navegação
    `Agent`.
- [X] T009 Mapear no `backend/AvaBot.Infra/Context/AvaBotContext.cs`:
  - as colunas novas de `avabot_agents`;
  - a renomeação para `ai_api_key_encrypted`;
  - `channel` em `avabot_chat_sessions` e `ai_mode` em `avabot_ai_usage` (padrão 2);
  - a tabela `avabot_agent_token_balances`, com PK composta `(agent_id, period_start)` e a FK
    `avabot_fk_agents_token_balances` em Cascade.
- [X] T010 Gerar a migração `AddAiModelsAndTokenQuota` (`dotnet ef migrations add
  AddAiModelsAndTokenQuota -p AvaBot.Infra -s AvaBot.API`) em `backend/AvaBot.Infra/Migrations/`.
  - Conferir que a coluna é renomeada (`RenameColumn`), sem drop e add.
  - Acrescentar a carga de R8 com `migrationBuilder.Sql`: `ai_mode = 2, ai_provider = 1` onde há
    chave; `ai_mode = 1` nos demais.
- [X] T011 [P] Criar as exceções em `backend/AvaBot.Infra.Interfaces/AppServices/`:
  - `TokenQuotaExceededException.cs`;
  - `AvaBotModelsNotConfiguredException.cs`;
  - `AiServiceUnavailable.cs`, com a constante `Message = "Sistema não disponível no momento.
    Tente novamente mais tarde."`.
- [X] T012 [P] Criar `AiConnection` (`Mode`, `Provider`, `Format`, `BaseUrl`, `Model`, `ApiKey`,
  com `ToString()` sem a chave) em `backend/AvaBot.Infra.Interfaces/AppServices/AiConnection.cs`.
- [X] T013 Criar a interface `IAiProtocolClient` em
  `backend/AvaBot.Infra.Interfaces/AppServices/IAiProtocolClient.cs`.
  - Métodos: `CompleteAsync`, `StreamAsync`, `CompleteWithToolsAsync`, `StreamWithToolsAsync` e
    `TestAsync`, todos recebendo `AiConnection`, o prompt e as mensagens.
  - Cada rodada entrega o usage por callback: `Action<AiRoundUsage>`, com entrada, saída, cache,
    raciocínio e duração.
- [X] T014 Renomear `IOpenAIService` para `IAiService` em
  `backend/AvaBot.Infra.Interfaces/AppServices/IAiService.cs`.
  - Mesmos métodos de chat, sem o parâmetro `model`: o modelo vem da conexão resolvida.
  - Sai `GenerateEmbeddingAsync`.
  - `TestApiKeyAsync` vira `TestConnectionAsync(AiConnection)`.
  - Atualizar todos os usos (`ChatService`, `IngestionService`, `AgentController`,
    `ConversationTools`, `AvaBot.Calibration/Program.cs`, `DependencyInjection.cs`).
- [X] T015 Extrair do `OpenAIService` atual o adaptador OpenAI-compatible, em
  `backend/AvaBot.Infra/AppServices/OpenAICompatibleClient.cs`.
  - Usa `OpenAIClient` com `OpenAIClientOptions.Endpoint = connection.BaseUrl`.
  - Mantém o streaming, o loop de ferramentas e o usage por rodada da 026.
- [X] T016 Criar o resolvedor de conexão em
  `backend/AvaBot.Infra/AppServices/AiConnectionResolver.cs` (interface `IAiConnectionResolver`
  em Infra.Interfaces).
  - Recebe o agente e as settings e devolve a `AiConnection` (data-model, tabela "Conexão
    resolvida").
  - Decifra a chave só na hora da chamada.
  - Modo AvaBot sem `ApiKey` lança `AvaBotModelsNotConfiguredException`; modo próprio sem chave
    lança `MissingOpenAIKeyException`, renomeada para `MissingAiKeyException`.
- [X] T017 Criar o roteador em `backend/AvaBot.Infra/AppServices/AiService.cs`, que substitui o
  `OpenAIService.cs` (o arquivo antigo é removido).
  - Resolve a conexão e escolhe o adaptador pelo `Format`.
  - Registra o usage com `provider` real e `AiMode`, via `AiUsageMapper`. Renomear
    `OpenAIUsageMapper.cs` para `AiUsageMapper.cs`, com mapeamento para as duas fontes de usage.
  - Ainda **sem** cota. Ela entra na T027.
- [X] T018 Registrar settings, resolvedor, adaptadores e `IAiService` em
  `backend/AvaBot.Application/DependencyInjection.cs` e em `backend/AvaBot.Calibration/Program.cs`.
- [X] T019 [P] Atualizar os testes existentes para `IAiService` e a assinatura sem `model`:
  - `backend/AvaBot.Tests/Application/Services/ChatServiceTest.cs`;
  - `IngestionServiceTest.cs` e `KnowledgeChunkBackfillServiceTest.cs`, no mesmo diretório;
  - renomear `backend/AvaBot.Tests/Infra/AppServices/OpenAIUsageMapperTest.cs` para
    `AiUsageMapperTest.cs`.
- [X] T020 [P] Testar o resolvedor em `backend/AvaBot.Tests/Infra/AppServices/AiConnectionResolverTest.cs`:
  - AvaBot com e sem chave;
  - próprio OpenAI, Qwen com os dois formatos e Claude;
  - URL padrão do catálogo quando `BaseUrl` é nula;
  - `ToString()` sem a chave.
- [X] T021 Rodar `dotnet build` e `dotnet test AvaBot.Tests`. Todos os testes devem passar, com os
  agentes existentes (OpenAI com chave) funcionando como antes.

**Checkpoint**: o comportamento atual está preservado e a fundação está pronta.

---

## Phase 3: User Story 1 - Agente pronto com os modelos da AvaBot (P1) 🎯 MVP

**Goal**: um agente criado só com o nome nasce no modo AvaBot com o prompt padrão e responde pelo
Qwen do sistema.

**Independent Test**: quickstart §1.

- [X] T022 [US1] Na criação do agente (`backend/AvaBot.Application/Services/AgentService.cs`), gravar
  `AiMode.AvaBot` e uma cópia do prompt padrão vindo de `IDefaultSystemPromptProvider`.
  - O provider lê `AvaBotModels:DefaultSystemPrompt` ou o recurso embutido.
  - Arquivo novo: `backend/AvaBot.Application/Services/AiConfig/DefaultSystemPromptProvider.cs`.
- [X] T023 [US1] Tirar `SystemPrompt`, `ChatModel`, `OpenAIApiKey` e `RemoveOpenAIApiKey` de
  `AgentInsertInfo` e ajustar `AgentInfo` em `backend/AvaBot.DTO/AgentDTOs.cs`.
  - `AgentInfo`: saem `systemPrompt`, `chatModel` e `hasOpenAIApiKey`; entram `aiMode`,
    `aiProvider` e `aiModel` efetivos.
  - Ajustar o validator do insert e o perfil do AutoMapper em `backend/AvaBot.Application/`.
- [X] T024 [US1] Fazer `ChatService` deixar de receber `chatModel` (`ProcessMessageAsync` e
  `TestMessageAsync`).
  - Arquivo: `backend/AvaBot.Application/Services/ChatService.cs`.
  - Ajustar os chamadores: `ChatWebSocketHandler`, `TelegramService`, `WhatsappService`,
    `AgentController` e `ConversationTools`.
- [X] T025 [P] [US1] Testar a criação em `backend/AvaBot.Tests/Application/Services/AgentServiceTest.cs`:
  - nasce AvaBot;
  - recebe o prompt padrão (do recurso, ou da configuração quando ela existe);
  - uma mudança posterior do padrão não altera agentes existentes.
- [X] T026 [P] [US1] Testar no `AiService` que o modo AvaBot usa o provedor, o modelo e a chave do
  sistema, e grava usage com `ai_mode = 1` e `provider = qwen`.
  - Arquivo: `backend/AvaBot.Tests/Infra/AppServices/AiServiceTest.cs`, com os adaptadores
    mockados.

**Checkpoint**: US1 funciona sozinha (ainda sem cota).

---

## Phase 4: User Story 3 - Cota mensal de tokens (P1)

**Goal**: no modo AvaBot, cada uso debita do saldo do mês; sem saldo, todos os canais respondem
"Sistema não disponível".

**Independent Test**: quickstart §3.

- [X] T027 [US3] Criar `IAgentTokenBalanceRepository<AgentTokenBalance>` e a implementação.
  - Arquivos: `backend/AvaBot.Infra.Interfaces/Repository/IAgentTokenBalanceRepository.cs` e
    `backend/AvaBot.Infra/Repository/AgentTokenBalanceRepository.cs`.
  - `EnsurePeriodAsync(agentId, periodStart, quota)` via `INSERT ... ON CONFLICT DO NOTHING`.
  - `GetAsync`.
  - `AddUsedAsync(agentId, periodStart, tokens)` e `IncrementBlockedAsync`, ambos com
    `ExecuteUpdateAsync` atômico.
- [X] T028 [US3] Criar `ITokenQuotaService` e `TokenQuotaService` (research R5) em
  `backend/AvaBot.Application/Services/AiConfig/TokenQuotaService.cs` (interface em
  Infra.Interfaces).
  - `CurrentPeriodStart(nowUtc)`: dia 1 do mês, em UTC−3.
  - `EnsureAvailableAsync(agentId)`: cria a linha do mês, lança `TokenQuotaExceededException` e
    incrementa `blocked_messages` quando `used >= quota`.
  - `DebitAsync(agentId, tokens)`: usa escopo de DI próprio e nunca lança; uma falha vira aviso
    no log.
  - `GetStatusAsync(agentId)`: devolve `TokenQuotaInfo` (contracts/api.md, bloco `quota`).
- [X] T029 [US3] Ligar a cota no `backend/AvaBot.Infra/AppServices/AiService.cs`.
  - Quando a conexão é AvaBot e o tipo é `Chat`, `SearchRewrite` ou `AgentTest`: chamar
    `EnsureAvailableAsync` antes da primeira rodada e `DebitAsync(input + output)` no `finally`
    de cada rodada.
  - Não debitar tokens nulos.
  - Nunca verificar nem debitar no modo próprio nem no `TestConnectionAsync`.
- [X] T030 [US3] Tratar `TokenQuotaExceededException` e `AvaBotModelsNotConfiguredException` com
  a mensagem `AiServiceUnavailable.Message` nos canais:
  - `backend/AvaBot.API/WebSocket/ChatWebSocketHandler.cs`: mensagem `type: "error"`, sem fechar
    a conexão;
  - `backend/AvaBot.Application/Services/TelegramService.cs` e
    `backend/AvaBot.Application/Services/WhatsappService.cs`: resposta ao usuário;
  - `backend/AvaBot.API/Controllers/AgentController.cs`, no teste: 503 com os `erros` do
    contrato;
  - `backend/AvaBot.API/Mcp/Tools/ConversationTools.cs`: texto da ferramenta.
  Logar o motivo sem dados do visitante.
- [X] T031 [P] [US3] Testar a cota em
  `backend/AvaBot.Tests/Application/Services/AiConfig/TokenQuotaServiceTest.cs`:
  - período em Brasília, inclusive na virada do mês às 21h UTC;
  - bloqueio com `used >= quota` e incremento de bloqueadas;
  - `DebitAsync` engolindo falha;
  - status `ok`, `low` (abaixo de 10%) e `exhausted`.
- [X] T032 [P] [US3] Acrescentar testes de cota em
  `backend/AvaBot.Tests/Infra/AppServices/AiServiceTest.cs`:
  - AvaBot sem saldo não chama o adaptador;
  - o débito soma entrada e saída por rodada, inclusive na reescrita;
  - o modo próprio não verifica nem debita;
  - tokens nulos não são debitados.
- [X] T033 [P] [US3] Testar no `ChatServiceTest` e num teste do handler/Telegram que a exceção de
  cota vira a mensagem de indisponível.
  - Arquivos: `backend/AvaBot.Tests/Application/Services/ChatServiceTest.cs` e
    `backend/AvaBot.Tests/Application/Services/TelegramServiceTest.cs`.

**Checkpoint**: US1 + US3 formam o MVP: modelos da AvaBot com limite.

---

## Phase 5: User Story 2 - Área "Modelos de IA" com modelos próprios (P1)

**Goal**: a pessoa edita o prompt e escolhe AvaBot ou modelos próprios (OpenAI, Qwen, Claude),
com chave cifrada e teste de conexão; o cadastro do agente perde esses campos.

**Independent Test**: quickstart §2.

- [X] T034 [US2] Criar o adaptador Anthropic-compatible com o SDK `Anthropic`, seguindo research
  R2, em `backend/AvaBot.Infra/AppServices/AnthropicCompatibleClient.cs`.
  - Cliente: `AnthropicClient { ApiKey, BaseUrl }`.
  - Chamadas: `Messages.Create` / `CreateStreaming`, com `max_tokens` 4.096 (512 na reescrita),
    `output_config.effort = low` e sem `thinking`.
  - Ferramentas: `Tool` com `InputSchema` a partir do `ParametersJsonSchema`. O loop reconstrói
    cada bloco da resposta como `*Param`, preservando `thinking` com a assinatura.
  - Tratar `stop_reason` `refusal` com a mensagem genérica.
  - Usar `fallbacks: "default"` só para o provedor Claude na URL oficial.
  - O usage vem de `message_start` / `message_delta` no streaming.
- [X] T035 [P] [US2] Testar o adaptador em
  `backend/AvaBot.Tests/Infra/AppServices/AnthropicCompatibleClientTest.cs`, com um
  `HttpMessageHandler` falso servindo respostas e SSE gravados:
  - texto simples, streaming, loop com uma ferramenta (thinking ecoado), recusa;
  - usage por rodada;
  - a `BaseUrl` do Qwen respeitada.
- [X] T036 [P] [US2] Criar os DTOs em `backend/AvaBot.DTO/AiConfigDTOs.cs`: `AiCatalogInfo`,
  `AgentAiConfigInfo`, `AgentAiConfigUpdateInfo`, `TokenQuotaInfo`, `AiConnectionTestInfo` e
  `AiConnectionTestResult`, com nomes e valores em camelCase do contracts/api.md.
- [X] T037 [US2] Criar `AgentAiConfigUpdateInfoValidator` com as regras da tabela do contrato em
  `backend/AvaBot.Application/Validators/AgentAiConfigUpdateInfoValidator.cs`. Inclui a regra
  "modelo atual fora da lista é aceito".
- [X] T038 [US2] Criar `AgentAiConfigService` em
  `backend/AvaBot.Application/Services/AiConfig/AgentAiConfigService.cs`.
  - `GetCatalog`, `GetAsync(agentId)` e `UpdateAsync(agentId, info)`.
  - Cifrar a chave, aplicar `removeApiKey` e apagar a chave quando o provedor muda sem chave nova.
  - `TestAsync(agentId, info)`: chamada mínima sem cota; mensagens amigáveis do contrato; aviso de
    ferramentas quando o Power BI está ativo.
- [X] T039 [US2] Criar `AiConfigController` em `backend/AvaBot.API/Controllers/AiConfigController.cs`
  com:
  - `GET ai/catalog`;
  - `GET`/`PUT agents/{id}/ai-config`;
  - `POST agents/{id}/ai-config/test`;
  - `GET agents/{id}/token-quota`.
  Checagem de membro (404 para não-membro), como nos controllers atuais.
- [X] T040 [US2] Remover `POST agents/{id}/openai/diagnose` e o código de diagnóstico ligado a ele
  em `backend/AvaBot.API/Controllers/AgentController.cs` (e no serviço correspondente).
- [X] T041 [P] [US2] Testar a configuração:
  - validator em `backend/AvaBot.Tests/Application/Validators/AgentAiConfigUpdateInfoValidatorTest.cs`;
  - serviço em `backend/AvaBot.Tests/Application/Services/AiConfig/AgentAiConfigServiceTest.cs`:
    chave cifrada, chave nunca devolvida, troca de provedor apaga a chave, `removeApiKey` e teste
    sem débito;
  - controller em `backend/AvaBot.Tests/API/Controllers/AiConfigControllerTest.cs`.
- [X] T042 [P] [US2] Escrever testes de API em `backend/AvaBot.Tests.API/Controllers/AiConfigControllerTest.cs`:
  - 200 no GET;
  - 400 sem chave no modo próprio;
  - 404 para não-membro;
  - 401 sem JWT.
- [X] T043 [P] [US2] Criar os tipos e o serviço do frontend:
  - `frontend/src/types/aiConfig.ts` (interfaces do contrato);
  - `frontend/src/Services/AiConfigService.ts` (`getCatalog`, `get`, `update`, `test`,
    `getQuota`), no padrão `handleResponse` + `AuthService.getAuthHeaders()`.
- [X] T044 [US2] Criar o hook `useAiConfig(agentId)` (carrega catálogo e configuração, salva,
  testa, estados de loading e erro) em `frontend/src/hooks/useAiConfig.ts`.
- [X] T045 [P] [US2] Criar os componentes em `frontend/src/components/admin/ai/` (contracts/ui.md):
  - `SystemPromptCard.tsx`: contador e "Restaurar padrão" com confirmação;
  - `ModeSelector.tsx`: fieldset;
  - `ProviderFields.tsx`: provedor, modelo com "(atual)", formato e URL do Qwen;
  - `ApiKeyField.tsx`: chave salva, substituir e remover;
  - `ConnectionTestResult.tsx`: `aria-live`.
- [X] T046 [US2] Criar a página `frontend/src/pages/admin/AiModelsPage.tsx`. Ela monta os cartões,
  avisa ao trocar de provedor, salva com toast (sonner) e mostra os erros junto de cada campo.
- [X] T047 [US2] Registrar a rota `/admin/ai-models` em `frontend/src/App.tsx` e o item "Modelos de
  IA" (ícone `spark`, `requiresAgent`, depois de "Configurações") em
  `frontend/src/components/admin/layout/adminNav.ts`.
- [X] T048 [US2] Tirar "Prompt do sistema", "Modelo" e "Chave OpenAI" do
  `frontend/src/components/admin/AgentForm.tsx`, com a nota/link para "Modelos de IA" na edição.
  Ajustar `frontend/src/types/agent.ts` e os usos de `chatModel`/`hasOpenAIApiKey`, como
  `frontend/src/components/admin/dashboard/connections.ts`.

**Checkpoint**: US2 funciona sozinha sobre a fundação.

---

## Phase 6: User Story 4 - Saldo visível no painel (P2)

**Goal**: cota, uso, saldo, renovação e bloqueadas na página "Modelos de IA" e no dashboard, com
avisos.

**Independent Test**: quickstart §3, passo 3.

- [X] T049 [P] [US4] Criar o hook `useTokenQuota(agentId)` em `frontend/src/hooks/useTokenQuota.ts`,
  com chave por agente e recarga, no padrão do `useTokenUsage`.
- [X] T050 [P] [US4] Criar o `QuotaCard.tsx` em `frontend/src/components/admin/ai/`:
  - barra `role="progressbar"`;
  - saldo e "Renova em ...";
  - bloqueadas;
  - avisos de `low` e `exhausted`.
  Usar `fmtCompact` e `fmtInt` de `components/admin/dashboard/format.ts`.
- [X] T051 [US4] Mostrar o `QuotaCard` no topo da `AiModelsPage` (só no modo AvaBot) e o
  `QuotaSummary.tsx` no dashboard, com link para "Modelos de IA".
  - Arquivos: `frontend/src/pages/admin/AiModelsPage.tsx`,
    `frontend/src/components/admin/dashboard/QuotaSummary.tsx` e
    `frontend/src/pages/admin/DashboardPage.tsx`.

**Checkpoint**: o saldo aparece nos dois lugares.

---

## Phase 7: User Story 5 - Conversar com o agente no dashboard (P2)

**Goal**: o dashboard mostra o chat do agente selecionado (canal `panel`), e essas conversas
aparecem em Sessões.

**Independent Test**: quickstart §4.

- [X] T052 [US5] Ajustar o início de sessão e o WebSocket para o canal `panel`:
  - `backend/AvaBot.API/Controllers/SessionController.cs`: aceitar `channel: "panel"` com JWT de
    membro, preencher nome e email pela conta e gravar `ChatSession.Channel`;
  - nos outros canais, gravar o canal de origem na criação da sessão (web, widget, Telegram,
    WhatsApp);
  - `backend/AvaBot.API/WebSocket/ChatWebSocketHandler.cs`: aceitar `channel=panel` e mapear para
    `AiUsageChannel.Panel`.
- [X] T053 [US5] Devolver o `channel` de cada sessão em `GET sessions/agents/{agentId}`.
  - Arquivos: `backend/AvaBot.DTO/ChatSessionDTOs.cs` e o mapeamento correspondente.
- [ ] T054 [P] [US5] Testar a sessão do painel: preenchimento pela conta, recusa sem JWT de membro
  e gravação do canal.
  - Arquivos: `backend/AvaBot.Tests/API/Controllers/SessionControllerTest.cs` e o serviço de
    sessão.
- [X] T055 [US5] Fazer o `frontend/src/hooks/useChat.ts` (e o serviço de sessão que ele usa)
  aceitar `channel` e iniciar sessão autenticada sem o formulário de coleta.
- [X] T056 [US5] Criar o cartão `frontend/src/components/admin/dashboard/AgentChatCard.tsx`:
  - reaproveita `ChatWindow`, com altura fixa e "Nova conversa";
  - reinicia a conversa ao trocar de agente;
  - mostra estado vazio sem agente.
  Inserir no `frontend/src/pages/admin/DashboardPage.tsx`.
- [X] T057 [US5] Mostrar o selo de canal ("Painel", "Site", "Widget", "Telegram", "WhatsApp") na
  lista de sessões, em `frontend/src/pages/admin/SessionListPage.tsx` e
  `frontend/src/types/chatHistory.ts`.

**Checkpoint**: todas as stories funcionam.

---

## Phase 8: Polish & Cross-Cutting

- [X] T058 Desligar os embeddings na ingestão (research R4).
  - `backend/AvaBot.Application/Services/IngestionService.cs` grava os trechos sem vetor, não
    chama IA nem cota e remove o caminho `allowMissingEmbeddings`.
  - Ajustar `backend/AvaBot.Application/Services/KnowledgeChunkBackfillService.cs` e os testes
    correspondentes.
- [X] T059 Atualizar o MCP (contracts/api.md, seção MCP):
  - `criar_agente` sem `chatModel`;
  - `atualizar_agente` sem `chatModel`/`systemPrompt`;
  - ferramentas novas `obter_modelos_ia` e `atualizar_modelos_ia` (sem chave).
  - Arquivos: `backend/AvaBot.API/Mcp/Tools/AgentTools.cs` e
    `backend/AvaBot.API/Mcp/Tools/AiModelTools.cs`; atualizar as instruções do servidor MCP.
- [X] T060 [P] Testar as ferramentas MCP novas e alteradas em
  `backend/AvaBot.Tests/API/Mcp/AiModelToolsTest.cs`: chave nunca exposta e troca para próprio
  sem chave recusada.
- [X] T061 [P] Escrever `docs/AI_MODELS.md` (analyst):
  - modos e provedores;
  - configuração `AiModels`/`AvaBotModels`;
  - como trocar o provedor da AvaBot;
  - cota e renovação;
  - mensagem de indisponível;
  - consultas SQL úteis.
  Acrescentar uma linha em `README.md` e atualizar `docs/TOKEN_USAGE.md` (provider real,
  `ai_mode`, embeddings desligados).
- [ ] T062 Preparar a secret nos ambientes (`devops-engineer`). **Exige confirmação explícita do
  usuário antes de qualquer mudança no cluster ou nos secrets.**
  - Mapear `AVABOT_AI_API_KEY` → `AvaBotModels__ApiKey` em `.github/workflows/deploy-prod.yml`.
  - Mapear `AVABOT_HOMOLOG_AI_API_KEY` em `.github/workflows/deploy-homolog.yml`, incluindo a
    regra de diferir da produção.
  - Ajustar o segredo do Kubernetes em `deploy/k8s/avabot/` e `deploy/k8s/avabot-homolog/`.
  - Atualizar `deploy/k8s/README.md` e a tabela de variáveis da constitution: só com a emenda
    T001, ou numa emenda PATCH própria.
- [X] T063 Conferir os nomes dos modelos do Qwen e a URL do modo compatível com Claude na
  documentação da Alibaba Cloud Model Studio (research R3). Ajustar o catálogo em
  `backend/AvaBot.API/appsettings.json` se necessário.
- [X] T064 Validação final:
  - `dotnet build` e `dotnet test AvaBot.Tests`;
  - `npm run lint` e `npx tsc -b --noEmit` em `frontend/`, sem problemas novos além dos
    existentes;
  - conferir que nenhuma resposta, log ou ferramenta MCP expõe chaves (grep por
    `ApiKey`/`apiKey` nos DTOs de saída).
- [ ] T065 Executar o `quickstart.md` em homologação. Depende de banco, da secret da T062 e de um
  deploy disparado à mão.

---

## Dependencies & Execution Order

- **Setup (T001–T004)**: a T001 (aprovação da dependência) bloqueia a T002. As demais são
  independentes.
- **Foundational (T005–T021)**: depende da T002. Bloqueia todas as stories. Ordem:
  - T005–T007, T011, T012 em paralelo;
  - T008 → T009 → T010;
  - T013 → T014 → T015 → T016 → T017 → T018;
  - depois T019 e T020;
  - por último T021.
- **US1 (T022–T026)**: depende da fundação.
- **US3 (T027–T033)**: depende da fundação e usa o modo AvaBot da US1. A T029 altera o mesmo
  `AiService` da T017.
- **US2 (T034–T048)**: depende só da fundação. Pode correr em paralelo com US1/US3, exceto na
  T040, que mexe em `AgentController.cs`, arquivo que a T030 também edita.
- **US4 (T049–T051)**: depende da T028 (status da cota) e da T039 (rota). Usa a página da T046.
- **US5 (T052–T057)**: depende da fundação. É independente das demais; a T030 trata a mensagem de
  indisponível também no canal `panel`.
- **Polish (T058–T065)**: depois das stories. A T062 depende da confirmação do usuário. A T065
  depende de tudo.

### Parallel Opportunities

- Fundação: T005, T006, T007, T011 e T012 juntas; depois T019 e T020.
- US3: T031, T032 e T033 juntas, depois da T029.
- US2:
  - T035 junto com T036;
  - T041 e T042 juntas;
  - frontend (T043 e T045) em paralelo ao backend (T037–T040).
- US4: T049 e T050 juntas.
- Polish: T060 e T061 juntas.

## Implementation Strategy

1. **MVP**: Setup, depois fundação, US1 e US3. Agentes novos respondem pelo Qwen da AvaBot com
   cota, e os agentes com chave OpenAI continuam como estão.
2. **Incremento 2**: US2. Página "Modelos de IA", Claude e Qwen próprios, cadastro enxuto.
3. **Incremento 3**: US4 e US5. Saldo visível e chat no dashboard.
4. **Fechamento**: embeddings, MCP, docs e secret nos ambientes (com confirmação). Depois, a
   validação em homologação.

## Notes

- Commits com prefixo `fix:`. Commit e push só quando pedidos.
- Nunca logar nem devolver chaves; `AiConnection.ToString()` não inclui a chave.
- A data-model da 026 e o `docs/TOKEN_USAGE.md` mudam com o `ai_mode` e o provider real (T061).
