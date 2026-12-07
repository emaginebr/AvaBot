# Quickstart: validar o ambiente Homolog

## 1. Local (Windows, sem cluster)

```powershell
cd backend; dotnet build AvaBot.sln; dotnet test AvaBot.Tests      # inclui o teste do webhook configurável
cd ../frontend; npx tsc -b --noEmit; npm run lint; npm run build
$env:VITE_APP_ENV='homolog'; npm run build                         # dist/index.html com noindex e dist/robots.txt
kubectl kustomize deploy/k8s/avabot-homolog                        # namespace avabot-homolog, host homolog.avabot.net
kubectl kustomize deploy/k8s/avabot                                # idêntico ao de antes da feature
```

Confira:
- O render do overlay só tem `namespace: avabot-homolog` e `host: homolog.avabot.net`, e o
  ConfigMap tem `ASPNETCORE_ENVIRONMENT: Homolog`.
- O render de produção é byte a byte igual ao do `main` (`diff`).
- O build normal (sem `VITE_APP_ENV`) não gera `robots.txt`, e o `index.html` continua com
  `index, follow`.

## 2. Preparação do admin (uma vez, com confirmação)

1. Criar o banco `avabot_homolog` e um usuário próprio. Anotar a connection string.
2. Na Cloudflare, adicionar ao túnel `emagine-k8s` a rota `homolog.avabot.net` → ingress-nginx.
3. Aplicar o bootstrap e cadastrar o kubeconfig no environment `homolog`:
   ```bash
   kubectl apply -f deploy/k8s/bootstrap-homolog/
   NAMESPACE=avabot-homolog deploy/k8s/bootstrap/make-kubeconfig.sh > "$TMP/h.kubeconfig"
   KUBECONFIG="$TMP/h.kubeconfig" kubectl auth can-i create deployments -n avabot-homolog   # yes
   KUBECONFIG="$TMP/h.kubeconfig" kubectl auth can-i get pods -n avabot                    # no
   gh secret set KUBECONFIG --env homolog < "$TMP/h.kubeconfig"; rm -f "$TMP/h.kubeconfig"
   ```
4. Criar o environment `homolog` (branch `env/homolog`) e cadastrar os segredos a partir de uma
   cópia preenchida do `.env.homolog.example`, **fora do repositório**:
   `gh secret set --env homolog -f "$TMP/homolog.env"`.

## 3. Publicação

1. Fazer merge de uma mudança no `env/homolog`. A pipeline **Deploy Homolog** roda sozinha.
2. Ao final:
   - `https://homolog.avabot.net/api/health` → saudável;
   - o painel mostra a faixa **Homologação**;
   - o log da API mostra `Ambiente: Homolog`.
3. Conferir que `https://avabot.net` não mudou (versão, idade dos pods em `avabot`).
4. Disparo manual:
   `gh workflow run deploy-homolog.yml --ref env/homolog -f ref=<branch-ou-tag>`.

## 4. Isolamento

- Criar uma conta e um agente em homologação. Eles não aparecem em produção.
- O token de login de produção, usado na API de homologação, recebe 401. O contrário também.
- Uma chave MCP de homologação, usada em produção, é recusada. O contrário também.
- Cadastrar no environment `homolog` a connection string de produção. A pipeline falha em
  "Validar secrets", antes de tocar no cluster. Depois, desfazer.

## 5. Roteiro da feature 023

Executar as seções 2 a 6 de `specs/023-agent-members-invites/quickstart.md` em
`https://homolog.avabot.net` (SC-005).

## Linha de base (antes da feature, 2026-12-06)

- `dotnet build backend/AvaBot.sln`: 0 erros, 12 avisos.
- `dotnet test backend/AvaBot.Tests`: 618 aprovados.
- `kubectl kustomize deploy/k8s/avabot`: render salvo (249 linhas) para comparar.

## Resultado (2026-12-06, nesta máquina)

- `dotnet build`: 0 erros, 12 avisos (os mesmos). `dotnet test`: 621 aprovados (618 + 3 do
  `TelegramServiceTest`).
- `ASPNETCORE_ENVIRONMENT=Homolog dotnet run`: loga `Ambiente: Homolog` e para na migração,
  porque não há banco local (esperado).
- Frontend:
  - `tsc -b` sem erros;
  - `npm run lint` sem problemas novos (os mesmos 5 arquivos antigos);
  - build normal: `index, follow`, sem `robots.txt`, widget com `avabot.net`;
  - build com `VITE_APP_ENV=homolog` e URLs de homologação: `noindex, nofollow`,
    `robots.txt Disallow: /`, faixa "Homologação" no bundle, widget com `homolog.avabot.net`.
- Manifestos:
  - overlay com 7 recursos, todos em `avabot-homolog`, host `homolog.avabot.net` e
    `ASPNETCORE_ENVIRONMENT: Homolog`;
  - render de produção idêntico ao da linha de base;
  - `git diff main -- deploy/k8s/avabot .github/workflows/deploy-prod.yml` vazio.
- Pipeline (`deploy-homolog.yml`, testada localmente com valores falsos):
  - YAML válido e todos os 17 scripts `run:` passam em `bash -n`;
  - nenhum `secrets.` em `run:`;
  - a troca de imagens com `sed` gera `avabot-api:sha-<c>` e `avabot-web:sha-<c>-homolog`;
  - a trava do overlay aprova homologação e recusa o render de produção;
  - "Validar secrets" aprova valores próprios, recusa a connection string igual à de produção,
    acusa os que faltam e o JWT curto, e aprova quando o de produção não está visível.
- **Pendente** (precisa do bootstrap do admin, T030): seções 2 a 5 deste roteiro.
