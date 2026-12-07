# Tasks: Planos dos agentes

**Input**: Design documents from `/specs/028-agent-plans/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/api.md, contracts/ui.md, quickstart.md

**Tests**: incluídos, no padrão do projeto. Os unitários ficam em `backend/AvaBot.Tests` e os de API em
`backend/AvaBot.Tests.API`, que precisam de banco. O responsável é o `qa-developer`.

**Organization**: uma fase por user story da spec (US1 a US5). Caminhos relativos à raiz do
repositório. Comandos .NET rodam de dentro de `backend/`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1 a US5 da spec

---

## Phase 1: Setup

**Objetivo**: catálogo de planos na configuração.

- [X] T001 Adicionar a seção `Plans` (`TokenPacks` e os 6 planos de data-model.md) e remover
  `AvaBotModels:MonthlyTokenQuota` em `backend/AvaBot.API/appsettings.json`. Conferir que nenhum
  `appsettings.{Ambiente}.json` sobrescreve `MonthlyTokenQuota`. Responsável: `devops-engineer`.
- [X] T002 [P] Criar `backend/AvaBot.DTO/PlanEnums.cs` com os enums `BillingCycle` (Monthly=1,
  Annual=2), `PlanFeature` (CustomBranding, Telegram, Whatsapp, PowerBI, Mcp) e `PlanChangeReason`
  (Created=1, Changed=2, Migration=3). Incluir helpers `ToKey()`/`Parse` para os valores do JSON:
  `monthly`/`annual`, `customBranding`/`telegram`/`whatsapp`/`powerBI`/`mcp`, `created`/`changed`/`migration`.
- [X] T003 [P] Criar `backend/AvaBot.DTO/Settings/PlansSettings.cs`, contendo:
  - `PlansSettings` (`SectionName = "Plans"`, `TokenPacks`, `Items`);
  - `PlanDefinition` (campos de research R1, `AnnualMonthlyPrice` e `AnnualTotalPrice` calculados,
    `Has(PlanFeature)`);
  - `Find(key)` e `Active` ordenados por `Order`;
  - `MinimumPlanFor(feature)`: o primeiro plano ativo que inclui o recurso.
- [X] T004 Remover `MonthlyTokenQuota` e `DEFAULT_MONTHLY_TOKEN_QUOTA` de
  `backend/AvaBot.DTO/Settings/AvaBotModelsSettings.cs`. Corrigir as referências, que são resolvidas na T012.

---

## Phase 2: Foundational (bloqueia todas as stories)

**Objetivo**: modelo de dados, migração, política de plano e cota vinda do plano.

- [X] T005 Registrar `PlansSettings` com `ValidateOnStart` em `backend/AvaBot.Application/DependencyInjection.cs`.
  O validador (`PlansSettingsValidator`, em `backend/AvaBot.Application/Services/Plans/`) exige:
  - chaves únicas e não vazias;
  - `free` e `max` presentes e ativos;
  - preços e tokens ≥ 0;
  - desconto entre 0 e 100;
  - `TokenPacks` não vazio e positivo.
- [X] T006 [P] Em `backend/AvaBot.Domain/Models/Agent.cs`:
  - adicionar as propriedades `PlanKey`, `BillingCycle`, `PlanStartedAt`, `PlanRenewsAt` e
    `ExtraTokenBalance`;
  - adicionar as navegações `Image`, `PlanChanges` e `TokenPacks`.
- [X] T007 [P] Criar as entidades `backend/AvaBot.Domain/Models/AgentPlanChange.cs`,
  `AgentTokenPack.cs` e `AgentImage.cs`, conforme data-model.md.
- [X] T008 Mapear as colunas novas e as 3 tabelas em `backend/AvaBot.Infra/Context/AvaBotContext.cs`:
  - nomes snake_case, FKs `fk_*` com `ClientSetNull` e índices de data-model.md;
  - `plan_key` com `varchar(40)`;
  - `content` como `bytea`.
- [X] T009 Gerar a migração `AddAgentPlans` com `dotnet ef migrations add AddAgentPlans -p AvaBot.Infra -s AvaBot.API`.
  Acrescentar a carga de research R9 no `Up`:
  - `plan_key='max'` e `billing_cycle=1`;
  - `plan_started_at=now()` e `plan_renews_at=now()+1 mês` (UTC);
  - uma linha `reason=3` em `avabot_agent_plan_changes` por agente;
  - `quota_tokens=10000000` nas linhas de `avabot_agent_token_balances` do mês corrente.

  Arquivo: `backend/AvaBot.Infra/Migrations/*_AddAgentPlans.cs`.
- [X] T010 [P] Criar `PlanFeatureUnavailableException`, com `Feature`, `CurrentPlan`, `RequiredPlan`
  e a mensagem de contracts/api.md, incluindo a exceção do Gratuito. Arquivo:
  `backend/AvaBot.Application/Services/Plans/PlanFeatureUnavailableException.cs`.
- [X] T011 Criar `IAgentPlanPolicy`/`AgentPlanPolicy` em
  `backend/AvaBot.Application/Services/Plans/AgentPlanPolicy.cs` e registrar no DI. Métodos:
  - `Get(agent)`: chave desconhecida vale como `free` e gera log de erro;
  - `Has(agent, feature)` e `Ensure(agent, feature)`;
  - `EffectiveName(agent)`, que devolve "Ava" sem `CustomBranding`;
  - `Features(agent)`.
- [X] T012 Ajustar o `TokenQuotaService` em `backend/AvaBot.Application/Services/AiConfig/TokenQuotaService.cs`
  para a cota mensal vir de `IAgentPlanPolicy.Get(agent).MonthlyTokens`, carregando o agente pelo id.
  Remover o uso de `MonthlyTokenQuota`.
- [X] T013 [P] Em `backend/AvaBot.DTO/AgentDTOs.cs` e `backend/AvaBot.Application/Profiles/AgentProfile.cs`:
  - `AgentInfo` ganha `planKey`, `planName`, `billingCycle`, `displayName`, `imageUrl` e `features`;
  - a resposta pública de `chat-config` ganha `displayName` e `imageUrl`.

  O preenchimento usa a política e a imagem (`imageUrl` fica nulo até a US5).
- [X] T014 [P] Testes da política em `backend/AvaBot.Tests/Application/Services/Plans/AgentPlanPolicyTest.cs`:
  - todas as combinações plano × recurso;
  - plano mínimo ignorando planos inativos;
  - chave desconhecida tratada como `free`;
  - nome efetivo.

  Também em `PlansSettingsValidatorTest.cs`: as recusas do validador.
- [X] T015 [P] Testes da cota por plano em `backend/AvaBot.Tests/Application/Services/AiConfig/TokenQuotaServiceTest.cs`:
  Pro nasce com 1.000.000 e Gratuito com 0.

**Checkpoint**: compila, migração gerada, testes da política passam.

---

## Phase 3: User Story 1 - Escolher o plano ao criar o agente (P1) 🎯 MVP

**Goal**: o agente nasce com plano e ciclo; no Gratuito o nome é "Ava".

**Independent Test**: criar agentes Gratuito, Basic anual e Pro e conferir plano, nome e saldo
(quickstart §2).

- [X] T016 [P] [US1] Criar `PlanInfo`, `PlanCatalogInfo` e `AgentPlanInfo` com `history` em
  `backend/AvaBot.DTO/PlanDTOs.cs`. Adicionar `planKey` e `billingCycle` ao `AgentInsertInfo` em
  `backend/AvaBot.DTO/AgentDTOs.cs`.
- [X] T017 [US1] Em `backend/AvaBot.API/Validators/AgentInsertInfoValidator.cs`:
  - na criação, plano ativo obrigatório ("Escolha um plano.");
  - ciclo obrigatório ("Escolha mensal ou anual.");
  - no Gratuito, nome não exigido.
- [X] T018 [P] [US1] Criar `IAgentPlanChangeRepository` e `AgentPlanChangeRepository`
  (`AddAsync`, `ListByAgentAsync(agentId, limit)`):
  - `backend/AvaBot.Infra.Interfaces/Repository/IAgentPlanChangeRepository.cs`;
  - `backend/AvaBot.Infra/Repository/AgentPlanChangeRepository.cs`.

  Registrar no DI.
- [X] T019 [US1] Em `AgentService.CreateAsync`
  (`backend/AvaBot.Application/Services/AgentService.cs`):
  - gravar plano, ciclo e as datas (renovação +1 mês ou +1 ano);
  - no Gratuito, nome "Ava", com slug pela geração existente;
  - gravar o histórico `Created` com o usuário.
- [X] T020 [US1] Criar `AgentPlanService` em `backend/AvaBot.Application/Services/Plans/AgentPlanService.cs`
  com `GetCatalog()` e `GetAsync(agentId, userId)` (plano, ciclo, datas, `canChange` = dono,
  `planActive`, histórico com o nome de quem trocou). Registrar no DI.
- [X] T021 [US1] Criar `PlanController` em `backend/AvaBot.API/Controllers/PlanController.cs` com:
  - `GET plans` (`[AllowAnonymous]`);
  - `GET agents/{id}/plan`.
- [X] T022 [US1] MCP: `criar_agente` ganha os parâmetros `plano` (obrigatório) e `ciclo` (padrão
  `mensal`), com o aviso de contracts/api.md quando o plano não inclui MCP. `listar_agentes` mostra
  `plano` e `mcp`. Arquivos: `backend/AvaBot.API/Mcp/Tools/AgentTools.cs`,
  `backend/AvaBot.DTO/McpDTOs.cs` e `backend/AvaBot.Application/Profiles/McpProfile.cs`.
- [X] T023 [P] [US1] Criar `frontend/src/types/plan.ts` com `PlanInfo`, `PlanCatalogInfo`,
  `AgentPlanInfo`, `PlanPreviewInfo`, `TokenPackInfo`, `PlanFeature` e `BillingCycle`.
  Atualizar `frontend/src/types/agent.ts`:
  - `AgentInfo` com os campos de plano, `displayName`, `imageUrl` e `features`;
  - `AgentInsertInfo` com `planKey` e `billingCycle`.
- [X] T024 [P] [US1] Criar `frontend/src/Services/PlanService.ts` (`getCatalog`, `getAgentPlan`) e
  `frontend/src/stores/usePlanStore.ts` (o catálogo, carregado uma vez).
- [X] T025 [US1] Criar `frontend/src/components/admin/plans/PlanCards.tsx`, conforme contracts/ui.md:
  - alternância mensal/anual;
  - um cartão por plano, com preço, tokens e a lista ✓/—;
  - marca "Atual" opcional;
  - prop `onSelect`.
- [X] T026 [US1] Plano no cadastro, em `frontend/src/components/admin/AgentForm.tsx` e
  `frontend/src/pages/admin/AgentFormPage.tsx`:
  - o primeiro cartão é **Plano** (`PlanCards`), com o aviso "Nesta fase não há cobrança...";
  - no Gratuito, nome desabilitado com "Ava" e a nota correspondente;
  - erro "Escolha um plano.";
  - na edição, um `Alert` aponta para `/admin/plan`.
- [X] T027 [P] [US1] Testes da criação em `backend/AvaBot.Tests/Application/Services/AgentServiceTest.cs`:
  - Gratuito vira "Ava" (slug `ava`, `ava-2`);
  - datas de renovação mensal e anual;
  - histórico `Created`.

  Testes do validador em `backend/AvaBot.Tests/API/Validators/AgentInsertInfoValidatorTest.cs`.
  No MCP, `criar_agente` com e sem MCP no plano, em `backend/AvaBot.Tests/API/Mcp/AgentToolsTest.cs`.
- [X] T028 [P] [US1] Testes de API em `backend/AvaBot.Tests.API/Controllers/PlanControllerTest.cs`:
  - `GET plans` sem login;
  - `POST agents` sem plano devolve 400;
  - `GET agents/{id}/plan` devolve o plano criado.

  Atualizar os corpos de `POST agents` nos testes existentes de `backend/AvaBot.Tests.API` com
  `planKey: "max"`.

**Checkpoint**: MVP — todo agente novo tem plano.

---

## Phase 4: User Story 2 - Regras do plano aplicadas em todo o produto (P1)

**Goal**: painel, API, MCP e tempo de execução respeitam o plano.

**Independent Test**: agente Basic recusa Telegram no painel, na API e no MCP, e o webhook não responde
(quickstart §3).

- [X] T029 [US2] Converter `PlanFeatureUnavailableException` em 403 com o envelope `Result`,
  `erros: ["plan_feature_unavailable"]` e `dados` (feature, currentPlan, requiredPlan). Num ponto só:
  filtro de exceção registrado nos controllers em `backend/AvaBot.API/Filters/PlanFeatureExceptionFilter.cs`
  e `backend/AvaBot.API/Program.cs`.
- [X] T030 [US2] Em `AgentService.UpdateAsync`/`UpdateProfileAsync`
  (`backend/AvaBot.Application/Services/AgentService.cs`):
  - no Gratuito, mudar o nome lança `CustomBranding`;
  - mudar os campos de Telegram sem o recurso lança `Telegram`.
- [X] T031 [P] [US2] Telegram em `backend/AvaBot.Application/Services/TelegramService.cs`:
  - `Ensure(Telegram)` em `SetupWebhookAsync`, `GetWebhookInfoAsync` e `RegenerateWebhookSecretAsync`;
  - `ProcessUpdateAsync` não processa (sem resposta, sem erro) quando o plano não inclui o Telegram.
- [X] T032 [P] [US2] WhatsApp:
  - `Ensure(Whatsapp)` em `StartSessionAsync`, `GetQrCodeAsync`, `GetStatusAsync` e `DisconnectAsync`;
  - `ProcessWebhookAsync` ignora a mensagem.

  Arquivos: `backend/AvaBot.Application/Services/WhatsappService.cs` e o serviço usado por
  `backend/AvaBot.API/Controllers/WhatsappAccessController.cs` (as operações de contatos e pedidos
  também exigem o WhatsApp).
- [X] T033 [P] [US2] Power BI:
  - `Ensure(PowerBI)` em todas as operações de configuração de
    `backend/AvaBot.Application/Services/PowerBIService.cs`;
  - `backend/AvaBot.Application/Services/PowerBIToolProvider.cs` não oferece ferramentas sem o recurso.

  **Atenção**: o `PowerBIToolProvider.cs` tem alterações locais do usuário. Editar só o trecho da
  checagem e não reverter nada.
- [X] T034 [US2] Criar `backend/AvaBot.API/Mcp/McpAgentAccess.cs`:
  - resolve o agente com checagem de membro e chama `Ensure(Mcp)`;
  - opcionalmente `Ensure` de um segundo recurso.

  Trocar os `ResolveAgentAsync` locais por ele em `backend/AvaBot.API/Mcp/Tools/` (AgentTools,
  AiModelTools, ChannelTools, ConversationTools, KnowledgeTools, PowerBITools,
  WhatsappAccessTools). Ficam de fora `quem_sou_eu`, `listar_agentes` e `criar_agente`.
- [X] T035 [US2] `McpErrorMapper` conhece `PlanFeatureUnavailableException` e devolve a mensagem.
  Arquivo: `backend/AvaBot.API/Mcp/McpErrorMapper.cs`.
- [X] T036 [P] [US2] Criar `frontend/src/components/admin/plans/PlanLock.tsx`, conforme contracts/ui.md:
  - cadeado e as mensagens de plano atual e mínimo;
  - "Trocar plano" só para o dono; para os membros, a nota "Peça ao dono...".
- [X] T037 [US2] Aplicar o `PlanLock` usando `selectedAgent.features` em:
  - `frontend/src/pages/admin/TelegramBotPage.tsx`;
  - `frontend/src/pages/admin/WhatsappPage.tsx`;
  - `frontend/src/pages/admin/PowerBIPage.tsx`;
  - na seção de chaves MCP de `frontend/src/pages/admin/AccountPage.tsx` (ou onde estiverem), que
    lista os agentes "que o MCP pode operar" e "fora do plano".
- [X] T038 [P] [US2] Em `frontend/src/components/admin/layout/adminNav.ts` e no componente do menu:
  - cadeado nos itens fora do plano (Telegram, WhatsApp, Power BI);
  - item novo "Plano" (`/admin/plan`, `requiresAgent`).
- [X] T039 [P] [US2] Nome e imagem efetivos no chat: `displayName` no lugar de `name` em:
  - `frontend/src/components/chat/ChatWindow.tsx`;
  - `ChatWidget.tsx`;
  - `AvatarBubble.tsx`;
  - `frontend/src/components/admin/dashboard/AgentChatCard.tsx`.
- [X] T040 [P] [US2] Testes unitários:
  - Telegram e WhatsApp: webhook ignorado e configuração recusada, em
    `backend/AvaBot.Tests/Application/Services/TelegramServiceTest.cs` e `WhatsappServiceTest.cs`;
  - Power BI sem ferramentas, em `PowerBIToolProviderTest.cs`. Esse arquivo tem alterações locais do
    usuário: acrescentar sem reverter;
  - `McpAgentAccess` e as ferramentas recusando agente Basic, em
    `backend/AvaBot.Tests/API/Mcp/McpAgentAccessTest.cs`;
  - `McpErrorMapperTest`;
  - renomear no Gratuito.
- [X] T041 [P] [US2] Testes de API em `backend/AvaBot.Tests.API/Controllers/PlanRestrictionTest.cs`.
  Com um agente Basic, conferir 403 `plan_feature_unavailable` em:
  - setup do Telegram;
  - WhatsApp;
  - Power BI.

  Com uma chave MCP, a ferramenta `obter_agente` recusada.

**Checkpoint**: nenhum recurso fora do plano funciona em nenhum ponto de entrada.

---

## Phase 5: User Story 3 - Trocar o plano de um agente (P2)

**Goal**: o dono troca de plano, com aviso do que será desligado. A configuração fica guardada.

**Independent Test**: Basic → Max libera Telegram; Max → Basic pede confirmação, e o bot para; a volta
ao Max restaura tudo (quickstart §4).

- [X] T042 [P] [US3] Criar `AgentPlanChangeInfo` (`planKey`, `billingCycle`, `confirm`) e
  `PlanPreviewInfo` em `backend/AvaBot.DTO/PlanDTOs.cs`. Criar o validador em
  `backend/AvaBot.API/Validators/AgentPlanChangeInfoValidator.cs`.
- [X] T043 [US3] Em `AgentPlanService` (`backend/AvaBot.Application/Services/Plans/AgentPlanService.cs`):
  - `PreviewAsync`: `lostFeatures` conforme a regra de data-model.md, `newMonthlyTokens` e
    `monthlyRemainingAfter`;
  - `ChangeAsync`:
    - só o dono ("Só o dono do agente pode fazer isso.");
    - plano ativo;
    - 409 sem `confirm` quando há perdas;
    - atualiza plano, ciclo e datas;
    - histórico `Changed`;
    - a cota do mês corrente passa a ser a do plano novo, via `IAgentTokenBalanceRepository.SetQuotaAsync`.
- [X] T044 [US3] Em `backend/AvaBot.Infra.Interfaces/Repository/IAgentTokenBalanceRepository.cs` e
  `backend/AvaBot.Infra/Repository/AgentTokenBalanceRepository.cs`: `SetQuotaAsync(agentId, period, quota)`,
  com `EnsurePeriod` + `ExecuteUpdate`.
- [X] T045 [US3] `PlanController`: `GET agents/{id}/plan/preview` e `PUT agents/{id}/plan`. O 409 leva
  `dados.lostFeatures` e o 403 é para quem não é dono. Arquivo: `backend/AvaBot.API/Controllers/PlanController.cs`.
- [X] T046 [P] [US3] `PlanService.ts`: `previewChange` e `changePlan`. Criar
  `frontend/src/hooks/useAgentPlan.ts` (plano, histórico, preview, troca e reload).
- [X] T047 [US3] Criar `frontend/src/pages/admin/PlanPage.tsx`, conforme contracts/ui.md:
  - plano atual e renovação;
  - `PlanCards` com "Atual" marcado;
  - confirmação com a lista de perdas, incluindo o aviso do Gratuito;
  - toast e recarga do agente selecionado no `useAgentStore`;
  - histórico;
  - estado somente leitura para membros.

  Registrar a rota em `frontend/src/App.tsx`.
- [X] T048 [P] [US3] Testes do `AgentPlanService` em
  `backend/AvaBot.Tests/Application/Services/Plans/AgentPlanServiceTest.cs`:
  - perdas de Max → Basic e de Max → Gratuito;
  - recusa sem confirmação;
  - recusa para não dono;
  - plano retirado recusado;
  - cota do mês = nova − consumo, nunca negativa;
  - só ciclo;
  - configuração de Telegram e Power BI intacta depois de descer e subir.
- [X] T049 [P] [US3] Testes de API em `PlanControllerTest.cs`: preview, troca com 409 e confirmação, e
  membro não dono com 403.

**Checkpoint**: troca de plano completa e reversível.

---

## Phase 6: User Story 4 - Comprar tokens avulsos (P2)

**Goal**: pacotes creditados na hora. O consumo sai do mensal e depois do avulso.

**Independent Test**: agente Gratuito sem saldo recebe 1 milhão e volta a responder (quickstart §5).

- [X] T050 [P] [US4] Criar `IAgentTokenPackRepository` e `AgentTokenPackRepository` (`AddAsync`,
  `ListByAgentAsync`) e registrar no DI. Arquivos:
  - `backend/AvaBot.Infra.Interfaces/Repository/IAgentTokenPackRepository.cs`;
  - `backend/AvaBot.Infra/Repository/AgentTokenPackRepository.cs`.
- [X] T051 [US4] Débito mensal → avulso (research R8):
  - `DebitAsync` devolve `used`/`quota` pelo `RETURNING` ou por uma releitura atômica;
  - `DebitExtraAsync(agentId, tokens)` faz o `ExecuteUpdate` em `extra_token_balance`.

  Arquivos: `AgentTokenBalanceRepository` e a interface.
- [X] T052 [US4] No `TokenQuotaService`:
  - `EnsureAvailableAsync` libera quando há saldo mensal ou avulso;
  - `DebitAsync` debita o excedente do avulso;
  - `GetStatusAsync` devolve `monthlyQuotaTokens`, `monthlyUsedTokens`, `monthlyRemainingTokens`,
    `extraTokens` e `remainingTokens`, com o status de contracts/api.md.

  Arquivos: `backend/AvaBot.Application/Services/AiConfig/TokenQuotaService.cs` e
  `TokenQuotaInfo` em `backend/AvaBot.DTO/AiConfigDTOs.cs`.
- [X] T053 [US4] Criar `TokenPackService` em `backend/AvaBot.Application/Services/Plans/TokenPackService.cs`:
  - `AddAsync` (só o dono; valor de `Plans:TokenPacks`; soma atômica e grava o pacote);
  - `ListAsync`.

  Rotas `GET`/`POST agents/{id}/token-packs` no `PlanController`, com validador
  `backend/AvaBot.API/Validators/TokenPackInfoValidator.cs`.
- [X] T054 [P] [US4] `frontend/src/types/aiConfig.ts`: `TokenQuotaInfo` com os campos novos. Criar o
  service e o hook `frontend/src/hooks/useTokenPacks.ts`.
- [X] T055 [US4] Criar `frontend/src/components/admin/plans/TokenPacksCard.tsx`:
  - botões 1, 5 e 10 milhões, só para o dono;
  - confirmação, toast e lista dos pacotes.

  Usar em `frontend/src/pages/admin/AiModelsPage.tsx`, no modo AvaBot, com o `Alert` de plano sem
  tokens. Em `frontend/src/components/admin/ai/QuotaCard.tsx`, mostrar mensal e avulso separados.
- [X] T056 [P] [US4] Testes em `TokenQuotaServiceTest.cs` e
  `backend/AvaBot.Tests/Application/Services/Plans/TokenPackServiceTest.cs`:
  - consumo só do mensal;
  - excedente sai do avulso;
  - só avulso;
  - nenhum saldo leva a "Sistema não disponível";
  - pacote inválido;
  - pedido de quem não é dono;
  - avulso preservado na virada do mês.
- [X] T057 [P] [US4] Testes de API em `PlanControllerTest.cs`: `POST token-packs` com valor válido,
  inválido e de não dono, e o `token-quota` refletindo o avulso.

**Checkpoint**: Gratuito e Basic conseguem usar os modelos da AvaBot com avulso.

---

## Phase 7: User Story 5 - Imagem do agente (P3)

**Goal**: o dono envia a imagem, e ela aparece em todos os chats. O Gratuito usa a padrão.

**Independent Test**: PNG no agente Basic aparece no chat público; arquivo inválido é recusado; no
Gratuito volta a padrão (quickstart §6).

- [X] T058 [P] [US5] Criar `IAgentImageRepository` e `AgentImageRepository` (`GetAsync`,
  `UpsertAsync`, `DeleteAsync`, `GetHashAsync`) e registrar no DI. Arquivos:
  - `backend/AvaBot.Infra.Interfaces/Repository/IAgentImageRepository.cs`;
  - `backend/AvaBot.Infra/Repository/AgentImageRepository.cs`.
- [X] T059 [US5] Criar `AgentImageService` em `backend/AvaBot.Application/Services/Plans/AgentImageService.cs`:
  - validação pelos bytes iniciais (PNG `89 50 4E 47`, JPEG `FF D8 FF`, WebP `RIFF....WEBP`);
  - até 2 MB e sha256;
  - só o dono, com `Ensure(CustomBranding)`;
  - `GetPublicAsync(slug)`: nulo se suspenso ou sem `CustomBranding`.
- [X] T060 [US5] Criar `AgentImageController` em `backend/AvaBot.API/Controllers/AgentImageController.cs`:
  - `PUT` e `DELETE agents/{id}/image`;
  - `GET agents/{slug}/image`, anônimo, com `ETag`, `Cache-Control` e 304.

  Configurar o limite de 2 MB do multipart na rota. Preencher `imageUrl` (`?v=` = início do sha256)
  em `AgentInfo` e `chat-config`.
- [X] T061 [P] [US5] Criar `frontend/src/Services/AgentImageService.ts` e
  `frontend/src/components/admin/AgentImageField.tsx` (prévia de 72 px, enviar e remover, erros no
  campo). Usar no cartão de identidade de `AgentForm.tsx`, só para o dono e com `features.customBranding`.
- [X] T062 [P] [US5] Adicionar `frontend/public/images/ava-default.svg` (imagem padrão da Ava). Em
  `AvatarBubble.tsx`, `ChatWindow.tsx`, `ChatWidget.tsx`, `AgentChatCard.tsx` e nas listas de agentes,
  usar `imageUrl ?? '/images/ava-default.svg'`.
- [X] T063 [P] [US5] Testes em `backend/AvaBot.Tests/Application/Services/Plans/AgentImageServiceTest.cs`:
  - tipos válidos e PDF renomeado recusado;
  - limite de 2 MB;
  - recusas no Gratuito e para quem não é dono;
  - leitura pública nula no Gratuito.
- [X] T064 [P] [US5] Testes de API em `backend/AvaBot.Tests.API/Controllers/AgentImageControllerTest.cs`:
  upload, GET com ETag e 304, e DELETE.

**Checkpoint**: personalização visual por plano completa.

---

## Phase 8: Polish & Cross-Cutting

- [X] T065 [P] Criar `docs/PLANS.md` (analyst):
  - catálogo e preços;
  - regras por recurso;
  - troca, tokens avulsos e imagem;
  - como ajustar a seção `Plans`.

  Atualizar `README.md` e a menção de `MonthlyTokenQuota` em `docs/AI_MODELS.md` e `docs/TOKEN_USAGE.md`.
- [X] T066 [P] Atualizar `McpServerInstructions` com a regra de plano do MCP e o parâmetro `plano` de
  `criar_agente`. Arquivo: `backend/AvaBot.API/Mcp/McpServerInstructions.cs`.
- [X] T067 Rodar `dotnet build` e `dotnet test AvaBot.Tests` (de `backend/`), e `npm run lint` e
  `npx tsc -b` (de `frontend/`). Corrigir o que falhar por causa da feature.
- [ ] T068 Validar o quickstart em homologação, depois de commit, PR para `env/homolog`, merge e deploy
  manual (com confirmação do usuário). Arquivo: `specs/028-agent-plans/quickstart.md`.

---

## Dependencies & Execution Order

- **Setup (T001–T004)** → **Foundational (T005–T015)**, que bloqueia todas as stories.
- **US1 (T016–T028)**: depende só da Foundational. É o MVP.
- **US2 (T029–T041)**: depende da Foundational. Usa os `features` do `AgentInfo` (T013) e não depende
  da US1, mas os testes de API criam agentes com plano (T019).
- **US3 (T042–T049)**: depende da US1 (`AgentPlanService`, histórico, `PlanCards`) e usa o `PlanLock`
  da US2 na experiência completa.
- **US4 (T050–T057)**: depende da Foundational (cota por plano). É independente de US1 a US3.
- **US5 (T058–T064)**: depende da Foundational e da T013. É independente das outras.
- **Polish (T065–T068)**: depois das stories desejadas.

### Within each story

DTOs e repositórios → serviços → controllers e MCP → frontend → testes. Os testes [P] podem ser
escritos em paralelo com o frontend.

## Parallel Example

```text
# Foundational, depois do T005:
T006 Agent.cs   |  T007 entidades novas   |  T010 exceção   |  T013 AgentInfo
# US2:
T031 Telegram   |  T032 WhatsApp   |  T033 Power BI   |  T036 PlanLock   |  T038 menu   |  T039 chat
# US4 e US5 em paralelo (arquivos diferentes):
T050–T053 tokens avulsos   ||   T058–T060 imagem
```

## Implementation Strategy

1. **MVP**: Setup + Foundational + US1. Todo agente novo nasce com plano, e os existentes ficam no Max.
2. **US2**: as regras passam a valer. A partir daqui o plano tem efeito real.
3. **US3 + US4**: troca de plano e tokens avulsos. Com elas, Gratuito e Basic ficam utilizáveis com
   os modelos da AvaBot.
4. **US5**: imagem do agente.
5. Polish e validação em homologação.
