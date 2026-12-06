# Research: Ambiente de homologação (Homolog)

Cada item segue o formato Decisão / Motivo / Alternativas.

## R1. Isolamento no cluster: namespace próprio `avabot-homolog`

- **Decisão**: homologação roda no namespace `avabot-homolog`, no mesmo cluster
  (`do-nyc2-emagine-k8s`). Os recursos têm os mesmos nomes de produção (`avabot-api`, `avabot-web`,
  `avabot`, `avabot-stream`, `avabot-api-env`, `avabot-api-secrets`, `ghcr-pull`), porque o
  namespace já os separa.
- **Motivo**:
  - o namespace é a fronteira natural de permissão (RBAC), de segredos e de rede de Service. É ele
    que garante o FR-003, o FR-009 e o FR-010;
  - com os mesmos nomes, os manifestos de produção podem ser reaproveitados sem renomear nada.
- **Alternativas**:
  - mesmo namespace com sufixo `-homolog` nos nomes: a credencial da pipeline de homologação
    poderia mexer em produção (viola o FR-010), e os Secrets ficariam lado a lado;
  - outro cluster: custo e operação dobrados, sem ganho para um ambiente de testes.

## R2. Manifestos: overlay Kustomize sobre `deploy/k8s/avabot`

- **Decisão**: nova pasta `deploy/k8s/avabot-homolog/` com um `kustomization.yaml` que usa
  `../avabot` como recurso e aplica:
  - `namespace: avabot-homolog`;
  - um label `app.kubernetes.io/environment: homolog` (sem entrar nos seletores);
  - patches JSON nos dois Ingress, trocando o host para `homolog.avabot.net`;
  - um patch no ConfigMap `avabot-api-env`, com `ASPNETCORE_ENVIRONMENT: Homolog`;
  - o bloco `images` próprio, no mesmo formato fixo de produção, para o fallback com `sed` da
    pipeline funcionar.
- **Motivo**:
  - não muda nenhum arquivo de `deploy/k8s/avabot/` (FR-017);
  - toda melhoria nos manifestos de produção chega a homologação automaticamente, sem cópia
    divergente;
  - a pipeline já trabalha com `deploy/k8s/$NAMESPACE`, então basta `NAMESPACE=avabot-homolog`.
- **Alternativas**:
  - reorganizar em `base/` + `overlays/production` + `overlays/homolog`: é o desenho "de livro",
    mas mexe no caminho que a pipeline de produção, a skill `avabot-deploy` e o README usam. Fica
    como evolução futura;
  - copiar os manifestos: duplicação que diverge com o tempo.
- **Detalhe**: o `namespace` do overlay sobrescreve o da base, e o Kustomize aceita uma pasta com
  `kustomization.yaml` em `resources`. Os patches dos Ingress usam `op: replace` em
  `/spec/rules/0/host`.

## R3. Bootstrap: namespace e credencial restrita de homologação

- **Decisão**:
  - nova pasta `deploy/k8s/bootstrap-homolog/` com `namespace.yaml` (`avabot-homolog`) e
    `deployer-rbac.yaml`. Este cria a ServiceAccount `avabot-deployer`, a Role, o RoleBinding e o
    token, com as mesmas regras de produção, todas só em `avabot-homolog`;
  - o `make-kubeconfig.sh` passa a aceitar `NAMESPACE`, com padrão `avabot` (sem mudança para
    produção), e o nome do contexto deriva dele;
  - o kubeconfig gerado vai para o secret `KUBECONFIG` do **environment `homolog`** do GitHub.
- **Motivo**:
  - a Role é por namespace: a credencial de homologação recebe "Forbidden" em `avabot` (FR-010,
    US4-AC1);
  - o bootstrap continua sendo tarefa do admin, feita uma vez, como em produção (constitution VII).
- **Alternativas**:
  - uma Role/RoleBinding em `avabot-homolog` ligada à ServiceAccount de produção: uma só credencial
    teria acesso aos dois ambientes, o que viola o FR-010;
  - um script que gera os YAMLs por namespace: complexidade desnecessária para dois arquivos
    pequenos.

## R4. Pipeline: `deploy-homolog.yml`, automática no `env/homolog` e manual

- **Decisão**: novo workflow `.github/workflows/deploy-homolog.yml`:
  - **gatilhos**:
    - `push` em `env/homolog` (FR-006);
    - `workflow_dispatch` com `ref` (padrão `env/homolog`) e `skip_tests` (FR-007);
  - **concorrência**: grupo `deploy-homolog`, com `cancel-in-progress: false`. Uma publicação nova
    espera a anterior terminar. O grupo é diferente de `deploy-production`, então as duas
    pipelines não se bloqueiam;
  - **jobs**: `test` → `manifests` → `images` → `deploy`, no mesmo desenho do `deploy-prod.yml`, com
    `NAMESPACE=avabot-homolog` e `environment: homolog`
    (`url: https://homolog.avabot.net`).
- **Motivo**:
  - o mesmo desenho já testado em produção, com cópia mínima;
  - o `deploy-prod.yml` não é tocado (FR-017);
  - o `version-tag.yml` só reage à `main`, então homologação não cria tag nem release (FR-015).
- **Alternativas**:
  - um workflow reutilizável (`workflow_call`) parametrizado por ambiente, chamado por dois
    workflows finos: menos duplicação, mas exige reescrever a pipeline de produção, que já
    funciona. Fica registrado como refatoração futura, se houver um terceiro ambiente;
  - um único workflow com o ambiente como input: o push automático em `env/homolog` ficaria
    misturado com o deploy manual de produção, e um erro de input poderia publicar em produção.

## R5. Segredos de homologação: nomes próprios e trava contra os de produção

- **Problema**: os secrets de produção (`AVABOT_CONNECTION_STRING`, `AVABOT_JWT_SECRET`,
  `POWERBI_SECRET_ENCRYPTION_KEY`...) estão no nível do **repositório**. No GitHub Actions, um job
  com `environment: homolog` que lê `secrets.AVABOT_CONNECTION_STRING` recebe o valor do
  repositório quando o environment não define o seu. Esquecer um secret de homologação ligaria
  homologação ao **banco de produção**, em silêncio.
- **Decisão**:
  - os segredos de homologação usam nomes próprios, no environment `homolog`:
    - `AVABOT_HOMOLOG_CONNECTION_STRING`;
    - `AVABOT_HOMOLOG_JWT_SECRET`;
    - `AVABOT_HOMOLOG_POWERBI_SECRET_ENCRYPTION_KEY`;
    - `AVABOT_HOMOLOG_USERNAME` e `AVABOT_HOMOLOG_PASSWORD` (opcionais);
    - `KUBECONFIG`.
    `GHCR_PULL_USER` e `GHCR_PULL_TOKEN` são reaproveitados (só leitura de pacotes);
  - o passo "Validar secrets" falha, sem imprimir valores, quando:
    - algum obrigatório falta;
    - o JWT tem menos de 32 bytes;
    - a connection string, o JWT ou a chave de cifragem de homologação é **igual** à de produção,
      quando a de produção é visível no nível do repositório (FR-004, FR-005).
- **Motivo**: nenhum nome de homologação existe no nível do repositório, então não há fallback
  silencioso, e a comparação pega o erro de colar o valor de produção.
- **Alternativas**:
  - mesmos nomes, confiando no environment: é o fallback perigoso descrito acima;
  - mover os secrets de produção para o environment `production`: correto, mas é mudança na
    configuração de produção e precisa de confirmação. Fica como recomendação no README.

## R6. Imagens: API compartilhada, frontend com tag própria

- **Decisão**:
  - **API**: a mesma imagem `ghcr.io/emaginebr/avabot-api:sha-<commit>` dos dois ambientes. A API
    não recebe nada no build, e o ambiente vem de variáveis em tempo de execução. Se a imagem do
    commit já existe, o build é pulado, nos dois sentidos;
  - **frontend**: `ghcr.io/emaginebr/avabot-web:sha-<commit>-homolog`, construída com
    `VITE_API_URL=https://homolog.avabot.net/api`, `VITE_WS_URL=wss://homolog.avabot.net/api` e
    `VITE_APP_ENV=homolog`.
- **Motivo**:
  - o frontend embute as URLs no build, então a imagem de homologação é outra;
  - com tag distinta, o "imagem já existe?" de produção (`sha-<commit>`) nunca reaproveita uma
    imagem de homologação, e vice-versa (FR-009, FR-012);
  - a API compartilhada garante que produção roda o mesmo binário que foi homologado.
- **Alternativas**:
  - um pacote `avabot-web-homolog` separado: exige configurar visibilidade e permissão de outro
    pacote no GHCR, sem ganho real sobre a tag;
  - configurar as URLs em tempo de execução (`config.js` gerado no start do nginx): resolve, mas
    muda o frontend e o widget mais do que o necessário.

## R7. Configuração .NET: `appsettings.Homolog.json` (padrão `dotnet-env`)

- **Decisão**:
  - novo `backend/AvaBot.API/appsettings.Homolog.json`, derivado do de produção, sem segredos, com
    `Telegram:WebhookBaseUrl = https://homolog.avabot.net/api/telegram` e o WPP Connect apontando
    para um endereço inválido;
  - o ConfigMap do overlay põe `ASPNETCORE_ENVIRONMENT=Homolog`;
  - Swagger e CORS aberto continuam só em Development/Docker: homologação se comporta como
    produção;
  - a API registra no log, na subida, `Ambiente: Homolog` (US3-AC1).
- **Motivo**: a skill `dotnet-env` usa um `appsettings.{Ambiente}.json` por ambiente, segredos fora
  do JSON e `ASPNETCORE_ENVIRONMENT` como chave (constitution III e V).
- **Alternativas**: reaproveitar `Production` com overrides só no ConfigMap. Funciona, mas o log e
  o comportamento não deixariam claro qual ambiente está rodando, e a spec pede um ambiente
  próprio (FR-001).

## R8. Endereços fixos de produção no código

- **Achados**:
  1. `TelegramService.WEBHOOK_BASE_URL = "https://avabot.net/api/telegram"` (constante). Um agente
     de homologação registraria o webhook do bot em **produção**.
  2. O widget (`frontend/src/widget/entry.tsx`) usa `https://avabot.net/api` como padrão de
     `apiUrl` e `wsUrl`. O widget servido por homologação chamaria a API de produção.
  3. O endereço do MCP no painel deriva de `VITE_API_URL`, e o link de convite usa
     `window.location.origin`. Os dois já ficam certos com o build de homologação.
- **Decisão**:
  1. Mover para a configuração `Telegram:WebhookBaseUrl`, com padrão `https://avabot.net/api/telegram`
     em `appsettings.json` (produção não muda) e valor de homologação no `appsettings.Homolog.json`.
     Teste unitário: o webhook registrado usa o valor configurado.
  2. O padrão do widget passa a ser `import.meta.env.VITE_API_URL` / `VITE_WS_URL`, com
     `https://avabot.net/api` como último recurso. Quem embute o widget e passa `apiUrl` continua
     mandando.
- **Motivo**: o FR-012 pede que links e integrações usem o endereço do ambiente.

## R9. Indicação visual e não indexação

- **Decisão**:
  - nova variável de build `VITE_APP_ENV`, com valor `homolog` em homologação e vazia ou ausente
    em produção;
  - um componente `EnvironmentBadge` mostra uma faixa fixa "Homologação: ambiente de testes, os
    dados não são de produção" no painel (`AdminLayout`) e nas telas de login/cadastro/convite
    (`AuthLayout`). Em produção, não renderiza nada (FR-013, SC-006);
  - um plugin no `vite.config.ts` (`transformIndexHtml`) troca o `<meta name="robots">` por
    `noindex, nofollow`, e o build gera um `robots.txt` com `Disallow: /`, os dois só quando
    `VITE_APP_ENV=homolog` (FR-014). Em produção, o `index.html` sai igual ao atual.
- **Motivo**: tudo no build da imagem de homologação, sem tocar no nginx nem no Ingress.
- **Alternativas**:
  - `X-Robots-Tag` por anotação `configuration-snippet` no Ingress: anotações de snippet costumam
    estar desligadas no ingress-nginx compartilhado (`allow-snippet-annotations=false`), por
    segurança;
  - um `nginx.homolog.conf`: outro arquivo de nginx para manter.

## R10. DNS, túnel e banco (preparação do admin)

- **Decisão**: a preparação inicial, feita uma vez pelo admin e documentada em
  `deploy/k8s/README.md`, tem estes passos:
  1. criar o banco `avabot_homolog` (e um usuário próprio) no PostgreSQL. Pode ser o mesmo servidor
     gerenciado de produção, cujo firewall já libera o cluster;
  2. na Cloudflare, adicionar ao túnel `emagine-k8s` a rota pública `homolog.avabot.net` →
     `http://ingress-nginx-controller.ingress-nginx.svc.cluster.local:80`, com o DNS em CNAME
     proxied;
  3. aplicar `deploy/k8s/bootstrap-homolog/`, gerar o kubeconfig com
     `NAMESPACE=avabot-homolog make-kubeconfig.sh` e cadastrá-lo no environment `homolog`;
  4. criar o environment `homolog` no GitHub, restrito ao branch `env/homolog` e a
     `workflow_dispatch`, e cadastrar os segredos `AVABOT_HOMOLOG_*`. O arquivo
     `.env.homolog.example` lista os nomes e serve de modelo para
     `gh secret set --env homolog -f <arquivo fora do repo>`.
- **Motivo**: são ações no cluster, na Cloudflare e no GitHub que exigem confirmação explícita do
  usuário (constitution VII). Não podem ficar dentro da pipeline.
- **Banco vazio**: a API aplica as migrações na subida (`Database:MigrateOnStartup`). Como não há
  agentes, o `UserBootstrapService` não exige conta de admin. A primeira conta vem do cadastro
  aberto, ou de `AVABOT_HOMOLOG_USERNAME`/`PASSWORD`, se definidos.

## R11. Constitution

- **Decisão**: emenda MINOR 2.1.0 → 2.2.0, via `/speckit.constitution`, na fase de Polish:
  - seção VII: ambiente Homolog (namespace `avabot-homolog`, `homolog.avabot.net`,
    `deploy-homolog.yml`, publicação automática **só** a partir do `env/homolog`, secrets
    `AVABOT_HOMOLOG_*` no environment `homolog`); "deploy só manual" passa a valer explicitamente
    para produção;
  - tabela de variáveis: `ASPNETCORE_ENVIRONMENT` ganha o valor `Homolog`, e entram
    `Telegram__WebhookBaseUrl` (backend) e `VITE_APP_ENV` (frontend);
  - `dotnet-env`: passa a listar quatro ambientes.
- **Motivo**: a constitution diz hoje "O deploy é só manual" e "Toda alteração no cluster exige
  confirmação explícita". A publicação automática de homologação precisa estar escrita lá. Ver
  Complexity Tracking no plano.
