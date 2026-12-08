# Research: Pagamento de planos e tokens (Asaas)

Decisões técnicas da feature 032. Base: skill `dotnet-asaas` (API REST v3), spec com as respostas Q1 = A
(cotação fixa), Q2 = A (sem débito) e Q3 = A (assinatura recorrente).

## R1. Integração com o Asaas

- **Decision**: seguir a skill `dotnet-asaas`, adaptada ao padrão do AvaBot:
  - `AsaasSettings` (`IOptions`) em `AvaBot.DTO/Settings`;
  - `IAsaasAppService` em `AvaBot.Infra.Interfaces/AppServices`, com a implementação
    `AsaasAppService` em `AvaBot.Infra/AppServices`;
  - `HttpClient` nomeado `"Asaas"` (`IHttpClientFactory`), header `access_token`, `User-Agent: AvaBot`
    e DTOs camelCase sem nulos;
  - erros mapeados para `AsaasException` (`ErrorCodes`, `IsTransient`, `IsMisconfigured`).
  - Métodos usados:
    - clientes: `FindCustomerByCpfCnpj`, `CreateCustomer`;
    - cobranças: `CreatePayment`, `GetPayment`, `DeletePayment`, `GetPixQrCode`, `GetBoleto`;
    - assinaturas: `CreateSubscription`, `UpdateSubscription`, `DeleteSubscription`,
      `ListSubscriptionPayments`, `UpdateSubscriptionCreditCard`.
  - Os três últimos não estão na skill: `PUT subscriptions/{id}`, `GET subscriptions/{id}/payments` e
    `PUT subscriptions/{id}/creditCard`, da documentação pública. Conferir os campos no Sandbox antes
    de produção.
- **Rationale**: a constitution exige seguir as skills. O `HttpClient` nativo evita dependência nova
  (stack fechada).
- **Alternatives considered**: SDK de comunidade do Asaas (dependência nova, fora da stack); checkout
  hospedado pelo Asaas com `billingType=UNDEFINED` (redireciona, proibido pela spec).

## R2. Pagamento desligado sem chave

- **Decision**: o pagamento é **opcional por ambiente**. Sem `Asaas:ApiKey`, a API sobe e:
  - as rotas de pagamento respondem `503` "Pagamento indisponível no momento.";
  - o upgrade e a compra de tokens ficam bloqueados, para não liberar nada de graça;
  - downgrade, cancelamento e leitura continuam.

  Com a chave presente, a validação da skill roda na subida: a chave tem de bater com o ambiente
  (`$aact_hmlg_` só com `Sandbox`, `$aact_prod_` só com `Production`), o `WebhookToken` é obrigatório e
  a URL tem de ser HTTPS.
- **Rationale**: o desenvolvimento local e os testes rodam sem conta no Asaas, e uma chave trocada derruba
  a subida em vez de cobrar no ambiente errado (FR-021).
- **Alternatives considered**: `ValidateOnStart` obrigatório (quebraria o desenvolvimento local e a
  pipeline sem os secrets).

## R3. Preço dos pacotes de tokens

- **Decision**: configuração `Payments`:
  - `TokenCostUsdPerMillion: 0.30` (US$ 6 por 20 milhões);
  - `TokenMarkup: 3`;
  - `UsdBrlRate: 5.50`;
  - `MinimumChargeBrl: 5.00`.

  `preço (R$) = round(tokens / 1.000.000 × 0,30 × 3 × UsdBrlRate, 2, AwayFromZero)`, sempre em `decimal`.
  Com 5,50, os pacotes custam R$ 4,95, R$ 24,75 e R$ 49,50. Um pacote abaixo do mínimo sai com
  `available = false` e o motivo, e a compra dele é recusada (`400`). O valor cobrado é gravado na compra.
- **Rationale**: Q1 = A. O cálculo fica explícito na configuração e é testável.
- **Alternatives considered**: guardar o preço final em reais (perde o vínculo com o custo); cotação
  online (descartada na Q1).

## R4. Cartão sem redirecionamento e sem dados sensíveis

- **Decision**:
  - **Envio**: o formulário do painel envia o cartão (número, nome, mês, ano, CCV) e o titular (nome,
    email, CPF/CNPJ, CEP, número do endereço, telefone) à API do AvaBot, por HTTPS e na mesma requisição
    do pagamento. A API repassa ao Asaas (`creditCard` + `creditCardHolderInfo` + `remoteIp`) e descarta
    tudo.
  - **O que o AvaBot guarda do cartão**: só a bandeira e os 4 últimos dígitos devolvidos pelo Asaas.
    **Não** guarda o `creditCardToken`: nas assinaturas, o próprio Asaas guarda o cartão para as
    renovações, e nos pacotes de tokens não há cartão salvo.
  - **Logs, banco e respostas**:
    - `CreditCardInfo` sobrescreve `ToString()` com `"***"`;
    - os validadores não usam `{PropertyValue}`;
    - não existe middleware que logue o corpo das requisições (verificado), e nenhum será criado;
    - erros do Asaas viram mensagens fixas por código, e a mensagem original não é repassada;
    - os logs registram só ids (`pay_`, `sub_`, `cus_`, `evt_`), situação e valor, com CPF/CNPJ
      mascarado.
  - **Frontend**: os campos do cartão ficam no estado local do componente, nunca no Zustand, no
    localStorage ou em cookie. Eles são limpos depois do envio, e o service não loga o corpo.
  - **IP do comprador**: `remoteIp` vem de `HttpContext.Connection.RemoteIpAddress`, já tratado pelos
    forwarded headers da API.
- **Rationale**: FR-003 e FR-008 a FR-012. Também reduz o escopo PCI: o dado passa pela API sem ser
  persistido.
- **Alternatives considered**:
  - tokenizar no navegador direto no Asaas (a API do Asaas exige a chave secreta, que não pode ir ao
    frontend);
  - checkout hospedado (redireciona).

## R5. Débito

- **Decision**: fora do escopo (Q2 = A). O enum de forma de pagamento não ganha débito agora.
- **Rationale**: no Asaas, o débito só funciona na fatura hospedada, o que contraria a regra de não
  redirecionar.

## R6. Assinatura recorrente

- **Decision**:
  - **Uma assinatura por agente**: uma ativa por agente, no Asaas, com `externalReference =
    "agent-subscription:{id}"`, `cycle` `MONTHLY` ou `YEARLY`, valor `MonthlyPrice` ou
    `AnnualTotalPrice`, e `billingType` `PIX`, `BOLETO` ou `CREDIT_CARD`.
  - **Primeira cobrança**:
    - o vencimento é hoje no PIX e no cartão, e hoje + 3 dias no boleto;
    - depois de criar a assinatura, a API lê a primeira cobrança (`GET subscriptions/{id}/payments`) e
      grava uma compra "Aguardando pagamento" com o `asaas_payment_id`;
    - no cartão, se a cobrança já vier `CONFIRMED`, o plano é aplicado na mesma requisição;
    - cartão recusado: o Asaas responde `400`, a assinatura não é criada, e a compra fica "Recusada".
  - **Ativação**: o plano é trocado pela mesma rotina da feature 031 (agente, cota e histórico, numa
    transação), chamada só na confirmação.
  - **Upgrade ou troca de mensal para anual**: cria uma assinatura nova em "Pendente". Na confirmação, a
    nova fica "Ativa", o plano muda, e a antiga é apagada no Asaas e marcada "Substituída". Sem
    pagamento, a antiga segue intacta. Não há valor proporcional.
  - **Downgrade para outro plano pago ou troca de anual para mensal**: grava o plano e o ciclo agendados
    na assinatura e atualiza o valor no Asaas (`PUT subscriptions/{id}` com `updatePendingPayments=false`).
    A troca é aplicada na próxima renovação paga.
  - **Cancelamento ou troca para o Gratuito**: apaga a assinatura no Asaas, que remove as cobranças
    pendentes, e marca `canceled_at` e `ends_at = plan_renews_at`. A rotina diária passa o agente para o
    Gratuito em `ends_at`.
  - **Renovação**: um aviso confirmado de uma cobrança da assinatura que não é a primeira:
    - estende `plan_started_at` e `plan_renews_at` por um ciclo;
    - aplica a troca agendada, se houver;
    - ajusta a cota do mês;
    - grava uma compra do tipo `Renewal`;
    - envia o email.
  - **Atraso**:
    - aviso `PAYMENT_OVERDUE`: assinatura "Em atraso" e email;
    - rotina diária: com 3 dias de atraso, segundo email; com 7 dias, o agente vai para o Gratuito
      (configurações guardadas, como no downgrade), a assinatura é apagada no Asaas e o dono recebe um
      email.
  - **PIX e boleto das renovações**: o Asaas gera a cobrança antes do vencimento. O AvaBot grava a compra
    "Aguardando pagamento" quando recebe o aviso `PAYMENT_CREATED` ou na conciliação, e manda um email
    com link para a página de plano do painel, onde o QR Code e a linha digitável aparecem.
  - **Avisos do Asaas ao pagador**: o cliente é criado com `notificationDisabled: true`, porque quem avisa
    é o AvaBot.
- **Rationale**: Q3 = A. Aplicar o plano só na confirmação cumpre FR-002 e SC-007.
- **Alternatives considered**:
  - cobranças avulsas por período, com renovação manual (descartada na Q3);
  - valor proporcional no upgrade (complexidade sem pedido do usuário).

## R7. Avisos do Asaas (webhook) e conciliação

- **Decision**:
  - **Rota**: `POST /webhooks/asaas` anônima. O header `asaas-access-token` é comparado em tempo
    constante.
  - **Idempotência**: tabela `avabot_payment_events`, com índice único em `asaas_event_id`. Um evento
    repetido responde `200` e não faz nada.
  - **Liberação**: antes de liberar qualquer coisa, a API confere com `GET payments/{id}` a situação e o
    valor. Um valor diferente marca a compra "Em revisão" e não libera.
  - **Resposta**: sempre `2xx` para erro de negócio. O corpo não é logado.
  - **Eventos tratados**:

    | Evento | Ação |
    |---|---|
    | `PAYMENT_CREATED` | cobrança de renovação: grava a compra "Aguardando pagamento" e manda o email |
    | `PAYMENT_CONFIRMED` / `PAYMENT_RECEIVED` | libera: credita os tokens, aplica o plano ou renova |
    | `PAYMENT_OVERDUE` | PIX ou boleto avulso: "Expirada". Renovação: assinatura "Em atraso" |
    | `PAYMENT_DELETED` | "Cancelada" |
    | `PAYMENT_REFUNDED` / `PAYMENT_CHARGEBACK_REQUESTED` | "Estornada" e reversão |
    | `PAYMENT_CREDIT_CARD_CAPTURE_REFUSED` / `PAYMENT_REPROVED_BY_RISK_ANALYSIS` | "Recusada" |

  - **Reversão de tokens estornados**: debita do saldo avulso o menor valor entre os tokens do pacote e o
    saldo atual, com `DebitExtraAsync` (já existe).
  - **Reversão de plano estornado**: a assinatura é cancelada e o agente vai para o Gratuito em
    `plan_renews_at`. A alternativa de voltar ao plano anterior exigiria um histórico de assinaturas.
  - **Conciliação**: um `BackgroundService` (`PaymentReconciliationService`) roda a cada 10 minutos.
    - Consulta as compras "Aguardando pagamento" com mais de 5 minutos e aplica a mesma rotina dos
      avisos.
    - Uma vez por dia (madrugada UTC), trata os atrasos, os fins de assinatura cancelada e os agentes
      antigos sem assinatura (R9).
- **Rationale**: FR-013, FR-014, SC-002 e SC-006, e as regras da skill (idempotência, conferência,
  sempre 2xx).

## R8. Situação na tela

- **Decision**:
  - **Atualização automática**: enquanto a tela de pagamento está aberta, o frontend consulta
    `GET /purchases/{id}/payment` a cada 3 segundos, por até 30 minutos.
  - **Fonte da situação**: a resposta vem do banco, atualizado pelo aviso ou pela conciliação. Com uma
    compra pendente há mais de 1 minuto, a rota consulta o Asaas, com limite de uma consulta a cada 30
    segundos por compra.
  - **PIX e boleto**: o QR Code e a linha digitável não são guardados; são lidos do Asaas quando a tela
    abre.
- **Rationale**: SC-005 (até 10 s) sem WebSocket novo.
- **Alternatives considered**: avisar pelo WebSocket do painel (mais código, e só os chats usam hoje).

## R9. Agentes já em plano pago sem assinatura

- **Decision**: a rotina diária procura agentes em plano pago sem assinatura ativa.
  - 7 dias antes de `plan_renews_at`, manda o email "Assine para manter o plano".
  - Em `plan_renews_at`, passa o agente para o Gratuito, com as configurações guardadas.
  - Os agentes criados num plano pago (feature 028) caem na mesma regra.
- **Rationale**: assumption da spec. Ninguém perde o plano antes do período já concedido.

## R10. Criação de agente

- **Decision**: a criação aceita só o Gratuito. Um plano pago no pedido vira Gratuito, e a resposta
  indica `requiresPayment`, para o painel abrir a assinatura do plano escolhido.
  - O validador continua aceitando a chave, para não quebrar a API.
  - O MCP (feature 029) não tem função de plano nem de compra, e continua sem.
- **Rationale**: FR-002 (nada pago sem pagamento).

## R11. Dados do pagador

- **Decision**:
  - **Usuário**: `avabot_users` ganha `cpf_cnpj` (só dígitos) e `asaas_customer_id`.
  - **CPF ou CNPJ**: pedido no primeiro pagamento, validado pelo dígito verificador e devolvido
    mascarado (`***.456.789-**`).
  - **Cliente no Asaas**: o `asaas_customer_id` é reaproveitado; sem ele, a API busca o cliente por CPF
    e, se não achar, cria.
  - **Titular do cartão**: CEP, número do endereço e telefone vão em cada pagamento com cartão e **não**
    são guardados.
- **Rationale**: o Asaas exige o CPF ou CNPJ do pagador. O mínimo é guardado.

## R12. Emails

- **Decision**:
  - **Emails da feature 031**: `plan-changed` e `tokens-purchased` ganham o campo `paymentNote`:
    - "Pagamento confirmado por {forma} em {data}." numa compra paga;
    - o texto atual de "Nenhuma cobrança foi feita" quando não houve cobrança (downgrade, cancelamento).
  - **Modelos novos**:
    - `payment-pending`: cobrança de renovação gerada (PIX ou boleto), com link para `/admin/plan`;
    - `payment-overdue`: renovação em atraso, enviada no vencimento e 3 dias depois;
    - `plan-expired`: agente voltou ao Gratuito, por falta de pagamento ou por fim da assinatura
      cancelada;
    - `subscription-required`: aviso aos agentes antigos sem assinatura (R9).
  - Todos saem pela fila da feature 025 e nunca desfazem a ação.
- **Rationale**: FR-016 e a regra de emails da constitution.

## R13. Configuração e deploy

- **Decision**:
  - **`appsettings.json`**: seção `Asaas` (padrão `Sandbox`, sem segredos) e seção `Payments` (R3).
    Responsável: `devops-engineer`.
  - **`appsettings.Production.json`**: `Asaas:Environment = Production`.
  - **Secrets**: `AVABOT_ASAAS_API_KEY` e `AVABOT_ASAAS_WEBHOOK_TOKEN` para produção;
    `AVABOT_HOMOLOG_ASAAS_API_KEY` e `AVABOT_HOMOLOG_ASAAS_WEBHOOK_TOKEN` para homologação, com chave
    do Sandbox. Eles viram `Asaas__ApiKey` e `Asaas__WebhookToken`.
  - **Pipelines**: os secrets são opcionais (sem eles, o pagamento fica desligado, R2). A pipeline de
    homologação recusa uma chave `$aact_prod_` e valores iguais aos de produção.
  - **Asaas**: o webhook é cadastrado no painel do Asaas (Sandbox para homologação, Produção para
    produção), com a URL `https://{host}/api/webhooks/asaas` e os eventos de cobrança.
  - **Confirmação**: criar os secrets e cadastrar o webhook exige confirmação do usuário (constitution
    VII). A conta e as chaves são do usuário.
- **Rationale**: o padrão da constitution e da skill.

## R14. Testes

- **Decision**:
  - **`AvaBot.Tests`**:
    - `AsaasAppService`, com `HttpMessageHandler` falso: headers, camelCase e mapeamento de erros;
    - `AsaasSettings`: ambiente e chave;
    - preço dos pacotes;
    - serviços de checkout e de assinatura: upgrade, downgrade, cancelamento, renovação e atraso;
    - processamento dos avisos: idempotência, conferência do valor e estorno;
    - conciliação;
    - controllers;
    - validadores do cartão, sem eco de valor;
    - teste de "não vaza": serializar os DTOs e logs capturados e procurar o número do cartão de teste.
  - **`AvaBot.Tests.API`**: rotas com pagamento desligado (`503`) e o webhook sem token (`401`). Os
    testes compilam, mas não rodam sem banco local.
  - **Sandbox**: validação manual pelo quickstart.
