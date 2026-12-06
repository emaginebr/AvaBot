# Data Model: Ambiente de homologação (Homolog)

Esta feature não cria tabelas nem migrações. O banco de homologação é um banco **novo**, com o
mesmo schema de produção, criado pelas migrações que a API aplica ao subir. As "entidades" aqui
são de configuração.

## Ambientes de execução

| | Development | Docker | **Homolog** (novo) | Production |
|---|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | Development | Docker | **Homolog** | Production |
| appsettings | `.Development.json` | `.Docker.json` | **`.Homolog.json`** | `.Production.json` |
| Onde roda | máquina local | compose local | cluster, ns **`avabot-homolog`** | cluster, ns `avabot` |
| Endereço | localhost | localhost | **`https://homolog.avabot.net`** | `https://avabot.net` |
| Segredos | JSON local | `.env` | **GitHub env `homolog` (`AVABOT_HOMOLOG_*`)** | GitHub (`AVABOT_*`) |
| Banco | local | container | **`avabot_homolog`** (vazio no início) | produção |
| Publicação | — | — | **automática no push em `env/homolog`, ou manual** | só manual |
| Swagger / CORS aberto | sim | sim | não | não |
| Faixa "Homologação" | não | não | **sim** | não |
| Indexação | — | — | **`noindex` + `robots.txt Disallow: /`** | `index, follow` |

## Recursos do namespace `avabot-homolog`

Têm os mesmos nomes de produção, separados pelo namespace:

| Recurso | Origem | Diferença em relação a produção |
|---|---|---|
| Deployment/Service `avabot-api` | base `deploy/k8s/avabot` | imagem `avabot-api:sha-<commit>` (a mesma de produção para o mesmo commit) |
| Deployment/Service `avabot-web` | base | imagem `avabot-web:sha-<commit>-homolog` |
| ConfigMap `avabot-api-env` | base + patch | `ASPNETCORE_ENVIRONMENT=Homolog` |
| Ingress `avabot`, `avabot-stream` | base + patch | host `homolog.avabot.net` |
| Secret `avabot-api-secrets` | pipeline | valores `AVABOT_HOMOLOG_*` |
| Secret `ghcr-pull` | pipeline | o mesmo PAT de leitura |
| ServiceAccount/Role/RoleBinding `avabot-deployer` + token | `bootstrap-homolog/` (admin) | permissões só em `avabot-homolog` |

## Secrets do environment `homolog` (GitHub)

| Nome | Obrigatório | Vira (no Secret do cluster) | Regra |
|---|---|---|---|
| `KUBECONFIG` | sim | — | kubeconfig da SA `avabot-deployer` de `avabot-homolog` |
| `AVABOT_HOMOLOG_CONNECTION_STRING` | sim | `ConnectionStrings__AvaBotContext` | diferente da de produção |
| `AVABOT_HOMOLOG_JWT_SECRET` | sim | `Auth__JwtSecret` | ≥ 32 bytes, diferente do de produção |
| `AVABOT_HOMOLOG_POWERBI_SECRET_ENCRYPTION_KEY` | sim | `PowerBI__SecretEncryptionKey` | diferente da de produção |
| `AVABOT_HOMOLOG_USERNAME` / `_PASSWORD` | não | `Auth__Username` / `Auth__Password` | administrador inicial opcional |
| `GHCR_PULL_USER` / `GHCR_PULL_TOKEN` | sim | Secret `ghcr-pull` | reaproveitados (organização/repositório) |

## Publicação de homologação (estados)

```
push em env/homolog ou dispatch(ref)
  → test (unitários + build do frontend)   [pulado se skip_tests]
  → manifests (render do overlay, sem credenciais)
  → images (API sha-<c>; web sha-<c>-homolog; reaproveita se já existir)
  → deploy (valida secrets → Secrets → set image → apply -k → rollout)
        falha em qualquer passo → a versão anterior continua no ar (maxUnavailable: 0)
```
