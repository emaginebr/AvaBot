# Feature Specification: Pacote mínimo de tokens, upgrade com desconto proporcional e downgrade no fim do período

**Feature Branch**: `035-plan-change-proration`
**Created**: 2026-12-09
**Status**: Draft
**Input**: User description:
- "Não consegue vender nada menor que 5 reais pelo Asaas, então suba o pacote de compra de tokens de 1 milhão para 2 milhões."
- "Quando o usuário fizer um upgrade de plano, o sistema deve calcular a proporção do que foi usado e dar de desconto para o usuário adquirir o novo plano."
- "Quando o usuário fizer um downgrade de plano, o plano que foi pago deve ficar ativo até o período contratado. Depois dessa data deve cobrar o novo plano, aí sim ele passa a valer, retirando todos os benefícios que ele tinha no plano anterior."
- "Deve deixar claro os casos de upgrade e downgrade no wizard de pagamento."

## Contexto

O que existe hoje:
- **Pacotes de tokens:** 1, 5 e 10 milhões. O de 1 milhão custa menos de R$ 5,00, abaixo do valor mínimo
  de cobrança do provedor de pagamento, e por isso não pode ser vendido.
- **Upgrade e troca de mensal para anual:** cobram o valor cheio do plano novo, sem considerar o que
  ainda resta do período já pago.
- **Downgrade para outro plano pago:** já fica agendado para a renovação. Esta feature deixa explícito
  quando o plano novo passa a valer e o que acontece com os benefícios e os tokens do plano anterior.
- **Wizard de pagamento:** não diz claramente se a troca é um upgrade (cobrado agora, com efeito
  imediato) ou um downgrade (sem cobrança agora, com efeito no fim do período).

## Clarifications

### Session 2026-12-09

- Q: O desconto do upgrade é proporcional a quê? → A: aos dias restantes do período pago. Crédito = valor efetivamente pago pelo período × (dias restantes ÷ dias do período), arredondado para baixo no centavo. O dia da troca conta como usado. Ex.: Pro de R$ 199,00 pago há 10 dos 30 dias → crédito de R$ 132,66.
- Q (2026-12-09): Como contar os dias usados e restantes? → A: dias nunca contam de forma parcial. O dia do início e o dia da troca contam como usados por inteiro, mesmo com poucos minutos de uso. Usados = hoje − início + 1; restantes = dias do período − usados. O máximo de desconto é 29 de 30 dias no mensal e 359 de 360 no anual. Um período que ainda não começou (compra futura) tem todos os dias restantes, porque entra inteiro. Ex.: Pro de R$ 199,00 no 10º dia do período (10 de 30 usados) → 20 restantes, crédito de R$ 132,66; troca no mesmo dia da contratação → 29 restantes, crédito de R$ 192,36.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Pacote mínimo de 2 milhões de tokens (Priority: P1)

Na compra de tokens, os pacotes passam a ser **2, 5 e 10 milhões**. O pacote de 1 milhão deixa de
existir, porque o valor dele fica abaixo do mínimo de cobrança.

**Why this priority**: hoje o menor pacote falha na cobrança. A mudança é simples e remove um erro que o
usuário já encontra.

**Independent Test**: abrir a compra de tokens e conferir os pacotes 2, 5 e 10 milhões, com o de 2
milhões custando pelo menos R$ 5,00. Comprar o de 2 milhões e ver a cobrança criada.

**Acceptance Scenarios**:

1. **Given** a página "Tokens" ou o checkout de tokens, **When** o usuário escolhe o pacote, **Then** as opções são 2, 5 e 10 milhões, cada uma com o preço em reais.
2. **Given** o pacote de 2 milhões, **When** o usuário paga com PIX, boleto ou cartão, **Then** a cobrança é criada e, depois de paga, entra um lote de 2 milhões de tokens.
3. **Given** um link ou chamada antiga pedindo o pacote de 1 milhão, **When** a compra é enviada, **Then** é recusada com a mensagem "Pacote indisponível. Escolha 2, 5 ou 10 milhões de tokens.".

---

### User Story 2 - Upgrade com desconto proporcional (Priority: P1)

O dono do agente está no Pro, pagou o período, usou parte dele e quer subir para o Business. O checkout
mostra o preço do Business, um **desconto pelo que ainda resta do plano atual** e o valor final a pagar.
Depois do pagamento, o Business passa a valer na hora, com um período novo de 30 dias.

**Why this priority**: sem o desconto, o usuário paga duas vezes pelo mesmo período e evita o upgrade.

**Independent Test**: com o Pro no 10º dia do período (10 de 30 dias usados), fazer o upgrade para o Business e conferir no
checkout o desconto, o valor final e a explicação do cálculo. Pagar e conferir o plano novo e a
cobrança no valor final.

**Acceptance Scenarios**:

1. **Given** um plano pago com parte do período ainda não usada, **When** o dono escolhe um plano superior, **Then** o checkout mostra: o preço do plano novo, a linha "Crédito do plano atual (não usado)" com o valor em reais e a explicação do cálculo, e o "Total a pagar" já com o desconto.
2. **Given** o pagamento confirmado, **When** o upgrade é aplicado, **Then**:
   - o plano novo passa a valer na hora, com um período novo de 30 dias a partir da confirmação;
   - o lote de tokens do plano anterior é encerrado;
   - entra o lote cheio do plano novo;
   - a cobrança foi feita no valor com o desconto.
3. **Given** a troca de mensal para anual no mesmo plano ou num plano superior, **When** o dono confirma, **Then** o mesmo crédito proporcional é descontado do valor anual.
4. **Given** o upgrade a partir do Gratuito, ou de um plano sem período pago em vigor (conta congelada, por exemplo), **When** o checkout é montado, **Then** não há crédito e o valor é o cheio.
5. **Given** um desconto que deixaria o total abaixo de R$ 5,00, **When** o checkout é montado, **Then** o total é R$ 5,00, o mínimo de cobrança, e o resumo explica isso.
6. **Given** o checkout aberto e o pagamento feito mais tarde (PIX ou boleto), **When** o pagamento é confirmado, **Then** vale o valor mostrado e cobrado na criação da cobrança, sem recálculo.

---

### User Story 3 - Downgrade só no fim do período, depois de pago (Priority: P1)

O dono está no Business e escolhe o Pro. Nada é cobrado agora. O Business continua com todos os
recursos e tokens até o fim do período já pago. No vencimento, a cobrança do Pro é gerada; quando ela é
paga, o Pro passa a valer e os benefícios do Business saem: recursos que o Pro não tem e os tokens do
lote do Business.

**Why this priority**: é a regra que o usuário pediu, e evita perda de benefício antes do fim do período
pago.

**Independent Test**: com o Business pago, escolher o Pro. Conferir que nada é cobrado, que a página
mostra "Muda para Pro em {data}" e que o Business segue ativo. Simular o vencimento e o pagamento do Pro
e conferir o plano, os recursos e os tokens.

**Acceptance Scenarios**:

1. **Given** um plano pago em vigor, **When** o dono escolhe um plano pago menor, **Then** nada é cobrado agora, e a página mostra "Seu plano continua Business até {vencimento}. Depois, a cobrança do Pro (R$ {valor}) é gerada e ele passa a valer quando for pago."
2. **Given** o downgrade agendado, **When** o período pago termina, **Then** a cobrança é gerada com o valor do plano menor, com vencimento no fim do período.
3. **Given** a cobrança do plano menor paga, **When** o pagamento é confirmado, **Then**:
   - o plano menor passa a valer, com um período novo;
   - os recursos que ele não tem são desligados (as configurações ficam guardadas);
   - o lote de tokens do plano anterior termina, mesmo que ainda tivesse saldo;
   - entra o lote do plano novo.
   Os tokens comprados à parte continuam, cada um até a própria validade.
4. **Given** o fim do período sem pagamento do plano menor, **When** o vencimento passa, **Then** a conta fica congelada, como em qualquer plano vencido (feature 033). O plano anterior não continua valendo.
5. **Given** o downgrade agendado, **When** o dono escolhe de novo o plano atual antes do vencimento, **Then** o agendamento é desfeito.
6. **Given** a troca para o Gratuito, **When** o dono confirma, **Then** vale a regra atual: o plano pago vai até o fim do período e não há nova cobrança.

---

### User Story 4 - Upgrade e downgrade claros no wizard (Priority: P2)

Ao escolher um plano no wizard, o usuário vê, antes de pagar ou confirmar, que tipo de troca está
fazendo e o que acontece.

**Why this priority**: evita surpresa com a cobrança imediata no upgrade e com a data de efeito no
downgrade.

**Independent Test**: no wizard, escolher um plano maior, um menor, o mesmo plano com outro ciclo e o
Gratuito, e conferir o selo e o texto de cada caso.

**Acceptance Scenarios**:

1. **Given** um plano maior, **When** ele é escolhido, **Then** o resumo mostra o selo **"Upgrade"** e "Cobrança agora, com desconto do que resta do plano atual. O {plano novo} começa assim que o pagamento for confirmado."
2. **Given** um plano menor e pago, **When** ele é escolhido, **Then** o resumo mostra o selo **"Downgrade"**, "Sem cobrança agora", a data de efeito, o valor da próxima cobrança e a lista "Você vai perder: {recursos}; os tokens restantes do plano atual expiram na troca." O botão final passa a ser "Agendar troca para {data}", sem etapa de pagamento.
3. **Given** o mesmo plano com outro ciclo, **When** ele é escolhido, **Then** aparece "Troca para anual" (com cobrança e desconto, como no upgrade) ou "Troca para mensal" (agendada, como no downgrade).
4. **Given** o Gratuito, **When** ele é escolhido, **Then** aparece "Cancelar plano pago", com a data até a qual o plano atual vale e a lista do que será desligado.
5. **Given** o plano escolhido igual ao atual (mesmo ciclo), **When** o wizard é aberto, **Then** a opção aparece como "Plano atual" e não pode ser escolhida.

### Edge Cases

- **Upgrade com downgrade agendado**: escolher um plano maior desfaz o agendamento. O crédito é
  calculado sobre o plano em vigor.
- **Upgrade com cobrança pendente**: vale a regra atual (feature 032): uma assinatura já pendente
  bloqueia outra.
- **Plano anual em vigor**: o crédito considera o que resta do período anual pago, com o desconto
  anual que foi efetivamente pago.
- **Upgrade logo depois de pagar**: o crédito pode chegar perto do valor pago. O total respeita o
  mínimo de R$ 5,00.
- **Mudança de preço do catálogo**: o crédito usa o valor efetivamente pago pelo período em vigor, e
  não o preço atual do catálogo.
- **Período pago com desconto do upgrade anterior**: o crédito usa o valor efetivamente pago, e não o
  preço cheio.

## Requirements *(mandatory)*

### Functional Requirements

**Pacotes de tokens**

- **FR-001**: Os pacotes de tokens MUST ser 2, 5 e 10 milhões. O de 1 milhão MUST ser recusado com a
  mensagem da US1.
- **FR-002**: Nenhuma cobrança MUST ser criada abaixo de R$ 5,00, o mínimo do provedor de pagamento.

**Upgrade**

- **FR-003**: No upgrade (plano de ordem maior) e na troca de mensal para anual, o sistema MUST
  descontar do valor do plano novo o crédito do período em vigor não usado: valor efetivamente pago ×
  (dias restantes ÷ dias do período), arredondado para baixo no centavo. Os dias são inteiros, em datas
  de Brasília, e nunca contam de forma parcial: o dia do início e o dia da troca contam como usados
  (usados = hoje − início + 1; restantes = dias do período − usados). No anual, os dias do período são
  360. O máximo de dias restantes é 29 de 30 no mensal e 359 de 360 no anual. Um período pago que ainda
  não começou entra com todos os dias restantes.
- **FR-004**: O crédito MUST usar o valor efetivamente pago pelo período em vigor e MUST ser zero
  quando não há período pago em vigor (Gratuito, conta congelada, plano sem pagamento).
- **FR-005**: O total a pagar MUST ser o maior entre (valor do plano novo − crédito) e R$ 5,00.
- **FR-006**: O valor com o desconto MUST ser o cobrado e o registrado no histórico de compras, com o
  crédito aplicado visível na compra.
- **FR-007**: As renovações seguintes do plano novo MUST cobrar o valor cheio do ciclo; o desconto vale
  só para a primeira cobrança.
- **FR-008**: O upgrade MUST continuar valendo só na confirmação do pagamento, com o período novo
  contado a partir dela (feature 033).

**Downgrade**

- **FR-009**: O downgrade para outro plano pago (e a troca de anual para mensal) MUST ser agendado para
  o fim do período pago, sem cobrança imediata. Os recursos e os tokens do plano atual MUST continuar
  até lá.
- **FR-010**: No fim do período, a cobrança do plano menor MUST ser gerada. O plano menor MUST passar a
  valer só na confirmação desse pagamento. Nesse momento, os recursos que ele não tem MUST ser
  desligados, e o lote de tokens do plano anterior MUST terminar.
- **FR-011**: Sem o pagamento do plano menor, o agente MUST ficar congelado no vencimento (feature
  033). O plano anterior não continua.
- **FR-012**: Os tokens comprados à parte MUST continuar valendo até a própria validade em qualquer
  troca.

**Wizard**

- **FR-013**: O wizard MUST classificar a troca e mostrar o selo e o texto de cada caso da US4:
  Upgrade, Downgrade, Troca para anual, Troca para mensal, Cancelar plano pago, Plano atual.
- **FR-014**: No upgrade, o resumo MUST mostrar o preço do plano novo, o crédito com a explicação, o
  total e o efeito imediato na confirmação.
- **FR-015**: No downgrade, o wizard MUST mostrar a data de efeito, o valor da próxima cobrança e o que
  será perdido, e MUST trocar a etapa de pagamento pela confirmação "Agendar troca para {data}".
- **FR-016**: A página "Plano" MUST mostrar o downgrade agendado ("Muda para {plano} em {data}"), com a
  opção de desfazer.

### Key Entities

- **Pacote de tokens** (catálogo): 2, 5 e 10 milhões.
- **Compra de plano** (já existe): passa a registrar o valor cheio, o crédito aplicado e o valor
  cobrado.
- **Troca agendada** (já existe): plano e ciclo de destino e data de efeito, igual ao fim do período
  pago.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% dos pacotes de tokens oferecidos podem ser pagos. Nenhuma cobrança é recusada por
  valor abaixo do mínimo.
- **SC-002**: Num upgrade feito na metade do período, o valor cobrado é o preço do plano novo menos
  aproximadamente metade do valor pago, com diferença de no máximo R$ 0,01 em relação ao cálculo
  mostrado no checkout.
- **SC-003**: Num downgrade, o usuário mantém 100% dos recursos e tokens do plano atual até o fim do
  período pago, e nenhuma cobrança é feita antes dessa data.
- **SC-004**: Em todas as trocas de plano, o wizard mostra o tipo de troca, se há cobrança agora e a
  data de efeito antes da confirmação.

## Assumptions

- O mínimo de cobrança do provedor é R$ 5,00. O preço do pacote continua vindo da regra atual (US$ 0,90
  por milhão, convertido pela cotação fixa).
- O downgrade continua cobrando o plano menor pela assinatura existente na renovação (feature 032),
  agora com a garantia de que a troca só vale na confirmação desse pagamento.
- O crédito do upgrade não é devolvido em dinheiro e não vira saldo. Ele só reduz a cobrança do plano
  novo.
- O desconto não se aplica a pacotes de tokens.
- Ainda não há clientes em produção. Não há migração de compras antigas.
