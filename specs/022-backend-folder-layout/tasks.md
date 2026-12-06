# Tasks: Backend na pasta `backend/`

**Input**: Design documents from `specs/022-backend-folder-layout/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, quickstart.md

**Tests**: a spec não pede testes novos; a validação usa a suíte unitária existente (mesma contagem
de aprovados antes/depois), build da imagem e as verificações do `quickstart.md`.

**Organization**: tarefas agrupadas por user story. Todos os caminhos são relativos à raiz do
repositório (`C:\repos\AvaBot`). Commits sempre com prefixo `fix:` e só quando o usuário pedir.

**Agentes** (constitution, Princípio IV): movimentação e `appsettings` do console → `dotnet-developer`;
`.gitignore`, `.dockerignore`, compose e pipeline → `devops-engineer`; testes → `qa-developer`;
README e `docs/` → `analyst`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: user story da spec (US1, US2, US3)

---

## Phase 1: Setup

**Purpose**: garantir um ponto de partida limpo e uma linha de base para comparar.

- [X] T001 Confirmar que as alterações pendentes da `main` (`.specify/memory/constitution.md` 2.0.0, `CLAUDE.md`, `README.md`, `.claude/`) já foram mergeadas num PR separado e rebasear `022-backend-folder-layout` sobre a `origin/main`; parar e avisar o usuário se não foram (FR-012)
- [X] T002 Confirmar que `git status` do branch só tem os arquivos da feature em `specs/022-backend-folder-layout/` (nenhuma outra mudança de conteúdo misturada)
- [X] T003 Registrar a linha de base: `dotnet build AvaBot.sln` e `dotnet test AvaBot.Tests` na raiz, anotando a quantidade de testes aprovados/falhos/ignorados em `specs/022-backend-folder-layout/quickstart.md` (seção "Linha de base")
- [X] T004 [P] Fazer backup dos arquivos locais ignorados para o scratchpad da sessão: `AvaBot.Tests.API/appsettings.json`, `AvaBot.Calibration/appsettings.json`, `calibration/schemas/*.json` (se existirem)

---

## Phase 2: Foundational

**Purpose**: deixar a árvore pronta para um commit de movimentação puro.

- [X] T005 Apagar todas as pastas `bin/` e `obj/` dos projetos `AvaBot.*` na raiz (para não carregar artefatos de build para `backend/`)
- [X] T006 Criar a pasta `backend/` na raiz

**Checkpoint**: árvore sem artefatos de build e `backend/` criado.

---

## Phase 3: User Story 1 - Backend organizado em `backend/` sem quebrar o build local (Priority: P1) 🎯 MVP

**Goal**: todo o código do backend em `backend/`, com histórico preservado, compilando e com os mesmos testes aprovados.

**Independent Test**: `cd backend; dotnet build AvaBot.sln; dotnet test AvaBot.Tests` com a mesma contagem do T003; `git log --follow` de um arquivo movido mostra commits antigos; raiz sem `AvaBot.*`.

### Implementation for User Story 1

- [X] T007 [US1] `git mv` da solução e dos projetos para `backend/`: `AvaBot.sln`, `AvaBot.API/`, `AvaBot.Application/`, `AvaBot.Domain/`, `AvaBot.DTO/`, `AvaBot.Infra/`, `AvaBot.Infra.Interfaces/`, `AvaBot.Console/`, `AvaBot.Calibration/`, `AvaBot.Tests/`, `AvaBot.Tests.API/` → `backend/<mesmo nome>`
- [X] T008 [US1] `git mv` dos demais arquivos do backend: `Dockerfile` → `backend/Dockerfile`, `scripts/` → `backend/scripts/`, `avabot.sql` → `backend/avabot.sql`, `calibration/` (parte rastreada) → `backend/calibration/`
- [X] T009 [US1] Conferir com `git status` e `git diff --cached -M --stat` que o índice só tem renomeações (nenhum arquivo modificado, adicionado ou apagado)
- [X] T010 [US1] Commit 1, só com as movimentações: `fix: move o backend para backend/` (somente com autorização do usuário para commitar)
- [X] T011 [US1] Mover à mão os arquivos locais ignorados para `backend/AvaBot.Tests.API/appsettings.json`, `backend/AvaBot.Calibration/appsettings.json` e `backend/calibration/schemas/` (restaurar do backup do T004 se preciso) e remover da raiz as pastas antigas que ficaram vazias
- [X] T012 [US1] Em `.gitignore`, trocar `AvaBot.Tests.API/appsettings.json` → `backend/AvaBot.Tests.API/appsettings.json`, `AvaBot.Calibration/appsettings.json` → `backend/AvaBot.Calibration/appsettings.json` e `calibration/schemas/` → `backend/calibration/schemas/`
- [X] T013 [US1] Verificar com `git check-ignore -v` os três caminhos novos do T012 e que `git status` não lista nenhum `appsettings.json` local nem schema como não rastreado
- [X] T014 [US1] Em `backend/`: `dotnet build AvaBot.sln` sem erros e sem avisos novos em relação ao T003
- [X] T015 [US1] Em `backend/`: `dotnet test AvaBot.Tests` com a mesma contagem de aprovados/falhos/ignorados do T003 (`qa-developer`)
- [X] T016 [P] [US1] Confirmar histórico: `git log --follow --oneline backend/AvaBot.API/Program.cs` mostra commits anteriores à mudança
- [X] T017 [P] [US1] Confirmar migrações intocadas: `git diff origin/main -M --stat -- backend/AvaBot.Infra` só com renomeações e nenhuma migração nova em `backend/AvaBot.Infra/Migrations/`

**Checkpoint**: US1 completa — backend em `backend/`, build e testes iguais, segredos ignorados.

---

## Phase 4: User Story 2 - Imagem e deploy continuam funcionando (Priority: P1)

**Goal**: imagem da API gerada a partir de `backend/` no compose e na pipeline, com o deploy continuando só manual.

**Independent Test**: `docker build backend` e `docker compose up --build api` no WSL2 com `/health` ok; pipeline manual a partir do branch (com confirmação) com testes, imagens e rollout ok.

### Implementation for User Story 2

- [X] T018 [P] [US2] Criar `backend/.dockerignore` com `bin/`, `obj/`, `*.md`, `.env`, `.env.*`, `AvaBot.Tests.API/appsettings.json`, `AvaBot.Calibration/appsettings.json`, `calibration/`, `scripts/`, `avabot.sql` (NÃO usar `**/appsettings.json`, que tiraria o `appsettings.json` da API)
- [X] T019 [P] [US2] Em `docker-compose.yml`, serviço `api`: `build.context: ./backend` (manter `dockerfile: Dockerfile`); o serviço do WPP Connect não muda
- [X] T020 [P] [US2] Em `docker-compose-prod.yml`, serviço `api`: `build.context: ./backend` (manter `dockerfile: Dockerfile`)
- [X] T021 [US2] Em `.github/workflows/deploy-prod.yml`, passo "Backend — build e testes unitários": trocar os três caminhos `AvaBot.Tests/AvaBot.Tests.csproj` por `backend/AvaBot.Tests/AvaBot.Tests.csproj` e ajustar o comentário que cita `AvaBot.Tests.API`
- [X] T022 [US2] Em `.github/workflows/deploy-prod.yml`, passo "Build e push — API": `context: backend` e `file: backend/Dockerfile`; não mudar imagens, tags, escopo de cache `avabot-api`, secrets nem o gatilho `workflow_dispatch`
- [X] T023 [US2] Conferir que nenhum outro passo de `.github/workflows/*.yml` referencia caminhos do backend na raiz (`grep -n "AvaBot\.\|Dockerfile" .github/workflows/*.yml`)
- [X] T024 [US2] No WSL2 (skill `wsl-docker`): `docker build -t avabot-api:local backend` conclui e a imagem final tem `AvaBot.API.dll` e o `appsettings.json` da API, sem `appsettings.json` de testes/calibração
- [ ] T025 [US2] No WSL2: `docker compose up -d --build api` (com `.env` local) sobe a API e `/health` responde com sucesso; depois `docker compose down` — **parcial**: as portas 5432/5000 estão ocupadas por containers de outros projetos no WSL; validado só `docker compose build api` (contexto `./backend`) e o conteúdo da imagem. `/health` fica para o deploy de verificação (T040)
- [X] T026 [US2] Commit 2 (com autorização): `fix: ajusta caminhos para backend/` contendo T012, T018–T022 e T027

**Checkpoint**: US2 completa — imagem e compose funcionando a partir de `backend/`.

---

## Phase 5: User Story 3 - Ferramentas, documentação e agentes com os caminhos novos (Priority: P2)

**Goal**: quem segue a documentação, as ferramentas de console ou a constitution encontra `backend/` e consegue executar os passos sem adaptar nada.

**Independent Test**: comando do passo 7 do `quickstart.md` sem ocorrências de caminhos antigos; calibração e console rodando a partir de `backend/`.

### Implementation for User Story 3

- [X] T027 [US3] Em `backend/AvaBot.Console/appsettings.json`, `AgentInput:BasePath` = `../agent_input` (mesmo padrão já usado em `backend/AvaBot.Console/Program.cs`)
- [X] T028 [US3] Validar as ferramentas a partir de `backend/`: `dotnet run --project AvaBot.Calibration -- --list-datasets` acha `calibration/schemas` e `dotnet run --project AvaBot.Console` lê `../agent_input` (pular a parte que exige banco/rede se não houver ambiente, e registrar isso) — feito: `--help` da calibração roda de `backend/`; `calibration/schemas` e `../agent_input` existem. O console não foi executado (sincroniza agentes na API)
- [X] T029 [P] [US3] Atualizar `README.md`: árvore de estrutura com `backend/`, comandos `dotnet run`/`dotnet test`/`dotnet ef` executados de `backend/` (ou com `--project backend/...`), caminhos `scripts/...` → `backend/scripts/...`, `AvaBot.API/appsettings.Development.json` → `backend/AvaBot.API/appsettings.Development.json`, `AvaBot.Tests.API/appsettings.Example.json` → `backend/AvaBot.Tests.API/appsettings.Example.json` (`analyst`)
- [X] T030 [P] [US3] Atualizar `docs/CALIBRATION.md`: comandos rodando de `backend/` e caminhos `backend/AvaBot.Calibration/appsettings*.json` e `backend/calibration/schemas/` (`analyst`)
- [X] T031 [P] [US3] Atualizar `docs/POWERBI_INTEGRATION.md` com os caminhos em `backend/` (`analyst`)
- [X] T032 [P] [US3] Atualizar `CLAUDE.md`: bloco "Project Structure" com `backend/` contendo os projetos `AvaBot.*`, e na seção "Constitution" remover a ressalva "hoje os projetos `AvaBot.*` ainda estão na raiz, ver TODO(layout-backend)"
- [X] T033 [US3] Emendar `.specify/memory/constitution.md` para 2.0.1 (PATCH): remover o `TODO(layout-backend)` do Princípio III, a ressalva "(enquanto o TODO(layout-backend) estiver aberto...)" na linha do `dotnet-developer` (Princípio IV), atualizar o Sync Impact Report e `Last Amended` (via `/speckit.constitution`)
- [X] T034 [P] [US3] Atualizar a memória `powerbi-schema-descriptions-source.md` (em `C:\Users\rodri\.claude\projects\C--repos-AvaBot\memory\`) para o caminho `backend/calibration/schemas`
- [X] T035 [US3] Rodar a busca do passo 7 do `quickstart.md` em `README.md`, `docs/`, `CLAUDE.md`, `AGENTS.md`, `.github/`, `docker-compose*.yml`, `.claude/agents/`, `.claude/skills/avabot-deploy/`, `.specify/memory/` e corrigir qualquer caminho antigo restante (specs `001`–`021` ficam como estão)
- [X] T036 [US3] Commit 3 (com autorização): `fix: documentação e constitution com backend/`

**Checkpoint**: US3 completa — nenhuma referência antiga fora das specs históricas.

---

## Phase 6: Polish & Cross-Cutting Concerns

- [X] T037 Rodar o `quickstart.md` inteiro de ponta a ponta e marcar os resultados
- [X] T038 Conferir que `git diff origin/main --stat -M` não tem mudanças de conteúdo fora das listadas no `data-model.md`
- [X] T039 Abrir o PR (com autorização) com título `fix: backend na pasta backend/ (022)`, descrevendo o passo manual para clones existentes (seção 1 do `quickstart.md`)
- [ ] T040 Deploy de verificação só com confirmação explícita do usuário: Actions → Deploy Production com `ref` = branch (ou `main` após o merge), conferindo testes, imagens, rollout e `/health` em produção (skill `avabot-deploy`)

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: T001 bloqueia tudo (pré-requisito do PR limpo).
- **Foundational (Phase 2)**: depende do Setup; bloqueia as user stories.
- **US1 (Phase 3)**: depende da Phase 2. É a base das demais (os arquivos precisam estar em `backend/`).
- **US2 (Phase 4)**: depende de T010 (movimentação commitada) e T011; pode correr em paralelo com US3.
- **US3 (Phase 5)**: depende de T010; pode correr em paralelo com US2. T033 depende de T014/T015 (layout validado).
- **Polish (Phase 6)**: depende de US1–US3. T040 depende do PR (T039) e de confirmação do usuário.

### User Story Dependencies

- **US1 (P1)**: sem dependência de outras histórias — é o MVP.
- **US2 (P1)**: depende de US1 (caminhos movidos).
- **US3 (P2)**: depende de US1; independente de US2.

### Within Each User Story

- US1: T007–T009 antes do commit T010; T011–T013 antes de build/testes; T014 antes de T015.
- US2: T018–T022 antes de T024–T025; T026 depois das validações.
- US3: T027 antes de T028; T029–T032 em paralelo; T035 depois de T029–T034.

### Parallel Opportunities

- T004 com T003.
- T016 e T017 entre si, depois de T010.
- T018, T019 e T020 (arquivos diferentes).
- T029, T030, T031, T032 e T034 (arquivos diferentes).
- US2 e US3 inteiras, por agentes diferentes (`devops-engineer` × `analyst`/`dotnet-developer`).

---

## Parallel Example: User Story 2

```text
devops-engineer: T018 backend/.dockerignore
devops-engineer: T019 docker-compose.yml
devops-engineer: T020 docker-compose-prod.yml
```

## Parallel Example: User Story 3

```text
analyst: T029 README.md
analyst: T030 docs/CALIBRATION.md
analyst: T031 docs/POWERBI_INTEGRATION.md
claude:  T032 CLAUDE.md
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1 (Setup) → Phase 2 (Foundational).
2. Phase 3 (US1): movimentação, ignores, build e testes iguais.
3. **Parar e validar**: a US1 sozinha já cumpre o layout da constitution localmente. Não abrir PR só com ela: sem a US2 a pipeline quebraria.

### Incremental Delivery

1. US1 → valida build/testes locais (commit 1).
2. US2 → valida imagem/compose (commit 2) — mínimo para o PR ser mergeável.
3. US3 → docs e constitution (commit 3).
4. Polish → PR único, deploy de verificação com confirmação.

---

## Notes

- O commit 1 tem que ser só de renomeações; qualquer edição vai nos commits 2 e 3.
- Nunca usar `**/appsettings.json` em regra de ignore do Docker.
- Não apagar `calibration/schemas/*.json` locais: são a fonte das descrições do Power BI.
- Sem commit, push, PR ou deploy sem autorização do usuário.
