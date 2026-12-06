# Quickstart: validar o backend em `backend/`

## 1. Quem já tem um clone

Depois de atualizar o branch, mova os arquivos locais ignorados (o git não os move):

```powershell
Move-Item AvaBot.Tests.API/appsettings.json backend/AvaBot.Tests.API/ -ErrorAction SilentlyContinue
Move-Item AvaBot.Calibration/appsettings.json backend/AvaBot.Calibration/ -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force backend/calibration/schemas | Out-Null
Move-Item calibration/schemas/*.json backend/calibration/schemas/ -ErrorAction SilentlyContinue
```

Depois apague as pastas antigas que sobraram só com `bin/`/`obj/`.

## 2. Estrutura

```powershell
Get-ChildItem -Name                         # sem AvaBot.* nem AvaBot.sln na raiz
Get-ChildItem backend -Name                 # AvaBot.sln, projetos, Dockerfile, scripts, calibration
git check-ignore -v backend/AvaBot.Tests.API/appsettings.json backend/AvaBot.Calibration/appsettings.json backend/calibration/schemas/x.json
```

## 3. Build e testes (Windows)

```powershell
cd backend
dotnet build AvaBot.sln
dotnet test AvaBot.Tests        # mesma quantidade de testes aprovados de antes
```

## 4. Histórico

```powershell
git log --follow --oneline backend/AvaBot.API/Program.cs | Select-Object -First 5   # mostra commits anteriores à mudança
git show --stat HEAD~N          # commit de movimentação: só renomeações (R100)
```

## 5. Imagem e compose (WSL2, skill `wsl-docker`)

```bash
docker build -t avabot-api:local backend
docker compose up -d --build api && curl -fsS http://localhost:<porta>/health
```

## 6. Ferramentas de console

```powershell
cd backend
dotnet run --project AvaBot.Calibration -- --list-datasets   # acha calibration/schemas
dotnet run --project AvaBot.Console                         # lê ../agent_input
```

## 7. Referências antigas

```bash
grep -rnE "(^|[^/])AvaBot\.(API|Application|Domain|DTO|Infra|Console|Calibration|Tests)/|AvaBot\.sln" \
  README.md docs CLAUDE.md AGENTS.md .github docker-compose*.yml .claude/agents .claude/skills/avabot-deploy .specify/memory
```

Resultado esperado: só ocorrências já prefixadas com `backend/`.

## 8. Deploy (só com confirmação do usuário)

Actions → **Deploy Production** com `ref` = `022-backend-folder-layout` (ou `main` após o merge):
testes ok, imagens publicadas, rollout concluído e `/health` respondendo em produção.

## Linha de base (antes da mudança, 2026-12-06)

- `dotnet build AvaBot.sln`: 0 erros, 10 avisos.
- `dotnet test AvaBot.Tests`: 579 aprovados, 0 com falha, 0 ignorados (579 no total).
