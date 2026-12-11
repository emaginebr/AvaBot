# Pagamentos (Asaas)

> Cobrança dos planos e dos pacotes de tokens pelo Asaas: formas de pagamento, preço dos tokens,
> assinatura recorrente com períodos de 30 dias, conta congelada no atraso, cartão de crédito salvo,
> avisos (webhook) e conciliação, dados sensíveis, configuração e testes no Sandbox, com o crédito
> proporcional do upgrade, a renovação paga aguardando o fim do período e o provedor invisível para o
> usuário final (features 032, 033, 034, 035 e 038).

**Created:** 2026-12-08
**Last Updated:** 2026-12-10

---

## Visão geral

Até a feature 031, a troca de plano e a compra de tokens valiam na hora, com a situação "Sem
cobrança". Desde a feature 032, as duas são **cobradas de verdade** pelo [Asaas](https://www.asaas.com),
pela API REST v3 (skill `dotnet-asaas`):

- **Pacotes de tokens**: uma cobrança avulsa por pacote. Desde a feature 033, cada pacote pago vira
  um lote válido por 30 dias.
- **Planos pagos**: uma **assinatura recorrente**, mensal ou anual conforme o ciclo, que cobra sozinha
  a cada período.
- **Nada é liberado antes do pagamento**: o plano ou os tokens só entram depois da confirmação do
  Asaas. No cartão de crédito aprovado, a confirmação vem na mesma requisição, e a liberação é imediata.
- **Só o dono** do agente inicia ou cancela um pagamento ou uma assinatura e troca o cartão. Os membros
  veem o histórico, a assinatura e as situações, sem os botões.

Regras de plano, tokens e histórico de compras em [PLANS.md](PLANS.md). Emails em [EMAILS.md](EMAILS.md).

> **Feature 033.** Cada pagamento confirmado abre um **período de 30 dias** do plano (o anual, 12
> períodos), e a próxima cobrança do Asaas é reposicionada para o vencimento. O atraso não leva mais
> ao Gratuito: a **conta fica congelada** até o pagamento. Os tokens comprados viram um **lote válido
> por 30 dias**. Preços novos dos planos em [PLANS.md](PLANS.md#catálogo-e-preços).

> **Feature 034.** O dono pode **salvar o cartão de crédito**, com consentimento, para comprar tokens,
> assinar, fazer upgrade e trocar o cartão da assinatura sem redigitar. Só o token do Asaas fica
> guardado, cifrado, com a bandeira e o final. Veja [Cartão salvo](#cartão-salvo).

> **Feature 035.** Pacotes de tokens de **2, 5 e 10 milhões** (todos acima do mínimo de R$ 5,00). O
> upgrade e a troca para anual cobram, **só na primeira cobrança**, o preço cheio menos o **crédito
> proporcional** do período não usado; a assinatura volta ao valor cheio na confirmação. A renovação
> com downgrade paga antes do vencimento fica **"paga, aguardando o fim do período"** e só é aplicada
> no vencimento. Veja [Upgrade e troca de mensal para anual](#upgrade-e-troca-de-mensal-para-anual) e
> [Renovação paga aguardando o fim do período](#renovação-paga-aguardando-o-fim-do-período).

> **Feature 036.** O wizard do primeiro agente usa o mesmo checkout com a origem `primeiro-agente`,
> sem mudança de regra nem de API. Veja [Primeiro agente](#primeiro-agente-origem-primeiro-agente).

> **Feature 038.** O provedor de pagamentos fica **invisível** para o usuário final: nenhum nome, id
> ou URL dele em telas, emails, mensagens, rotas públicas e respostas da API. O PDF do boleto passa a
> ser baixado pela própria API (`GET purchases/{purchaseId}/boleto`), o webhook muda para
> `POST /api/webhooks/payments`, os secrets passam a `AVABOT_PAYMENT_*` / `AVABOT_HOMOLOG_PAYMENT_*` e
> as colunas com ids do provedor passam a `gateway_*` (migração `NeutralPaymentGatewayNames`), sem
> mudança de regra de cobrança. Veja [Provedor invisível](#provedor-invisível).

---

## Formas de pagamento

| Forma | Chave | Como aparece no painel | Prazo | Liberação |
|---|---|---|---|---|
| PIX | `pix` | QR Code, "Copiar código PIX", valor e validade | 24 horas | na confirmação (segundos) |
| Boleto | `boleto` | linha digitável, "Baixar boleto (PDF)" (baixado pela API do AvaBot, feature 038) e vencimento | vence em 3 dias corridos; compensação em até 3 dias úteis | na compensação |
| Cartão de crédito | `credit_card` | formulário no próprio diálogo de pagamento, ou o cartão salvo da conta (feature 034) | à vista, sem parcelamento | na hora, se aprovado |

- **Sem redirecionamento**: nenhuma página do Asaas é aberta, nem em nova aba nem em quadro embutido.
  No cartão, a pessoa preenche número, nome impresso, validade, CVV e os dados do titular (nome, email,
  CPF ou CNPJ, CEP, número do endereço e telefone) no painel do AvaBot. Com um
  [cartão salvo](#cartão-salvo), ela só confirma o pagamento. Desde a feature 038 não há **nenhum**
  link externo: o PDF do boleto também é entregue pela API do AvaBot
  (`GET purchases/{purchaseId}/boleto`), e o navegador não acessa nenhum domínio do provedor.
- **Cartão de débito: fora por ora.** No Asaas, o débito só funciona na fatura hospedada por ele, o
  que contraria a regra de não redirecionar. Fica para uma feature futura.
- **CPF ou CNPJ**: o Asaas exige o documento do pagador. Ele é pedido no primeiro pagamento, validado
  pelo dígito verificador, guardado no cadastro do usuário e sempre devolvido mascarado
  (`***.456.789-**`).
- **Cliente no Asaas**: criado uma vez por usuário e reaproveitado (`gateway_customer_id`). Sem ele, a
  API busca o cliente pelo CPF ou CNPJ e, se não achar, cria. O cliente é criado com
  `notificationDisabled: true`, porque quem avisa o dono é o AvaBot, não o Asaas.
- **Duplo clique ou duas abas**: cada compra tem no máximo uma cobrança ativa. Um pedido repetido do
  mesmo pacote devolve a cobrança pendente existente (`409` `payment_pending`, com o
  `PaymentCheckoutInfo` dela), e um pedido de assinatura com outra pendente responde `409`
  `subscription_pending`. A trava contra o clique duplo é por processo (veja
  [Limitações conhecidas](#limitações-conhecidas)).
- **Tela que se atualiza sozinha**: com o diálogo aberto, o painel consulta
  `GET purchases/{id}/payment` a cada 3 segundos, por até 30 minutos, e mostra "Pagamento confirmado"
  sem recarregar a página.

---

## Cartão salvo

Feature 034. Até a feature 033, cada compra com cartão exigia o cartão completo. Agora o usuário pode
**salvar o cartão** e pagar as próximas compras só com a confirmação. A renovação da assinatura não
muda: o próprio Asaas continua cobrando o cartão que já está nela.

### Consentimento

- O formulário do cartão tem a caixa **"Salvar este cartão para as próximas compras"**, **desmarcada
  por padrão**. Nenhum cartão é salvo sem a caixa marcada.
- A caixa aparece nos quatro fluxos com cartão: pacote de tokens, assinatura nova, upgrade (ou troca de
  mensal para anual) e troca do cartão da assinatura.
- Se a conta já tem um cartão salvo, o formulário avisa: "Este cartão vai substituir o Visa •••• 2220
  salvo.".
- Com cartão salvo, o checkout vem com ele selecionado ("Mastercard •••• 8275") e oferece "Usar outro
  cartão". A cobrança só sai pelo botão **"Pagar {valor} com {bandeira} •••• {final}"**. O CVV não é
  pedido de novo, porque a cobrança com o token do Asaas não o aceita.
- O cartão é **da conta** (usuário), não do agente, e só aparece no checkout dos agentes de que o
  usuário é dono.
- PIX e boleto não mudam.

### O que é guardado

Tabela `avabot_user_saved_cards` (migração `AddUserSavedCards`), com **no máximo um cartão por
usuário** (índice único `ux_user_saved_cards_user` em `user_id`):

| Coluna | Conteúdo |
|---|---|
| `saved_card_id` | identificador |
| `user_id` | dono do cartão (`avabot_users`) |
| `gateway_customer_id` | cliente do Asaas que gerou o token (era `asaas_customer_id` até a feature 038) |
| `token_encrypted` | `creditCardToken` do Asaas **cifrado com o `ISecretProtector`** (AES-GCM, a mesma chave das credenciais de integrações) |
| `brand` | bandeira normalizada em maiúsculas (ex.: `MASTERCARD`) |
| `last4` | 4 últimos dígitos |
| `created_at` / `updated_at` | UTC; `updated_at` muda na substituição |

- **Número, validade e CVV continuam nunca guardados**, como na feature 032.
- O token **nunca sai da API**: não é devolvido em resposta, não vai ao navegador e não é logado. Os
  logs registram só o id do usuário e a bandeira.
- Salvar outro cartão **substitui** a linha (`UPSERT` por `user_id`). Remover é `DELETE`: o token
  não fica guardado depois de removido.
- Um cartão salvo em homologação (Sandbox) não existe em produção, e vice-versa.

### Fluxo

O corpo de pagamento (`PaymentInfo`) e o da troca de cartão (`SubscriptionCardUpdateInfo`) ganharam
dois campos, ambos opcionais e falsos por padrão:

- **`saveCard`**: salvar o cartão digitado. Vale só com `method = credit_card` e o cartão aberto
  (`creditCard` e `creditCardHolder`).
- **`useSavedCard`**: pagar com o cartão salvo. Vale só com `method = credit_card`, com `creditCard` e
  `creditCardHolder` vazios e `saveCard` falso (o token já carrega os dados do titular).

**Com `saveCard`** (`SavedCardService.PrepareAsync` e `CommitAsync`):

1. Antes de cobrar, a API **tokeniza** o cartão no Asaas (`POST creditCard/tokenizeCreditCard`, com
   `customer`, `creditCard`, `creditCardHolderInfo` e `remoteIp`), que devolve o token, a bandeira e o
   final.
2. A cobrança (`POST payments`), a assinatura (`POST subscriptions`) ou a troca de cartão
   (`PUT subscriptions/{id}/creditCard`) é feita **com o token** (`creditCardToken`), no lugar do
   cartão aberto.
3. O cartão é **gravado quando a cobrança é aceita**: aprovada ou **pendente** (em análise de risco,
   `PENDING`, ou a primeira cobrança da assinatura ainda não gerada), ou com a troca de cartão concluída.
   Só a **recusa imediata** não salva, e o token gerado fica sem uso. A compra registra que salvou o
   cartão (`saved_card_on_purchase`); se ela for **recusada ou reprovada depois**, o cartão é apagado
   (veja [Quando o cartão é apagado](#quando-o-cartão-é-apagado)).
4. A resposta traz `cardSaved` e `cardSavedMessage`.

**Com `useSavedCard`**: a API lê o cartão salvo, confere o cliente do Asaas, decifra o token e cobra
com ele. A compra segue as mesmas regras da compra com cartão: aplicação só na aprovação, histórico,
emails, uma única cobrança por confirmação (botão desabilitado no envio, trava de compra por agente e
idempotência). A compra é marcada com `paid_with_saved_card = true`.

```mermaid
sequenceDiagram
    actor Dono
    participant Painel
    participant API as API AvaBot
    participant DB as PostgreSQL
    participant Asaas

    alt saveCard (cartão digitado, caixa marcada)
        Painel->>API: POST agents/{id}/token-packs (credit_card, saveCard: true, cartão e titular)
        API->>Asaas: POST creditCard/tokenizeCreditCard
        alt tokenização ok
            Asaas-->>API: creditCardToken, bandeira, final
            API->>Asaas: POST payments (creditCardToken)
        else tokenização falhou (ex.: recurso não liberado)
            API->>Asaas: POST payments (cartão aberto, como na feature 032)
        end
        Asaas-->>API: CONFIRMED, PENDING (análise de risco) ou recusa
        opt aceita (aprovada ou pendente) e com token
            API->>DB: UPSERT avabot_user_saved_cards (token cifrado, bandeira, final, cliente)
            API->>DB: compra com saved_card_on_purchase = true
        end
        API-->>Painel: PaymentCheckoutInfo com cardSaved (true ou false)
    else useSavedCard
        Dono->>Painel: "Pagar R$ 24,75 com Mastercard •••• 8275"
        Painel->>API: POST agents/{id}/token-packs (credit_card, useSavedCard: true)
        API->>DB: lê o cartão salvo
        alt sem cartão ou cliente do Asaas diferente
            API->>DB: apaga o cartão (se houver)
            API-->>Painel: 400 saved_card_unavailable
        else cartão válido
            API->>Asaas: POST payments (creditCardToken decifrado)
            Asaas-->>API: aprovada ou recusada
            API-->>Painel: 201 (paid_with_saved_card) ou 402 payment_refused (cartão continua salvo)
        end
    end
```

### Quando dá errado

| Situação | O que acontece | Resposta |
|---|---|---|
| A tokenização falha (ex.: `403`/`invalid_action` com o recurso não liberado na conta), vem sem token, ou faltam o cliente do Asaas ou o IP | a compra **segue com o cartão digitado**, como na feature 032; nada é salvo | `cardSaved = false`, "Não foi possível salvar o cartão. A compra foi concluída normalmente." |
| A cobrança com o token novo encontra o cliente do Asaas apagado | o cliente é recriado e a cobrança segue com o cartão digitado; nada é salvo | `cardSaved = false` |
| A gravação do cartão falha depois da aprovação | a compra já foi feita e não é desfeita | `cardSaved = false` |
| Cobrança com `saveCard` recusada na hora | nada é salvo | `402` `payment_refused`, como na feature 032 |
| Cobrança com `saveCard` pendente (análise de risco, `PENDING` ou primeira cobrança da assinatura ainda não gerada) | o cartão **é salvo** | `cardSaved = true`, "Cartão salvo para as próximas compras." |
| Essa compra pendente é **recusada ou reprovada depois** (aviso `PAYMENT_REPROVED_BY_RISK_ANALYSIS` ou `PAYMENT_CREDIT_CARD_CAPTURE_REFUSED`, cobrança cancelada ou vencida antes de paga) | o cartão salvo por ela **é apagado**, se ainda for o mesmo | — (a compra fica "Recusada", "Cancelada" ou "Expirada") |
| **Recusa com o cartão salvo** (vencido, sem limite, cancelado) | o cartão **continua salvo**; o painel abre o formulário para outro cartão | `402` `payment_refused`, "O cartão salvo foi recusado. Use outro cartão." |
| `useSavedCard` sem cartão salvo | — | `400` `saved_card_unavailable`, "Não há cartão salvo. Use outro cartão." |
| **Cartão salvo ligado a outro cliente do Asaas** (ou token ilegível, ou cliente apagado no Asaas na hora da cobrança) | o cartão **é apagado** | `400` `saved_card_unavailable` |

A validade do cartão não é guardada: um cartão salvo vencido só aparece como recusa na cobrança.

### Quando o cartão é apagado

No Asaas, o token pertence ao cliente que o gerou e é recusado com outro cliente. Por isso, o cartão
salvo é apagado:

- quando o usuário **remove** o cartão em "Minha conta" (`DELETE me/saved-card`);
- na **troca do CPF/CNPJ** de pagador (`PUT me/billing-profile` ou um pagamento com outro documento);
- na **troca do cliente do Asaas** (outro cliente associado à conta, ou o cliente apagado no Asaas e
  esquecido pela API);
- quando a cobrança com `useSavedCard` encontra um `gateway_customer_id` diferente do atual;
- quando a **compra que salvou o cartão** (`saved_card_on_purchase`), aceita como pendente, fecha depois
  **sem pagamento**: recusada, reprovada na análise de risco, cancelada ou vencida, pelo aviso do Asaas,
  pela conciliação ou pelo dono. Na assinatura nova ou no upgrade, vale a compra da primeira cobrança.
  O cartão só é apagado se ainda for o que essa compra salvou: `updated_at` do cartão ≤ `created_at` da
  compra (o cartão salvo por uma compra é gravado com o `created_at` dela) e o mesmo final e bandeira.
  Um cartão substituído depois (por outra compra ou pela troca do cartão da assinatura) continua.

Não há expiração automática: fora desses casos, o cartão vale até ser substituído ou removido, mesmo
depois de uma recusa.

### Troca do cartão da assinatura

O token só vale com o cliente do Asaas que o gerou, e a assinatura pode ser de um cliente anterior do
usuário (CPF/CNPJ trocado depois de assinar). Por isso, a troca (`PUT agents/{id}/subscription/card`)
lê o cliente da assinatura no Asaas (`GET subscriptions/{id}`) e o usa no lugar do cliente atual:

- **com `useSavedCard`**: se o cartão salvo for de outro cliente que não o da assinatura, responde
  `400` `saved_card_unavailable`, "O cartão salvo é de outro cadastro de pagador. Use outro cartão.". O
  cartão **não** é apagado, porque continua válido para as compras novas;
- **com `saveCard`**: o cartão é tokenizado com o cliente da assinatura e trocado. Ele só fica salvo se
  esse cliente for o cliente atual do usuário; senão (inclusive sem cliente atual), a troca segue e a
  resposta traz `cardSaved = false`;
- o cartão só é salvo se a troca der certo.

**Assinaturas ativas não mudam** ao remover o cartão: o Asaas continua cobrando nelas o cartão que já
está na assinatura. Para mudar isso, o dono troca o cartão da assinatura
(`PUT agents/{id}/subscription/card`). Na tela: "Remover o cartão salvo? As assinaturas já ativas
continuam cobrando no cartão delas.".

### Em "Minha conta"

O cartão "Forma de pagamento" mostra "{bandeira} •••• {final}, salvo em {data}" e o botão "Remover
cartão", com confirmação no próprio cartão (sem diálogo modal). Sem cartão salvo: "Nenhum cartão salvo.
Você pode salvar um cartão ao pagar com cartão de crédito.".

---

## Preço dos pacotes de tokens

O custo de referência é **US$ 6,00 por 20 milhões de tokens**, ou US$ 0,30 por milhão. O preço de
venda é **três vezes** o custo: US$ 0,90 por milhão. O valor cobrado é em reais, por uma **cotação
fixa** guardada na configuração e ajustada à mão (padrão R$ 5,50 por dólar):

```text
preço (R$) = round(tokens / 1.000.000 × TokenCostUsdPerMillion × TokenMarkup × UsdBrlRate, 2)
           = round(tokens / 1.000.000 × 0,30 × 3 × 5,50, 2)
```

- O cálculo usa `decimal` e arredonda para o centavo, com `MidpointRounding.AwayFromZero`.
- O Asaas não aceita cobranças abaixo de **R$ 5,00** (`MinimumChargeBrl`). Um pacote abaixo do mínimo
  aparece **indisponível**, com o motivo "Valor abaixo do mínimo de R$ 5,00 para pagamento.", e a
  compra dele é recusada com `400`.
- O valor cobrado é **gravado na compra**: mudar a cotação depois não altera as compras feitas.

| Pacote | Custo (US$) | Preço (US$) | Preço com R$ 5,50 | Situação |
|---|---|---|---|---|
| 2 milhões | 0,60 | 1,80 | R$ 9,90 | disponível |
| 5 milhões | 1,50 | 4,50 | R$ 24,75 | disponível |
| 10 milhões | 3,00 | 9,00 | R$ 49,50 | disponível |

Desde a feature 035, o catálogo (`Plans:TokenPacks`) é **2, 5 e 10 milhões**. O pacote de 1 milhão
custava R$ 4,95, abaixo do mínimo do Asaas, e saiu do catálogo: um pedido de 1 milhão (por exemplo,
de um link antigo) é recusado com `400` "Pacote indisponível. Escolha 2, 5 ou 10 milhões de tokens.".
A regra do mínimo continua como segunda proteção. No diálogo, o resumo mostra o valor em R$ e a conta, por exemplo "US$ 4,50 × cotação
R$ 5,50".

Os tokens comprados valem **30 dias a partir da confirmação do pagamento**
(`PurchasedTokenValidityHours`, padrão 720 horas). Na confirmação, o pacote vira um lote com essa
validade, em vez de somar a um saldo avulso (veja [PLANS.md](PLANS.md#tokens-comprados)).

O preço dos **planos** continua o do catálogo (`Plans`): `MonthlyPrice` no mensal e o total anual com
desconto no anual. Desde a feature 033: Pro R$ 199, Business R$ 399, Business + BI R$ 990 (Basic R$
120 e Max R$ 2.500 não mudaram). Veja [PLANS.md](PLANS.md#catálogo-e-preços). Desde a feature 035,
a primeira cobrança de um upgrade ou de uma troca para anual desconta o crédito proporcional (veja
[Upgrade e troca de mensal para anual](#upgrade-e-troca-de-mensal-para-anual)); o crédito não vale para
os pacotes de tokens.

---

## Situação da compra

Cada compra do histórico (`avabot_agent_purchases`) tem uma situação de pagamento:

| Valor | Chave | Na tela | Significado |
|---|---|---|---|
| 1 | `not_charged` | Sem cobrança | compras antigas (feature 031), downgrade e cancelamento |
| 2 | `pending` | Aguardando pagamento | cobrança criada, sem confirmação |
| 3 | `paid` | Paga | confirmada e aplicada (tokens creditados ou plano trocado) |
| 4 | `refused` | Recusada | cartão recusado ou recusado pela análise de risco |
| 5 | `expired` | Expirada | PIX ou boleto vencido sem pagamento |
| 6 | `canceled` | Cancelada | cancelada pelo dono ou apagada no Asaas |
| 7 | `refunded` | Estornada | estorno ou chargeback depois do crédito |
| 8 | `review` | Em revisão | valor pago diferente do cobrado; precisa de revisão manual |

```mermaid
stateDiagram-v2
    state "Aguardando pagamento (pending)" as Pending
    state "Paga (paid)" as Paid
    state "Recusada (refused)" as Refused
    state "Expirada (expired)" as Expired
    state "Cancelada (canceled)" as Canceled
    state "Em revisão (review)" as Review
    state "Estornada (refunded)" as Refunded
    state "Sem cobrança (not_charged)" as NotCharged

    [*] --> Pending: cobrança criada no Asaas
    [*] --> Paid: cartão aprovado na hora
    [*] --> Refused: cartão recusado na hora (invalid_creditCard)
    [*] --> Canceled: Asaas recusou os dados ou ficou indisponível
    [*] --> NotCharged: compra antiga, downgrade ou cancelamento
    Pending --> Paid: confirmação conferida no Asaas
    Pending --> Refused: captura recusada ou análise de risco
    Pending --> Expired: venceu sem pagamento
    Pending --> Canceled: dono cancela ou cobrança apagada
    Pending --> Review: valor pago diferente do cobrado
    Paid --> Refunded: estorno ou chargeback
    Paid --> [*]
    Refused --> [*]
    Expired --> [*]
    Canceled --> [*]
    Review --> [*]
    Refunded --> [*]
    NotCharged --> [*]
```

- Uma compra `paid` tem `applied_at` preenchido: é ele que garante que o crédito ou o plano é
  aplicado **uma única vez**, mesmo com avisos repetidos. A única exceção (feature 035) é a renovação
  com downgrade paga antes do vencimento: fica `paid` com `applied_at` nulo e `apply_at` preenchido
  ("paga, aguardando o fim do período") até ser aplicada (veja
  [Renovação paga aguardando o fim do período](#renovação-paga-aguardando-o-fim-do-período)).
- **Estorno de tokens**: o que resta do lote do pacote é retirado, e o lote aparece como "Estornado".
  O que já foi consumido não é cobrado de volta.
- **Estorno de plano**: os lotes do plano daquela compra, ativos ou a liberar, são retirados
  ("Estornado"). A assinatura é apagada no Asaas e cancelada com `ends_at = plan_renews_at`.
  Nessa data, a rotina diária passa o agente para o Gratuito, com as configurações guardadas, e envia
  o email `plan-expired`.
- **Cancelar uma compra pendente** (`POST purchases/{id}/cancel`, só o dono): apaga a cobrança no
  Asaas e marca "Cancelada". Se for a primeira cobrança de uma assinatura pendente, a assinatura vira
  `Failed`. Uma compra que não está pendente responde `400` "Só é possível cancelar um pagamento
  pendente.", e uma **renovação** responde `400` "A cobrança de renovação é cancelada pela
  assinatura." (para não pagar a renovação, cancele a assinatura).
- No histórico, as linhas pendentes de PIX ou boleto têm "Ver PIX" ou "Ver boleto", que reabre o
  diálogo, e "Cancelar" (só o dono). A coluna "Forma" mostra "PIX", "Boleto", "Cartão •••• 1234" ou
  "—".
- **Pago com o cartão salvo** (feature 034): a coluna `avabot_agent_purchases.paid_with_saved_card`
  (`boolean`, padrão `false`) marca as compras pagas com `useSavedCard`, e o `PurchaseInfo` a devolve
  como `paidWithSavedCard`. A coluna "Forma" continua "Cartão •••• {final}", e `card_brand` e
  `card_last4` são preenchidos como antes.

---

## Assinatura dos planos

Cada agente tem **no máximo uma assinatura ativa ou em atraso** (`avabot_agent_subscriptions`, índice
único parcial). No Asaas, ela é criada com `externalReference = "agent-subscription:{id}"`, `cycle`
`MONTHLY` ou `YEARLY` e `billingType` `PIX`, `BOLETO` ou `CREDIT_CARD`.

### Ciclo de vida

| Valor | Situação | Quando |
|---|---|---|
| 1 | `Pending` | assinatura criada, esperando o primeiro pagamento |
| 2 | `Active` | primeiro pagamento confirmado; renova a cada período |
| 3 | `Overdue` | renovação vencida sem pagamento; desde a feature 033, o agente fica congelado |
| 4 | `Canceled` | cancelada pelo dono, troca para o Gratuito ou estorno |
| 5 | `Replaced` | substituída por uma assinatura nova (upgrade ou troca de mensal para anual) |
| 6 | `Failed` | o primeiro pagamento foi recusado, expirou ou foi cancelado, a criação no Asaas falhou, ou o dono cancelou a assinatura ainda pendente |

`GET agents/{id}/subscription` mostra a assinatura atual (ativa, em atraso ou cancelada ainda no
período pago) ou, sem ela, a pendente; sem nenhuma, `status = "none"`. A resposta traz plano, ciclo,
valor, forma, `card { brand, last4 }`, `nextDueDate` (vencimento do período em vigor e data da
próxima cobrança), `endsAt`, a troca agendada (`scheduledPlanKey`, `scheduledPlanName`,
`scheduledBillingCycle`), o `pendingPurchaseId` (primeira cobrança de um upgrade em andamento ou
renovação em aberto), `frozen` (feature 033), `pendingApplyAt` e `pendingPlanName` (feature 035:
renovação paga aguardando o fim do período) e, só em atraso, `overdueSince`. O campo `graceEndsAt`
**foi removido** na feature 033, junto com a tolerância.

```mermaid
stateDiagram-v2
    [*] --> Pending: dono assina (upgrade, troca para anual ou primeira assinatura)
    Pending --> Active: primeiro pagamento confirmado, período de 30 dias e lotes do plano
    Pending --> Failed: recusa, expiração ou cancelamento da primeira cobrança, ou falha no Asaas
    Active --> Active: renovação paga até o vencimento (período colado ao anterior)
    Active --> Overdue: vencimento sem pagamento (agente congelado)
    Overdue --> Active: pagamento confirmado (período a partir da confirmação)
    Overdue --> Canceled: dono cancela ou troca para o Gratuito (Gratuito na hora)
    Active --> Canceled: dono cancela ou troca para o Gratuito
    Active --> Replaced: nova assinatura confirmada (upgrade)
    Overdue --> Replaced: nova assinatura confirmada (upgrade)
    Canceled --> [*]
    Replaced --> [*]
    Failed --> [*]
```

### Primeira cobrança e ativação

- `POST agents/{id}/subscription` (só o dono) aceita só plano pago e ativo; o Gratuito responde `400`
  "Escolha um plano pago. Para o Gratuito, cancele a assinatura.", e o mesmo plano e ciclo da
  assinatura atual, `400` "O agente já tem a assinatura deste plano e ciclo.".
- O vencimento da primeira cobrança, em data de Brasília, é **hoje** no PIX e no cartão, e **hoje +
  3 dias** (`BoletoDueDays`) no boleto.
- A API grava a assinatura `Pending` e a compra "Aguardando pagamento", cria a assinatura no Asaas e
  lê a primeira cobrança. Se o Asaas ainda não a tiver gerado, a resposta traz "A cobrança está sendo
  gerada. Esta tela atualiza sozinha." e o aviso `PAYMENT_CREATED` associa a cobrança depois. No
  cartão, se a cobrança já vier confirmada, o plano é aplicado na mesma requisição.
- **Recusa do cartão**: só o código `invalid_creditCard` do Asaas conta como recusa. A resposta é
  `402` `payment_refused` ("Pagamento recusado pelo emissor do cartão."), a compra fica "Recusada" e
  a assinatura `Failed`. Outro `400` do Asaas responde `400` com mensagem fixa ("Não foi possível
  processar o cartão. Confira os dados." ou "Não foi possível gerar a cobrança. Confira o CPF ou CNPJ
  e os dados do pagador."); demais erros respondem `503`. Nos dois casos, a compra fica "Cancelada" e
  a assinatura `Failed`.
- **O plano muda só na confirmação**, pela mesma rotina da feature 031 (agente e histórico, numa
  transação). Desde a feature 033, a confirmação abre o período de 30 dias (anual: 12 períodos), cria
  os lotes do plano e reposiciona a próxima cobrança (veja
  [Período de 30 dias e próxima cobrança](#período-de-30-dias-e-próxima-cobrança)). O email
  `plan-changed` sai com a `paymentNote` e o vencimento.
- Recursos em uso que seriam desligados seguem a regra da feature 028: sem `confirm: true`, `409`
  `plan_change_confirmation_required` com `{ pendingPurchaseId: null, lostFeatures }`.

### Upgrade e troca de mensal para anual

- Cria uma **assinatura nova** em `Pending`. Desde a feature 035, a primeira cobrança é o preço cheio
  do novo período **menos o crédito proporcional** dos dias não usados do período pago:
  - crédito = valor pago × dias restantes ÷ dias do período (30 no mensal, 360 no anual), com
    truncamento no centavo (`PlanProration.Compute`);
  - os dias são inteiros, em datas de Brasília, sem contagem parcial: o dia do início e o dia da troca
    contam como usados (usados = hoje − início + 1; restantes = dias do período − usados), com máximo
    de 29 de 30 no mensal e 359 de 360 no anual; um período que ainda não começou tem todos os dias
    restantes. Ex.: Pro de R$ 199,00 no 10º dia → 20 restantes, R$ 132,66; no dia da contratação → 29
    restantes, R$ 192,36;
  - uma renovação já paga aguardando o fim do período entra **inteira** no crédito e é fechada sem ser
    aplicada na confirmação do upgrade;
  - total = `max(preço cheio − crédito, MinimumChargeBrl)`; o crédito que sobrar acima disso **se
    perde** (não vira saldo nem é devolvido);
  - crédito zero no Gratuito, com a conta congelada ou sem compra paga em vigor.

  A cotação é refeita no servidor (`PlanChangeQuoteService`), sem confiar no valor da prévia. Regras e
  exemplo em [PLANS.md](PLANS.md#upgrade-com-crédito-proporcional).
- **Desconto só na primeira cobrança** (research R3): o Asaas cobra o cartão na criação da assinatura,
  então não dá para mudar o valor da primeira cobrança depois. Por isso:
  - a assinatura é criada no Asaas com `value` = total já descontado, em qualquer forma de pagamento;
  - `avabot_agent_subscriptions.value` guarda o **preço cheio** do ciclo;
  - na confirmação, a mesma chamada que reposiciona a próxima cobrança (`UpdateSubscriptionAsync`)
    envia também `value` = preço cheio, com `updatePendingPayments=true`. As cobranças seguintes saem
    no valor cheio;
  - se essa chamada falhar, a conciliação diária confere o valor da assinatura no Asaas e o reaplica
    enquanto ela ainda estiver com o desconto (`ReconcileValueAsync`).
- A compra registra `list_amount` (preço cheio), `proration_credit` (crédito) e `amount` (valor
  cobrado), devolvidos no `AgentPurchaseInfo` como `listAmount`, `prorationCredit` e `amount`.
- No 1º pagamento confirmado: a nova fica `Active`, o plano muda, e a antiga é apagada no Asaas e
  marcada `Replaced` (com um downgrade agendado nela desfeito). Os lotes do plano anterior, ativos ou a
  liberar, são encerrados ("Substituído"), e o período novo começa na confirmação, com a cota cheia do
  plano novo. Os lotes comprados não mudam.
- Com PIX ou boleto pagos depois, vale o valor cobrado na criação da cobrança, sem recálculo.
- Sem pagamento, a antiga segue intacta e o agente continua no plano atual.
- Pela troca de plano (`PUT agents/{id}/plan`), upgrade, troca de mensal para anual e plano pago sem
  assinatura respondem **`402` `payment_required`** ("Esta troca precisa de pagamento. Assine o plano
  escolhido.") com `{ requiresPayment: true, planKey, billingCycle }`, e o painel abre
  `POST agents/{id}/subscription` com esses valores.
- Com uma cobrança de upgrade pendente, uma nova assinatura responde **`409` `subscription_pending`**
  ("Já existe uma assinatura aguardando pagamento para este agente.") com
  `{ pendingPurchaseId, lostFeatures: [] }`; o painel avisa e oferece cancelar o pagamento pendente
  antes. Antes de recusar, a API relê a cobrança no Asaas: se ela já foi paga, recusada ou expirou, a
  assinatura pendente é encerrada e o pedido segue.

### Downgrade e troca de anual para mensal

- A troca é **agendada para o fim do período pago**, sem cobrança agora: o plano e o ciclo novos
  ficam em `scheduled_plan_key` e `scheduled_billing_cycle`, e o valor da assinatura no Asaas é
  atualizado (`PUT subscriptions/{id}` com `updatePendingPayments=false`).
- `PUT agents/{id}/plan` responde `200` com o `AgentPlanInfo`, que traz
  `scheduled = { planKey, planName, billingCycle, effectiveAt }` (`effectiveAt` = `plan_renews_at`).
  O plano atual continua, com recursos e tokens, até o fim do período já pago. Na tela: "Muda para Pro
  em 08/01/2027", com "Desfazer". No wizard, essa troca não tem etapa de pagamento: o botão é
  "Agendar troca para {data}".
- Escolher de novo o plano e o ciclo atuais desfaz o agendamento. Um upgrade também o desfaz.
- Agendar não grava compra nem envia email. A troca agendada é aplicada pela **renovação paga**, que
  entra no histórico como Renovação e envia o email de renovação. Desde a feature 035, ela só vale no
  **vencimento**, mesmo paga antes (veja
  [Renovação paga aguardando o fim do período](#renovação-paga-aguardando-o-fim-do-período)).
- Sem o pagamento da renovação até o vencimento, a conta fica **congelada**, como em qualquer plano
  vencido; o plano anterior não continua.

### Cancelamento e troca para o Gratuito

- Apaga a assinatura no Asaas, que remove as cobranças pendentes, e marca `canceled_at` e
  `ends_at = plan_renews_at`.
- **Nada é cobrado de novo**, e o plano pago **vale até o fim do período** já pago ("Cancelada — vale
  até 08/01/2027").
- O dono recebe o email `plan-changed` (para o Gratuito) com a `paymentNote` "Assinatura cancelada. O
  plano Business continua até 08/01/2027; depois o agente passa para o Gratuito. Nenhuma nova cobrança
  será feita.".
- Em `ends_at`, a rotina diária passa o agente para o Gratuito (configurações guardadas) e envia o
  email `plan-expired`. Uma assinatura nova confirmada antes disso anula essa volta ao Gratuito.
- O lote do plano em vigor continua até a própria expiração. Não entra lote novo do plano.
- **Com a conta congelada**, a cobertura já acabou: cancelar (ou trocar para o Gratuito) leva o agente
  **na hora** ao Gratuito, as compras pendentes da assinatura ficam "Canceladas" e sai o email
  `plan-expired`.
- `DELETE agents/{id}/subscription` sem assinatura atual cancela a assinatura **pendente** (upgrade em
  andamento), que vira `Failed`; sem nenhuma, responde `400` "O agente não tem assinatura para
  cancelar.".
- Trocar para o Gratuito num agente sem assinatura vale na hora, como na feature 031.

### Renovação

- Cada cobrança de renovação gerada pelo Asaas vira uma compra "Aguardando pagamento" do tipo
  `renewal`, ao chegar o aviso `PAYMENT_CREATED` ou na rotina diária (cobranças da assinatura ainda
  sem compra).
- **Cartão**: o Asaas cobra sozinho no vencimento. Não sai email de cobrança pendente.
- **PIX e boleto**: o Asaas gera a cobrança do período antes do vencimento, e o AvaBot envia o email
  `payment-pending`, com link para a página de plano do painel (`/admin/plan`), onde o QR Code e a
  linha digitável aparecem. O email nunca leva a uma página do Asaas.
- **Renovação paga**: abre o período seguinte pela regra de 30 dias (paga até o vencimento, começa no
  dia do vencimento; paga com atraso, começa na confirmação), cria os lotes do plano, aplica a troca
  agendada, reposiciona a próxima cobrança, tira a assinatura do atraso, marca a compra **Renovação**
  como "Paga" e envia o email `plan-changed` com o rótulo "Renovação do plano", a `paymentNote` e o
  vencimento.
- **Valor da renovação**: se o valor cobrado bater com o do plano agendado, a renovação aplica o
  agendamento; se bater com o do plano atual (cobrança gerada antes do agendamento), mantém o plano
  atual; se não bater com nenhum, a compra fica "Em revisão".
- A compra de renovação não pode ser cancelada por `POST purchases/{id}/cancel` (`400`); quem não
  quer renovar cancela a assinatura.
- **Renovação com downgrade paga antes do vencimento** (feature 035): não abre o período nem aplica a
  troca na confirmação; fica aguardando o fim do período (veja abaixo).

### Renovação paga aguardando o fim do período

Feature 035 (research R5). O Asaas gera a cobrança da renovação dias antes do vencimento. Antes, uma
renovação com downgrade paga nesse intervalo aplicava o plano menor na hora, e os benefícios do plano
pago sumiam antes do fim do período. Agora:

- **Na confirmação** (`OnRenewalPaidAsync`), se a renovação é para um plano de ordem menor (ou do
  anual para o mensal) e chegou antes de `plan_renews_at`:
  - a compra fica `paid`, com `applied_at` nulo e **`apply_at` = `plan_renews_at`**;
  - nada muda no agente: plano, recursos, lotes e próxima cobrança ficam como estão, e o email de
    renovação fica para a aplicação;
  - `GET agents/{id}/plan` (`AgentPlanInfo`) e `GET agents/{id}/subscription` (`AgentSubscriptionInfo`)
    trazem `pendingApplyAt` e `pendingPlanName`. A página "Plano" mostra "Pagamento confirmado. O
    {plano} passa a valer em {data}.", e o histórico, "Paga, vale a partir de {data}"
    (`scheduledApplyAt` no `AgentPurchaseInfo`).
- **No vencimento**, a compra é aplicada por quem chegar primeiro:
  - a **conciliação**, em toda rodada de 10 minutos (`ApplyDueScheduledRenewalsAsync`, compras pagas
    com `apply_at ≤ agora` e `applied_at` nulo, pelo índice parcial `ix_agent_purchases_apply_at`);
  - o **`AgentFreezeService`**, que, antes de decidir que o agente está congelado, aplica a compra
    vencida dele (`ApplyDueForAgentAsync`), sem janela de congelamento entre o vencimento e a próxima
    rodada.
- **A aplicação** (`IScheduledRenewalApplier`, numa transação):
  - `applied_at` é marcado por um `UPDATE` atômico, então duas rodadas ou requisições nunca aplicam a
    mesma compra duas vezes;
  - `PlanChangeApplier` troca o plano e **desliga os recursos** que o plano menor não tem (as
    configurações ficam guardadas);
  - o **lote do plano anterior é encerrado** ("Substituído"), mesmo com saldo, e entram os lotes do
    plano novo, com o período a partir de `apply_at`;
  - o agendamento da assinatura é limpo, a próxima cobrança é reposicionada no Asaas e sai o email de
    renovação;
  - os **tokens comprados à parte continuam**, cada um até a própria validade.
- Se a assinatura deixou de estar em vigor (cancelada depois do pagamento), a compra só é fechada, sem
  aplicar.
- Um **upgrade** feito enquanto a renovação aguarda abate o valor inteiro dela no crédito e a fecha sem
  aplicar na confirmação.
- Uma renovação paga **depois** do vencimento (conta congelada) é aplicada na confirmação, como antes.
  A renovação do **mesmo plano** também não muda.

```mermaid
stateDiagram-v2
    state "Aguardando pagamento" as Pending
    state "Paga, aguardando o fim do período (apply_at)" as Awaiting
    state "Paga e aplicada (applied_at)" as Applied
    state "Agente congelado" as Frozen

    [*] --> Pending: Asaas gera a cobrança da renovação com downgrade
    Pending --> Awaiting: paga antes de plan_renews_at
    Pending --> Applied: paga depois do vencimento (aplica na confirmação)
    Pending --> Frozen: vencimento sem pagamento
    Frozen --> Applied: pagamento confirmado
    Awaiting --> Applied: apply_at chegou (conciliação ou AgentFreezeService)
    Awaiting --> Applied: upgrade confirmado (fechada sem aplicar, valor abatido no crédito)
    Applied --> [*]
```

### Período de 30 dias e próxima cobrança

Feature 033 (research R2 e R3). O Asaas não tem ciclo de 30 dias, então a assinatura continua
`MONTHLY` ou `YEARLY`, e a API reposiciona a próxima cobrança a cada pagamento confirmado.

- **Período**: começa na data da confirmação (Brasília) e vence 30 dias depois
  (`PlanPeriodDays`). O plano vale até o fim do dia do vencimento. Exemplos: pago em 09/12 → vence
  08/01; pago atrasado em 12/01 → vence 11/02.
- **Renovação em dia**: paga até o vencimento, o período seguinte começa no dia do vencimento (08/01 →
  vence 07/02), sem perder dias. O lote novo do plano libera quando o anterior expira.
- **Upgrade e troca de mensal para anual**: o período começa na confirmação, mesmo antes do fim do
  anterior. Os dias não usados do anterior viram crédito na primeira cobrança (feature 035).
- **Downgrade e troca de anual para mensal**: o período novo começa no vencimento do atual, mesmo com a
  renovação paga antes (feature 035).
- **Anual**: um pagamento cobre 12 períodos (`AnnualPeriods`, 360 dias), com um lote do plano a cada
  30 dias. A próxima cobrança anual vence no fim do 12º período.
- **`nextDueDate`**: a cada confirmação, a API chama `UpdateSubscriptionAsync` com
  `nextDueDate` = vencimento do período novo (o último dia coberto, não o dia seguinte) e
  `updatePendingPayments: true`, para a cobrança já gerada também mudar. Sem esse ajuste, o ciclo
  `MONTHLY` iria para o mesmo dia do mês seguinte (08/01 → 08/02, 31 dias). Desde a feature 035,
  depois de um upgrade com crédito, a mesma chamada leva também `value` = preço cheio do ciclo.
- **Falha no reposicionamento**: não desfaz a confirmação. Ela é só logada, e a rotina diária da
  conciliação confere o vencimento no Asaas das assinaturas ativas e o reaplica se divergir.
- `avabot_agents.plan_renews_at` é o fim da cobertura paga (00:00 de Brasília do dia seguinte ao
  vencimento), e `avabot_agent_subscriptions.next_due_date` é o vencimento do período em vigor.

A função pura `PlanPeriod.Compute` (`backend/AvaBot.Application/Services/Plans/PlanPeriod.cs`)
concentra a regra, e o `TokenLotService` cria os lotes de cada subperíodo.

### Atraso: conta congelada

Desde a feature 033, o atraso **não leva mais ao Gratuito**. Um plano pago vencido sem pagamento
**congela** o agente: ele para em todos os canais (site, widget, chat do painel, Telegram, WhatsApp e
MCP), e o painel mostra o aviso com **"Pagar agora"** (só o dono). O congelamento é derivado da data
(`plan_renews_at` passado, plano pago e assinatura não cancelada), sem job. Regras completas em
[PLANS.md](PLANS.md#conta-congelada).

| Momento | O que acontece |
|---|---|
| Fim do dia do vencimento | o agente fica **congelado**, na hora; nenhum lote novo do plano entra |
| Aviso `PAYMENT_OVERDUE` (ou conciliação da compra pendente) | assinatura `Overdue`, `overdue_since` preenchido, email `payment-overdue` ("agente congelado"); **não** muda o plano |
| Congelado há `OverdueSecondNoticeDays` dias (padrão 3) | lembrete `payment-overdue`, pela rotina diária |
| Pagamento confirmado | período novo de 30 dias a partir da confirmação, lote novo do plano, próxima cobrança reposicionada; a assinatura volta a `Active` e os avisos são zerados |
| Dono cancela ou troca para o Gratuito | Gratuito **na hora**, compras pendentes "Canceladas", email `plan-expired` |

- Os dias contam pela data de Brasília.
- Cada aviso sai uma única vez: `overdue_notices` guarda quantos já foram (0, 1 ou 2).
- Configuração, base de conhecimento, integrações e tokens comprados ficam guardados. Os lotes
  comprados continuam vencendo nas próprias datas.
- O cartão recusado na renovação segue a mesma regra.
- A tolerância de 7 dias (`OverdueGraceDays`) e a queda automática para o Gratuito da feature 032
  **foram removidas**.

### Agentes antigos sem assinatura

Os agentes que já estavam num plano pago antes desta feature (trocas da feature 031, criação na
feature 028 e a migração para o Max) **mantêm o plano até a data de renovação atual**:

- **Faltando exatamente 7 dias para `plan_renews_at`** (`SubscriptionInviteDays`, data de Brasília):
  email `subscription-required` ("Assine para manter o plano do agente ..."). Na página de plano: "Seu
  plano vale até 08/01/2027. Assine para manter.", com o botão "Assinar".
- **Em `plan_renews_at`**, sem assinatura: o agente volta para o Gratuito, com as configurações
  guardadas, e o dono recebe o email `plan-expired`.

### Criação de agente

A criação aceita só o Gratuito. Um plano pago no pedido vira Gratuito, e a resposta (`AgentInfo`)
traz `requiresPayment = { requiresPayment: true, planKey, billingCycle }` com o plano e o ciclo
escolhidos (nulo no Gratuito). O painel segue para a página de plano com o diálogo de assinatura desse
plano aberto. O MCP não tem função de plano nem de compra.

#### Primeiro agente (origem `primeiro-agente`)

Feature 036. O wizard "Crie seu agente" (`/admin/comecar`, veja
[PLANS.md](PLANS.md#página-principal-e-wizard-do-primeiro-agente)) cria o agente no Gratuito e, num
plano pago, navega a `checkoutUrl({ tipo: 'assinatura', agente, plano, ciclo, origem: 'primeiro-agente' })`.
A origem `primeiro-agente` entra na lista fechada `CHECKOUT_ORIGINS`. **As regras de cobrança e a API
não mudam**: é o mesmo checkout da assinatura (dados do pagador, PIX, boleto, cartão, cartão salvo e
"Salvar este cartão"). Só muda a moldura:

| Ponto | Com a origem `primeiro-agente` |
|---|---|
| Cabeçalho | o das 3 etapas do wizard, com "Pagamento" ativa e o modo foco (sem menu lateral) |
| "Voltar" no 1º passo | `/admin/comecar?etapa=plano` |
| Cartão aprovado | apaga o plano lembrado (`avabot.signupPlan`) e vai a `/admin` com "Tudo pronto! Seu plano {Plano} está ativo." |
| PIX ou boleto gerado | mostra o QR Code ou a linha digitável; "Ir para o painel" apaga o plano lembrado e vai a `/admin`, onde o plano aparece como "Aguardando pagamento" até a confirmação |

---

## Avisos do Asaas (webhook)

### `POST /api/webhooks/payments`

Desde a feature 038 o endereço é neutro (`PaymentWebhookController`, `[Route("webhooks/payments")]`).
O endereço antigo `/api/webhooks/asaas` **deixou de existir** (`404`), sem período de transição: os
avisos perdidos entre a publicação e o recadastro no painel do provedor são recuperados pela
[conciliação](#conciliação) em até 30 minutos.

- **Rota anônima**, autenticada pelo header **`asaas-access-token`** (nome definido pelo provedor), comparado em tempo constante com
  `Asaas:WebhookToken`. Ausente ou errado (ou sem `WebhookToken` configurado, como no pagamento
  desligado): `401`, sem ler o corpo.
- O corpo tem limite de 256 KB. Um corpo inválido é ignorado com `200`.
- **Idempotência**: cada aviso é registrado em `avabot_payment_events` (`outcome = received`) antes de
  ser processado, com índice único em `gateway_event_id`. Um evento repetido responde `200` e não faz
  nada (`outcome = duplicate`). No fim, o resultado substitui o `received`.
- Só eventos `PAYMENT_*` com id de cobrança são processados; os demais ficam `ignored`. A compra é
  achada pelo `gateway_payment_id`, pelo `externalReference` (`purchase:{id}`, se a gravação do id foi
  interrompida) ou, numa cobrança de assinatura, pela assinatura (`agent-subscription:{id}`).
- **Conferência antes de aplicar**: antes de liberar qualquer coisa, a API consulta a cobrança no
  Asaas (`GET payments/{id}`) e confere a situação e o valor. O corpo do aviso nunca é usado sozinho
  para creditar.
- **Divergência de valor**: um valor pago diferente do cobrado marca a compra **"Em revisão"**
  (`review`, `outcome = amount_mismatch`) e não libera nada.
- **Resposta**: sempre `200` para evento repetido, ignorado, de cobrança desconhecida ou de outro
  ambiente, e para erro de negócio. O corpo do aviso **não é logado nem gravado**, porque traz nome,
  CPF e email do pagador.

A ação depende da situação da cobrança **relida no Asaas**, não só do nome do evento:

| Evento típico | Situação no Asaas | Ação |
|---|---|---|
| `PAYMENT_CREATED` | pendente, cobrança de assinatura sem compra | grava a compra (primeira cobrança ou renovação "Aguardando pagamento") e, na renovação por PIX ou boleto, envia `payment-pending` |
| `PAYMENT_CONFIRMED` / `PAYMENT_RECEIVED` | `CONFIRMED` / `RECEIVED` | libera: cria o lote de tokens comprados, ou aplica o plano ou renova (período de 30 dias, lotes do plano e `nextDueDate` reposicionado) |
| `PAYMENT_OVERDUE` | `OVERDUE` | PIX ou boleto avulso: "Expirada". Renovação: assinatura "Em atraso" e email `payment-overdue` (agente congelado); o plano não muda |
| `PAYMENT_DELETED` | apagada ou não encontrada | "Cancelada" |
| `PAYMENT_REFUNDED` / `PAYMENT_CHARGEBACK_REQUESTED` | estornada | "Estornada" e reversão |
| `PAYMENT_CREDIT_CARD_CAPTURE_REFUSED` / `PAYMENT_REPROVED_BY_RISK_ANALYSIS` | (a recusa só chega pelo evento) | "Recusada" |

Os resultados possíveis em `avabot_payment_events.outcome` são `received` (em processamento),
`applied`, `ignored`, `duplicate`, `unknown_payment`, `amount_mismatch` e `error`. Uma cobrança
desconhecida ou de outro ambiente fica `unknown_payment`.

### Fluxo do PIX

```mermaid
sequenceDiagram
    actor Dono
    participant Painel
    participant API as API AvaBot
    participant DB as PostgreSQL
    participant Asaas
    participant Fila as Fila de email

    Dono->>Painel: escolhe 5 milhões de tokens e PIX
    Painel->>API: POST agents/{id}/token-packs (tokens, payment.method = pix)
    API->>Asaas: busca ou cria o cliente (CPF ou CNPJ)
    API->>Asaas: POST payments (billingType PIX, R$ 24,75)
    Asaas-->>API: pay_... (PENDING)
    API->>DB: compra "Aguardando pagamento" com gateway_payment_id
    API->>Asaas: GET payments/{id}/pixQrCode
    API-->>Painel: 201 PaymentCheckoutInfo (QR Code, copia e cola, validade)
    loop a cada 3 s, por até 30 min
        Painel->>API: GET purchases/{id}/payment
        API-->>Painel: status pending
    end
    Dono->>Asaas: paga o PIX no aplicativo do banco
    Asaas->>API: POST /api/webhooks/payments (asaas-access-token, PAYMENT_RECEIVED)
    API->>API: confere o token em tempo constante
    API->>DB: grava o evento em avabot_payment_events (índice único)
    API->>Asaas: GET payments/{id} (confere situação e valor)
    API->>DB: cria o lote de 30 dias, applied_at, compra "Paga" (uma transação)
    API->>Fila: tokens-purchased com a paymentNote e a validade
    API-->>Asaas: 200
    Painel->>API: GET purchases/{id}/payment
    API-->>Painel: status paid
    Painel-->>Dono: "Pagamento confirmado" e o lote em Tokens de IA
```

### Conciliação

Um `BackgroundService` (`PaymentReconciliationService`) cobre os avisos perdidos e os prazos. A
primeira rodada é 1 minuto depois da subida da API; depois, uma a cada 10 minutos.

- **A cada 10 minutos**: as compras "Aguardando pagamento" com mais de 5 minutos (até 200 por rodada)
  são consultadas no Asaas (`GET payments/{id}`) e passam pela mesma rotina dos avisos. Um aviso
  perdido é recuperado em até 30 minutos.
- **A cada rodada, também** (feature 035): as renovações pagas aguardando o fim do período cujo
  `apply_at` chegou são aplicadas (até 200 por rodada). Essa parte não fala com o Asaas, então roda
  mesmo sem `Asaas:ApiKey`.
- **Uma vez por dia, na primeira rodada a partir das 06:00 UTC**:
  - cobranças das assinaturas ativas ou em atraso que ainda não têm compra (renovações sem aviso) e,
    nas ativas, o `nextDueDate` no Asaas, reaplicado se divergir do vencimento esperado (feature 033);
  - nas assinaturas ativas cuja primeira cobrança teve o crédito do upgrade e que ainda não renovaram,
    o valor no Asaas, reaplicado ao cheio se ainda estiver com o desconto (feature 035);
  - assinaturas em atraso: aviso de agente congelado (se o do `PAYMENT_OVERDUE` não saiu) e lembrete
    com 3 dias congelado; sem volta ao Gratuito;
  - assinaturas canceladas com `ends_at` passado: Gratuito e email `plan-expired`;
  - agentes em plano pago sem assinatura: convite 7 dias antes de `plan_renews_at` e Gratuito na data.
- Cada item roda no próprio escopo e é tratado isoladamente: um erro não para os outros.
- **Sem `Asaas:ApiKey`**, só rodam as partes que não falam com o Asaas: renovações aguardando o fim
  do período, fim das assinaturas canceladas e agentes sem assinatura.

Além disso, `GET purchases/{id}/payment` consulta o Asaas quando a compra está pendente há mais de 1
minuto, no máximo uma vez a cada 30 segundos por compra (`status_checked_at`).

---

## Dados sensíveis

### O que é guardado

| Dado | Onde | Observação |
|---|---|---|
| Bandeira e 4 últimos dígitos do cartão | `avabot_agent_purchases.card_brand` / `card_last4`, `avabot_agent_subscriptions.card_brand` / `card_last4`, `avabot_user_saved_cards.brand` / `last4` | devolvidos pelo Asaas; aparecem só no histórico, na assinatura, no checkout e em "Minha conta" |
| Token do cartão salvo, **só com consentimento** (feature 034) | `avabot_user_saved_cards.token_encrypted` | `creditCardToken` do Asaas cifrado com o `ISecretProtector`, ligado ao `gateway_customer_id`; um por usuário; nunca devolvido nem logado |
| CPF ou CNPJ do pagador | `avabot_users.cpf_cnpj` (só dígitos) | sempre devolvido e logado mascarado |
| Id do cliente no Asaas | `avabot_users.gateway_customer_id` | `cus_...`; limpo se o Asaas responder 404; nunca devolvido ao navegador |
| Ids da cobrança e da assinatura | `avabot_agent_purchases.gateway_payment_id`, `avabot_agent_subscriptions.gateway_subscription_id` | `pay_...`, `sub_...`; nunca devolvidos ao navegador |
| Avisos recebidos | `avabot_payment_events` (`gateway_event_id`, `gateway_payment_id`) | só id, tipo, id da cobrança, resultado e data |

Os nomes `gateway_*` vêm da feature 038 (antes, `asaas_*`); veja
[Nomes neutros no banco](#nomes-neutros-no-banco).

### O que nunca é guardado

- **Número do cartão, CVV e validade**: nem em banco, arquivo, cache, fila, exceção, log ou resposta da
  API.
- **Token do cartão em claro** (`creditCardToken`): desde a feature 034, a regra "nenhum dado de
  cartão guardado" passou a **"só o token do Asaas cifrado, a bandeira e o final, com consentimento"**.
  O token só é gravado com a caixa "Salvar este cartão" marcada e a cobrança aprovada, sempre cifrado.
  Sem o cartão salvo, nada muda: nas assinaturas, o próprio Asaas guarda o cartão para as renovações.
- **CEP, número do endereço e telefone do titular**: vão ao Asaas em cada pagamento com cartão e são
  descartados.
- **Corpo dos avisos do Asaas**, a chave de API e o token do webhook.

### Como isso é garantido

- Os dados do cartão vão do formulário à API por HTTPS, na mesma requisição do pagamento. A API os
  repassa ao Asaas (`creditCard`, `creditCardHolderInfo` e `remoteIp`) e descarta tudo. Com
  `saveCard`, fica só o token devolvido pelo Asaas, cifrado, depois da aprovação.
- Os DTOs do cartão sobrescrevem `ToString()` com `"***"`, e os validadores não repetem o valor
  enviado ("Número do cartão inválido.", "Validade do cartão vencida.").
- Não há middleware que logue o corpo das requisições.
- Os erros do Asaas viram mensagens fixas por código; a mensagem original não é repassada. Cartão
  recusado: "Pagamento recusado pelo emissor do cartão.".
- **Logs só com ids** (`pay_`, `sub_`, `cus_`, `evt_`), situação e valor, com o CPF ou CNPJ mascarado.
- **No frontend**, os campos do cartão ficam no estado local do componente, nunca no Zustand, no
  localStorage, em cookie ou no console, e são apagados depois do envio ou ao fechar o diálogo.
- O teste de vazamento em `AvaBot.Tests` roda o checkout com o cartão de teste e procura o número e o
  CVV nos logs capturados, nas entidades gravadas e nas respostas serializadas.
- **Token do cartão salvo** (feature 034): os DTOs do Asaas mascaram o `creditCardToken` no
  `ToString()`, os DTOs de saída (`PaymentCheckoutInfo`, `CardSummaryInfo`, `SavedCardInfo`) não têm o
  token, e o token decifrado vive só durante a requisição (o `CardCharge` o apaga da memória depois da
  cobrança). O teste de vazamento também procura o token nos logs, nas respostas e sem cifrar no
  repositório.

---

## Provedor invisível

Feature 038, regras da skill `pagamento-asaas`. O usuário final não pode identificar qual provedor de
pagamentos o AvaBot usa: se uma falha do provedor for divulgada, o AvaBot não deve ser apontável como
alvo. Este documento é interno e pode continuar citando o Asaas.

### Regras

- **Nada do provedor fora do servidor**: nenhum nome, id (`pay_`, `cus_`, `sub_`, `evt_`) ou URL do
  provedor em telas, emails, mensagens de erro, rotas públicas e respostas da API (`plans`,
  `me/billing-profile`, `me/saved-card`, `agents/{id}/token-packs`, `agents/{id}/subscription*`,
  `agents/{id}/plan*`, `agents/{id}/purchases`, `purchases/{id}/*`).
- **Textos do painel** falam em **"instituição de pagamento parceira"**:

  | Componente | Texto |
  |---|---|
  | `OrderSummary` | "Pagamentos processados por instituição de pagamento parceira, com certificação PCI-DSS. Os dados do cartão são enviados com segurança e não ficam guardados no AvaBot." |
  | `CreditCardForm` (caixa "Salvar este cartão") | "Guardamos só uma referência segura do cartão, a bandeira e o final. O número e o código de segurança não ficam no AvaBot." |
  | `PurchaseHistoryTable` | "Pagamentos processados por instituição de pagamento parceira. Os dados do cartão não ficam guardados no AvaBot." |

- **Nenhuma página ou arquivo do provedor** é aberto pelo navegador: o PDF do boleto vem de
  `GET purchases/{purchaseId}/boleto` (veja [Boleto em PDF](#boleto-em-pdf-feature-038)).
- **Rota pública neutra**: o webhook é `POST /api/webhooks/payments`.
- **Secrets neutros e padronizados**: `AVABOT_PAYMENT_*` e `AVABOT_HOMOLOG_PAYMENT_*` (veja
  [Secrets por ambiente](#secrets-por-ambiente)).
- **Código do painel** sem o nome do provedor, inclusive em comentários e nomes de tipos.
- Os erros do provedor continuam virando mensagens fixas, sem citar o provedor.
- A camada de integração do servidor mantém o nome do provedor, como manda a skill `dotnet-asaas`:
  `AsaasSettings`, `IAsaasAppService`, DTOs em `AvaBot.DTO.Asaas`, seção `Asaas` e variáveis
  `Asaas__*` do container.

### Nomes neutros no banco

Migração `NeutralPaymentGatewayNames`, só com `RenameColumn` e `RenameIndex` (valores, tipos,
tamanhos, nulidade e unicidade preservados; nenhum dado copiado):

| Tabela | Antes | Agora |
|---|---|---|
| `avabot_users` | `asaas_customer_id` | `gateway_customer_id` |
| `avabot_user_saved_cards` | `asaas_customer_id` | `gateway_customer_id` |
| `avabot_agent_purchases` | `asaas_payment_id` | `gateway_payment_id` |
| `avabot_agent_subscriptions` | `asaas_subscription_id` | `gateway_subscription_id` |
| `avabot_payment_events` | `asaas_event_id` | `gateway_event_id` |
| `avabot_payment_events` | `asaas_payment_id` | `gateway_payment_id` |

| Índice antigo | Índice novo | Filtro |
|---|---|---|
| `ux_agent_purchases_asaas_payment` | `ux_agent_purchases_gateway_payment` | `gateway_payment_id IS NOT NULL` |
| `ux_agent_subscriptions_asaas` | `ux_agent_subscriptions_gateway` | `gateway_subscription_id IS NOT NULL` |

No Domain, as propriedades passam de `Asaas*Id` para `GatewayCustomerId`, `GatewayPaymentId`,
`GatewaySubscriptionId` e `GatewayEventId`. A `externalReference` enviada ao provedor
(`purchase:{id}`, `agent-subscription:{id}`) não muda.

### Checagem automática

- **Backend**: `ProviderNeutralityTest` (`AvaBot.Tests`) serializa as respostas de checkout,
  assinatura, histórico, cartão salvo e perfil de pagador montadas com dados simulados do Sandbox e
  falha se encontrar `asaas` (qualquer caixa), `pay_`, `cus_`, `sub_` ou `evt_`; percorre os DTOs
  públicos (fora de `AvaBot.DTO.Asaas` e `AvaBot.DTO.Settings`) e falha se um `JsonPropertyName`
  contiver `asaas` ou `bankSlip`; confere que `webhooks/payments` existe e `webhooks/asaas` não; e
  confere as mensagens fixas de pagamento.
- **Frontend**: `frontend/scripts/check-provider-neutrality.mjs` varre `src/` (e `dist/`, quando
  existir), inclusive comentários, e sai com código 1 listando arquivo e linha. Roda em
  `npm run lint` (`eslint . && node scripts/check-provider-neutrality.mjs`) e em
  `npm run check:neutral`. As pipelines rodam o script também **depois do build**, para checar o
  bundle.

```bash
cd backend && dotnet test AvaBot.Tests --filter "FullyQualifiedName~ProviderNeutrality"
cd frontend && npm run lint
cd frontend && npm run build && npm run check:neutral
```

### Exposição residual (fora do alcance)

- O **código PIX** e o **boleto** identificam a instituição recebedora: é próprio desses meios.
- O header **`asaas-access-token`** do webhook tem o nome definido pelo provedor; ele só circula
  entre o provedor e a API, nunca no navegador.
- Os **logs do servidor** podem citar o provedor; não chegam ao cliente.
- Documentos internos (`docs/`, `specs/`, `deploy/`) podem citar o provedor: não são publicados no
  site.

---

## Rotas

| Método | Rota | Quem | Descrição |
|---|---|---|---|
| GET | `plans` | anônimo | catálogo, com `tokenPackPrices` (preço em US$ e R$, `available`, motivo) e `payments` (`enabled`, `methods`, `minimumChargeBrl`) |
| GET / PUT | `me/billing-profile` | autenticado | CPF ou CNPJ do pagador, mascarado; trocar o documento apaga o cartão salvo |
| GET | `me/saved-card` | autenticado | cartão salvo: `{ brand, last4, createdAt }`, ou `dados = null` sem cartão; o token nunca aparece (feature 034) |
| DELETE | `me/saved-card` | autenticado | remove o cartão salvo; `200` "Cartão removido.", mesmo sem cartão; assinaturas ativas não mudam (feature 034) |
| POST | `agents/{id}/token-packs` | dono | compra de tokens com pagamento; `201` com `PaymentCheckoutInfo` |
| GET | `agents/{id}/subscription` | membros | assinatura do agente |
| POST | `agents/{id}/subscription` | dono | upgrade, troca para anual ou primeira assinatura; desde a feature 035, com o crédito proporcional recalculado no servidor (a compra traz `listAmount` e `prorationCredit`) |
| GET | `agents/{id}/plan/preview?planKey=&billingCycle=` | dono | prévia da troca: `changeKind`, `chargeNow`, `listAmount`, `prorationCredit`, `prorationDays`, `prorationPeriodDays`, `paidAmount`, `totalAmount`, `minimumApplied`, `effectiveAt`, `nextChargeAmount` e `nextChargeDate` (feature 035; detalhes em [PLANS.md](PLANS.md#prévia-da-troca)) |
| DELETE | `agents/{id}/subscription` | dono | cancela; o plano vale até `endsAt` |
| PUT | `agents/{id}/subscription/card` | dono | troca o cartão das próximas cobranças; aceita `saveCard` e `useSavedCard` |
| PUT | `agents/{id}/plan` | dono | downgrade agendado (`scheduled`) ou Gratuito; upgrade responde `402` `payment_required` |
| GET | `purchases/{purchaseId}/payment` | membros | situação atualizada, PIX ou boleto lidos do Asaas; o boleto traz `pdfAvailable`, sem URL (feature 038) |
| GET | `purchases/{purchaseId}/boleto` | membros | PDF do boleto entregue pela API: `200` `application/pdf`; `400` "Esta compra não tem boleto."; `503` `boleto_unavailable` (feature 038) |
| POST | `purchases/{purchaseId}/cancel` | dono | cancela uma compra pendente (renovações não: `400`) |
| POST | `webhooks/payments` | provedor (`asaas-access-token`) | avisos de cobrança (feature 038; antes `webhooks/asaas`, que não existe mais) |

### Boleto em PDF (feature 038)

`GET purchases/{purchaseId}/boleto` (`[Authorize]`, e-mail confirmado):

| Resposta | Quando |
|---|---|
| `200` | corpo `application/pdf`, com `Content-Disposition: attachment; filename="boleto-{purchaseId}.pdf"`, `Cache-Control: no-store` e `X-Content-Type-Options: nosniff` |
| `400` | "Esta compra não tem boleto." (outra forma de pagamento ou compra sem cobrança) |
| `404` | compra inexistente ou de um agente do qual o usuário não é membro |
| `503` `boleto_unavailable` | "Boleto indisponível no momento. Tente de novo em instantes." (pagamento desligado, cobrança sem PDF, falha ou timeout no provedor, URL fora da lista permitida, arquivo que não é PDF ou maior que 5 MB) |

- A API relê a cobrança no Asaas (`GET payments/{id}`), pega o `bankSlipUrl` e baixa o PDF
  (`IAsaasAppService.DownloadBankSlipAsync`). Só baixa URL `https` cujo host termina em `asaas.com`
  (proteção contra SSRF), até 5 MB, com conteúdo começando com `%PDF` e o timeout de
  `Asaas:TimeoutSeconds`. O PDF não é guardado.
- O log registra só o `purchaseId`, o id da cobrança e o motivo; nunca a URL do provedor.
- O `BoletoDisplayInfo` (em `PaymentCheckoutInfo.boleto`) **perdeu `bankSlipUrl`** e ganhou
  **`pdfAvailable`** (`true` quando o provedor informou um PDF para a cobrança):

  ```json
  { "identificationField": "23793.38128 60082.677219 63000.063305 9 10230000024750",
    "pdfAvailable": true, "dueDate": "2026-12-13" }
  ```

- No painel (`BoletoPanel`), "Baixar boleto (PDF)" é um botão: mostra "Baixando…", busca o PDF com o
  JWT (`PaymentService.downloadBoleto`), salva por `URL.createObjectURL` e um `<a download>` e revoga
  a URL. Em erro, um toast com a mensagem da API; a linha digitável continua na tela. Vale no
  checkout, no "Ver boleto" do histórico (inclusive boletos gerados antes da feature 038) e na página
  de plano.

### Campos do cartão salvo (feature 034)

O `PaymentInfo` (em `POST agents/{id}/token-packs` e `POST agents/{id}/subscription`) e o
`SubscriptionCardUpdateInfo` (em `PUT agents/{id}/subscription/card`) aceitam:

```json
{ "method": "credit_card", "useSavedCard": true }
```

```json
{ "method": "credit_card", "saveCard": true,
  "creditCard": { "holderName": "...", "number": "...", "expiryMonth": "05", "expiryYear": "2030", "ccv": "123" },
  "creditCardHolder": { "name": "...", "email": "...", "cpfCnpj": "...", "postalCode": "...", "addressNumber": "...", "phone": "..." } }
```

| Campo | Regra | Mensagem de validação (`400`) |
|---|---|---|
| `saveCard` | opcional, padrão `false`; só com `credit_card` e o cartão aberto | "O cartão salvo só vale no pagamento com cartão de crédito." |
| `useSavedCard` | opcional, padrão `false`; só com `credit_card`; `creditCard` e `creditCardHolder` vazios e `saveCard` falso | "O cartão salvo só vale no pagamento com cartão de crédito." ou "Para usar o cartão salvo, não envie os dados de outro cartão." |

Na resposta, o `PaymentCheckoutInfo` e, na troca de cartão, o `CardSummaryInfo` ganham:

| Campo | Valor |
|---|---|
| `cardSaved` | `null` sem `saveCard`; `true` se o cartão foi salvo (cobrança aprovada ou pendente); `false` se não foi possível salvar (a compra seguiu normalmente) ou, na troca do cartão, se a assinatura é de outro cliente que não o atual |
| `cardSavedMessage` | "Cartão salvo para as próximas compras.", "Não foi possível salvar o cartão. A compra foi concluída normalmente." ou `null` |

O `PurchaseInfo` do histórico ganha `paidWithSavedCard` (bool). As rotas de cartão continuam com
`[SensitivePayload]`.

### Erros

Respostas de erro (envelope `Result`, código em `erros`):

| HTTP | Código | Quando | `dados` |
|---|---|---|---|
| 400 | — | dado inválido, pacote fora do catálogo ("Pacote indisponível. Escolha 2, 5 ou 10 milhões de tokens.") ou abaixo do mínimo, plano gratuito no `POST subscription`, renovação no cancelamento, combinação inválida de `saveCard`/`useSavedCard`; mensagens fixas, sem eco dos valores | — |
| 400 | `saved_card_unavailable` | `useSavedCard` sem cartão salvo, ou com o cartão ligado a outro cliente do Asaas (o cartão é apagado): "Não há cartão salvo. Use outro cartão." (feature 034). Na troca do cartão da assinatura com o cartão salvo de outro cliente que não o da assinatura: "O cartão salvo é de outro cadastro de pagador. Use outro cartão." (o cartão não é apagado) | — |
| 402 | `payment_refused` | cartão recusado (só o código `invalid_creditCard` do Asaas). Com o cartão salvo, a mensagem é "O cartão salvo foi recusado. Use outro cartão." e o cartão continua salvo | `PaymentCheckoutInfo` da compra recusada (nulo na troca de cartão) |
| 402 | `payment_required` | `PUT agents/{id}/plan` com upgrade, mensal → anual ou plano pago sem assinatura | `{ requiresPayment, planKey, billingCycle }` |
| 403 | — | não é o dono | — |
| 404 | — | agente ou compra fora do alcance do usuário | — |
| 409 | `payment_pending` | já existe compra pendente do mesmo pacote | `PaymentCheckoutInfo` dela |
| 409 | `subscription_pending` | já existe assinatura pendente | `{ pendingPurchaseId, lostFeatures }` |
| 409 | `plan_change_confirmation_required` | recursos em uso seriam desligados, sem `confirm` | `{ pendingPurchaseId, lostFeatures }` (no `PUT plan`, o formato da feature 028) |
| 503 | `payment_unavailable` | pagamento desligado ou erro do Asaas ("Pagamento indisponível no momento.") | — |
| 400 | — | `GET purchases/{id}/boleto` de uma compra sem boleto: "Esta compra não tem boleto." (feature 038) | — |
| 503 | `boleto_unavailable` | PDF do boleto não obtido: "Boleto indisponível no momento. Tente de novo em instantes." (feature 038) | — |

Um erro inesperado responde `500` "Não foi possível concluir o pagamento agora. Tente de novo em
instantes.". Contrato completo em
[`specs/032-asaas-payments/contracts/api.md`](../specs/032-asaas-payments/contracts/api.md) e, para o
cartão salvo, em [`specs/034-saved-card-checkout/contracts/api.md`](../specs/034-saved-card-checkout/contracts/api.md).

---

## Configuração

### Seção `Asaas`

| Chave | Variável de ambiente | Padrão | Descrição |
|---|---|---|---|
| `Asaas:Environment` | `Asaas__Environment` | `Sandbox` (`Production` no `appsettings.Production.json`) | ambiente do Asaas |
| `Asaas:ApiKey` | `Asaas__ApiKey` | vazio | chave de API. **Secreta.** Vazia desliga o pagamento. |
| `Asaas:WebhookToken` | `Asaas__WebhookToken` | vazio | token esperado no header `asaas-access-token`. **Secreto.** Obrigatório com a chave. |
| `Asaas:ApiUrl` | `Asaas__ApiUrl` | vazio | vazio usa a URL padrão do ambiente; precisa ser HTTPS |
| `Asaas:UserAgent` | `Asaas__UserAgent` | `AvaBot` | |
| `Asaas:TimeoutSeconds` | `Asaas__TimeoutSeconds` | `30` | prazo de cada chamada |

### Seção `Payments`

| Chave | Variável de ambiente | Padrão | Descrição |
|---|---|---|---|
| `Payments:TokenCostUsdPerMillion` | `Payments__TokenCostUsdPerMillion` | `0.30` | custo por milhão de tokens (US$ 6 por 20 milhões) |
| `Payments:TokenMarkup` | `Payments__TokenMarkup` | `3` | multiplicador do preço de venda |
| `Payments:UsdBrlRate` | `Payments__UsdBrlRate` | `5.50` | cotação fixa do dólar, ajustada à mão |
| `Payments:MinimumChargeBrl` | `Payments__MinimumChargeBrl` | `5.00` | mínimo do Asaas por cobrança |
| `Payments:PixExpirationHours` | `Payments__PixExpirationHours` | `24` | validade do PIX avulso |
| `Payments:BoletoDueDays` | `Payments__BoletoDueDays` | `3` | vencimento do boleto, em dias corridos |
| `Payments:OverdueSecondNoticeDays` | `Payments__OverdueSecondNoticeDays` | `3` | dias congelado até o lembrete `payment-overdue` |
| `Payments:SubscriptionInviteDays` | `Payments__SubscriptionInviteDays` | `7` | antecedência do convite aos agentes antigos sem assinatura |
| `Payments:PlanPeriodDays` | `Payments__PlanPeriodDays` | `30` | duração de cada período do plano, em dias (feature 033) |
| `Payments:AnnualPeriods` | `Payments__AnnualPeriods` | `12` | períodos cobertos por um pagamento anual (feature 033) |
| `Payments:PurchasedTokenValidityHours` | `Payments__PurchasedTokenValidityHours` | `720` | validade dos tokens comprados, a partir da confirmação (feature 033) |

- `Payments:OverdueGraceDays` **foi removida** na feature 033: o atraso congela o agente em vez de
  levá-lo ao Gratuito. Se ainda estiver em algum `appsettings` ou variável de ambiente, é ignorada.
- A cotação só muda por deploy. As compras já feitas mantêm o valor gravado.

### Validação na subida e pagamento desligado

- **Sem `Asaas:ApiKey`**, a API sobe com o pagamento **desligado**:
  - as rotas que iniciam pagamento respondem **`503`** "Pagamento indisponível no momento.";
  - o upgrade e a compra de tokens ficam bloqueados, para não liberar nada de graça;
  - downgrade, cancelamento e leitura continuam funcionando;
  - no painel, os botões de compra ficam desabilitados com a mesma dica.
- **Com a chave**, a validação roda na subida, e a API não sobe se algo estiver errado:
  - `$aact_hmlg_...` só com `Sandbox`, e `$aact_prod_...` só com `Production`;
  - `WebhookToken` obrigatório;
  - URL HTTPS;
  - as mensagens de erro nunca contêm o valor da chave.

### Secrets por ambiente

| Ambiente | `Asaas:Environment` | Secrets (GitHub) | Viram |
|---|---|---|---|
| Produção | `Production` | `AVABOT_PAYMENT_API_KEY`, `AVABOT_PAYMENT_WEBHOOK_TOKEN` (environment `production`) | `Asaas__ApiKey`, `Asaas__WebhookToken` |
| Homologação | `Sandbox` | `AVABOT_HOMOLOG_PAYMENT_API_KEY`, `AVABOT_HOMOLOG_PAYMENT_WEBHOOK_TOKEN` (environment `homolog`) | `Asaas__ApiKey`, `Asaas__WebhookToken` |
| Development / Docker | `Sandbox` | nenhum (opcional, no terminal ou no `.env`) | — |

- Desde a feature 038, os secrets têm **nomes neutros**. Os antigos (`AVABOT_ASAAS_API_KEY`,
  `AVABOT_ASAAS_WEBHOOK_TOKEN`, `AVABOT_HOMOLOG_ASAAS_API_KEY`, `AVABOT_HOMOLOG_ASAAS_WEBHOOK_TOKEN`)
  não são mais lidos. As variáveis do container (`Asaas__*`) não mudam, e
  `POWERBI_SECRET_ENCRYPTION_KEY` (que cifra o cartão salvo) não foi renomeado.
- Os secrets são **opcionais**: sem nenhum deles (nem antigo nem novo), a pipeline passa e o
  pagamento fica desligado.
- **Só os nomes antigos**: o passo "Validar secrets" das duas pipelines **falha** quando um secret
  com o nome antigo existe e o novo correspondente não, com uma mensagem que cita o nome novo e nunca
  o valor (ex.: "Secret AVABOT_ASAAS_API_KEY foi renomeado para AVABOT_PAYMENT_API_KEY. Crie o novo
  com o mesmo valor e apague o antigo."). Isso evita publicar com o pagamento desligado por
  esquecimento.
- A pipeline de produção recusa uma chave que não comece com `$aact_prod_`; a de homologação recusa
  uma chave `$aact_prod_` e valores iguais aos de produção.
- O webhook é cadastrado no painel do Asaas de cada ambiente (Integrações → Webhooks), com a URL
  `https://{host}/api/webhooks/payments`, o token igual ao secret, API v3 e os eventos de cobrança.
- **Troca da feature 038**, em cada ambiente, no momento da publicação: criar os secrets novos com os
  mesmos valores dos antigos, apagar os antigos, publicar e trocar a URL do webhook no painel do Asaas
  para `https://homolog.avabot.net/api/webhooks/payments` (Sandbox) ou
  `https://avabot.net/api/webhooks/payments` (produção), com o mesmo token. Passo a passo em
  [`specs/038-payment-provider-neutrality/quickstart.md`](../specs/038-payment-provider-neutrality/quickstart.md).
- Criar os secrets e cadastrar o webhook exige a confirmação do responsável pela conta. Detalhes do
  deploy em [`deploy/k8s/README.md`](../deploy/k8s/README.md).

---

## Testes no Sandbox

Resumo do [`quickstart.md`](../specs/032-asaas-payments/quickstart.md), em homologação
(`https://homolog.avabot.net`).

**Pré-requisitos**: conta no Sandbox (`https://sandbox.asaas.com`) com chave `$aact_hmlg_...`; os
secrets `AVABOT_HOMOLOG_PAYMENT_*` no environment `homolog`; o webhook cadastrado com a URL
`https://homolog.avabot.net/api/webhooks/payments`; e o deploy em homologação.

| # | Cenário | Resultado esperado |
|---|---|---|
| 1 | Preços | 2 milhões a R$ 9,90, 5 milhões a R$ 24,75 e 10 milhões a R$ 49,50; um pedido de 1 milhão é recusado (feature 035) |
| 2 | Tokens com PIX | QR Code e código; confirmar no Sandbox; em até 10 s "Pagamento confirmado", lote "Compra" de 5 milhões em Tokens de IA com validade de 30 dias, "Paga · PIX" e email |
| 3 | Aviso repetido | reenviar o aviso pelo Sandbox não muda o saldo |
| 4 | Cartão aprovado | crédito na hora, sem página do Asaas, "Cartão •••• final" no histórico |
| 5 | Cartão recusado | mensagem de recusa, nada creditado, compra "Recusada" |
| 6 | Boleto | linha digitável e "Baixar boleto (PDF)", que baixa `boleto-{id}.pdf` pelo AvaBot (feature 038); confirmar no Sandbox libera o crédito |
| 7 | Assinatura com cartão | Business mensal num agente Basic: plano muda na hora, assinatura "Ativa" |
| 8 | Assinatura com PIX | Pro com PIX: o plano só muda depois da confirmação |
| 9 | Downgrade | Business → Pro: sem etapa de pagamento, "Muda para Pro em ...", plano continua Business; a renovação paga antes do vencimento fica "Pagamento confirmado. O Pro passa a valer em ..." e só é aplicada no vencimento (feature 035) |
| 10 | Cancelamento | "Cancelada — vale até ...", sem cobranças pendentes no Sandbox |
| 11 | Atraso | depois do vencimento, agente congelado em todos os canais, aviso "Pagar agora" e email `payment-overdue`; pagar reativa com um período novo a partir da confirmação (cenários da feature 033 em [`quickstart.md`](../specs/033-plan-prices-token-expiry/quickstart.md)) |
| 12 | Webhook sem token | `POST /api/webhooks/payments` sem o header responde `401`; `POST /api/webhooks/asaas` responde `404` (feature 038) |
| 13 | Dados sensíveis | o número e o CVV do cartão de teste não aparecem nos logs nem no banco; só bandeira e final (e, com o cartão salvo, o token cifrado) |
| 14 | Membro | vê assinatura e histórico, sem botões de pagar ou cancelar |
| 15 | Pagamento desligado | sem os secrets, "Pagamento indisponível no momento."; downgrade e cancelamento funcionam |
| 16 | Salvar o cartão (034) | caixa "Salvar" desmarcada; marcada e pago com o Mastercard 5263 8372 5327 8275: "Cartão salvo para as próximas compras." e "Mastercard •••• 8275" em "Minha conta"; `token_encrypted` cifrado no banco |
| 17 | Comprar com o cartão salvo (034) | cartão salvo já selecionado; "Pagar R$ 24,75 com Mastercard •••• 8275" aprova sem digitar; assinatura e troca de cartão da assinatura também aceitam |
| 18 | Recusa e substituição (034) | outro cartão que recusa (5184 0197 4037 3151) com "Salvar": recusa e o cartão salvo não muda; outro que aprova com "Salvar": aviso de substituição e o novo cartão em "Minha conta" |
| 19 | Remover e trocar CPF/CNPJ (034) | "Remover cartão" volta a pedir o cartão completo; trocar o CPF/CNPJ apaga o cartão salvo |
| 20 | Tokenização indisponível (034) | compra concluída e "Não foi possível salvar o cartão. A compra foi concluída normalmente." |
| 21 | Upgrade com crédito (035) | Pro no 10º dia do período (10 de 30 usados) → Business: selo "Upgrade", crédito de R$ 132,66 (20 de 30 dias), total R$ 266,34; depois da confirmação, a assinatura no Asaas volta a R$ 399,00 e o histórico mostra "crédito de R$ 132,66" |
| 22 | Mínimo de cobrança (035) | crédito maior que o preço menos R$ 5,00: total de R$ 5,00 com a nota do mínimo |
| 23 | Boleto pela API (038) | `GET /api/purchases/{id}/boleto` de uma compra com boleto: `200` com o PDF; na aba Rede do DevTools, só requisições ao `homolog.avabot.net`; "Ver boleto" de uma compra pendente anterior à publicação também baixa pelo AvaBot |
| 24 | Boleto indisponível (038) | a mesma rota numa compra PIX: `400` "Esta compra não tem boleto."; com o pagamento desligado: `503` `boleto_unavailable` "Boleto indisponível no momento. Tente de novo em instantes." |
| 25 | Boleto de membro e de estranho (038) | um membro do agente baixa o PDF; um usuário de outra conta recebe `404` |
| 26 | Neutralidade das telas e respostas (038) | checkout, caixa "Salvar este cartão" e histórico com "instituição de pagamento parceira"; nenhuma resposta com `pay_`, `cus_`, `sub_`, `evt_`, o nome ou o domínio do provedor |
| 27 | Neutralidade do código (038) | `cd frontend && npm run lint` passa e falha ao inserir o nome do provedor num comentário; depois do build, `npm run check:neutral` não encontra nada em `dist/` |
| 28 | Secrets antigos (038) | pipeline só com `AVABOT_HOMOLOG_ASAAS_*`: falha em "Validar secrets" citando os nomes novos |
| 29 | Aviso perdido na troca (038) | PIX pago com o webhook ainda no endereço antigo: a compra fica "Paga" em até 30 minutos pela conciliação |

Cenários do cartão salvo detalhados em
[`specs/034-saved-card-checkout/quickstart.md`](../specs/034-saved-card-checkout/quickstart.md), os
da feature 035 em [`specs/035-plan-change-proration/quickstart.md`](../specs/035-plan-change-proration/quickstart.md)
e os da feature 038 em [`specs/038-payment-provider-neutrality/quickstart.md`](../specs/038-payment-provider-neutrality/quickstart.md). No
cenário 16, procure também o token devolvido pelo Sandbox nos logs da API: ele não deve aparecer.

Busca de vazamento depois dos testes com cartão (cenário 13), trocando pelo número do cartão de teste
usado:

```bash
kubectl -n avabot-homolog logs deploy/avabot-api | grep -E "5162306219378829|ccv|creditCard"
```

```sql
SELECT agent_purchase_id, payment_method, payment_status, card_brand, card_last4
FROM avabot_agent_purchases
WHERE card_last4 IS NOT NULL
ORDER BY created_at DESC
LIMIT 20;
```

Avisos recebidos e o resultado de cada um:

```sql
SELECT received_at, event, gateway_payment_id, outcome
FROM avabot_payment_events
ORDER BY received_at DESC
LIMIT 50;
```

---

## Limitações conhecidas

- **Trava de compra por processo.** A proteção contra o clique duplo (uma compra de tokens ou uma
  assinatura de cada vez por agente) é um semáforo em memória. Com várias réplicas da API, dois
  pedidos simultâneos que caiam em réplicas diferentes podem gerar duas cobranças; a verificação de
  compra ou assinatura pendente no banco reduz, mas não elimina, essa janela.
- **Rotina diária sem marca persistente.** A marca "já rodou hoje" fica na memória do processo. Se a
  API reiniciar depois das 06:00 UTC, ou se houver mais de uma réplica, a rotina diária roda de novo
  no mesmo dia. Os avisos de congelamento, os fins de assinatura e a volta ao Gratuito são protegidos pelo banco
  (`overdue_notices`, situação da assinatura), mas o email **`subscription-required` pode sair
  repetido** nesse dia.
- **Estorno de plano**: o agente vai para o Gratuito em `plan_renews_at`, e não para o plano anterior,
  porque não há histórico de assinaturas por plano.
- **Cotação manual**: `UsdBrlRate` só muda por deploy.
- **Tokenização em produção (feature 034)**: a tokenização de cartão
  (`POST creditCard/tokenizeCreditCard`) pode precisar ser **liberada pelo Asaas** na conta de
  produção. É um item de lançamento: confirmar no Sandbox e com o suporte do Asaas. Sem a liberação, a
  chamada falha (por exemplo, `403` ou `invalid_action`), e a compra **continua sem salvar** o cartão
  (`cardSaved = false`); nenhuma compra é bloqueada.
- **Um cartão por conta**: salvar outro substitui o anterior. Vários cartões salvos ficam para depois.
- **Crédito excedente do upgrade se perde (feature 035)**: quando o crédito passa do preço do plano novo
  menos R$ 5,00 (por exemplo, com uma renovação inteira aguardando o fim do período), o total fica no
  mínimo e o resto não vira saldo nem é devolvido; fica só um aviso no log. Uma renovação paga depois
  da criação da cobrança do upgrade não entra na cotação, mas é fechada sem aplicar na confirmação
  (registrada no log como não abatida).

---

## Referências

- Especificação: [`specs/032-asaas-payments/spec.md`](../specs/032-asaas-payments/spec.md)
- Decisões técnicas: [`research.md`](../specs/032-asaas-payments/research.md)
- Modelo de dados: [`data-model.md`](../specs/032-asaas-payments/data-model.md)
- Contratos: [API](../specs/032-asaas-payments/contracts/api.md) e [UI](../specs/032-asaas-payments/contracts/ui.md)
- Validação: [`quickstart.md`](../specs/032-asaas-payments/quickstart.md)
- Período de 30 dias, conta congelada e lotes de tokens:
  [`specs/033-plan-prices-token-expiry/spec.md`](../specs/033-plan-prices-token-expiry/spec.md)
  ([`research.md`](../specs/033-plan-prices-token-expiry/research.md),
  [`contracts/api.md`](../specs/033-plan-prices-token-expiry/contracts/api.md))
- Cartão salvo: [`specs/034-saved-card-checkout/spec.md`](../specs/034-saved-card-checkout/spec.md)
  ([`research.md`](../specs/034-saved-card-checkout/research.md),
  [`data-model.md`](../specs/034-saved-card-checkout/data-model.md),
  [`contracts/api.md`](../specs/034-saved-card-checkout/contracts/api.md),
  [`quickstart.md`](../specs/034-saved-card-checkout/quickstart.md))
- Pacotes de 2 milhões, crédito proporcional e renovação aguardando o fim do período:
  [`specs/035-plan-change-proration/spec.md`](../specs/035-plan-change-proration/spec.md)
  ([`research.md`](../specs/035-plan-change-proration/research.md),
  [`data-model.md`](../specs/035-plan-change-proration/data-model.md),
  [`contracts/api.md`](../specs/035-plan-change-proration/contracts/api.md),
  [`quickstart.md`](../specs/035-plan-change-proration/quickstart.md)); migração `PlanChangeProration`
- Provedor invisível, boleto pela API, webhook e secrets neutros:
  [`specs/038-payment-provider-neutrality/spec.md`](../specs/038-payment-provider-neutrality/spec.md)
  ([`research.md`](../specs/038-payment-provider-neutrality/research.md),
  [`data-model.md`](../specs/038-payment-provider-neutrality/data-model.md),
  [`contracts/api.md`](../specs/038-payment-provider-neutrality/contracts/api.md),
  [`contracts/ui.md`](../specs/038-payment-provider-neutrality/contracts/ui.md),
  [`quickstart.md`](../specs/038-payment-provider-neutrality/quickstart.md)); migração
  `NeutralPaymentGatewayNames`
- Planos e histórico de compras: [PLANS.md](PLANS.md)
- Emails: [EMAILS.md](EMAILS.md)
