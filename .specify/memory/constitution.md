<!--
  SYNC IMPACT REPORT
  ==================
  Version change: 2.5.0 -> 2.6.0 (MINOR: responsável do frontend e modelo do /speckit.implement)
  Modified principles:
    - IV. Responsabilidades dos Agentes: o frontend (`frontend/`) passa do `frontend-react-developer`
      para o `react-developer` (tabela, estrutura de pastas, regras de colaboração e seção VI); nova
      regra explícita: backend sempre pelo `dotnet-developer`, frontend sempre pelo `react-developer`,
      com o orquestrador delegando em vez de editar o código
    - II. Regras Gerais: o `/speckit.implement` roda com o modelo `sonnet`
  Added sections: nenhuma
  Removed sections: nenhuma
  Templates requiring updates:
    - .specify/templates/plan-template.md ✅ no update needed
    - .specify/templates/spec-template.md ✅ no update needed
    - .specify/templates/tasks-template.md ✅ no update needed
    - .claude/commands/speckit.implement.md ✅ já tem `model: sonnet`
    - CLAUDE.md ✅ linha "Agentes" atualizada
    - docs/design/PLAN_PAGE_SPEC.md ⚠ pending (cita `frontend-react-developer`; documento histórico
      da feature 028, atualizar pelo analyst se for reaproveitado)
  Follow-up TODOs: nenhum
  Histórico: 2.5.0 (feature 029) trocou a chave MCP por usuário pelo token do agente; 2.4.0 (feature
  027) adicionou provedores de IA além da OpenAI; 2.3.3 deixou a pipeline de homologação só sob
  demanda; 2.3.2 retirou a conta de administrador inicial; 2.3.1 retirou o WPP Connect; 2.3.0
  (feature 025) adicionou a MailerSend.
-->

# AvaBot Constitution

O AvaBot é um webapp (backend + frontend): agentes de IA com base de conhecimento (PostgreSQL),
chat web/widget, Telegram, WhatsApp (sem provedor configurado no momento), consultas Power BI e
servidor MCP para gestão dos agentes.

## Core Principles

### I. Skills Obrigatórias

Para implementação de novas entidades e funcionalidades, as seguintes skills **DEVEM** ser utilizadas:

| Skill | Quando usar | Invocação |
|---|---|---|
| **dotnet-architecture** | Criar/modificar entidades, services, repositories, DTOs, migrations, DI no backend | `/dotnet-architecture` |
| **dotnet-auth** | Referência para mudanças na autenticação de usuários (JWT Bearer, cadastro, login, `me`, hash de senha) — adaptada ao padrão já existente no AvaBot (ver Backend › Autenticação) | `/dotnet-auth` |
| **react-architecture** | Criar Types, Service, store e hook no frontend (adaptado: estado em stores Zustand, ver Frontend) | `/react-architecture` |
| **k8s-deploy** | Configurar e operar o deploy no cluster Kubernetes | `/k8s-deploy` |
| **avabot-deploy** | Subir, fazer rollback, reiniciar ou ver logs do AvaBot em produção | `/avabot-deploy` |

**NÃO** reimplemente esses padrões manualmente — siga as skills.

### II. Regras Gerais

- **Docker** roda apenas dentro do WSL2 (skill `wsl-docker`) — **NÃO** existe `docker` no Windows;
  não tente executá-lo diretamente no PowerShell/Git Bash.
- **Secrets** (connection strings, tokens, chaves) **NUNCA** entram no Git, em logs ou no código
  cliente (frontend).
- **Versionamento** com GitVersion (`GitVersion.yml` + workflows `version-tag.yml` e
  `create-release.yml`, gerados pela skill `gitversion`).
- **Commits** usam o prefixo **`fix:`** (patch) por padrão. Outro prefixo — `feat:` (minor),
  `major:`/`breaking:`/`!` (major) — **somente** quando o usuário pedir explicitamente. Escopo
  opcional: `fix(api): ...`. Só commitar/push quando solicitado.
- **Documentação** em `docs/`, mantida pelo agente `analyst`, em pt-BR, com nomes em
  `UPPER_SNAKE_CASE` (padrão atual do repositório, ex.: `MCP_SETUP.md`, `POWERBI_INTEGRATION.md`).
- Cada agente só altera as pastas sob sua responsabilidade (seção **Responsabilidades dos Agentes**).
- O comando `/speckit.implement` roda com o modelo `sonnet` (frontmatter `model: sonnet` em
  `.claude/commands/speckit.implement.md`).

### III. Estrutura do Repositório

O projeto é dividido em componentes, **cada um na sua pasta**. Nenhum código de um componente pode
ficar fora da sua pasta, e a raiz contém só arquivos de repositório, documentação e infraestrutura.

```text
/
├── backend/              # API .NET: AvaBot.sln, AvaBot.API, AvaBot.Application, AvaBot.Domain,
│                         #   AvaBot.DTO, AvaBot.Infra, AvaBot.Infra.Interfaces, AvaBot.Console,
│                         #   AvaBot.Tests, AvaBot.Tests.API, Dockerfile (dotnet-developer)
├── frontend/             # aplicação web React (react-developer)
├── docs/                 # documentação (analyst)
├── specs/                # especificações do Spec Kit (analyst)
├── deploy/k8s/           # manifestos Kubernetes (devops-engineer)
└── .github/workflows/    # pipelines (devops-engineer)
```

- Os contratos entre componentes (DTOs ↔ types TypeScript) DEVEM usar os mesmos nomes de
  propriedades em camelCase no JSON.
- Cada componente tem build, testes e Dockerfile próprios dentro da sua pasta.
- Comandos .NET (`dotnet build/test/run/ef`) rodam de dentro de `backend/`; caminhos relativos
  das ferramentas (`calibration/schemas`, `../agent_input`) dependem disso.

### IV. Responsabilidades dos Agentes

Toda tarefa DEVE ser executada pelo agente responsável. Um agente que receber uma tarefa fora do seu
escopo DEVE declarar que ela está fora do escopo, indicar o agente responsável e parar.

| Agente | Responsabilidade | Pastas |
|---|---|---|
| `analyst` | Documentação, README, diagramas Mermaid; especificações e análise de requisitos | `docs/`, `specs/`, `README.md` |
| `ux-designer` | Direção visual, design tokens, mockups HTML/CSS, specs de componentes, ícones/banners — **nunca** código `.tsx` | `docs/design/` (propostas HTML atuais em `docs/*_PROPOSTA.html`) |
| `dotnet-developer` | API .NET: Clean Architecture, EF Core, migrations, validação, autenticação JWT, configuração (`IOptions`) | `backend/` |
| `react-developer` | Frontend React + TypeScript: types, services, stores, hooks, páginas, widget, implementação dos designs do `ux-designer` | `frontend/` |
| `qa-developer` | Testes unitários (`AvaBot.Tests`) e testes de API (`AvaBot.Tests.API`) — só testes | projetos de teste em `backend/` |
| `devops-engineer` | Infraestrutura: Dockerfiles, ambientes .NET (`dotnet-env`: `appsettings.{Ambiente}.json`, `docker-compose`, `.env`), deploy em produção no cluster Kubernetes (`k8s-deploy`, `avabot-deploy`), operação do cluster, DNS/Cloudflare | `deploy/`, `.github/workflows/`, `Dockerfile`s, `docker-compose*.yml`, `appsettings.*.json`, `.env.example`, `.env.prod.example`, `.env.homolog.example` |

#### Regras de colaboração

- **Fluxo de uma funcionalidade**: `analyst` (especificação) → `ux-designer` (design, se houver UI)
  → desenvolvedor(es) do componente → `qa-developer` (testes) → `devops-engineer` (deploy).
- Mudança que atravessa componentes (ex.: novo endpoint + tela) é dividida por agente; nenhum agente
  implementa a parte do outro.
- Ajustes de aplicação exigidos pelo deploy (endpoint `/health`, forwarded headers, variáveis de
  ambiente) são feitos pelo desenvolvedor do componente, a pedido do `devops-engineer`.
- O `ux-designer` entrega especificações; quem converte em código é o `react-developer`.
- Toda implementação de backend é feita pelo `dotnet-developer` e toda implementação de frontend pelo
  `react-developer`; o orquestrador delega a eles em vez de editar o código diretamente.

### V. Backend (`backend/`)

Responsável: `dotnet-developer` (testes: `qa-developer`).

#### Stack Tecnológica

| Tecnologia | Versão | Finalidade |
|---|---|---|
| .NET / ASP.NET Core | 9.0 | Runtime e framework principal (REST + WebSocket) |
| Entity Framework Core + Npgsql | 9.x | ORM e migrações |
| PostgreSQL | 17 | Banco relacional e base de conhecimento (`tsvector` + GIN, feature 021) |
| Swashbuckle | 7.x | Swagger / OpenAPI |
| FluentValidation | 11.x | Validação de DTOs |
| AutoMapper | 16.x | Mapeamento |
| OpenAI SDK | 2.10 | Chat e tool calling em endpoints compatíveis com OpenAI (OpenAI, Qwen) |
| Anthropic SDK (`Anthropic`) | 13.x | Chat e tool calling com Claude e endpoints compatíveis com Claude (feature 027) |
| Telegram.Bot | 22.x | Bot do Telegram |
| ModelContextProtocol.AspNetCore | 2.2.0 | Servidor MCP de gestão dos agentes |
| xUnit + Moq + FluentAssertions + Flurl.Http | — | Testes unitários e de API |

- **NÃO** introduzir ORMs alternativos (Dapper, etc.) — EF Core é o único ORM permitido.
- **NÃO** usar Elasticsearch: a busca na base de conhecimento é no PostgreSQL (feature 021).
- **NÃO** usar NAuth nem zTools (legados).
- Skills de apoio: `dotnet-env` (ambientes Development/Docker/Homolog/Production — arquivos de ambiente
  pelo `devops-engineer`, classes `IOptions` pelo `dotnet-developer`),
  `dotnet-fluent-validation` (validação),
  `dotnet-mailersend` (email transacional pela MailerSend, API REST v1 com `IHttpClientFactory`;
  sem zTools nem pacote de comunidade),
  `dotnet-test` / `dotnet-test-api` (testes, via `qa-developer`).

#### Convenções de Código (.NET)

| Elemento | Convenção | Exemplo |
|---|---|---|
| Namespaces | PascalCase, file-scoped | `namespace AvaBot.Domain.Services;` |
| Classes / Interfaces | PascalCase | `AgentService`, `IAgentRepository` |
| Métodos | PascalCase | `GetById()`, `MapToDto()` |
| Propriedades | PascalCase | `AgentId`, `CreatedAt` |
| Campos privados | _camelCase | `_repository`, `_context` |
| Constantes | UPPER_CASE | `BUCKET_NAME` |

- `[JsonPropertyName("camelCase")]` em todas as propriedades de DTOs.
- DTOs seguem `Info`, `InsertInfo`, `Result` e as chaves `sucesso`, `mensagem`, `erros`
  (detalhes na skill `dotnet-architecture`).

#### Banco de Dados (PostgreSQL)

| Elemento | Convenção | Exemplo |
|---|---|---|
| Tabelas | snake_case plural, prefixo `avabot_` | `avabot_agents`, `avabot_knowledge_chunks` |
| Colunas | snake_case | `agent_id`, `created_at` |
| Primary Keys | `{entidade}_id`, bigint identity | `agent_id bigint PK` |
| Constraint PK | `{tabela}_pkey` | `avabot_agents_pkey` |
| Foreign Keys | `fk_{pai}_{filho}` | `fk_agent_session` |
| Delete behavior | `ClientSetNull` | Nunca Cascade |
| Timestamps | `timestamp without time zone` | Sem timezone |
| Strings | `varchar` com MaxLength | `varchar(260)` |
| Booleans | `boolean` com default | `DEFAULT true` |
| Status/Enums | `integer` | `DEFAULT 1` |
| Dados semiestruturados | `jsonb` | schema do Power BI |

> DbContext, Fluent API e migrações (`dotnet ef`) são detalhados na skill `dotnet-architecture`.
> A API aplica as migrações na subida quando `Database:MigrateOnStartup` = `true`.

#### Autenticação e Segurança

O AvaBot tem autenticação JWT própria (feature 016), que é o padrão do projeto. Mudanças nela usam
a skill `dotnet-auth` como referência, **mantendo** as chaves de configuração e rotas abaixo.
**NÃO** criar outros esquemas de login de usuário e **NÃO** usar NAuth (legado).

| Aspecto | Padrão |
|---|---|
| Esquema | JWT Bearer (`JwtBearerDefaults.AuthenticationScheme`), HS256 — emitido por `JwtTokenIssuer` |
| Header | `Authorization: Bearer {token}` |
| Expiração | **30 dias** por padrão (`Auth:TokenExpirationMinutes` = `43200`), configurável por ambiente |
| Secret | `Auth:JwtSecret` com ≥ 32 bytes; a API não sobe sem ele |
| Claims | `sub` (userId), `email`, `name` |
| Senha | PBKDF2 com salt (`System.Security.Cryptography`) |
| Endpoints | `POST auth/register`, `POST auth/login`, `GET auth/me`; recuperação de senha: `POST auth/password/forgot` e `POST auth/password/reset` (anônimos; só trocam a senha e **não** emitem token de login — não são um esquema de login novo) |
| Usuário logado | `User.GetUserId()` (`ClaimsPrincipalExtensions`) — nunca do body/query |
| Proteção de rotas | `[Authorize]` na classe do controller, `[AllowAnonymous]` explícito nos públicos |
| MCP | esquema próprio por token do agente (`AgentMcpTokenAuthenticationHandler`, tabela `avabot_agent_mcp_tokens`, hash SHA-256) e policy dedicada; o token opera um único agente, age com as permissões de membro do dono e não executa ações exclusivas do dono. O próprio agente executa as funções do MCP no chat do painel, só para membros autenticados (o WebSocket das sessões do painel exige o JWT) e com plano que inclui MCP; ações irreversíveis exigem confirmação na conversa |
| Isolamento | todo dado de agente é dos **membros** do agente (`avabot_agent_members`); o dono (`owner_user_id`) é sempre membro e é o único que suspende/reativa o agente e remove membros; agente de que o usuário não é membro responde "não encontrado" |

- Agentes **não são excluídos**: não existe operação de exclusão na API, no painel nem no MCP; o
  máximo é suspender (`status` 0), que para o atendimento em todos os canais e mantém os dados.
- Convites de acesso a agentes (link `/convite/<token>`) guardam o token só como hash SHA-256 e
  cópia cifrada com `ISecretProtector`; **nunca** logar o token.
- **NUNCA** logar senha, hash, token ou chave de acesso, nem expor connection strings ou secrets em
  respostas da API.
- Credenciais de integrações (chave de API de qualquer provedor de IA, Power BI, Telegram, WhatsApp) nunca são devolvidas pela
  API nem pelo MCP — só "configurado"/"não configurado". Segredos novos guardados no banco DEVEM ser
  cifrados com o `ISecretProtector` (AES-GCM, `PowerBI:SecretEncryptionKey`), como já são a chave
  OpenAI e o segredo do Power BI.
- Login inválido devolve sempre a mesma mensagem genérica (não revelar se o email existe).
- Não existe conta de administrador criada por configuração: toda conta, inclusive a primeira de
  um banco vazio, vem do cadastro (`POST auth/register`). **NÃO** reintroduzir credenciais de
  usuário em variáveis de ambiente, appsettings ou secrets.
- Recuperação de senha: o pedido responde sempre a mesma mensagem, exista ou não a conta; o token
  (`avabot_pwd_`) fica no banco só como hash SHA-256, vai no fragmento `#` do link
  (`/redefinir-senha#<token>`), vale 1 hora e uma vez, e **nunca** é logado; no máximo 3 links por
  conta por hora.
- Controllers com dados sensíveis DEVEM ter `[Authorize]`.
- CORS `AllowAnyOrigin` apenas em Development.
- A API confia em forwarded headers (`X-Forwarded-For`/`X-Forwarded-Proto`) e expõe `/health`.

#### Variáveis de Ambiente

| Variável | Obrigatória | Descrição |
|---|---|---|
| `ConnectionStrings__AvaBotContext` | Sim | Connection string PostgreSQL do AvaBot |
| `ASPNETCORE_ENVIRONMENT` | Sim | Development, Docker, Homolog, Production |
| `Auth__JwtSecret` | Sim | Secret de assinatura do JWT (≥ 32 bytes; só em secrets, nunca no Git) |
| `Auth__TokenExpirationMinutes` | Não | Expiração do token em minutos (padrão `43200` = 30 dias) |
| `PowerBI__SecretEncryptionKey` | Sim | Chave de cifragem das credenciais de integrações |
| `Database__MigrateOnStartup` | Não | Aplica migrações na subida (padrão `true`) |
| `Telegram__WebhookBaseUrl` | Não | Base do webhook do Telegram (padrão `https://avabot.net/api/telegram`) |
| `AvaBotModels__ApiKey` | Sim (secreta) | Chave do provedor dos modelos da AvaBot (feature 027); vazia, os agentes no modo AvaBot respondem "Sistema não disponível" |
| `MailerSend__ApiToken` | Sim (secreta) | Token da MailerSend; vazio desliga o envio de email |
| `MailerSend__ApiUrl` | Não | Base da API (padrão `https://api.mailersend.com/v1/`) |
| `MailerSend__FromEmail` | Não | Remetente de domínio verificado (padrão `nao-responda@avabot.net`) |
| `MailerSend__FromName` | Não | Nome do remetente (padrão `AvaBot`) |
| `MailerSend__ReplyToEmail` | Não | Endereço de resposta (vazio: sem `reply_to`) |
| `MailerSend__TimeoutSeconds` | Não | Prazo de cada chamada (padrão `10`) |
| `App__PublicUrl` | Não | Base dos links dos emails (produção `https://avabot.net`, homologação `https://homolog.avabot.net`) |
| `Email__SubjectPrefix` | Não | Prefixo do assunto por ambiente (ex.: `[Homologação] `) |

#### Emails transacionais

- Os modelos ficam em `backend/AvaBot.Application/EmailTemplates/`, como recurso embutido: uma pasta
  por email com `subject.txt`, `body.html` e `body.txt`, mais a moldura `_layout.*`.
- Todo dado inserido no HTML DEVE ser codificado.
- Uma falha de envio **nunca** desfaz a ação principal (cadastro, convite, suspensão, troca de senha).
- **NUNCA** logar o token da MailerSend, links com token nem o corpo do email.

#### Tratamento de Erros

```csharp
try { /* lógica */ }
catch (Exception ex) { return StatusCode(500, ex.Message); }
```

#### Checklist do Backend

- [ ] Utilizou a skill `dotnet-architecture` para novas entidades
- [ ] Tabelas e colunas seguem snake_case (prefixo `avabot_`) no PostgreSQL
- [ ] Autenticação segue o padrão JWT do projeto (sem NAuth, sem esquema novo)
- [ ] Controllers com dados sensíveis possuem `[Authorize]`; dados filtrados pelo dono
- [ ] Nenhuma credencial de integração é devolvida pela API ou pelo MCP
- [ ] Testes criados/atualizados pelo `qa-developer`

### VI. Frontend (`frontend/`)

Responsável: `react-developer` (design: `ux-designer`).

#### Stack Tecnológica

| Tecnologia | Versão | Finalidade |
|---|---|---|
| React | 19.x | Framework UI |
| TypeScript | 6.x | Tipagem estática |
| React Router | 7.x | Roteamento SPA |
| Vite | 8.x | Build toolchain |
| Tailwind CSS | 4.x | Estilização utility-first (layout, grid e componentes) |
| Zustand | 5.x | Estado global (stores em `src/stores/`) |
| sonner | 2.x | Toasts / alertas |
| react-markdown | 10.x | Renderização das respostas do chat |
| react-dropzone | 15.x | Upload de documentos da base |
| Fetch API | Nativo | HTTP client |

- **Vite é o bundler obrigatório** — NÃO usar CRA, Webpack manual ou outros bundlers.
- **Tailwind CSS é obrigatório** — NÃO usar Bootstrap, React-Bootstrap, Material UI ou outros
  frameworks CSS de componentes.
- **Zustand é o padrão de estado global** — um store por domínio em `src/stores/use<Dominio>Store.ts`.
  **NÃO** adicionar Redux, MobX ou outro state management; Context API só para estado local de
  árvore de componentes.
- **UI só em pt-BR**, sem biblioteca de i18n (i18next não faz parte da stack). Adotar i18n exige
  emenda desta constitution.
- **NÃO** usar Axios — HTTP via Fetch API nos `Services/`.
- Skills de apoio: `react-modal`, `react-alert` (sonner), `frontend-design`.

#### Case Sensitivity de Diretórios (Inviolável)

| Diretório | Casing | Motivo |
|---|---|---|
| `Services/` | Uppercase S | Compatibilidade Docker/Linux |
| `stores/` | Lowercase s | Convenção Zustand do projeto |
| `hooks/` | Lowercase h | Convenção React |
| `types/` | Lowercase t | Convenção TypeScript |
| `components/`, `pages/`, `widget/` | Lowercase | Convenção do projeto |

**Todos os imports DEVEM corresponder exatamente ao casing no disco.**

#### Convenções de Código (TypeScript/React)

| Elemento | Convenção | Exemplo |
|---|---|---|
| Componentes | PascalCase | `LoginPage`, `AgentCard` |
| Interfaces | PascalCase | `AgentInfo` |
| Stores | `use<Dominio>Store` | `useAgentStore` |
| Variáveis / Funções | camelCase | `getHeaders`, `loadAgents` |
| Constantes | UPPER_CASE | `AUTH_STORAGE_KEY` |
| Tipos | `interface` (não `type`) | `interface AgentInfo {}` |
| Funções | Arrow functions | `const fn = () => {}` |
| Variáveis | `const` por padrão | `const agents = []` |

#### Autenticação e Segurança

- Header `Authorization: Bearer {token}` em toda chamada autenticada (JWT do backend).
- Token e usuário guardados no localStorage (`AuthService`); ao receber **401**, limpar a sessão e
  redirecionar para o login.
- **NUNCA** armazenar o token de autenticação em cookies — usar localStorage. Cookies só para dados
  de sessão do chat por agente (feature 008).
- **NUNCA** expor connection strings ou secrets no frontend.

#### Variáveis de Ambiente

| Variável | Obrigatória | Descrição |
|---|---|---|
| `VITE_API_URL` | Sim | URL base da API (vazio = mesma origem, atrás do mesmo Ingress) |
| `VITE_WS_URL` | Não | URL do WebSocket do chat |
| `VITE_SITE_BASENAME` | Não | Base path do React Router |
| `VITE_APP_ENV` | Não | `homolog` no build de homologação (faixa "Homologação" e `noindex`) |

**Prefixo obrigatório `VITE_`** — acessar via `import.meta.env.VITE_*`. **NÃO** usar `REACT_APP_`.

#### Checklist do Frontend

- [ ] Utilizou a skill `react-architecture` (adaptada a stores Zustand) para novas entidades
- [ ] Imports respeitam o casing exato dos diretórios
- [ ] Variáveis de ambiente usam prefixo `VITE_`
- [ ] Telas novas seguem a especificação do `ux-designer`
- [ ] `npm test` e `npm run lint` passam

### VII. Infraestrutura e Deploy

Responsável: `devops-engineer` (skills `k8s-deploy` e `avabot-deploy`).

- Produção roda no cluster Kubernetes compartilhado da emagine (`do-nyc2-emagine-k8s`), atrás do
  Cloudflare Tunnel `emagine-k8s` e do `ingress-nginx`. Namespace do projeto: `avabot`.
- Manifestos em `deploy/k8s/` (Kustomize), gerados a partir dos templates da skill `k8s-deploy`;
  pipeline em `.github/workflows/deploy-prod.yml` (imagens no GHCR + `kubectl apply -k`).
- **O deploy de produção é só manual** (`workflow_dispatch`): merge na `main` **não** publica. Disparar pelo
  Actions → Deploy Production ou `gh workflow run deploy-prod.yml`, sempre com confirmação do usuário.
- Imagens: `avabot-api` (backend) e `avabot-web` (frontend), tag `sha-<commit>`.
- Secrets exclusivos do projeto no GitHub com prefixo `AVABOT_` (ex.: `AVABOT_CONNECTION_STRING` →
  `ConnectionStrings__AvaBotContext`, `AVABOT_JWT_SECRET` → `Auth__JwtSecret`; também
  `POWERBI_SECRET_ENCRYPTION_KEY` → `PowerBI__SecretEncryptionKey`); a pipeline usa só o kubeconfig
  da ServiceAccount do projeto (`avabot-deployer`), **nunca** o kubeconfig de admin.
- Secrets opcionais de email: `AVABOT_MAILERSEND_API_TOKEN` (produção) e
  `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN` (homologação), ambos → `MailerSend__ApiToken`; sem eles o
  envio fica desligado e a pipeline passa.
- Sem TLS no Ingress (HTTPS termina na Cloudflare); a aplicação confia em forwarded headers.
- Sem Elasticsearch. O WPP Connect foi retirado da infraestrutura (cluster, docker compose, pipeline
  e secrets): o WhatsApp fica desligado até a escolha de um novo provedor, numa feature própria.
- **Homologação** (`https://homolog.avabot.net`, namespace `avabot-homolog`):
  - manifestos em `deploy/k8s/avabot-homolog` (overlay sobre `deploy/k8s/avabot`, que não é
    alterado por causa de homologação);
  - pipeline `.github/workflows/deploy-homolog.yml`, disparada **só sob demanda** (`workflow_dispatch`;
    push e merge em `env/homolog` **não** publicam) e que **nunca** toca no namespace `avabot`;
  - credencial própria: SA `avabot-deployer` do namespace `avabot-homolog`, sem acesso a `avabot`;
  - secrets `AVABOT_HOMOLOG_*` no environment `homolog` do GitHub, **nunca** iguais aos de produção
    (a pipeline recusa, inclusive `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN`); banco próprio, sem cópia de
    dados de produção;
  - imagem da API compartilhada com produção (`sha-<commit>`); frontend com tag
    `sha-<commit>-homolog` (URLs de homologação no build).
- Toda alteração no cluster ou nos secrets exige confirmação explícita do usuário.

## Governance

- Esta constitution prevalece sobre qualquer outra prática ou preferência individual.
- Emendas só via `/speckit.constitution` (ou `/generate-constitution`), com incremento de versão
  semântico: MAJOR (remoção/redefinição de princípio), MINOR (princípio ou seção nova), PATCH
  (clarificação/redação).
- Todo plano (`/speckit.plan`) e toda revisão de código DEVEM verificar conformidade com estes
  princípios; desvios precisam de justificativa explícita no plano (seção Complexity Tracking).
- Emendas que tornam código existente não conforme DEVEM registrar um TODO com o plano de migração.

**Version**: 2.6.0 | **Ratified**: 2026-04-02 | **Last Amended**: 2026-12-14
