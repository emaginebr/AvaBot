# Research: Backend na pasta `backend/`

Levantamento feito no repositório em 2026-12-06 (branch `022-backend-folder-layout`).

## R1. Como mover preservando o histórico

- **Decision**: `git mv` de cada pasta de projeto e dos arquivos do backend para `backend/`, num
  commit que contém **só** as movimentações. Os ajustes de conteúdo (pipeline, compose, ignores,
  docs) vão em commit(s) seguintes do mesmo PR.
- **Rationale**: com o commit de movimentação "puro" (100% de similaridade), o git detecta as
  renomeações com certeza; `git log --follow` e `git blame` continuam funcionando e outros branches
  conseguem fazer merge/rebase com detecção de rename.
- **Alternatives considered**: mover e editar no mesmo commit (risco de o git ver apagar+criar em
  arquivos editados, como o `Dockerfile`); `git filter-repo` (reescreve histórico, inaceitável num
  repositório compartilhado).

## R2. Referências entre projetos e a solução

- **Decision**: nenhuma mudança em `.csproj` nem em `AvaBot.sln`.
- **Rationale**: todos os `ProjectReference` são relativos entre irmãos (`..\AvaBot.X\AvaBot.X.csproj`)
  e a solução referencia os projetos relativos a ela; movendo solução e projetos juntos, os caminhos
  continuam válidos. Não há `Directory.Build.*`, `global.json` nem `nuget.config` no repositório.
- **Alternatives considered**: nenhuma necessária.

## R3. Dockerfile e contexto de build da API

- **Decision**: mover `Dockerfile` para `backend/Dockerfile` **sem alterar o conteúdo** e usar
  `backend/` como contexto de build. Criar `backend/.dockerignore` (o Docker lê o `.dockerignore` da
  raiz do contexto), com `bin/`, `obj/`, `*.md`, `.env*`, os `appsettings.json` locais e
  `calibration/`.
- **Rationale**: os `COPY` do Dockerfile são relativos ao contexto (`AvaBot.API/...`); com o
  contexto em `backend/` eles continuam corretos. O contexto menor também deixa de enviar
  `frontend/`, `docs/` etc. para o build da API.
- **Alternatives considered**: manter contexto `.` e prefixar os `COPY` com `backend/` (mantém o
  envio desnecessário do repositório inteiro e muda o arquivo no mesmo commit da movimentação).
- O `.dockerignore` da raiz continua, porque `wppconnect.Dockerfile` usa o contexto `.`.

## R4. Compose e pipeline

- **Decision**:
  - `docker-compose.yml` e `docker-compose-prod.yml`: serviço `api` com `context: ./backend` e
    `dockerfile: Dockerfile`. O serviço do WPP Connect não muda.
  - `.github/workflows/deploy-prod.yml`: passo de testes usa `backend/AvaBot.Tests/AvaBot.Tests.csproj`;
    build da API com `context: backend` e `file: backend/Dockerfile`. Nomes das imagens, tags,
    escopo de cache (`avabot-api`), secrets e o gatilho só manual não mudam.
  - `version-tag.yml` e `create-release.yml`: não mudam (GitVersion roda na raiz com `GitVersion.yml`).
- **Rationale**: só caminhos; nenhum workflow usa filtro `paths:`.

## R5. Regras do `.gitignore`

- **Decision**: trocar `AvaBot.Tests.API/appsettings.json` → `backend/AvaBot.Tests.API/appsettings.json`,
  `AvaBot.Calibration/appsettings.json` → `backend/AvaBot.Calibration/appsettings.json` e
  `calibration/schemas/` → `backend/calibration/schemas/`. `bin/` e `obj/` continuam valendo.
- **Rationale**: no `.gitignore`, padrão com `/` no meio é ancorado na pasta do `.gitignore`; sem o
  prefixo os arquivos com segredos passariam a aparecer como não rastreados (risco de commit).
- Verificação: `git check-ignore -v` nos três caminhos novos antes do commit.

## R6. Diretório de trabalho dos programas de console

- **Fato**: `AvaBot.Calibration` resolve `calibration/schemas/<ToolKey>.json` relativo ao diretório
  atual; `AvaBot.Console` usa `AgentInput:BasePath` = `agent_input` (relativo ao diretório atual).
  Hoje os dois rodam da raiz.
- **Decision**: a convenção passa a ser **rodar os comandos .NET de dentro de `backend/`**
  (`cd backend; dotnet run --project AvaBot.Calibration`). `calibration/` vai para `backend/`, então a
  calibração continua achando os schemas. `agent_input/` fica na raiz (é conteúdo dos agentes, não
  código), e o `AgentInput:BasePath` em `backend/AvaBot.Console/appsettings.json` passa para
  `../agent_input` — o mesmo valor que o `Program.cs` já usa como padrão.
- **Rationale**: uma regra só ("rode de `backend/`"), sem mexer em código C#; a troca no
  `appsettings` é ajuste de caminho, não de comportamento (FR-006).
- **Alternatives considered**: rodar tudo da raiz com `--project backend/...` (exigiria manter
  `calibration/` na raiz, contrariando FR-003); mover `agent_input/` para `backend/` (não é código do
  backend).

## R7. Arquivos locais não versionados

- **Fato**: `git mv` move só o que é rastreado. Ficam para trás nas pastas antigas: `bin/`, `obj/`,
  `AvaBot.Tests.API/appsettings.json`, `AvaBot.Calibration/appsettings.json`,
  `calibration/schemas/*.json` (fonte das descrições do Power BI — não pode se perder).
- **Decision**: antes do `git mv`, apagar `bin/` e `obj/`; depois, mover manualmente os arquivos
  locais ignorados para os caminhos novos e conferir que as pastas antigas ficaram vazias antes de
  removê-las. O quickstart traz o passo para quem já tem um clone.

## R8. Migrações do banco

- **Fato**: as migrações estão em `AvaBot.Infra` e são identificadas pelo nome/ID da classe, não pelo
  caminho; o `StartupMigrator` aplica na subida.
- **Decision**: nada a fazer além de mover. Verificação: `dotnet ef migrations list` (ou o teste do
  modelo) sem migração pendente nova; `git diff --stat` do commit de movimentação só com renomeações.

## R9. Referências em documentação, agentes e constitution

- **Achados** (caminhos antigos fora de `specs/`): `README.md` (estrutura, comandos `dotnet run`,
  `dotnet test`, `dotnet ef`, `scripts/...`), `docs/CALIBRATION.md`, `docs/POWERBI_INTEGRATION.md`,
  `CLAUDE.md` (Project Structure e seção Constitution), `.specify/memory/constitution.md`
  (`TODO(layout-backend)` e ressalvas). `AGENTS.md`, `.claude/agents/*` e a skill `avabot-deploy`
  não citam os caminhos.
- **Decision**: atualizar esses arquivos; a constitution recebe emenda PATCH (2.0.0 → 2.0.1)
  removendo o TODO. `specs/001`–`021` ficam como registro histórico.

## R10. Validação sem Docker nem banco no Windows

- **Fato**: no ambiente do Claude Code não há banco nem `docker` no Windows (Docker só no WSL2).
- **Decision**: no Windows, validar `dotnet build backend/AvaBot.sln` e os testes unitários. Build da
  imagem e compose, no WSL2 (skill `wsl-docker`). Deploy de verificação só com confirmação do
  usuário, disparando a pipeline manual a partir do branch.
