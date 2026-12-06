# Implementation Plan: Ambiente de homologação (Homolog)

**Branch**: `024-homolog-environment` | **Date**: 2026-12-06 | **Spec**: [spec.md](spec.md)
**Input**: Feature specification from `specs/024-homolog-environment/spec.md`

## Summary

Criar o quarto ambiente, **Homolog**, no padrão da skill `dotnet-env` (`appsettings.Homolog.json`,
`ASPNETCORE_ENVIRONMENT=Homolog`).

**Onde roda**: no mesmo cluster Kubernetes de produção, no namespace isolado `avabot-homolog`, em
`https://homolog.avabot.net`.

**Manifestos**: um overlay Kustomize sobre `deploy/k8s/avabot`. Ele troca o namespace, o host dos
Ingress e o ambiente da API, sem mudar nenhum arquivo de produção.

**Credencial**: o bootstrap de homologação cria uma ServiceAccount própria, com permissão só no
namespace novo.

**Pipeline**: um workflow novo, `deploy-homolog.yml`, publica a cada push em `env/homolog` e
também à mão. Ele reaproveita a imagem da API (`sha-<commit>`) e constrói o frontend com URLs de
homologação (`sha-<commit>-homolog`). Os segredos são `AVABOT_HOMOLOG_*`, no environment
`homolog`, e há uma trava que impede usar os valores de produção.

**Mudanças na aplicação**:
- o webhook do Telegram passa a vir da configuração (hoje é constante de produção);
- o widget passa a usar as URLs do build;
- a variável `VITE_APP_ENV` liga a faixa "Homologação" e o `noindex`.

## Technical Context

**Language/Version**:
- C# / .NET 9.0 (backend);
- TypeScript 6.x + React 19, com Vite 8 (frontend);
- YAML (Kustomize, GitHub Actions) e Bash (scripts de bootstrap).

**Primary Dependencies**:
- Kustomize, embutido no `kubectl`;
- `docker/build-push-action@v6` e `azure/setup-kubectl@v4`, já usados em produção;
- ASP.NET Core 9 `IConfiguration`.

**Nenhuma dependência nova.**

**Storage**:
- PostgreSQL: um banco novo, `avabot_homolog`, criado pelo admin. Esta feature não tem migração
  nova. O schema vem das migrações existentes, aplicadas na subida.
- Elasticsearch: não se aplica.

**Testing**:
- xUnit + Moq: novo teste do `TelegramService` com o webhook vindo da configuração;
- `kubectl kustomize` (render dos dois ambientes) no job `manifests`;
- build do frontend com e sem `VITE_APP_ENV`;
- validação de ponta a ponta pelo `quickstart.md`.

**Target Platform**: cluster DOKS `do-nyc2-emagine-k8s` (Linux), atrás do Cloudflare Tunnel
`emagine-k8s` e do ingress-nginx compartilhado.

**Project Type**: web application (backend + frontend) mais infraestrutura.

**Performance Goals**: versão no ar em até 15 min após o push (SC-001). A pipeline de produção
leva cerca de 8 a 10 min hoje.

**Constraints**:
- zero mudança em produção, seja em manifestos, workflow ou endereços (FR-009, FR-017);
- credencial restrita ao namespace (FR-010);
- nenhum segredo no repositório (FR-011);
- a mesma folga de memória de produção: a API pede 256Mi e o frontend 32Mi.

**Scale/Scope**: uma réplica da API e uma do frontend; uso interno de testes.

## Constitution Check

*GATE: Must pass before Phase 0 research. Re-check after Phase 1 design.*

| Princípio | Situação |
|---|---|
| III. Estrutura do repositório (`deploy/k8s/`, `.github/workflows/`, `appsettings.*.json`) | ✅ Tudo nas pastas previstas: `deploy/k8s/avabot-homolog/`, `deploy/k8s/bootstrap-homolog/`, `.github/workflows/deploy-homolog.yml`, `backend/AvaBot.API/appsettings.Homolog.json`. |
| IV. Responsabilidades dos agentes | ✅ `devops-engineer`: manifestos, workflow, appsettings, `.env.homolog.example`, README do k8s. `dotnet-developer`: `Telegram:WebhookBaseUrl` e o log do ambiente. `frontend-react-developer`: `VITE_APP_ENV`, faixa, widget, plugin do Vite. `qa-developer`: teste do Telegram. `analyst`: README. |
| V. Backend: segredos só em secrets, JWT ≥ 32 bytes, forwarded headers, `/health` | ✅ Valem igual para homologação, com segredos próprios e a trava contra os de produção. |
| V. CORS aberto só em Development | ✅ Homolog segue produção, sem CORS aberto nem Swagger. |
| VI. Frontend: variáveis com prefixo `VITE_` | ✅ `VITE_APP_ENV`. |
| VII. Kubernetes, Kustomize, GHCR `sha-<commit>`, SA do projeto e nunca kubeconfig de admin | ✅ A SA própria `avabot-deployer` em `avabot-homolog`. A imagem web tem o sufixo `-homolog` porque o build é outro (justificado no R6). |
| VII. "O deploy é só manual" e "Toda alteração no cluster exige confirmação explícita" | ⚠️ **Desvio justificado**. A spec pede publicação automática no push em `env/homolog`. Isso se limita ao namespace de homologação, e o merge no `env/homolog` é a ação explícita do usuário. Produção continua só manual. Formalizado por uma emenda MINOR (2.2.0) nesta feature (R11). Ver Complexity Tracking. |
| VII. Secrets com prefixo `AVABOT_` | ✅ `AVABOT_HOMOLOG_*`. |
| Commits `fix:` (GitVersion) | ✅ |

**Resultado**: passa, com um desvio justificado e uma emenda planejada.

**Reavaliação pós-design**: o design (overlay, SA própria, nomes de secret distintos, tag web
própria) mantém todas as linhas ✅. O único ⚠️ continua sendo a publicação automática, coberta
pela emenda.

## Project Structure

### Documentation (this feature)

```text
specs/024-homolog-environment/
├── plan.md
├── research.md            # R1–R11
├── data-model.md          # matriz de ambientes, recursos, secrets e estados da publicação
├── quickstart.md
├── contracts/
│   ├── deploy-homolog.md  # contrato da pipeline
│   └── configuration.md   # chaves de configuração por ambiente
├── checklists/requirements.md
└── tasks.md               # gerado pelo /speckit.tasks
```

### Source Code (repository root)

```text
.github/workflows/
└── deploy-homolog.yml                 # NOVO: push em env/homolog e dispatch
.env.homolog.example                   # NOVO: nomes dos secrets do environment homolog, com valores fictícios
.gitignore                             # + .env.homolog (o exemplo fica versionado)

deploy/k8s/
├── avabot/                            # produção: NÃO muda
├── avabot-homolog/                    # NOVO: overlay
│   └── kustomization.yaml             #   resources ../avabot; namespace; patches de host e ambiente; images
├── bootstrap/
│   └── make-kubeconfig.sh             # aceita NAMESPACE (padrão avabot)
├── bootstrap-homolog/                 # NOVO: namespace avabot-homolog + SA/Role/RoleBinding/token
│   ├── namespace.yaml
│   └── deployer-rbac.yaml
└── README.md                          # seção "Homologação"

backend/
├── AvaBot.API/
│   ├── appsettings.json               # + Telegram:WebhookBaseUrl (padrão de produção)
│   ├── appsettings.Homolog.json       # NOVO
│   └── Program.cs                     # log "Ambiente: {EnvironmentName}"
├── AvaBot.Application/Services/TelegramService.cs   # webhook vindo da configuração
└── AvaBot.Tests/Application/Services/TelegramServiceTest.cs  # teste do webhook configurado

frontend/
├── Dockerfile                         # ARG/ENV VITE_APP_ENV
├── vite.config.ts                     # plugin: noindex + robots.txt quando VITE_APP_ENV=homolog
├── src/vite-env.d.ts                  # tipo de VITE_APP_ENV (se existir o arquivo)
├── src/components/EnvironmentBadge.tsx              # NOVO
├── src/components/admin/AdminLayout.tsx             # usa a faixa
├── src/components/auth/AuthLayout.tsx               # usa a faixa
└── src/widget/entry.tsx               # padrões a partir de VITE_API_URL/VITE_WS_URL

README.md                              # ambientes (4), homologação
.specify/memory/constitution.md        # emenda 2.2.0 (via /speckit.constitution)
CLAUDE.md                              # tecnologias da feature 024 (script de contexto)
```

**Structure Decision**:
- o layout atual (`backend/` + `frontend/` + `deploy/k8s/`) se mantém;
- homologação entra como overlay e workflow novos, deixando os artefatos de produção intactos.

A única mudança em arquivo de produção que afeta o comportamento é o webhook do Telegram, que sai
da constante para a configuração. O padrão continua com a mesma URL, então nada muda em produção.
O widget só lê as mesmas URLs, agora vindas do build.

## Complexity Tracking

| Violation | Why Needed | Simpler Alternative Rejected Because |
|-----------|------------|-------------------------------------|
| Publicação automática (push em `env/homolog`), contra "deploy só manual" (constitution VII) | A spec (FR-006) pede que homologação reflita o `env/homolog` sem passos manuais. É o propósito de um branch de ambiente. O alcance é só o namespace `avabot-homolog`, e o merge é a confirmação do usuário. | Só manual: cada merge exigiria um disparo à parte, e homologação ficaria fora de sincronia com o branch, que deixaria de ser confiável. Produção continua manual. A regra vira explícita na emenda 2.2.0. |
| Segundo workflow quase igual ao `deploy-prod.yml` | Evita mexer na pipeline de produção, que funciona (FR-017). | `workflow_call` reutilizável: exige reescrever `deploy-prod.yml` e revalidar produção. Fica como refatoração futura, se surgir um terceiro ambiente. |
