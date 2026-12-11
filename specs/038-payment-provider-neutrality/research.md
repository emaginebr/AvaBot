# Research: Pagamentos sem expor o provedor (feature 038)

Nenhum item ficou em aberto no Technical Context. As decisões abaixo resolvem as escolhas de
implementação das diferenças D1 a D7 da spec.

## R1. PDF do boleto servido pela API

**Decision**: rota nova `GET purchases/{purchaseId}/boleto` (membros do agente, `[Authorize]`). A API
relê a cobrança no provedor (`GET payments/{id}`), pega o `bankSlipUrl`, baixa o PDF com um
`HttpClient` nomeado e devolve `application/pdf` com `Content-Disposition: attachment;
filename="boleto-{purchaseId}.pdf"` e `Cache-Control: no-store`. O método novo fica no adaptador:
`IAsaasAppService.DownloadBankSlipAsync(string paymentId, CancellationToken)` → `byte[]?`.

- **Proteção contra SSRF**: o adaptador só baixa URL `https` cujo host termina em `asaas.com` (Sandbox
  e produção); outra URL é tratada como indisponível.
- **Limites**: até 5 MB, conteúdo começando com `%PDF`, timeout de `Asaas:TimeoutSeconds`.
- **Falha** (cobrança sem boleto, 404, timeout, URL fora da lista, não-PDF): `503` com
  "Boleto indisponível no momento. Tente de novo em instantes.". Compra que não é boleto ou sem
  cobrança: `400` "Esta compra não tem boleto.".
- O `BoletoDisplayInfo.bankSlipUrl` sai e entra `pdfAvailable` (bool). O frontend monta a URL a partir
  do `purchaseId`; a resposta não traz URL nenhuma.
- **Frontend**: o PDF é baixado com `fetch` (com o JWT), vira `Blob` e é salvo por um `<a download>`
  com `URL.createObjectURL` (revogado em seguida). Um link direto não serve porque a rota exige o
  header `Authorization`.

**Rationale**: elimina a única requisição do navegador ao domínio do provedor (SC-002) sem guardar o
PDF. Reler a cobrança garante que a URL é a atual.

**Alternatives considered**: guardar o PDF no banco ou num bucket (dado a mais para proteger, sem
ganho); redirecionar `302` para o provedor (continua expondo o domínio); link com token na query
(token em log de proxy).

## R2. Endereço do webhook

**Decision**: o controller vira `PaymentWebhookController` com `[Route("webhooks/payments")]`; a rota
antiga é removida (sem alias). Header de autenticação, comparação em tempo constante, limite de 256 KB,
idempotência e `200` sempre depois de autenticado não mudam. A URL pública fica
`https://{host}/api/webhooks/payments`.

**Rationale**: a spec decidiu sem transição; a conciliação (10 min, pendentes com mais de 5 min)
recupera o que se perder entre a publicação e o recadastro no painel.

**Alternatives considered**: manter as duas rotas por um período (prolonga a exposição e exige uma
segunda publicação para remover).

## R3. Nomes neutros no banco e no domínio

**Decision**: migração `NeutralPaymentGatewayNames` só com `RenameColumn` e `RenameIndex` (sem
copiar dados):

| Tabela | De | Para |
|---|---|---|
| `avabot_users` | `asaas_customer_id` | `gateway_customer_id` |
| `avabot_user_saved_cards` | `asaas_customer_id` | `gateway_customer_id` |
| `avabot_agent_purchases` | `asaas_payment_id` | `gateway_payment_id` |
| `avabot_agent_subscriptions` | `asaas_subscription_id` | `gateway_subscription_id` |
| `avabot_payment_events` | `asaas_event_id` | `gateway_event_id` |
| `avabot_payment_events` | `asaas_payment_id` | `gateway_payment_id` |

Índices: `ux_agent_purchases_asaas_payment` → `ux_agent_purchases_gateway_payment` (filtro
`gateway_payment_id IS NOT NULL`) e `ux_agent_subscriptions_asaas` → `ux_agent_subscriptions_gateway`
(filtro `gateway_subscription_id IS NOT NULL`). O filtro de um índice parcial guarda o nome da coluna;
o PostgreSQL atualiza a expressão no `RENAME COLUMN`, então só o nome do índice muda. O EF gera
`DropIndex`/`CreateIndex` quando o filtro muda no modelo: a migração é **editada à mão** para usar
`RenameIndex` e evitar recriar índices únicos.

As propriedades das entidades do Domain passam de `Asaas*Id` para `Gateway*Id`
(`GatewayCustomerId`, `GatewayPaymentId`, `GatewaySubscriptionId`, `GatewayEventId`), com os
repositórios, serviços e testes. Os DTOs do provedor (`AvaBot.DTO.Asaas`), `AsaasSettings`,
`IAsaasAppService` e `AsaasAppService` **não** mudam (padrão da skill `dotnet-asaas`, só servidor).

**Rationale**: o Domain não é a camada de integração; nomes neutros nele mantêm o banco e o código
coerentes. Renomear coluna preserva valores e índices únicos (SC-004).

**Alternatives considered**: renomear só as colunas e manter `Asaas*Id` nas entidades (mistura de
nomes); colunas novas com cópia (mais lento, janela de inconsistência).

## R4. Secrets padronizados

**Decision**:

| Antes | Depois | Vira |
|---|---|---|
| `AVABOT_ASAAS_API_KEY` | `AVABOT_PAYMENT_API_KEY` | `Asaas__ApiKey` |
| `AVABOT_ASAAS_WEBHOOK_TOKEN` | `AVABOT_PAYMENT_WEBHOOK_TOKEN` | `Asaas__WebhookToken` |
| `AVABOT_HOMOLOG_ASAAS_API_KEY` | `AVABOT_HOMOLOG_PAYMENT_API_KEY` | `Asaas__ApiKey` |
| `AVABOT_HOMOLOG_ASAAS_WEBHOOK_TOKEN` | `AVABOT_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` | `Asaas__WebhookToken` |

Nas duas pipelines, o passo "Validar secrets" passa a:

1. falhar se um secret com o nome antigo existir e o novo correspondente não (mensagem: "Secret
   AVABOT_ASAAS_API_KEY foi renomeado para AVABOT_PAYMENT_API_KEY. Crie o novo com o mesmo valor e
   apague o antigo.");
2. manter as validações atuais com os nomes novos (prefixo de produção, homologação diferente da
   produção, token obrigatório com a chave);
3. passar sem nenhum dos dois (pagamento desligado).

As variáveis do container (`Asaas__*`) não mudam. `POWERBI_SECRET_ENCRYPTION_KEY` não é renomeado
(spec, Assumptions).

**Rationale**: o item 1 evita publicar com o pagamento desligado por esquecimento depois da troca.
Os valores ficam no GitHub e só o dono pode recriá-los: a pipeline orienta, não migra.

**Alternatives considered**: aceitar os dois nomes (mantém o nome antigo vivo indefinidamente).

## R5. Verificação de neutralidade

**Decision**:

- **Backend** (`AvaBot.Tests`, `qa-developer`): teste `ProviderNeutralityTest` que
  - serializa `PaymentCheckoutInfo`, `AgentSubscriptionInfo`, `PurchaseInfo`/`AgentPurchaseInfo`,
    `SavedCardInfo`, `CardSummaryInfo` e `BillingProfileInfo` preenchidos pelos serviços com dados do
    Sandbox simulado (ids `pay_`, `cus_`, `sub_`, URL do boleto do provedor) e procura `asaas`
    (sem diferenciar maiúsculas), `pay_`, `cus_`, `sub_`, `evt_`;
  - percorre por reflexão os tipos públicos de `AvaBot.DTO` fora do namespace `AvaBot.DTO.Asaas` e
    `AvaBot.DTO.Settings` e falha se algum `JsonPropertyName` contiver `asaas` ou `bankSlip`;
  - confere que a rota `webhooks/asaas` não existe e que `webhooks/payments` existe;
  - confere as mensagens fixas de pagamento (constantes) sem o nome do provedor.
- **Frontend** (sem runner de testes; a stack não muda): script `frontend/scripts/check-provider-neutrality.mjs`
  que varre `src/` (e `dist/`, se existir) procurando `asaas` sem diferenciar maiúsculas, incluindo
  comentários, e sai com código 1 listando arquivo e linha. O `npm run lint` passa a rodar
  `eslint . && node scripts/check-provider-neutrality.mjs`. A pipeline já roda o build; o script roda
  também depois do build para checar o bundle.

**Rationale**: cobre FR-001, FR-004, FR-009 e SC-006 sem dependência nova; o `lint` já faz parte do
checklist do frontend na constitution.

**Alternatives considered**: adicionar Vitest só para isso (dependência nova); regra do ESLint
(`no-restricted-syntax` não vê comentários).

## R6. Textos do painel

**Decision**:

| Onde | Texto novo |
|---|---|
| `OrderSummary` | "Pagamentos processados por instituição de pagamento parceira, com certificação PCI-DSS. Os dados do cartão são enviados com segurança e não ficam guardados no AvaBot." |
| `CreditCardForm` (caixa "Salvar") | "Guardamos só uma referência segura do cartão, a bandeira e o final. O número e o código de segurança não ficam no AvaBot." |
| `PurchaseHistoryTable` | "Pagamentos processados por instituição de pagamento parceira. Os dados do cartão não ficam guardados no AvaBot." |

Comentários em `BoletoPanel.tsx`, `PaymentService.ts`, `types/payment.ts`, `OrderSummary.tsx` e onde
mais o script apontar passam a dizer "provedor de pagamentos". Emails e mensagens de erro já são
neutros (verificado: nenhum modelo de email cita o provedor).

## R7. O que não muda

Regras de cobrança, valores, prazos, cartão salvo, assinatura, conciliação, logs do servidor (podem
citar o provedor), `AsaasSettings` e variáveis `Asaas__*`, header `asaas-access-token` (definido pelo
provedor), documentos internos em `docs/` e `specs/` (atualizados só nos nomes de rota e secrets).
