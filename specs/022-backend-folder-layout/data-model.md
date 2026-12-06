# Data Model: Backend na pasta `backend/`

Esta feature **não altera dados**: nenhuma tabela, coluna, migração, DTO ou contrato de API muda.
O "modelo" aqui é o mapa de caminhos do repositório.

## Mapa de movimentação (rastreados, via `git mv`)

| Antes (raiz) | Depois |
|---|---|
| `AvaBot.sln` | `backend/AvaBot.sln` |
| `AvaBot.API/` | `backend/AvaBot.API/` |
| `AvaBot.Application/` | `backend/AvaBot.Application/` |
| `AvaBot.Domain/` | `backend/AvaBot.Domain/` |
| `AvaBot.DTO/` | `backend/AvaBot.DTO/` |
| `AvaBot.Infra/` | `backend/AvaBot.Infra/` |
| `AvaBot.Infra.Interfaces/` | `backend/AvaBot.Infra.Interfaces/` |
| `AvaBot.Console/` | `backend/AvaBot.Console/` |
| `AvaBot.Calibration/` | `backend/AvaBot.Calibration/` |
| `AvaBot.Tests/` | `backend/AvaBot.Tests/` |
| `AvaBot.Tests.API/` | `backend/AvaBot.Tests.API/` |
| `Dockerfile` | `backend/Dockerfile` |
| `scripts/` | `backend/scripts/` |
| `avabot.sql` | `backend/avabot.sql` |
| `calibration/` | `backend/calibration/` |

## Arquivos locais ignorados (mover à mão)

| Antes | Depois |
|---|---|
| `AvaBot.Tests.API/appsettings.json` | `backend/AvaBot.Tests.API/appsettings.json` |
| `AvaBot.Calibration/appsettings.json` | `backend/AvaBot.Calibration/appsettings.json` |
| `calibration/schemas/*.json` | `backend/calibration/schemas/*.json` |

`bin/` e `obj/` são apagados antes e regenerados pelo build.

## Ficam na raiz

`frontend/`, `docs/`, `specs/`, `deploy/`, `.github/`, `bruno/`, `assets/`, `agent_input/`,
`GitVersion.yml`, `docker-compose.yml`, `docker-compose-prod.yml`, `wppconnect.Dockerfile`,
`wppconnect.config.js`, `.env*`, `.dockerignore` (do contexto do WPP Connect), `.gitignore`,
`.gitattributes`, `README.md`, `LICENSE`, `CLAUDE.md`, `AGENTS.md`, `.claude/`, `.specify/`,
`.agents/`, `.qwen/`.

## Arquivos novos

| Arquivo | Conteúdo |
|---|---|
| `backend/.dockerignore` | `bin/`, `obj/`, `*.md`, `.env*`, `AvaBot.Tests.API/appsettings.json` e `AvaBot.Calibration/appsettings.json` (nunca um `**/appsettings.json` genérico, que tiraria o da API), `calibration/`, `scripts/`, `avabot.sql` |

## Arquivos com ajuste de caminho

| Arquivo | Ajuste |
|---|---|
| `docker-compose.yml`, `docker-compose-prod.yml` | serviço `api`: `context: ./backend` |
| `.github/workflows/deploy-prod.yml` | testes em `backend/AvaBot.Tests/...`; imagem da API com `context: backend`, `file: backend/Dockerfile` |
| `.gitignore` | prefixo `backend/` nas três regras ancoradas (R5) |
| `backend/AvaBot.Console/appsettings.json` | `AgentInput:BasePath` = `../agent_input` (R6) |
| `README.md`, `docs/CALIBRATION.md`, `docs/POWERBI_INTEGRATION.md`, `CLAUDE.md` | caminhos e comandos (rodar de `backend/`) |
| `.specify/memory/constitution.md` | emenda 2.0.1: remove `TODO(layout-backend)` |
