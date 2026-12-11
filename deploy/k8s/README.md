# AvaBot no Kubernetes (DigitalOcean)

Cluster DOKS `do-nyc2-emagine-k8s`, namespace `avabot`. Tráfego: **Cloudflare** (TLS público,
proxy) → **Cloudflare Tunnel compartilhado** `emagine-k8s` (pods `cloudflared` no namespace
`cloudflared`, conexão de saída, sem IP público nem Load Balancer) → **ingress-nginx compartilhado**
(interno, Service ClusterIP, HTTP) → Services `avabot-api` (8080) e `avabot-web` (80). O
PostgreSQL é externo ao cluster e guarda também a base de conhecimento (tabela
`avabot_knowledge_chunks`, busca textual nativa; feature 021). Não há Elasticsearch.

**WhatsApp fora do ar**: não há provedor de WhatsApp na infraestrutura (ver [WhatsApp](#whatsapp)).
A API sobe normalmente; as telas de WhatsApp mostram erro de conexão. Chat web, widget, Telegram, Power BI e MCP funcionam.

O deploy antigo (SSH + `docker compose` no servidor Docker, mais o build do frontend no
`emagine-deploy`) foi substituído por esta pipeline, disparada à mão, que publica a API e o frontend no
cluster.

| Pasta | Conteúdo | Quem aplica |
|---|---|---|
| [`bootstrap/`](bootstrap/) | namespace `avabot` e a credencial restrita da pipeline (ServiceAccount `avabot-deployer`) | admin do cluster, uma vez |
| [`avabot/`](avabot/) | API, frontend, Ingress e ConfigMap via Kustomize | pipeline **Deploy Production** (`kubectl apply -k`) |

A entrada compartilhada (ingress-nginx e cloudflared) é infra do **cluster** e já existe; não é
mantida neste repositório.

Nenhum arquivo daqui contém credenciais. Os Secrets `avabot-api-secrets` e `ghcr-pull` são
criados pela pipeline a partir dos secrets do GitHub; o job `manifests` confere a cada execução que
nenhum Secret com dados foi versionado. O token do túnel (Secret `cloudflared-token`, namespace
`cloudflared`) é credencial do cluster e não vai para o GitHub do projeto.

## Arquitetura

```
cliente → Cloudflare (HTTPS, Always Use HTTPS, Redirect Rule do www)
        → túnel emagine-k8s → pods cloudflared
        → http://ingress-nginx-controller.ingress-nginx.svc.cluster.local:80
        → Ingress avabot (/api → avabot-api:8080, / → avabot-web:80)
        → Ingress avabot-stream (/api/ws WebSocket do chat, /api/mcp; sem buffer, timeout 1 h)
avabot-api → PostgreSQL externo (dados e base de conhecimento)
```

- Sem TLS no Ingress: o HTTPS termina na Cloudflare.
- `/api` chega à API **sem rewrite**: a API usa `PathBase=/api` (ConfigMap) e continua aceitando
  os caminhos sem prefixo nas chamadas internas.
- A API confia em `X-Forwarded-For`/`X-Forwarded-Proto` (o Service é ClusterIP: só o ingress fala
  com ela), então enxerga o IP real do cliente.
- CORS aberto (`*`) na API pelas anotações do Ingress, como no nginx antigo: o widget
  (`https://avabot.net/widget.js`) é embutido em sites de terceiros.
- Upload de arquivos até 100 MB (`proxy-body-size`).
- Health: API `GET /api/health` (inclui o banco); frontend `/healthz`.
- A Cloudflare corta requisições HTTP sem resposta por mais de ~100 s (erro 524).

## Secrets

| Nome no GitHub | Onde | Uso |
|---|---|---|
| `KUBECONFIG` | environment `production` | kubeconfig da ServiceAccount `avabot-deployer` (gerado no bootstrap) |
| `GHCR_PULL_USER` (variable) / `GHCR_PULL_TOKEN` | organização ou environment `production` | Secret `ghcr-pull` (PAT classic só com `read:packages`) |
| `AVABOT_CONNECTION_STRING` | repositório ou `production` | `ConnectionStrings__AvaBotContext` |
| `AVABOT_JWT_SECRET` (≥ 32 bytes) | repositório ou `production` | `Auth__JwtSecret` |
| `POWERBI_SECRET_ENCRYPTION_KEY` | repositório ou `production` | `PowerBI__SecretEncryptionKey` (a mesma de hoje, senão os segredos salvos ficam ilegíveis) |
| `AVABOT_MAILERSEND_API_TOKEN` (opcional) | environment `production` | `MailerSend__ApiToken`. Sem ele, os emails não saem e a API registra "envio desligado" ([docs/EMAILS.md](../../docs/EMAILS.md)) |
| `AVABOT_PAYMENT_API_KEY` (opcional) | environment `production` | `Asaas__ApiKey` (features 032 e 038). Sem ele, o pagamento fica desligado. Precisa começar com `$aact_prod_`; outra chave faz a pipeline falhar em "Validar secrets" |
| `AVABOT_PAYMENT_WEBHOOK_TOKEN` (opcional; obrigatório com a chave) | environment `production` | `Asaas__WebhookToken`: o mesmo token cadastrado no webhook do provedor de pagamento (`https://avabot.net/api/webhooks/payments`), conferido no header `asaas-access-token`. Chave sem token faz a pipeline falhar |

### Migração dos secrets de pagamento (feature 038)

Os secrets de pagamento foram renomeados e a rota do webhook mudou de `/api/webhooks/asaas` para
`/api/webhooks/payments` (a antiga deixou de existir). A pipeline **não** migra valores: se o nome
antigo existir e o novo não, "Validar secrets" falha com "Secret `<antigo>` foi renomeado para
`<novo>`. Crie o novo com o mesmo valor e apague o antigo."

| Antes | Depois |
|---|---|
| `AVABOT_ASAAS_API_KEY` | `AVABOT_PAYMENT_API_KEY` |
| `AVABOT_ASAAS_WEBHOOK_TOKEN` | `AVABOT_PAYMENT_WEBHOOK_TOKEN` |
| `AVABOT_HOMOLOG_ASAAS_API_KEY` | `AVABOT_HOMOLOG_PAYMENT_API_KEY` |
| `AVABOT_HOMOLOG_ASAAS_WEBHOOK_TOKEN` | `AVABOT_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` |

Para cada ambiente, **antes** de publicar a versão da feature 038:

1. Criar o secret novo com o **mesmo valor** do antigo, no mesmo environment (`production` ou
   `homolog`). O valor não é legível no GitHub: copie-o da origem (painel do provedor de
   pagamento ou cofre de senhas). Ex.: `gh secret set AVABOT_PAYMENT_API_KEY --env production`
   (o valor é pedido no terminal; não passe com `-b`, que fica no histórico do shell).
2. Apagar o antigo: `gh secret delete AVABOT_ASAAS_API_KEY --env production` (idem para o token
   e para os `AVABOT_HOMOLOG_ASAAS_*` em `--env homolog`). Se o antigo estava no nível do
   repositório, use o comando sem `--env`.
3. Publicar pela pipeline e, logo depois, **recadastrar o webhook** no painel do provedor de
   pagamento com a URL nova (`https://avabot.net/api/webhooks/payments` em produção,
   `https://homolog.avabot.net/api/webhooks/payments` no Sandbox), mantendo o mesmo token. Até o
   recadastro, os avisos para a URL antiga recebem 404; a conciliação em segundo plano cobre o
   intervalo. Depois do recadastro, confira no painel se a fila de avisos do webhook ficou
   pausada por causa das falhas e reative-a.

Os secrets `AVABOT_*` e `POWERBI_*` já existem no repositório (eram do deploy antigo) e
são reaproveitados. Cada um vira uma chave do Secret `avabot-api-secrets`.

## Bootstrap (admin, uma vez)

Requer `kubectl` na máquina do admin, com o kubeconfig **de admin** do cluster. Esse kubeconfig
nunca vai para o GitHub nem para o repositório.

1. **Pré-requisitos**:
   - liberar o cluster no firewall do PostgreSQL (Managed DB: *Trusted sources*);
   - conferir a folga de memória: a API pede 256Mi e o frontend 32Mi
     (`kubectl describe nodes | grep -A6 'Allocated resources'`). Sem folga, o pod fica
     `Pending`;
   - **anotar o IP do servidor atual** no registro A/AAAA de `avabot.net` (para a reversão);
   - conferir a infra compartilhada: `kubectl -n ingress-nginx get deploy` e
     `kubectl -n cloudflared get pods` (2/2 Running).
2. **Namespace e credencial da pipeline** (gere o kubeconfig num diretório temporário fora do
   repositório):

   ```bash
   kubectl apply -f deploy/k8s/bootstrap/namespace.yaml
   kubectl apply -f deploy/k8s/bootstrap/deployer-rbac.yaml
   umask 077
   deploy/k8s/bootstrap/make-kubeconfig.sh > "$TMP/avabot-deployer.kubeconfig"
   KUBECONFIG="$TMP/avabot-deployer.kubeconfig" kubectl auth can-i create deployments -n avabot    # yes
   KUBECONFIG="$TMP/avabot-deployer.kubeconfig" kubectl auth can-i get pods -n kube-system          # no
   gh secret set KUBECONFIG --env production < "$TMP/avabot-deployer.kubeconfig"
   rm -f "$TMP/avabot-deployer.kubeconfig"
   ```

   Cadastrar também `GHCR_PULL_USER`/`GHCR_PULL_TOKEN`, se ainda não existirem na organização.

## Deploy

Só à mão (merge na `main` não publica sozinho): Actions → **Deploy Production** → `ref` = `main`
(ou uma tag). A pipeline roda os testes unitários e o build do frontend, publica as imagens
`ghcr.io/emaginebr/avabot-api` e `avabot-web` com a tag `sha-<commit>`, cria os Secrets do
cluster, aplica `deploy/k8s/avabot` e espera o rollout da API e do frontend. As migrações do
banco são aplicadas pela própria API na subida.

Pela linha de comando (inclusive de um branch ainda não mergeado):

```bash
gh workflow run deploy-prod.yml --ref <branch> -f ref=<branch>
```

## Base de conhecimento (migração do Elasticsearch)

Desde a feature 021, os trechos dos arquivos ficam na tabela `avabot_knowledge_chunks` do
PostgreSQL. Na subida, a API reprocessa sozinha, a partir de `file_content`, os arquivos prontos que
ainda não têm trechos (`KnowledgeChunkBackfillService`, um arquivo por vez; o custo dos embeddings
na OpenAI é pequeno). Isso faz a migração do índice antigo sem acesso ao Elasticsearch e também
cobre arquivos enviados pelo servidor antigo até a troca (entram no próximo restart). Para desligar:
`KnowledgeBackfill__Enabled=false` no ConfigMap.

Conferir **antes da troca na Cloudflare**:

```bash
kubectl -n avabot logs deploy/avabot-api | grep '\[Backfill\]'
# esperado: "[Backfill] concluído: total=N, migrados=N, falhas=0, ..."
```

Arquivos com falha ficam com status **Erro** no painel (Arquivos) e podem ser reprocessados por lá.

**Limpeza do Elasticsearch que chegou a ser criado no cluster** (admin, uma vez; `kubectl apply -k`
não apaga o que saiu do Kustomize; o volume usa a StorageClass `retain`):

```bash
kubectl -n avabot delete statefulset avabot-elasticsearch --ignore-not-found
kubectl -n avabot delete service avabot-elasticsearch --ignore-not-found
PV=$(kubectl -n avabot get pvc data-avabot-elasticsearch-0 -o jsonpath='{.spec.volumeName}')
kubectl -n avabot delete pvc data-avabot-elasticsearch-0 --ignore-not-found
kubectl delete pv "$PV"   # depois apague o volume correspondente no painel da DigitalOcean
kubectl apply -f deploy/k8s/bootstrap/deployer-rbac.yaml   # Role sem statefulsets/pvc
```

O Elasticsearch do servidor antigo (porta 9200 publicada sem autenticação) é desligado junto com
o ambiente antigo.

## WhatsApp

O WhatsApp está desligado: o WPP Connect foi retirado da infraestrutura (cluster, `docker compose`,
pipeline e secrets) e não há outro provedor configurado. O código da integração continua na API,
à espera de um novo provedor; até lá as telas de WhatsApp mostram erro de conexão.

## Troca da origem na Cloudflare

1. **Validar por dentro** antes da troca, com um pod temporário (sem `--rm`, que perde linhas da
   saída):

   ```bash
   kubectl -n avabot run routecheck --restart=Never --image=curlimages/curl:8.17.0 --command -- sh -c \
     "curl -s -H Host:avabot.net http://ingress-nginx-controller.ingress-nginx.svc.cluster.local/api/health; echo; curl -s -o /dev/null -w '%{http_code}' -H Host:avabot.net http://ingress-nginx-controller.ingress-nginx.svc.cluster.local/"
   kubectl -n avabot wait --for=jsonpath='{.status.phase}'=Succeeded pod/routecheck --timeout=90s
   kubectl -n avabot logs routecheck
   kubectl -n avabot delete pod routecheck
   ```

2. **www**: hoje o redirect `www.avabot.net` → `avabot.net` é feito pelo nginx do servidor antigo,
   que deixa de receber tráfego na troca. Antes dela, criar na Cloudflare: Rules → Redirect Rules,
   Request URL `https://www.avabot.net/*` → `https://avabot.net/${1}`, 301, preservando a query
   string (o registro do `www` precisa estar proxied); e SSL/TLS → Edge Certificates → **Always
   Use HTTPS** ligado. O `www` não entra no túnel nem no Ingress.
3. **Troca** (alguns segundos fora do ar):
   - Cloudflare → DNS da zona: apagar o registro A/AAAA de `avabot.net` (IP anotado no bootstrap);
   - Zero Trust → Networks → Tunnels → `emagine-k8s` → **Add route → Published application**:
     hostname `avabot.net`, Service `HTTP` `ingress-nginx-controller.ingress-nginx.svc.cluster.local:80`;
   - conferir o CNAME `avabot.net` → `<id-do-túnel>.cfargotunnel.com` (proxied); se o painel não o
     criar, criar à mão.
4. **Confirmar que o tráfego chega ao cluster**: o log do ingress deve mostrar o IP público real
   dos clientes (`kubectl -n ingress-nginx logs deploy/ingress-nginx-controller --since=2m | grep avabot.net`).
   Resposta com `server: cloudflare` não prova nada: compare com uma rota que só existe no cluster
   (`/api/health`).
5. **Validação funcional**: login no painel, chat em `/chat/biia`, widget num site externo (CORS e
   WebSocket), busca na base de conhecimento (backfill concluído), Telegram (o webhook já é
   `https://avabot.net/api/telegram/...`, nada a mudar) e MCP (`https://avabot.net/api/mcp`).

**Reverter a troca**: remover a rota de `avabot.net` no túnel (e o CNAME, se ficar) e recriar o
registro A/AAAA (proxied) com o IP anotado. O efeito é quase imediato. O ambiente antigo continua
de pé até ser desligado.

## Desligar o ambiente antigo

Troca feita em 2026-11-26 (tráfego de `avabot.net` confirmado no ingress do cluster).

- [x] `emagine-deploy`: blocos de `avabot.net`/`www.avabot.net` fora do `nginx.conf`, `scripts/build-avabot.ps1` e `builds/avabot/` apagados (commit `3da03d5`).
- [x] Cluster: StatefulSet, Service, PVC e PV do Elasticsearch apagados; `bootstrap/deployer-rbac.yaml` reaplicado.
- [ ] DigitalOcean: apagar o volume órfão do PV do Elasticsearch (StorageClass retain), em Volumes.
- [ ] Servidor Docker: `docker rm -f avabot-api` e apagar `/opt/avabot`.
- [ ] `emagine-deploy`: tirar o Elasticsearch da infra compartilhada se nenhum outro projeto o usar (porta 9200 publicada sem autenticação).
- [ ] GitHub: remover os secrets do deploy antigo (`PROD_SSH_*`), se nenhum outro workflow usar.

## Operação

| Ação | Como |
|---|---|
| Deploy | Actions → Deploy Production (`ref`) |
| Rollback rápido | Deploy Production com a tag anterior e `skip_tests=true` (a imagem já existe, o build é pulado) |
| Rollback de emergência | `kubectl -n avabot rollout undo deployment/avabot-api` (e `avabot-web`) |
| Logs | `kubectl -n avabot logs deploy/avabot-api --tail=200 -f` |
| Backfill da base | `kubectl -n avabot logs deploy/avabot-api \| grep '\[Backfill\]'` |
| Status | `kubectl -n avabot get deploy,pods,ingress -o wide` |
| Túnel | `kubectl -n cloudflared logs deploy/cloudflared --tail=50` (erro 1033 na Cloudflare = túnel sem conector) |
| Rotacionar a credencial da pipeline | apagar o Secret `avabot-deployer-token`, reaplicar `bootstrap/deployer-rbac.yaml`, gerar outro kubeconfig e atualizar o secret `KUBECONFIG` |

## Homologação (`avabot-homolog`)

Ambiente de testes em **`https://homolog.avabot.net`** (feature 024). Fica no mesmo cluster, mas
isolado de produção em quatro pontos:

| | Produção | Homologação |
|---|---|---|
| Namespace | `avabot` | `avabot-homolog` |
| Manifestos | `deploy/k8s/avabot` | `deploy/k8s/avabot-homolog` (overlay sobre `../avabot`: só namespace, host e `ASPNETCORE_ENVIRONMENT=Homolog`) |
| Pipeline | `deploy-prod.yml`, só manual | `deploy-homolog.yml`, só manual (push em `env/homolog` não publica) |
| Credencial | SA `avabot-deployer` em `avabot` | SA `avabot-deployer` em `avabot-homolog` (sem acesso a `avabot`) |
| Segredos | `AVABOT_*` (repositório/`production`) | `AVABOT_HOMOLOG_*` no environment `homolog` |
| Banco | produção | `avabot_homolog` (próprio, começa vazio) |
| Imagens | API `sha-<c>`, web `sha-<c>` | API `sha-<c>` (a **mesma** de produção), web `sha-<c>-homolog` (URLs de homologação no build) |

Os demais pontos:

- O tráfego passa pelo mesmo túnel `emagine-k8s` e pelo mesmo ingress-nginx. Os Ingress de
  homologação respondem só ao host `homolog.avabot.net`.
- O painel mostra a faixa **"Homologação"**, e o site sai com `noindex` e
  `robots.txt Disallow: /` (`VITE_APP_ENV=homolog`).
- A API roda como `Homolog` (`backend/AvaBot.API/appsettings.Homolog.json`). O webhook do
  Telegram vai para `https://homolog.avabot.net/api/telegram` (`Telegram:WebhookBaseUrl`).

### Secrets do environment `homolog`

| Nome | Obrigatório | Uso |
|---|---|---|
| `KUBECONFIG` | sim | kubeconfig da SA `avabot-deployer` de `avabot-homolog` |
| `AVABOT_HOMOLOG_CONNECTION_STRING` | sim | `ConnectionStrings__AvaBotContext` do banco `avabot_homolog` |
| `AVABOT_HOMOLOG_JWT_SECRET` | sim | `Auth__JwtSecret` (≥ 32 bytes) |
| `AVABOT_HOMOLOG_POWERBI_SECRET_ENCRYPTION_KEY` | sim | `PowerBI__SecretEncryptionKey` |
| `AVABOT_HOMOLOG_MAILERSEND_API_TOKEN` | não | `MailerSend__ApiToken` de homologação (token próprio; igual ao de produção é recusado) |
| `AVABOT_HOMOLOG_PAYMENT_API_KEY` | não | `Asaas__ApiKey` do **Sandbox** (features 032 e 038). Igual à de produção ou com prefixo `$aact_prod_` é recusada. Sem ela, o pagamento fica desligado |
| `AVABOT_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` | só com a chave | `Asaas__WebhookToken` do webhook do Sandbox (`https://homolog.avabot.net/api/webhooks/payments`); igual ao de produção é recusado |
| `GHCR_PULL_USER` / `GHCR_PULL_TOKEN` | sim | reaproveitados (só leitura de pacotes) |

**Por que nomes próprios:** os secrets `AVABOT_*` de produção estão no nível do **repositório**.
Se homologação usasse os mesmos nomes e um faltasse no environment, o GitHub entregaria o valor de
produção sem avisar. Com nomes próprios isso não acontece. Além disso, o passo "Validar secrets"
**falha** se a connection string, o JWT, a chave de cifragem, o token da MailerSend ou a chave e o
token de pagamento de homologação forem iguais aos de produção, se a chave de pagamento for de
produção (`$aact_prod_`), se houver chave sem token ou se só existir o nome antigo
`AVABOT_HOMOLOG_ASAAS_*` (ver "Migração dos secrets de pagamento"). O pagamento de homologação roda no Sandbox: `ASPNETCORE_ENVIRONMENT=Homolog` não lê o
`appsettings.Production.json`, então vale o `Asaas:Environment=Sandbox` do `appsettings.json`. *Recomendado:* mover os `AVABOT_*` de produção para o environment `production`.

O modelo está em [`.env.homolog.example`](../../.env.homolog.example), na raiz do repositório.
Preencha uma cópia **fora do repositório** e rode `gh secret set --env homolog -f <cópia>`.

### Bootstrap (admin, uma vez)

1. **Banco**: criar o banco `avabot_homolog` e um usuário só dele no PostgreSQL. Pode ser o mesmo
   servidor gerenciado de produção, cujo firewall já libera o cluster. **Não** copie dados de
   produção. A API aplica as migrações na primeira subida.
2. **Cloudflare**:
   - no túnel `emagine-k8s` (Zero Trust → Networks → Tunnels → Public hostnames), adicionar
     `homolog.avabot.net` → `http://ingress-nginx-controller.ingress-nginx.svc.cluster.local:80`;
   - o DNS fica como CNAME proxied para o túnel. O HTTPS público é o da Cloudflare, como em
     produção.
3. **Namespace e credencial**:

   ```bash
   kubectl apply -f deploy/k8s/bootstrap-homolog/
   umask 077
   NAMESPACE=avabot-homolog deploy/k8s/bootstrap/make-kubeconfig.sh > "$TMP/avabot-homolog.kubeconfig"
   KUBECONFIG="$TMP/avabot-homolog.kubeconfig" kubectl auth can-i create deployments -n avabot-homolog   # yes
   KUBECONFIG="$TMP/avabot-homolog.kubeconfig" kubectl auth can-i get pods -n avabot                    # no
   gh secret set KUBECONFIG --env homolog < "$TMP/avabot-homolog.kubeconfig"
   rm -f "$TMP/avabot-homolog.kubeconfig"
   ```
4. **Environment `homolog` no GitHub**: Settings → Environments → `homolog`, com deployment
   branches restritos a `env/homolog` (e às refs usadas no disparo manual, se quiser). Cadastrar
   os segredos da tabela acima.
5. **Capacidade**: homologação pede mais 256Mi para a API e 32Mi para o frontend. Sem folga nos
   nós, os pods ficam `Pending`, e produção não é afetada.

### Deploy e rollback

- **Só sob demanda**: push e merge em `env/homolog` não publicam. Para publicar (inclusive um
  branch ainda não mergeado):
  `gh workflow run deploy-homolog.yml --ref env/homolog -f ref=<branch-ou-tag>`.
  A primeira vez só passa depois do bootstrap; antes disso, a pipeline falha em "Validar secrets",
  sem tocar no cluster.
- **Rollback**: o mesmo disparo com a ref anterior e `-f skip_tests=true`. Se as imagens já
  existem, o build é pulado.
- Homologação não cria tag nem release: o GitVersion só reage à `main`.

### Operação

| Ação | Como |
|---|---|
| Status | `kubectl -n avabot-homolog get deploy,pods,ingress -o wide` |
| Logs | `kubectl -n avabot-homolog logs deploy/avabot-api --tail=200` (a primeira linha mostra `Ambiente: Homolog`) |
| Reiniciar | `kubectl -n avabot-homolog rollout restart deployment/avabot-api` |
| Rollback de emergência | `kubectl -n avabot-homolog rollout undo deployment/avabot-api` (e `avabot-web`) |
| Saúde | `curl -fsS https://homolog.avabot.net/api/health` |

### Cuidados

- **Telegram**: o Telegram guarda **um** webhook por bot, e vale o último registrado. Configure
  em homologação só **bots de teste**. Se usar o bot de produção, ele passa a responder em
  homologação até alguém registrar o webhook de novo em produção.
- **WhatsApp**: desligado, como em produção.
- **Banco vazio**: o primeiro acesso é pelo cadastro aberto (`/register`); não existe conta de
  administrador criada por variável.
- **Dados**: logins, chaves MCP e convites de um ambiente não valem no outro (JWT e banco
  próprios).
