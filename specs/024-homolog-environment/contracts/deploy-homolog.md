# Contrato: pipeline `Deploy Homolog` (`.github/workflows/deploy-homolog.yml`)

## Gatilhos

| Gatilho | Ref publicada | Testes |
|---|---|---|
| `push` em `env/homolog` | o commit do push | sempre |
| `workflow_dispatch` (`ref`, padrão `env/homolog`; `skip_tests`, padrão `false`) | `ref` | conforme `skip_tests` |

- `concurrency: deploy-homolog`, sem cancelar a execução em andamento.
- Não dispara `version-tag.yml` nem `create-release.yml`.

## Entradas

- O environment `homolog` do GitHub, com os secrets da tabela do `data-model.md`.
- `env`: `NAMESPACE=avabot-homolog`, `API_IMAGE=ghcr.io/emaginebr/avabot-api`,
  `WEB_IMAGE=ghcr.io/emaginebr/avabot-web`, `WEB_TAG_SUFFIX=-homolog`,
  `PUBLIC_URL=https://homolog.avabot.net`.

## Garantias (verificáveis)

1. **Só no namespace de homologação**: todo `kubectl` usa `-n avabot-homolog` ou
   `apply -k deploy/k8s/avabot-homolog`, com o kubeconfig da SA de homologação. Mesmo um erro de
   script não alcança `avabot`, porque a Role não permite.
2. **Falha cedo com segredo errado**: antes de qualquer `kubectl`, a pipeline falha se:
   - falta um obrigatório;
   - o JWT tem menos de 32 bytes;
   - a connection string, o JWT ou a chave de cifragem de homologação é igual à de produção
     (comparação feita só quando a de produção é visível; nenhum valor é impresso).
3. **Imagens**:
   - API em `sha-<commit>`, reaproveitada se já existir;
   - frontend em `sha-<commit>-homolog`, com
     `VITE_API_URL=https://homolog.avabot.net/api`, `VITE_WS_URL=wss://homolog.avabot.net/api`,
     `VITE_APP_ENV=homolog` e `NGINX_CONF=nginx.k8s.conf`;
   - o manifesto renderizado é conferido antes do apply.
4. **Sem queda**: o rollout espera a API e o frontend (`--timeout=10m`). Se falhar, a versão
   anterior continua atendendo, e o job mostra o diagnóstico só do namespace de homologação.
5. **Sem vazamento**: os secrets entram só por `env:`, os arquivos temporários usam `umask 077` em
   `$RUNNER_TEMP`, e nada de `set -x`.
6. **Resumo**: o job mostra URL, ref, commit, imagens e quem disparou.

## Saída observável

- `https://homolog.avabot.net/api/health` → 200 com a versão nova.
- `https://homolog.avabot.net/` → painel com a faixa "Homologação".
- `https://avabot.net` → inalterado.
