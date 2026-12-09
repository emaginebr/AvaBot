# Research: Cartão de crédito salvo

**Feature**: 034-saved-card-checkout | **Date**: 2026-12-09

---

## R1. Como obter o token do cartão no Asaas

**Decision**: tokenizar **antes** de cobrar, com `POST /v3/creditCard/tokenizeCreditCard`, quando o
usuário marca "Salvar este cartão". A cobrança é feita **com o token** (`creditCardToken`), e não com o
cartão aberto. O token é gravado quando a cobrança é aceita, aprovada ou pendente (revisto em R10).
- Corpo da tokenização: `customer`, `creditCard` (holderName, number, expiryMonth, expiryYear, ccv),
  `creditCardHolderInfo` e `remoteIp`.
- Resposta: `creditCardNumber` (final), `creditCardBrand` e `creditCardToken`.
- Na recusa, o token não é gravado e fica sem uso.
- Se a tokenização falhar (por exemplo, `403` ou `invalid_action` porque o recurso não está habilitado
  na conta), a compra continua pelo caminho atual, com o cartão aberto, e a resposta traz
  `cardSaved: false` com a mensagem do Edge Case da spec.

**Rationale**: um único caminho para todos os fluxos.
- Pacote de tokens: cobrança avulsa.
- Assinatura nova e upgrade: assinatura com cartão.
- Troca do cartão da assinatura: `PUT subscriptions/{id}/creditCard`.

Os três aceitam `creditCardToken` no lugar de `creditCard` + `creditCardHolderInfo`. Ler o token da
resposta da cobrança só funcionaria na cobrança avulsa: a criação da assinatura não devolve o token
diretamente.

**Alternatives considered**:
- **Ler `creditCard.creditCardToken` da resposta do pagamento:** funciona só na cobrança avulsa e
  exigiria um segundo caminho para as assinaturas.
- **Tokenizar depois de aprovar:** o cartão aberto passaria duas vezes pelo Asaas, e a segunda chamada
  pode falhar depois de a compra já estar cobrada.

## R2. Onde e como guardar

**Decision**: tabela nova `avabot_user_saved_cards`, com no máximo uma linha por usuário (índice
único em `user_id`).
- O token fica cifrado com o `ISecretProtector` (AES-GCM, a mesma chave das credenciais de
  integrações), como exige a constitution para segredos novos.
- Também são gravados a bandeira, o final, o `asaas_customer_id` do momento e `created_at`.
- **Substituir** o cartão é um `UPSERT` na linha do usuário. **Remover** é `DELETE`: o token não fica
  guardado depois de removido.

**Rationale**: o cartão é da conta (spec, Assumptions). Uma tabela própria isola o segredo, deixa
`avabot_users` sem coluna sensível nova e permite vários cartões no futuro, bastando retirar o índice
único.

**Alternatives considered**: colunas em `avabot_users`. São mais simples, mas misturam um segredo com
o cadastro e dificultam a evolução para vários cartões.

## R3. Vínculo com o cliente do Asaas

**Decision**: o token só é usado se `saved_card.asaas_customer_id` for igual ao
`user.AsaasCustomerId` atual.
- `PaymentCustomerService`, ao trocar o CPF/CNPJ (e com ele o cliente no Asaas), apaga o cartão
  salvo (FR-012).
- Uma divergência encontrada na hora de cobrar também apaga o cartão e responde
  `saved_card_unavailable`.

**Rationale**: no Asaas, o token pertence ao cliente que o gerou. Usá-lo com outro cliente é recusado.

## R4. Contrato do pagamento

**Decision**: `PaymentInfo` ganha dois campos.
- `saveCard` (bool): vale só com `method = credit_card` e cartão aberto.
- `useSavedCard` (bool): `credit_card` sem `creditCard` e sem `creditCardHolder`.

Validação (FluentValidation, em `PaymentInfoValidator`):
- com `useSavedCard`, `creditCard` e `creditCardHolder` têm de vir vazios, e `saveCard` tem de ser
  falso;
- sem `useSavedCard`, a regra atual da feature 032 continua.

A resposta de checkout (`PaymentCheckoutInfo`) ganha `cardSaved` (bool ou nulo).

**Rationale**: muda pouco o contrato da feature 032 e serve igual para os quatro fluxos.

## R5. Proteção contra compra acidental e duplicada

**Decision**:
- A confirmação explícita é o botão "Pagar {valor} com {bandeira} •••• {final}". O CVV não é pedido,
  porque a cobrança com token do Asaas não o aceita.
- O clique duplo é contido pelas proteções da feature 032: botão desabilitado durante o envio, trava
  de compra por agente e idempotência da compra.
- Nenhuma rota nova de "compra rápida": o cartão salvo é só uma forma de pagamento nas rotas que já
  existem.

## R6. Sigilo do token

**Decision**: o token é tratado como dado de cartão.
- `CreditCardToken` nos DTOs do Asaas com `ToString()` mascarado.
- Os DTOs de saída nunca têm o token.
- `SensitivePayload` continua nas rotas de cartão.
- O `AsaasAppService` não loga corpo de requisição nem de resposta (como hoje). A resposta da
  tokenização é lida só para extrair os três campos.
- O teste de vazamento (`CardDataLeakTest`) passa a cobrir:
  - token nos logs;
  - token em respostas da API;
  - token sem cifrar no repositório.

## R7. Rotas novas

**Decision**:
- `GET me/saved-card`: autenticado; devolve `{ brand, last4, createdAt }` ou `null`.
- `DELETE me/saved-card`: autenticado; apaga e devolve 200 mesmo sem cartão.

Ficam no `PaymentController`, junto de `me/billing-profile`.

## R8. Frontend

**Decision**:
- **`CreditCardForm`** ganha a caixa "Salvar este cartão para as próximas compras" (desmarcada) e o
  aviso de substituição quando já há cartão salvo.
- **Componente novo `SavedCardOption`**:
  - mostra o cartão salvo selecionado e "Usar outro cartão";
  - fica dentro da forma "Cartão de crédito" em `CheckoutMethodStep` e `CheckoutPaymentStep`, e na
    `ChangeCardPage`;
  - com o cartão salvo, a etapa do pagador (`CheckoutPayerStep`) não pede dados do titular, porque o
    token já carrega esses dados.
- **Botão de pagar**: "Pagar {valor} com {bandeira} •••• {final}".
- **Recusa**: com o cartão salvo, a tela abre o formulário com a mensagem da US2.
- **`AccountPage`** ganha o cartão "Forma de pagamento", com confirmação inline (`InlineConfirm`).
- **Hook `useSavedCard`** e funções em `PaymentService.ts`.
- O ux-designer especifica `SavedCardOption`, a caixa "Salvar" e o cartão em "Minha conta".

## R9. Riscos

- **Habilitação em produção:** a tokenização pode precisar ser liberada pelo Asaas na conta de
  produção. É um item de lançamento: confirmar no Sandbox (quickstart) e com o suporte. Sem ela, a
  feature degrada para "não salva", e as compras continuam funcionando.
- **Validade do cartão:** o token de um cartão vencido é recusado só na cobrança (spec, Edge Cases).

## R10. Cobrança pendente e troca do cartão com o cliente da assinatura

**Contexto**: na primeira versão, o cartão só era gravado com a cobrança aprovada na hora. Com
`saveCard`, uma cobrança em análise de risco (`AWAITING_RISK_ANALYSIS`), pendente ou a primeira
cobrança de uma assinatura ainda não gerada respondia `cardSaved = false`, e o token se perdia, embora a
compra seguisse. Além disso, a troca do cartão da assinatura usava o cliente atual do usuário, que pode
não ser o da assinatura (CPF/CNPJ trocado depois de assinar), e o token só vale com o cliente que o
gerou.

**Decision (pendente)**:
- O cartão é salvo quando a cobrança é **aceita**: aprovada ou pendente. Só a recusa imediata (o
  Asaas recusa na criação) não salva. A resposta fica `cardSaved = true`, "Cartão salvo para as próximas
  compras.".
- A compra registra que salvou o cartão: coluna `avabot_agent_purchases.saved_card_on_purchase`
  (`boolean`, padrão `false`), gravada junto com a cobrança. Na assinatura nova ou no upgrade, é a compra
  da primeira cobrança.
- Se essa compra fechar depois **sem pagamento** (`PaymentApplyService.MarkAsync`: aviso
  `PAYMENT_REPROVED_BY_RISK_ANALYSIS` ou `PAYMENT_CREDIT_CARD_CAPTURE_REFUSED`, cobrança apagada,
  vencida ou cancelada, pelo webhook, pela conciliação ou pelo dono; e o cancelamento da assinatura
  pendente), o cartão salvo do comprador é apagado, **se ainda for o que ela salvou**.
- **Critério "ainda é o mesmo cartão"** (`SavedCardService.ForgetSavedByPurchaseAsync`), as duas
  condições juntas:
  1. `updated_at` do cartão ≤ `created_at` da compra. Ao salvar por uma compra, o `CommitAsync` grava
     `updated_at = created_at` da compra. Qualquer substituição posterior (outra compra, criada depois,
     ou a troca do cartão da assinatura, gravada com o relógio) deixa o `updated_at` maior. O `DELETE` é
     condicional no banco (`DeleteByUserIfNotUpdatedAfterAsync`), sem janela entre conferir e apagar.
  2. O final (e a bandeira, quando as duas pontas a têm) igual ao gravado na compra. Protege do caso raro
     de duas compras simultâneas do mesmo usuário, em agentes diferentes, gravarem o cartão fora de
     ordem.
- Uma compra paga **com** o cartão salvo (`useSavedCard`) e recusada depois não apaga nada (FR-008):
  ela não salvou o cartão.

**Decision (troca do cartão da assinatura)**:
- A API lê o cliente da assinatura no Asaas (`GET subscriptions/{id}`, campo `customer`), porque a
  `avabot_agent_subscriptions` não guarda esse id.
- **`useSavedCard`**: se o `asaas_customer_id` do cartão salvo for diferente do cliente da assinatura,
  `400` `saved_card_unavailable`, "O cartão salvo é de outro cadastro de pagador. Use outro cartão.". O
  cartão **não** é apagado: continua válido para o cliente atual.
- **`saveCard`**: tokeniza com o cliente da assinatura e troca o cartão. O cartão só é gravado se esse
  cliente for o `user.AsaasCustomerId` atual; senão (inclusive sem cliente atual), a troca segue e a
  resposta é `cardSaved = false`.
- A troca só salva se der certo, como antes.

**Rationale**: o token tokenizado é válido assim que a cobrança é aceita; perdê-lo na análise de risco
obrigava o usuário a redigitar o cartão sem motivo. Apagar o cartão quando a compra é reprovada evita
guardar um cartão que o Asaas não aceitou, sem afetar um cartão salvo depois.

**Alternatives considered**:
- **Guardar o token pendente e salvar só na confirmação (webhook)**: exigiria guardar o token fora do
  cartão salvo (outra tabela ou coluna na compra), com o mesmo cuidado de sigilo, por um ganho pequeno.
- **Coluna com o instante do salvamento na compra**: mais explícita, mas o `created_at` da compra já
  serve de marca e evita outra coluna.
- **Comparar só bandeira e final**: o mesmo cartão salvo de novo por outra compra seria apagado pela
  recusa da primeira.
- **Na troca do cartão, apagar o cartão salvo de outro cliente**: perderia um cartão válido para as
  compras novas.
