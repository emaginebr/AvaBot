---
description: "Tarefas da feature 030 — imagens prontas para o agente"
---

# Tasks: Imagens prontas para o agente

**Input**: Design documents from `/specs/030-agent-preset-images/`

**Prerequisites**: plan.md, spec.md, research.md (R1–R7), data-model.md, contracts/api.md, contracts/ui.md,
quickstart.md

**Tests**: incluídos, porque o plano define testes xUnit no `AvaBot.Tests` e no `AvaBot.Tests.API`.

**Organization**: tarefas agrupadas por história, para cada uma ser implementada e testada de forma
independente.

**Responsáveis**:
- `dotnet-developer`: backend e imagens (T001–T016);
- `frontend-react-developer`: frontend (T017–T021, T026);
- `qa-developer`: testes (T022–T025, T027);
- `analyst`: docs (T028).

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: história da spec (US1, US2, US3)

---

## Phase 1: Setup

**Purpose**: preparar as imagens das personagens (R3).

- [X] T001 Gerar os retratos quadrados de 512×512 em JPEG (qualidade 90, cerca de 40 KB cada; o PNG passava de 600 KB), recortados no rosto
  e nos ombros, com fundo claro:
  - `backend/AvaBot.Application/AgentImagePresets/ava.jpg`, a partir de
    `agent_input/ava/fotos/ava-inicial.png`;
  - `backend/AvaBot.Application/AgentImagePresets/bia.jpg`, a partir de `agent_input/biia/fotos/Biia (6).png`.
  - Usar um script descartável fora do repositório (por exemplo, `System.Drawing` no PowerShell) e
    conferir visualmente o resultado.
- [X] T002 Incluir `<EmbeddedResource Include="AgentImagePresets\*.jpg" LogicalName="AgentImagePresets/%(Filename)%(Extension)" />`
  em `backend/AvaBot.Application/AvaBot.Application.csproj`, junto dos recursos `EmailTemplates` e
  `Prompts`.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: coluna, DTOs e catálogo, usados por todas as histórias.

**⚠️ CRITICAL**: as histórias só começam depois desta fase.

- [X] T003 [P] Adicionar `public string? ImagePreset { get; set; }` em `backend/AvaBot.Domain/Models/Agent.cs`, com
  um comentário da feature 030: chave da imagem pronta, nula = sem imagem pronta.
- [X] T004 Mapear `ImagePreset` em `backend/AvaBot.Infra/Context/AvaBotContext.cs`: coluna `image_preset`,
  `HasMaxLength(40)`, nula.
- [X] T005 Gerar a migração `AddAgentImagePreset` com `dotnet ef migrations add AddAgentImagePreset
  --project AvaBot.Infra --startup-project AvaBot.API`, de dentro de `backend/`. Ela só adiciona a
  coluna; conferir `backend/AvaBot.Infra/Migrations/*_AddAgentImagePreset.cs` e o snapshot.
- [X] T006 [P] Criar `backend/AvaBot.DTO/AgentImagePresetDTOs.cs` com:
  - `AgentImagePresetInfo { Key, Name, ImageUrl }`;
  - `AgentImagePresetSelectInfo { Preset }`.
- [X] T007 [P] Adicionar `public string? ImagePreset { get; set; }` em:
  - `AgentInfo`, em `backend/AvaBot.DTO/AgentDTOs.cs` (não no `AgentChatConfigInfo` público);
  - `AgentImageUploadResultInfo`, em `backend/AvaBot.DTO/PlanDTOs.cs`.
- [X] T008 Criar `backend/AvaBot.Application/Services/Plans/AgentImagePresetCatalog.cs` (singleton, R2):
  - registro `AgentImagePreset(Key, Name, ContentType, Content, Sha256, Active, Order)`;
  - lista fixa: `ava`/"Ava"/ordem 1 e `bia`/"Bia"/ordem 2, ambas ativas;
  - na construção, carregar os bytes de `AgentImagePresets/{key}.jpg` pelo
    `Assembly.GetManifestResourceStream` e calcular o SHA-256 em hex minúsculo;
  - recurso ausente → `InvalidOperationException` na subida;
  - métodos `Find(string key)` (inclui inativas, sem diferenciar maiúsculas), `ListActive()` (ativas,
    por `Order`) e `BuildPreviewUrl(preset)` = `/agent-image-presets/{key}/image?v={sha256[..8]}`.
- [X] T009 Registrar `AgentImagePresetCatalog` como singleton em `backend/AvaBot.Application/DependencyInjection.cs`.
- [X] T010 Em `backend/AvaBot.Application/Profiles/AgentProfile.cs`, mapear `Agent.ImagePreset` →
  `AgentInfo.ImagePreset`.

**Checkpoint**: solução compila (`dotnet build AvaBot.sln`).

---

## Phase 3: User Story 1 - Escolher uma imagem pronta para o agente (Priority: P1) 🎯 MVP

**Goal**: o dono escolhe Ava ou Bia, e a imagem aparece no chat, no widget e no painel.

**Independent Test**: escolher "Bia" num agente Basic, abrir `/chat/{slug}` e ver a Bia (quickstart 1–6).

### Backend (US1)

- [X] T011 [US1] Em `backend/AvaBot.Application/Services/Plans/AgentImageService.cs`, injetar o
  `AgentImagePresetCatalog` e:
  - criar `SelectPresetAsync(long agentId, long userId, string preset)`:
    - `LoadOwnedAsync`, depois `_policy.Ensure(agent, PlanFeature.CustomBranding)`;
    - chave vazia, desconhecida ou inativa → `ArgumentException("Imagem não encontrada.")`;
    - mesma chave já em uso → devolve sem mudança;
    - senão: `_images.SelectPresetAsync(agentId, key)` (apaga a imagem própria e grava a chave numa transação, no repositório)
      e devolve `AgentImageUploadResultInfo { ImageUrl, ImagePreset }`;
  - `UploadAsync`: depois do upsert, limpar `agent.ImagePreset` se estiver preenchido;
  - `DeleteAsync`: também limpar `agent.ImagePreset`;
  - `GetImageUrlAsync` e `GetImageUrlsAsync`: com `CustomBranding` e `agent.ImagePreset` de uma chave
    existente no catálogo, devolver `BuildImageUrl(slug, preset.Sha256)` sem consultar
    `avabot_agent_images`; a imagem pronta vence a própria (data-model);
  - `GetPublicAsync(slug)` devolve um resultado comum `(byte[] Content, string ContentType, string Sha256)`,
    com a imagem pronta quando houver; ajustar o tipo de retorno e o controller.
- [X] T012 [US1] Atualizar `ApplyAsync` em `backend/AvaBot.Application/Services/Plans/AgentImageService.cs` para
  preencher também `info.ImagePreset = agent.ImagePreset`. Conferir os pontos que montam `AgentInfo` em
  `backend/AvaBot.API/Controllers/AgentController.cs` (listas e detalhe).
- [X] T013 [P] [US1] Criar `backend/AvaBot.API/Validators/AgentImagePresetSelectInfoValidator.cs`:
  - `Preset` obrigatório e com até 40 caracteres;
  - mensagem "Imagem não encontrada.";
  - registrar como os demais validadores.
- [X] T014 [US1] Em `backend/AvaBot.API/Controllers/AgentImageController.cs`:
  - criar `PUT agents/{id:long}/image/preset`, com corpo `AgentImagePresetSelectInfo`, validador,
    `SelectPresetAsync` e resposta `AgentImageUploadResultInfo { ImageUrl, ImagePreset }`, usando os mesmos
    erros de `Failure`;
  - no `Upload`, responder `ImagePreset = null`;
  - no `Get(slug)`, usar o novo retorno de `GetPublicAsync` (ETag = SHA-256 da imagem servida).
- [X] T015 [US1] Em `backend/AvaBot.API/Controllers/AgentImageController.cs`, criar:
  - `GET agent-image-presets` (JWT), que devolve `List<AgentImagePresetInfo>` de `ListActive()`;
  - `GET agent-image-presets/{key}/image` (`[AllowAnonymous]`), com bytes, ETag, `Cache-Control` igual ao
    da rota do agente, 304 por `If-None-Match` e 404 para chave desconhecida; serve também inativas.
- [X] T016 [US1] Conferir que `backend/AvaBot.API/Controllers/AgentController.cs`, na rota pública
  `GET /agents/{slug}` (`AgentChatConfigInfo`), continua usando `GetImageUrlAsync`, agora com a imagem
  pronta, e não expõe `imagePreset`.

### Frontend (US1)

- [X] T017 [P] [US1] Em `frontend/src/types/agent.ts`:
  - adicionar `imagePreset: string | null` em `AgentInfo`;
  - criar o tipo `AgentImagePreset { key: string; name: string; imageUrl: string }`;
  - adicionar `imagePreset` no tipo de resultado do envio.
- [X] T018 [US1] Em `frontend/src/Services/AgentImageService.ts`:
  - `listPresets(): Promise<Result<AgentImagePreset[]>>`, com `GET /agent-image-presets`;
  - `selectPreset(agentId, preset)`, com `PUT /agents/{id}/image/preset` e corpo `{ preset }`;
  - logs no padrão `[AgentImageService]`.
- [X] T019 [US1] Criar `frontend/src/components/admin/AgentImagePresetPicker.tsx` (contracts/ui.md):
  - `role="radiogroup"` com miniaturas redondas de 56 px (`AgentImageService.resolveUrl(preset.imageUrl)`) e o
    nome embaixo;
  - a opção em uso tem anel na cor da marca e `aria-checked`;
  - teclado com setas e Enter;
  - props: `presets`, `selected`, `disabled`, `busyKey` e `onSelect(key)`.
- [X] T020 [US1] Em `frontend/src/components/admin/AgentImageField.tsx`:
  - carregar as imagens prontas uma vez;
  - mostrar a legenda da opção em uso ("Ava"/"Bia", "Imagem própria" ou "Imagem padrão");
  - incluir o `AgentImagePresetPicker` acima de "Ou envie a sua";
  - ao escolher:
    - com imagem própria (`imageUrl` sem `imagePreset`), confirmar "Trocar pela imagem da {nome}? A imagem
      que você enviou será descartada." (Cancelar / Trocar), pelo `useConfirm`;
    - chamar `selectPreset`, mostrar o toast "Imagem do agente atualizada." e chamar `loadAgents()`;
    - em caso de erro, mostrar a mensagem em `role="alert"` e voltar à seleção anterior;
  - "Remover" aparece também com imagem pronta;
  - o envio de arquivo atualiza `imagePreset` para nulo no estado local.

**Checkpoint**: US1 funcional e testável sozinha.

---

## Phase 4: User Story 2 - Ver qual imagem está em uso (Priority: P2)

**Goal**: membros não donos veem a imagem e a opção em uso, sem trocar; o plano sem personalização mostra
a galeria travada.

**Independent Test**: entrar como membro não dono e ver a galeria só para ver; agente Gratuito mostra o
`PlanLock` (quickstart 7–8).

- [X] T021 [US2] Em `frontend/src/components/admin/AgentImageField.tsx`:
  - deixar de devolver `null` para quem não é dono ou para plano sem `customBranding`;
  - **não dono**: prévia, legenda e picker com `disabled`, sem botões, e a nota "Só o dono do agente
    troca a imagem.";
  - **plano sem `customBranding`**: prévia com a imagem padrão, picker esmaecido, `PlanLock` com a
    mensagem do plano mínimo (como nas outras travas da feature 028) e nenhuma ação.
  - Conferir em `frontend/src/components/admin/AgentForm.tsx` que o cartão é renderizado para todos os
    membros.

**Checkpoint**: US1 e US2 funcionam juntas.

---

## Phase 5: User Story 3 - Acrescentar novas imagens prontas depois (Priority: P3)

**Goal**: personagem nova entra com um arquivo e uma linha; personagem retirada continua valendo para quem
a usa.

**Independent Test**: teste unitário com catálogo de teste contendo uma personagem inativa (T023).

- [X] T022 [US3] Documentar no comentário de `backend/AvaBot.Application/Services/Plans/AgentImagePresetCatalog.cs`
  como acrescentar uma personagem (arquivo JPEG de 512 px em `AgentImagePresets/` e uma linha na lista) e
  como retirar uma (`Active = false`, nunca apagar a linha nem o arquivo).
  - Permitir criar o catálogo com uma lista e um assembly informados, para os testes.

---

## Phase 6: Testes

- [X] T023 [P] Criar `backend/AvaBot.Tests/Application/Services/Plans/AgentImagePresetCatalogTest.cs`:
  - os recursos reais carregam com bytes JPEG e SHA-256 de 64 caracteres;
  - `ListActive` vem na ordem certa e exclui as inativas;
  - `Find` encontra inativas e não diferencia maiúsculas;
  - `BuildPreviewUrl` está no formato do contrato.
- [X] T024 [P] Atualizar `backend/AvaBot.Tests/Application/Services/Plans/AgentImageServiceTest.cs` (ou criar,
  se não existir) com os casos abaixo:
  - `SelectPresetAsync` em cada situação:
    - não dono → `AgentOwnerRequiredException`;
    - sem plano → `PlanFeatureUnavailableException`;
    - chave inválida ou inativa → `ArgumentException`;
    - descarta a imagem própria;
    - repetir a mesma chave não muda nada;
  - `UploadAsync` limpa a escolha e `DeleteAsync` limpa as duas;
  - `GetImageUrlAsync` e `GetImageUrlsAsync` com imagem pronta, sem plano (nulo) e com chave órfã;
  - `GetPublicAsync` devolve a imagem pronta;
  - rebaixamento mantém a chave guardada.
- [X] T025 [P] Atualizar `backend/AvaBot.Tests/API/Controllers/AgentImageControllerTest.cs` (ou equivalente) com:
  - `PUT .../image/preset` em sucesso, 400, 403 e 404;
  - `GET agent-image-presets`;
  - `GET agent-image-presets/{key}/image` com 200, 304 e 404;
  - `GET agents/{slug}/image` servindo a imagem pronta.
- [X] T026 [P] Rodar, de dentro de `frontend/`, `npx tsc -b`, `npm run lint` (sem problemas novos) e
  `npm run build`.
- [X] T027 [P] Criar `backend/AvaBot.Tests.API/Controllers/AgentImagePresetTest.cs` com o fluxo do quickstart
  (listar, escolher, ler a imagem pública, enviar arquivo e remover). Os testes compilam, mas não rodam
  sem banco local.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T028 [P] Atualizar `README.md`, se ele citar a imagem do agente, com a galeria de imagens prontas.
- [X] T029 Verificação final: `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests`, rodados de dentro de
  `backend/`, e build do frontend.
- [ ] T030 Validar o `quickstart.md` em homologação, depois do deploy feito a pedido do usuário.

---

## Dependencies & Execution Order

- **Setup (T001–T002)** → **Foundational (T003–T010)** → histórias.
- **US1 (T011–T020)**:
  - backend: T011 → T012 → T014/T015 → T016; T013 em paralelo;
  - frontend: T017 → T018 → T019 → T020.
  - O frontend pode começar junto com o backend, a partir do contrato.
- **US2 (T021)** depende de T020, no mesmo arquivo.
- **US3 (T022)** depende de T008.
- **Testes (T023–T027)** dependem do código das histórias; T023 só depende de T008.
- **Polish (T028–T030)** por último; T030 depende do deploy.

## Parallel Example: User Story 1

```text
dotnet-developer:          T011 → T012 → T014 → T015 → T016 (T013 em paralelo)
frontend-react-developer:  T017 → T018 → T019 → T020
```

## Implementation Strategy

1. **MVP**: Setup, Foundational e US1. O dono já escolhe Ava ou Bia, e a imagem aparece em todo lugar.
2. **US2**: visão de membro e trava de plano.
3. **US3**: catálogo extensível e documentado.
4. **Testes, verificação e deploy em homologação**, a pedido do usuário.
