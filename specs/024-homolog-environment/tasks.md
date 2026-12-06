# Tasks: Ambiente de homologação (Homolog)

**Input**: Design documents from `specs/024-homolog-environment/`
**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/, quickstart.md

**Tests**: a spec não pede TDD. Entra só um teste unitário, porque o plano o exige: o webhook do
Telegram vindo da configuração (o comportamento de produção não pode mudar). O resto se valida pelo
render do Kustomize, pelo build do frontend e pelo `quickstart.md`.

**Regras de execução**:
- Nenhuma tarefa altera arquivos de `deploy/k8s/avabot/` nem `.github/workflows/deploy-prod.yml`
  (FR-017).
- Ações no cluster, na Cloudflare e nos secrets do GitHub (T030) **não** são feitas pelo agente
  sem confirmação explícita do usuário (constitution VII).
- Commits com prefixo `fix:`.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: pode rodar em paralelo (arquivos diferentes, sem dependência pendente)
- **[Story]**: US1, US2, US3, US4 (ver spec.md)

---

## Phase 1: Setup

**Purpose**: linha de base e proteção dos segredos de homologação no repositório.

- [X] T001 Registrar a linha de base em `specs/024-homolog-environment/quickstart.md` (seção nova "Linha de base"): resultado de `dotnet build backend/AvaBot.sln` (erros e avisos), `dotnet test backend/AvaBot.Tests` (aprovados) e `npm run build` em `frontend/`. Salvar também o render de produção, `kubectl kustomize deploy/k8s/avabot > <scratchpad>/prod-before.yaml`, fora do repositório, para comparar em T034.
- [X] T002 [P] Em `.gitignore`, logo após `.env.prod`, acrescentar `.env.homolog`, e após `!.env.prod.example` acrescentar `!.env.homolog.example`.
- [X] T003 [P] Criar `.env.homolog.example` na raiz.
  - Comentário inicial: o arquivo lista os secrets do **environment `homolog`** do GitHub. O uso é preencher uma cópia **fora do repositório** e rodar `gh secret set --env homolog -f <cópia>`. Os valores **devem ser diferentes dos de produção**.
  - Valores fictícios:
    - `AVABOT_HOMOLOG_CONNECTION_STRING=Host=db.example;Port=25060;Database=avabot_homolog;Username=avabot_homolog;Password=troque-me;SslMode=Require`;
    - `AVABOT_HOMOLOG_JWT_SECRET=` (comentário: ≥ 32 bytes, gere com `openssl rand -base64 48`);
    - `AVABOT_HOMOLOG_POWERBI_SECRET_ENCRYPTION_KEY=` (comentário: `openssl rand -base64 32`);
    - `AVABOT_HOMOLOG_USERNAME=` e `AVABOT_HOMOLOG_PASSWORD=` (opcionais).
  - Comentário final: `KUBECONFIG` é cadastrado à parte, a partir do arquivo gerado em `make-kubeconfig.sh`. `GHCR_PULL_USER`/`GHCR_PULL_TOKEN` são reaproveitados.
  - **Atenção**: a linha `Password=troque-me` faz o grep do job `manifests` falhar **só** se o arquivo estiver em `deploy/k8s/`. Mantenha o arquivo na raiz.

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: manifestos e bootstrap do namespace `avabot-homolog`, usados por todas as histórias.

**⚠️ CRITICAL**: US1, US2 e US4 dependem desta fase.

- [X] T004 [P] Criar `deploy/k8s/bootstrap-homolog/namespace.yaml`: Namespace `avabot-homolog` com os labels `app.kubernetes.io/part-of: avabot` e `app.kubernetes.io/environment: homolog`. Comentário: criado uma vez pelo admin; a pipeline não cria nem apaga namespaces.
- [X] T005 [P] Criar `deploy/k8s/bootstrap-homolog/deployer-rbac.yaml`, cópia de `deploy/k8s/bootstrap/deployer-rbac.yaml`:
  - os mesmos nomes (`avabot-deployer`, `avabot-deployer-token`) e as mesmas regras;
  - todo `namespace:` trocado para `avabot-homolog`;
  - o comentário inicial passa a dizer que o kubeconfig vai para o secret `KUBECONFIG` do environment **`homolog`** e que essa credencial não tem acesso ao namespace `avabot`;
  - o `kind: Secret` continua **sem** `data`/`stringData`.
- [X] T006 Em `deploy/k8s/bootstrap/make-kubeconfig.sh`:
  - trocar `NAMESPACE="avabot"` por `NAMESPACE="${NAMESPACE:-avabot}"`;
  - trocar `CONTEXT_NAME="avabot"` por `CONTEXT_NAME="${NAMESPACE}"`;
  - no cabeçalho de uso, documentar o exemplo de homologação: `NAMESPACE=avabot-homolog deploy/k8s/bootstrap/make-kubeconfig.sh > ...` e `gh secret set KUBECONFIG --env homolog < ...`;
  - para produção nada muda (padrão `avabot`). Conferir com `bash -n`.
- [X] T007 Criar `deploy/k8s/avabot-homolog/kustomization.yaml` (overlay; research R2):
  - `apiVersion: kustomize.config.k8s.io/v1beta1`, `kind: Kustomization`;
  - comentário explicando o overlay;
  - `resources: [../avabot]` e `namespace: avabot-homolog`;
  - `labels` com `app.kubernetes.io/environment: homolog` (`includeSelectors: false`, `includeTemplates: true`);
  - `patches`:
    - (a) `target: {kind: Ingress, name: avabot}` com patch JSON `[{op: replace, path: /spec/rules/0/host, value: homolog.avabot.net}]`;
    - (b) o mesmo para `name: avabot-stream`;
    - (c) `target: {kind: ConfigMap, name: avabot-api-env}` com `[{op: replace, path: /data/ASPNETCORE_ENVIRONMENT, value: Homolog}]`;
  - bloco `images`, no **mesmo formato** do de produção (`- name: ghcr.io/emaginebr/avabot-api` / `newTag: latest`, depois `avabot-web`), para o fallback com `sed` da pipeline funcionar.
- [X] T008 Validar o overlay:
  - `kubectl kustomize deploy/k8s/avabot-homolog` só pode ter `namespace: avabot-homolog`, `host: homolog.avabot.net` e `ASPNETCORE_ENVIRONMENT: Homolog`, e nenhum `avabot.net` sem `homolog.`;
  - `kubectl kustomize deploy/k8s/avabot` deve ser idêntico ao render salvo em T001 (`diff`);
  - se o `kubectl` não estiver disponível localmente, registrar e deixar a validação para o job `manifests` (T013).

**Checkpoint**: o overlay renderiza só recursos de homologação, e produção continua idêntica.

---

## Phase 3: User Story 1 - Publicar uma versão em homologação (Priority: P1) 🎯 MVP

**Goal**: cada push em `env/homolog` (ou disparo manual) publica em `https://homolog.avabot.net`,
sem tocar em produção.

**Independent Test**: merge de uma mudança visível no `env/homolog`. Ela aparece em
`homolog.avabot.net` em até 15 min e não aparece em `avabot.net`.

- [X] T009 [P] [US1] Em `frontend/Dockerfile`, acrescentar `ARG VITE_APP_ENV=` (vazio por padrão) e incluir `VITE_APP_ENV=$VITE_APP_ENV` no `ENV` existente, antes de `RUN npm run build`. Com o padrão vazio, o build de produção sai igual.
- [X] T010 [P] [US1] Criar `frontend/src/components/EnvironmentBadge.tsx`:
  - lê `import.meta.env.VITE_APP_ENV`. Se não for `homolog`, retorna `null`;
  - se for, mostra uma faixa fixa no topo (`role="status"`, fundo âmbar com contraste AA, texto curto: "Homologação: ambiente de testes. Os dados não são de produção.") e não cobre conteúdo clicável;
  - exportar também `isHomolog()`, para reuso;
  - se existir `frontend/src/vite-env.d.ts`, tipar `VITE_APP_ENV?: string` em `ImportMetaEnv`; se não existir, criar com o `/// <reference types="vite/client" />` e a interface. — Feito, sem `isHomolog()` exportado: a regra `react-refresh/only-export-components` do lint não permite, e ninguém mais usava a função. O `vite-env.d.ts` foi criado.
- [X] T011 [US1] Usar `<EnvironmentBadge />` no topo de `frontend/src/components/admin/AdminLayout.tsx` e de `frontend/src/components/auth/AuthLayout.tsx`. Em produção (sem `VITE_APP_ENV`), o DOM fica igual ao atual (FR-013, SC-006).
- [X] T012 [P] [US1] Em `frontend/vite.config.ts`, adicionar um plugin local (sem dependência nova) que, **só quando** `process.env.VITE_APP_ENV === 'homolog'` (ou `loadEnv`):
  - em `transformIndexHtml`, troca `<meta name="robots" content="index, follow" />` por `content="noindex, nofollow"`;
  - em `generateBundle`, emite `robots.txt` com `User-agent: *\nDisallow: /\n`.
  - Sem a variável, o plugin não faz nada (FR-014).
  - Conferir: `npm run build` sem a variável não gera `dist/robots.txt`. Com `VITE_APP_ENV=homolog`, gera, e o `dist/index.html` tem `noindex`. — Feito. Também `vite.config.widget.ts` passou a definir `VITE_API_URL`/`VITE_WS_URL` a partir do ambiente do build (antes fixava `''`), senão o padrão do widget (T018) seria sempre produção.
- [X] T013 [US1] Criar `.github/workflows/deploy-homolog.yml`, copiando a estrutura de `.github/workflows/deploy-prod.yml` (que **não** é alterado), com estas diferenças (contrato em `contracts/deploy-homolog.md`):
  - **cabeçalho**: `name: Deploy Homolog`, com um comentário explicando o ambiente;
  - **gatilhos**: `on.push.branches: [env/homolog]` e `workflow_dispatch` com `ref` (padrão `env/homolog`) e `skip_tests`. A expressão de ref em todos os checkouts e passos é `${{ inputs.ref || github.ref_name }}`;
  - **concorrência**: `concurrency.group: deploy-homolog`, `cancel-in-progress: false`;
  - **`env`**:
    - `NAMESPACE: avabot-homolog`;
    - `API_IMAGE` e `WEB_IMAGE` iguais aos de produção;
    - `WEB_TAG_SUFFIX: -homolog`;
    - `PUBLIC_URL: https://homolog.avabot.net`;
  - **job `test`**: igual ao de produção;
  - **job `manifests`**: igual (render de `deploy/k8s/$NAMESPACE`, bash -n e varredura de credenciais em `deploy/k8s/`). Acrescentar um passo que renderiza o overlay e falha se aparecer `namespace: avabot` sem `-homolog`, ou um host diferente de `homolog.avabot.net`;
  - **job `images`**:
    - `environment: homolog`;
    - a checagem de existência usa `$API_IMAGE:sha-$SHA` para a API e `$WEB_IMAGE:sha-$SHA$WEB_TAG_SUFFIX` para o frontend;
    - a API é publicada como `sha-<sha>` mais a reftag;
    - o frontend é publicado como `sha-<sha>-homolog` mais `homolog`, com `build-args`: `VITE_API_URL=https://homolog.avabot.net/api`, `VITE_WS_URL=wss://homolog.avabot.net/api`, `VITE_APP_ENV=homolog`, `NGINX_CONF=nginx.k8s.conf`;
    - os escopos de cache são `avabot-api` (compartilhado) e `avabot-web-homolog`;
  - **job `deploy`**:
    - `environment: {name: homolog, url: https://homolog.avabot.net}`;
    - "Definir as imagens" grava `sha-$SHA` na API e `sha-$SHA$WEB_TAG_SUFFIX` no frontend, tanto no `kustomize edit set image` quanto no fallback `sed`, e confere os dois no render;
    - os rollouts e o diagnóstico ficam em `-n "$NAMESPACE"`;
    - o resumo diz "Deploy de homologação" e mostra a URL de homologação;
  - **segredos**: os passos "Validar secrets" e "Secrets do cluster" estão em T017 (US2). Até lá, use os nomes `AVABOT_HOMOLOG_*` já previstos no `data-model.md`.
- [X] T014 [US1] Validar o workflow localmente:
  - YAML válido (`python -c "import yaml,sys;yaml.safe_load(open(sys.argv[1]))" .github/workflows/deploy-homolog.yml`);
  - nenhum `secrets.` dentro de `run:` (só em `env:`);
  - todo `kubectl` com `-n "$NAMESPACE"` ou `-k deploy/k8s/$NAMESPACE`;
  - nenhuma ocorrência de `avabot.net` sem `homolog.` no arquivo, exceto em comentários;
  - se houver `actionlint` disponível, rodá-lo.

**Checkpoint**: com a preparação do admin feita (T030), um push em `env/homolog` publica a versão.

---

## Phase 4: User Story 2 - Dados de homologação isolados de produção (Priority: P1)

**Goal**: homologação nunca usa banco, chave de login ou webhook de produção.

**Independent Test**: conta e agente criados em homologação não aparecem em produção. Tokens e
chaves MCP de um ambiente são recusados no outro. Colocar a connection string de produção no
environment `homolog` faz a pipeline falhar antes do cluster.

- [X] T015 [P] [US2] Teste em `backend/AvaBot.Tests/Application/Services/TelegramServiceTest.cs` (arquivo novo), no padrão xUnit + Moq do projeto:
  - (a) com `Telegram:WebhookBaseUrl = https://homolog.avabot.net/api/telegram`, a URL registrada do agente `slug-x` é `https://homolog.avabot.net/api/telegram/slug-x/webhook`;
  - (b) sem a chave, a URL continua `https://avabot.net/api/telegram/slug-x/webhook`, como hoje.
  - Se o registro chamar a API do Telegram diretamente, isolar o cálculo da URL num método `internal`/`public` testável (por exemplo, `BuildWebhookUrl(slug)`), sem mudar o comportamento. — 3 testes (inclui barra final). O cálculo virou o método estático `TelegramService.BuildWebhookUrl(IConfiguration, slug)`.
- [X] T016 [US2] Em `backend/AvaBot.Application/Services/TelegramService.cs`:
  - remover a constante `WEBHOOK_BASE_URL`;
  - receber `IConfiguration` no construtor (registrar na DI se preciso, em `backend/AvaBot.Application/DependencyInjection.cs`);
  - ler `Telegram:WebhookBaseUrl` com padrão `https://avabot.net/api/telegram` e `TrimEnd('/')`;
  - usar o valor na montagem do webhook (linha `var webhookUrl = ...`);
  - acrescentar `"Telegram": { "WebhookBaseUrl": "https://avabot.net/api/telegram" }` em `backend/AvaBot.API/appsettings.json`;
  - atualizar as construções de `TelegramService` nos testes existentes (por exemplo, `backend/AvaBot.Tests/API/Mcp/ChannelToolsTest.cs`, se ele constrói o service) até T015 passar.
- [X] T017 [US2] Em `.github/workflows/deploy-homolog.yml`, job `deploy` (research R5):
  - **"Validar secrets"**:
    - recebe por `env:` `KUBECONFIG`, `GHCR_PULL_USER`, `GHCR_PULL_TOKEN`, `AVABOT_HOMOLOG_CONNECTION_STRING`, `AVABOT_HOMOLOG_JWT_SECRET` e `AVABOT_HOMOLOG_POWERBI_SECRET_ENCRYPTION_KEY`, mais os de produção só para comparar (`PROD_CONNECTION_STRING: ${{ secrets.AVABOT_CONNECTION_STRING }}`, `PROD_JWT_SECRET`, `PROD_POWERBI_KEY`);
    - falha (`::error::`, sem imprimir valores) se:
      - falta um obrigatório;
      - o JWT tem menos de 32 bytes;
      - algum valor de homologação é igual ao de produção (comparação só quando o de produção não está vazio). A mensagem diz que homologação não pode usar o banco ou as chaves de produção;
  - **"Secrets do cluster"**: monta `avabot-api-secrets` com os pares
    - `ConnectionStrings__AvaBotContext:AVABOT_HOMOLOG_CONNECTION_STRING`;
    - `Auth__JwtSecret:AVABOT_HOMOLOG_JWT_SECRET`;
    - `PowerBI__SecretEncryptionKey:AVABOT_HOMOLOG_POWERBI_SECRET_ENCRYPTION_KEY`;
    - `Auth__Username:AVABOT_HOMOLOG_USERNAME`;
    - `Auth__Password:AVABOT_HOMOLOG_PASSWORD`;
    - mais o `ghcr-pull`, tudo em `-n "$NAMESPACE"`. Sem `WPP_SECRET_KEY`.
- [X] T018 [P] [US2] Em `frontend/src/widget/entry.tsx`, trocar os padrões `apiUrl = 'https://avabot.net/api'` e `wsUrl = 'wss://avabot.net/api'` por `apiUrl = import.meta.env.VITE_API_URL || 'https://avabot.net/api'` e `wsUrl = import.meta.env.VITE_WS_URL || 'wss://avabot.net/api'`. Conferir que `vite.config.widget.ts` não bloqueia `import.meta.env` (o build atual já usa `VITE_*`). Em produção, o build continua com as mesmas URLs (FR-012).

**Checkpoint**: nada de homologação aponta para recursos de produção, e um segredo de produção
colado por engano é barrado.

---

## Phase 5: User Story 3 - Configuração do ambiente Homolog no projeto (Priority: P2)

**Goal**: ambiente Homolog no padrão `dotnet-env`, identificável no log.

**Independent Test**: `ASPNETCORE_ENVIRONMENT=Homolog dotnet run` carrega
`appsettings.Homolog.json` e loga `Ambiente: Homolog`.

- [X] T019 [P] [US3] Criar `backend/AvaBot.API/appsettings.Homolog.json`, a partir de `appsettings.Production.json`, sem nenhum segredo (chaves vazias):
  - `Logging` igual ao de produção;
  - `Telegram.WebhookBaseUrl = https://homolog.avabot.net/api/telegram`;
  - `WppConnect.BaseUrl = http://wppconnect-indisponivel.invalid:21465`;
  - `WppConnect.WebhookBaseUrl = http://avabot-api:8080/api`.
  - Conferir que o `.csproj` publica `appsettings.*.json` (padrão do SDK). Se não publicar, incluir.
- [X] T020 [US3] Em `backend/AvaBot.API/Program.cs`, logo após `var app = builder.Build();`, registrar `app.Logger.LogInformation("Ambiente: {Environment}", app.Environment.EnvironmentName);`. Swagger e CORS continuam só em Development/Docker, sem mudança.
- [X] T021 [US3] Validação local: com `ASPNETCORE_ENVIRONMENT=Homolog`, `dotnet run --project backend/AvaBot.API` deve registrar `Ambiente: Homolog`. Sem banco local (ver memória do projeto), a API pode parar depois, na migração. Basta a linha de log aparecer antes disso. Registrar o resultado em `quickstart.md`. — `Ambiente: Homolog` aparece no log; depois a API para sem banco (esperado).

**Checkpoint**: quatro ambientes com `appsettings` próprio.

---

## Phase 6: User Story 4 - Operar o ambiente de homologação (Priority: P3)

**Goal**: logs, situação, reinício e rollback de homologação documentados, sem tocar em produção.

**Independent Test**: com o kubeconfig de homologação, `kubectl -n avabot-homolog get pods` funciona
e `kubectl -n avabot get pods` é negado.

- [X] T022 [P] [US4] Em `deploy/k8s/README.md`, nova seção "Homologação (`avabot-homolog`)":
  - arquitetura (mesmo túnel e ingress; host `homolog.avabot.net`; overlay `deploy/k8s/avabot-homolog`);
  - tabela de secrets do environment `homolog`;
  - **bootstrap do admin**:
    - criar o banco `avabot_homolog` e o usuário;
    - criar a rota do túnel e o CNAME proxied;
    - `kubectl apply -f deploy/k8s/bootstrap-homolog/`;
    - `NAMESPACE=avabot-homolog make-kubeconfig.sh` e conferir com `auth can-i`;
    - criar o environment `homolog` restrito ao `env/homolog`;
    - `gh secret set --env homolog -f` com a cópia do `.env.homolog.example`;
  - **deploy**: automático no push, ou `gh workflow run deploy-homolog.yml --ref env/homolog -f ref=<ref>`; rollback com `ref=<tag ou sha>` e `skip_tests=true`;
  - **operação**: `kubectl -n avabot-homolog logs/get/rollout restart`;
  - **cuidados**:
    - Telegram: use bots de teste, porque o último webhook registrado vence;
    - WhatsApp: desligado;
    - banco vazio: o primeiro acesso é pelo cadastro;
  - **recomendação**: mover os secrets `AVABOT_*` de produção do nível do repositório para o environment `production`.
- [X] T023 [P] [US4] Em `.claude/skills/avabot-deploy/SKILL.md`, acrescentar uma seção curta "Homologação":
  - pipeline `deploy-homolog.yml`, namespace `avabot-homolog`, URL `https://homolog.avabot.net`;
  - publica sozinha no push em `env/homolog`;
  - disparo manual, rollback e logs com `-n avabot-homolog`;
  - a skill continua exigindo confirmação para ações em produção.

**Checkpoint**: operação documentada para quem não acompanhou a feature.

---

## Phase 7: Polish & Cross-Cutting Concerns

- [X] T024 [P] Em `README.md`:
  - a seção de ambientes passa a listar quatro (Development, Docker, Homolog, Production), com endereço, appsettings e como publicar;
  - novas variáveis: `Telegram__WebhookBaseUrl` (backend) e `VITE_APP_ENV` (frontend);
  - link para `deploy/k8s/README.md#homologação-avabot-homolog`.
- [X] T025 [P] Em `CLAUDE.md`, seção "Deploy de produção", acrescentar uma linha: homologação em `https://homolog.avabot.net` (namespace `avabot-homolog`), publicada sozinha a cada push em `env/homolog` pela `deploy-homolog.yml`. Produção continua só manual.
- [X] T026 Emenda da constitution via `/speckit.constitution` (MINOR 2.1.0 → 2.2.0; research R11). Mudar somente:
  - seção VII:
    - ambiente Homolog (namespace `avabot-homolog`, `https://homolog.avabot.net`, `deploy-homolog.yml`, credencial própria do namespace);
    - "o deploy de **produção** é só manual";
    - homologação publica automaticamente **só** no push em `env/homolog`;
    - secrets de homologação `AVABOT_HOMOLOG_*` no environment `homolog`, nunca iguais aos de produção;
  - tabela de variáveis do backend: `ASPNETCORE_ENVIRONMENT` com `Homolog`, e a nova `Telegram__WebhookBaseUrl`;
  - tabela do frontend: `VITE_APP_ENV`;
  - skills de apoio: `dotnet-env` com quatro ambientes;
  - Sync Impact Report atualizado.
- [X] T027 Rodar e registrar em `quickstart.md` (seção "Resultado"):
  - `dotnet build backend/AvaBot.sln` (mesmos avisos da linha de base);
  - `dotnet test backend/AvaBot.Tests` (linha de base + 2);
  - `npx tsc -b --noEmit`, `npm run lint` (sem problemas novos) e `npm run build`, com e sem `VITE_APP_ENV=homolog`, em `frontend/`.
- [X] T028 Conferir que produção não mudou:
  - `git diff main -- deploy/k8s/avabot .github/workflows/deploy-prod.yml` vazio;
  - render de produção idêntico ao de T001;
  - o build do frontend sem `VITE_APP_ENV` gera um `index.html` com `index, follow` e nenhum `robots.txt`.
- [X] T029 Revisão de segurança dos arquivos novos:
  - nenhum valor real em `.env.homolog.example`, `deploy/k8s/avabot-homolog/`, `deploy/k8s/bootstrap-homolog/` e `appsettings.Homolog.json`;
  - os secrets entram no workflow só por `env:`;
  - `git status` não mostra `.env.homolog`.
- [ ] T030 **Preparação do admin (manual, com confirmação explícita do usuário)**, conforme `quickstart.md` seção 2:
  - banco `avabot_homolog`;
  - rota do túnel e DNS de `homolog.avabot.net`;
  - `kubectl apply -f deploy/k8s/bootstrap-homolog/` e o kubeconfig no environment `homolog`;
  - environment `homolog` restrito ao branch `env/homolog`;
  - secrets `AVABOT_HOMOLOG_*`.
  - O agente só executa o que o usuário autorizar, e registra no `quickstart.md` o que foi feito e o que ficou com o usuário. — **Pendente: ação do usuário/admin** (banco, Cloudflare, bootstrap, environment e secrets).
- [ ] T031 Validação de ponta a ponta, depois de T030 e do merge no `env/homolog`, seguindo `quickstart.md` seções 3 a 5:
  - publicação automática;
  - `https://homolog.avabot.net/api/health`;
  - faixa no painel e `noindex`;
  - produção inalterada;
  - isolamento de tokens e chaves MCP;
  - trava da connection string de produção;
  - roteiro da feature 023 (SC-005).
  - Registrar os resultados. — **Pendente**: depende do T030 e do merge no `env/homolog`.

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: sem dependências.
- **Foundational (Phase 2)**: depende de T001 (render de base). Bloqueia US1, US2 e US4.
- **US1 (Phase 3)**: depende da Phase 2.
- **US2 (Phase 4)**:
  - T017 edita o workflow criado em T013, então depende de US1;
  - T015, T016 e T018 são independentes de US1.
- **US3 (Phase 5)**: independente das outras (só backend).
- **US4 (Phase 6)**: depende da Phase 2 e do nome do workflow (T013).
- **Polish (Phase 7)**:
  - T026 a T029: depois das histórias;
  - T030: precisa só da Phase 2 e de T003 (os arquivos do bootstrap e o exemplo de secrets);
  - T031: depois de tudo, mais o merge no `env/homolog`.

### Within Each User Story

- US2: T015 (teste) → T016 (implementação).
- US1: T009, T010 e T012 em paralelo → T011 → T013 → T014.

### Parallel Opportunities

- T002 e T003.
- T004 e T005 (T006 e T007 também são arquivos distintos, mas T008 espera os quatro).
- Em US1: T009, T010 e T012.
- Em US2: T015 e T018 (T016 depois de T015).
- US3 inteira em paralelo com US1.
- T022, T023, T024 e T025.

---

## Parallel Example: User Story 1

```bash
Task: "T009 ARG VITE_APP_ENV em frontend/Dockerfile"
Task: "T010 EnvironmentBadge em frontend/src/components/EnvironmentBadge.tsx"
Task: "T012 plugin noindex/robots.txt em frontend/vite.config.ts"
```

## Parallel Example: User Story 2

```bash
Task: "T015 TelegramServiceTest (webhook configurável)"
Task: "T018 padrões do widget a partir de VITE_API_URL/VITE_WS_URL em frontend/src/widget/entry.tsx"
```

---

## Implementation Strategy

### MVP First (US1 + US2, ambos P1)

1. Phase 1 e Phase 2 (overlay e bootstrap).
2. US1 (pipeline e build de homologação) e US2 (segredos próprios, trava, webhook e widget). As
   duas são P1 e só podem ir ao ar **juntas**: publicar US1 sem a trava de US2 arrisca ligar
   homologação ao banco de produção.
3. **STOP and VALIDATE**: T030 (preparação do admin) → merge no `env/homolog` → quickstart seções
   3 e 4.

### Incremental Delivery

1. MVP (US1 + US2) → homologação no ar.
2. US3 → ambiente identificável no log e `appsettings` próprio. Também pode entrar junto com o MVP.
3. US4 → operação documentada.
4. Polish → constitution 2.2.0, README e validação de ponta a ponta (inclusive o roteiro da 023).

### Notes

- Nenhuma tarefa toca em `deploy/k8s/avabot/` ou em `deploy-prod.yml`.
- O agente não aplica nada no cluster, na Cloudflare nem nos secrets sem confirmação (T030).
- Commits `fix:`. O PR da feature vai para o `env/homolog`. O merge dispara a primeira publicação
  automática, então a preparação do admin (T030) deve estar pronta **antes** desse merge, senão a
  pipeline falha em "Validar secrets" (falha segura, nada é aplicado).
