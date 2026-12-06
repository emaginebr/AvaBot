# Implementation Plan: Backend na pasta `backend/`

**Branch**: `022-backend-folder-layout` | **Date**: 2026-12-06 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/022-backend-folder-layout/spec.md`

## Summary

Mover a solução .NET, os 10 projetos, o `Dockerfile`, `scripts/`, `avabot.sql` e `calibration/`
para `backend/`, fechando o `TODO(layout-backend)` da constitution v2.0.0 (Princípio III). A
movimentação vai num commit só de `git mv` (histórico preservado, renomeações 100%); em seguida,
commits de ajuste de caminhos: compose e pipeline passam a usar `backend/` como contexto da imagem
da API, `.gitignore` ganha o prefixo `backend/` nas regras ancoradas, um `backend/.dockerignore`
novo, `AgentInput:BasePath` do console vira `../agent_input`, e README, docs, `CLAUDE.md` e
constitution (2.0.1) são atualizados. Nenhum código C#, `.csproj`, `.sln` ou migração muda.

## Technical Context

**Language/Version**: C# / .NET 9.0 (backend); YAML (GitHub Actions, compose); Markdown (docs)
**Primary Dependencies**: nenhuma nova; Docker Buildx (`docker/build-push-action@v6`) na pipeline
**Storage**: PostgreSQL — não afetado (sem migração)
**Testing**: `dotnet build backend/AvaBot.sln`; `dotnet test` em `backend/AvaBot.Tests` (mesma contagem de aprovados); build da imagem e compose no WSL2; deploy manual de verificação
**Target Platform**: imagem Linux `avabot-api` no cluster `do-nyc2-emagine-k8s`
**Project Type**: webapp (backend + frontend) — mudança de layout do repositório
**Performance Goals**: N/A
**Constraints**: sem mudança de comportamento (FR-006); histórico preservado (FR-005); PR próprio (FR-012); sem Docker/banco no Windows
**Scale/Scope**: ~10 projetos movidos, 1 Dockerfile, 2 compose, 1 workflow, `.gitignore`, 1 `.dockerignore` novo, 1 `appsettings`, 4 documentos + constitution

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio | Verificação | Status |
|---|---|---|
| III. Estrutura do Repositório | A feature implementa exatamente o layout exigido (`backend/` + `frontend/`; raiz só com repo, docs e infra) e fecha o `TODO(layout-backend)` | ✅ |
| II. Regras Gerais | Commits `fix:`; Docker só no WSL2; nenhum segredo versionado (regras de ignore ajustadas e verificadas com `git check-ignore`) | ✅ |
| IV. Responsabilidades dos Agentes | Movimentação e `appsettings` do console: `dotnet-developer`; pipeline, compose, Dockerfile, `.dockerignore`: `devops-engineer`; README/docs: `analyst`; validação de testes: `qa-developer`. Tarefas serão divididas por agente | ✅ |
| V. Backend | Nenhuma mudança de stack, convenções, banco ou autenticação; migrações intocadas | ✅ |
| VI. Frontend | Não afetado | ✅ |
| VII. Infraestrutura e Deploy | Deploy continua só manual; imagens, tags, secrets e ServiceAccount iguais | ✅ |
| Governança | Emenda PATCH 2.0.0 → 2.0.1 só remove o TODO e as ressalvas de transição | ✅ |

**Re-check pós-design**: ✅ sem violações. O `backend/.dockerignore` e a troca do `BasePath` são
ajustes de caminho, não de comportamento.

## Project Structure

### Documentation (this feature)

```text
specs/022-backend-folder-layout/
├── plan.md              # este arquivo
├── research.md          # decisões R1–R10
├── data-model.md        # mapa de caminhos (antes → depois)
├── quickstart.md        # validação passo a passo
├── checklists/requirements.md
└── tasks.md             # gerado por /speckit.tasks
```

Sem `contracts/`: a feature não muda nenhuma interface externa (API, MCP, WebSocket, widget).

### Source Code (repository root)

```text
/
├── backend/
│   ├── AvaBot.sln
│   ├── Dockerfile
│   ├── .dockerignore            # novo
│   ├── AvaBot.API/
│   ├── AvaBot.Application/
│   ├── AvaBot.Domain/
│   ├── AvaBot.DTO/
│   ├── AvaBot.Infra/
│   ├── AvaBot.Infra.Interfaces/
│   ├── AvaBot.Console/
│   ├── AvaBot.Calibration/
│   ├── AvaBot.Tests/
│   ├── AvaBot.Tests.API/
│   ├── calibration/
│   ├── scripts/
│   └── avabot.sql
├── frontend/
├── docs/  specs/  deploy/  bruno/  assets/  agent_input/
├── .github/workflows/
├── docker-compose.yml  docker-compose-prod.yml  wppconnect.Dockerfile  wppconnect.config.js
└── GitVersion.yml  README.md  CLAUDE.md  AGENTS.md  .gitignore  .dockerignore  .env*
```

**Structure Decision**: layout "multi" da constitution (Princípio III). Comandos .NET passam a ser
executados de dentro de `backend/` (research R6).

## Sequência de implementação

1. **Pré-requisito**: as alterações pendentes da `main` (constitution 2.0.0, `CLAUDE.md`, README,
   `.claude/`) entram num PR separado antes; este branch é rebaseado sobre ele (FR-012).
2. Apagar `bin/`/`obj/`; **commit 1** (`fix: move o backend para backend/`): só `git mv` (data-model).
3. Mover os arquivos locais ignorados (R7) e remover as pastas antigas vazias.
4. **Commit 2** (`fix: ajusta caminhos para backend/`): compose, `deploy-prod.yml`, `.gitignore`,
   `backend/.dockerignore`, `AgentInput:BasePath`.
5. Validar: build + testes unitários (Windows); imagem + compose (WSL2); `git check-ignore`.
6. **Commit 3** (`fix: documentação e constitution com backend/`): README, `docs/CALIBRATION.md`,
   `docs/POWERBI_INTEGRATION.md`, `CLAUDE.md`, constitution 2.0.1; atualizar a memória sobre
   `calibration/schemas`.
7. PR; deploy de verificação manual só com confirmação do usuário.

## Complexity Tracking

Sem violações da constitution a justificar.
