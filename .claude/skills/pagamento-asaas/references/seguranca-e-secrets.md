# Segurança, provedor invisível e secrets

## Provedor invisível

Objetivo: quem usa ou inspeciona o sistema não consegue saber, pelo próprio sistema, qual provedor de
pagamentos está por trás. Assim, uma falha divulgada no provedor não transforma este sistema em alvo
óbvio.

### Onde o nome do provedor **pode** aparecer (só servidor)

- Camada de integração: `{Project}.DTO/Asaas`, `AsaasSettings`, `IAsaasAppService`, `AsaasAppService`
  (padrão da skill `dotnet-asaas`), e seus testes.
- Seção de configuração `Asaas` e as variáveis `Asaas__*` dentro do container.
- Logs internos do servidor (só ids e situações; nunca enviados ao cliente).
- Documentação interna de operação (fora do site e do repositório público, se ele for público).

### Onde **não pode** aparecer

| Superfície | Como fazer |
|---|---|
| Telas, textos legais exibidos, tooltips | "instituição de pagamento parceira" |
| Emails transacionais | sem nome do provedor; links só para páginas do próprio sistema |
| Mensagens de erro da API | mensagens fixas por código; nunca a original do provedor |
| Rotas públicas | `/api/webhooks/payments`, nunca `/webhooks/asaas` |
| Respostas da API | sem ids do provedor (`pay_`, `cus_`, `sub_`, `evt_`), sem URLs dele, sem campos `asaas*` |
| URL do boleto | proxy pela própria API (`GET orders/{id}/boleto.pdf`); nunca `bankSlipUrl` |
| Bundle do frontend | sem o nome em strings, tipos, nomes de arquivo ou comentários; sem SDK/JS do provedor; CSP sem domínio do provedor |
| Banco de dados | colunas `gateway_*`, não `asaas_*` |
| Notificações do provedor ao pagador | desligadas (`notificationDisabled: true` no cliente) |
| Nomes de secrets | neutros (tabela abaixo) |
| Cabeçalhos HTTP de resposta e páginas de erro | sem menção |

### Exposição residual (não dá para eliminar)

- O PIX copia e cola e o boleto identificam a **instituição recebedora** (beneficiário, banco emissor
  e, no PIX dinâmico, a URL do PSP). É do arranjo de pagamento; não tente adulterar.
- A fatura do cartão pode mostrar o intermediador. Se o provedor permitir configurar o nome exibido na
  fatura, use o nome do produto.
- O provedor chama o webhook com o header `asaas-access-token`: só quem já tem acesso ao tráfego vê.

Trate a neutralidade como **redução de superfície**, não como segredo absoluto: a segurança real vem
da conferência no provedor, do token do webhook, da idempotência e de não guardar dado de cartão.

### Textos legais

Termos de uso e política de privacidade citam "instituição de pagamento parceira, certificada
PCI-DSS, que processa os dados do cartão". Se a LGPD ou um contrato exigir a identificação do operador,
isso é decisão do jurídico do projeto: pergunte ao usuário em vez de supor.

## Dados sensíveis

### Guardado

| Dado | Onde | Observação |
|---|---|---|
| bandeira e final do cartão | pedido, assinatura, cartão salvo | únicos dados de cartão exibidos |
| token do cartão (com consentimento) | `app_user_saved_cards.token_encrypted` | AES-GCM; nunca devolvido nem logado |
| CPF/CNPJ | usuário, só dígitos | sempre mascarado na saída e no log |
| ids do provedor | colunas `gateway_*` | nunca devolvidos ao cliente |
| avisos | `app_payment_events` | só id, tipo, id da cobrança, resultado, datas |

### Nunca guardado

Número do cartão, CVV, validade, token em claro, CEP/número/telefone do titular (vão ao provedor e são
descartados), corpo dos avisos, chave de API, token do webhook. Nem em banco, arquivo, cache, fila,
exceção, log, resposta ou estado global do frontend.

### Como garantir

- Cartão vai do formulário à API por HTTPS, na mesma requisição; nenhum middleware loga corpo de
  requisição.
- DTOs do cartão e do provedor sobrescrevem `ToString()` (`"***"`), incluindo o `creditCardToken`.
- DTOs de saída **não têm** campo de token.
- O token decifrado vive só durante a cobrança (zere a referência depois).
- `[SensitivePayload]` nas rotas de cartão/CPF (erro de binding sem eco do valor).
- Logs só com ids, situação e valor; CPF mascarado.
- Teste de vazamento automatizado ([testes.md](testes.md)).
- Chave de cifragem de 32 bytes, fora do banco, rotacionável (cartões cifrados com a chave anterior
  passam a ser "indisponíveis" e o usuário salva de novo).

## Secrets padronizados

`<APP>` é o nome do projeto em `UPPER_SNAKE_CASE` (ex.: `LOJA`, `MEUAPP`). Os nomes são neutros
(`PAYMENT`, não o nome do provedor). Produção não tem sufixo de ambiente; os demais ambientes têm
(`HOMOLOG`, `STAGING`).

| Secret (GitHub Actions) | Environment | Vira (variável do container) | Obrigatório |
|---|---|---|---|
| `<APP>_PAYMENT_API_KEY` | `production` | `Asaas__ApiKey` | não: sem ele, pagamento desligado |
| `<APP>_PAYMENT_WEBHOOK_TOKEN` | `production` | `Asaas__WebhookToken` | sim, se houver a chave |
| `<APP>_SECRET_ENCRYPTION_KEY` | `production` | `Security__SecretEncryptionKey` | sim, se houver cartão salvo |
| `<APP>_HOMOLOG_PAYMENT_API_KEY` | `homolog` | `Asaas__ApiKey` | não |
| `<APP>_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` | `homolog` | `Asaas__WebhookToken` | sim, se houver a chave |
| `<APP>_HOMOLOG_SECRET_ENCRYPTION_KEY` | `homolog` | `Security__SecretEncryptionKey` | sim, se houver cartão salvo |

`Asaas__Environment` **não é secret**: fica no `appsettings.json` (`Sandbox`) e no
`appsettings.Production.json` (`Production`).

Se a chave de cifragem já existir no projeto para outras credenciais, reutilize-a (mesmo
`ISecretProtector`) em vez de criar uma segunda; documente que trocá-la torna ilegíveis os segredos e
cartões salvos.

### Geração

```bash
openssl rand -hex 32      # <APP>_PAYMENT_WEBHOOK_TOKEN (64 caracteres hex)
openssl rand -base64 32   # <APP>_SECRET_ENCRYPTION_KEY (32 bytes)
```

A chave de API é gerada no painel do provedor: `$aact_hmlg_...` no Sandbox, `$aact_prod_...` em
produção. Criar secrets e cadastrar o webhook exige a confirmação do responsável pela conta: peça ao
usuário, não faça sem autorização.

### Validação na pipeline

Os secrets são opcionais (sem eles a pipeline passa e o pagamento fica desligado), mas, se existirem,
precisam ser do ambiente certo. Use aspas simples no prefixo por causa do `$`:

```bash
# produção
if [[ -n "${APP_PAYMENT_API_KEY:-}" && "$APP_PAYMENT_API_KEY" != '$aact_prod_'* ]]; then
  echo "::error::<APP>_PAYMENT_API_KEY não é uma chave de produção."; exit 1
fi
if [[ -n "${APP_PAYMENT_API_KEY:-}" && -z "${APP_PAYMENT_WEBHOOK_TOKEN:-}" ]]; then
  echo "::error::<APP>_PAYMENT_WEBHOOK_TOKEN é obrigatório com a chave."; exit 1
fi

# homologação
if [[ -n "${APP_HOMOLOG_PAYMENT_API_KEY:-}" && "$APP_HOMOLOG_PAYMENT_API_KEY" == '$aact_prod_'* ]]; then
  echo "::error::<APP>_HOMOLOG_PAYMENT_API_KEY é uma chave de produção. Use a do Sandbox."; exit 1
fi
# e recuse valores iguais aos de produção (chave, token do webhook e chave de cifragem)
```

As mensagens de erro citam o **nome** do secret, nunca o valor. Não ecoe secrets no log (`set +x`).

### Entrega ao container

- Kubernetes (`k8s-deploy`): um `Secret` por ambiente, com as chaves `Asaas__ApiKey`,
  `Asaas__WebhookToken` e `Security__SecretEncryptionKey`, montado por `envFrom`. Crie com
  `kubectl create secret generic ... --dry-run=client -o yaml | kubectl apply -f -`, adicionando cada
  chave só se o secret existir.
- SSH + docker compose (`deploy-prod`): as mesmas variáveis no `.env` do servidor e no
  `.env.prod.example` (com valores vazios).
- Desenvolvimento: `dotnet user-secrets set 'Asaas:ApiKey' '$aact_hmlg_...'` (aspas simples no
  PowerShell). Sem chave, o pagamento fica desligado localmente.

### Cadastro do webhook (por ambiente)

| Ambiente | URL | Token |
|---|---|---|
| produção | `https://{dominio}/api/webhooks/payments` | `<APP>_PAYMENT_WEBHOOK_TOKEN` |
| homologação | `https://{dominio-homolog}/api/webhooks/payments` | `<APP>_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` |

API v3, eventos de cobrança (`PAYMENT_*`), fila ativa. Teste com um aviso sem o header: deve
responder `401`.
