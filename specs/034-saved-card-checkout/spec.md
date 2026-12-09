# Feature Specification: Cartão de crédito salvo para compras sem redigitar

**Feature Branch**: `034-saved-card-checkout`
**Created**: 2026-12-09
**Status**: Draft
**Input**: User description: "No pagamento por cartão do Asaas, é necessário digitar o número do cartão toda vez que fizer uma compra? Não existe uma forma de armazenar um token desse cartão? Outras soluções de pagamento dão essa opção. Pode criar essa funcionalidade."

## Contexto

Hoje, cada compra com cartão no painel exige o cartão completo: pacote de tokens, assinatura nova e
upgrade. A renovação da assinatura já não pede o cartão, porque fica guardada no provedor de
pagamento. A feature 032 decidiu não guardar nada do cartão no AvaBot.

Esta feature permite que o dono da conta **salve o cartão**. O que fica guardado é uma referência
segura emitida pelo provedor de pagamento (o "token do cartão"), mais a bandeira e os 4 últimos
dígitos. Com isso, as próximas compras saem com um clique de confirmação.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Salvar o cartão ao pagar (Priority: P1)

Ao pagar com cartão no checkout, o usuário vê a opção **"Salvar este cartão para as próximas
compras"**, desmarcada por padrão. Se marcar e o pagamento for aprovado ou ficar em análise, o cartão fica salvo na conta
e aparece como "Mastercard •••• 8275".

**Why this priority**: sem salvar, não há o que reutilizar. É a base das outras histórias.

**Independent Test**: comprar um pacote de tokens com cartão marcando "Salvar este cartão" e
conferir, em "Minha conta", o cartão salvo com bandeira e final.

**Acceptance Scenarios**:

1. **Given** o checkout com cartão, **When** o formulário aparece, **Then** a opção "Salvar este cartão para as próximas compras" está visível e desmarcada.
2. **Given** a opção marcada, **When** o pagamento é aprovado ou fica em análise, **Then** o cartão fica salvo na conta com bandeira e os 4 últimos dígitos, e o usuário vê a confirmação "Cartão salvo para as próximas compras.".
3. **Given** a opção marcada, **When** o pagamento é recusado (na hora ou depois da análise), **Then** nada fica salvo: se o cartão foi salvo enquanto o pagamento estava em análise, ele é apagado quando a compra termina sem pagamento.
4. **Given** a opção desmarcada, **When** o pagamento é aprovado, **Then** nada é salvo, como hoje.
5. **Given** a conta já tem um cartão salvo, **When** o usuário paga com outro cartão marcando "Salvar", **Then** o novo cartão substitui o anterior, depois de um aviso no formulário: "Este cartão vai substituir o Visa •••• 2220 salvo.".

---

### User Story 2 - Comprar com o cartão salvo (Priority: P1)

Com um cartão salvo, o checkout já mostra **"Mastercard •••• 8275"** selecionado na forma de pagamento
"Cartão de crédito", com a opção "Usar outro cartão". O usuário revê o pedido e confirma com o botão
**"Pagar R$ 24,75 com Mastercard •••• 8275"**, sem digitar o cartão.

**Why this priority**: é o ganho que o usuário pediu, menos atrito em cada compra.

**Independent Test**: com o cartão salvo, comprar um pacote de tokens e assinar um plano sem digitar
dados do cartão. Conferir a cobrança aprovada e o crédito ou o plano aplicados.

**Acceptance Scenarios**:

1. **Given** um cartão salvo, **When** o usuário escolhe "Cartão de crédito" no checkout, **Then** o cartão salvo vem selecionado e o formulário do cartão fica oculto até ele clicar em "Usar outro cartão".
2. **Given** o cartão salvo selecionado, **When** o usuário clica em "Pagar {valor} com {bandeira} •••• {final}", **Then** a cobrança é feita no cartão salvo e o resultado aparece como numa compra normal: aprovado e aplicado, ou recusado.
3. **Given** uma compra de pacote de tokens, uma assinatura nova, um upgrade ou a troca do cartão da assinatura, **When** há cartão salvo, **Then** todos esses fluxos aceitam o cartão salvo.
4. **Given** o cartão salvo é recusado (vencido, sem limite ou cancelado), **When** a compra falha, **Then** o usuário vê "O cartão salvo foi recusado. Use outro cartão.", com o formulário aberto, e o cartão salvo continua salvo.
5. **Given** a confirmação, **When** o usuário clica duas vezes, **Then** só uma cobrança é feita.

---

### User Story 3 - Ver e remover o cartão salvo (Priority: P2)

Em **"Minha conta"**, o cartão **"Forma de pagamento"** mostra o cartão salvo (bandeira, final e data em
que foi salvo) e o botão **"Remover cartão"**. Sem cartão salvo, mostra "Nenhum cartão salvo. Você
pode salvar um cartão ao pagar com cartão de crédito."

**Why this priority**: o usuário precisa de controle sobre um dado de pagamento, mas isso não bloqueia
a compra.

**Independent Test**: remover o cartão salvo em "Minha conta" e conferir que o checkout volta a pedir o
cartão completo.

**Acceptance Scenarios**:

1. **Given** um cartão salvo, **When** o usuário abre "Minha conta", **Then** vê "{bandeira} •••• {final}, salvo em {data}" e "Remover cartão".
2. **Given** o usuário clica em "Remover cartão", **When** confirma no próprio cartão ("Remover o cartão salvo? As assinaturas já ativas continuam cobrando no cartão delas."), **Then** o cartão deixa de existir na conta e o checkout volta a pedir o cartão completo.
3. **Given** uma assinatura ativa que usa esse cartão, **When** o cartão salvo é removido, **Then** a assinatura continua sendo cobrada normalmente. Para mudar isso, o usuário troca o cartão da assinatura.

---

### Edge Cases

- **Agentes de que o usuário é só membro**: o cartão salvo pertence à conta e só o dono do agente paga.
  O cartão salvo só aparece no checkout dos agentes de que o usuário é dono.
- **Dados do titular**: o cartão salvo usa os dados de pagador (CPF/CNPJ) da conta. Se o usuário trocar
  o CPF/CNPJ de pagador, o cartão salvo é removido, porque está ligado ao pagador antigo.
- **Provedor recusa salvar**: se o provedor não devolver a referência do cartão (por exemplo, recurso
  não habilitado na conta), a compra segue aprovada, nada é salvo, e o usuário vê "Não foi possível
  salvar o cartão. A compra foi concluída normalmente."
- **Cartão salvo com validade passada**: a validade não é guardada, então a recusa só aparece na
  cobrança (cenário 4 da US2).
- **Troca do cartão de uma assinatura de outro cadastro de pagador**: se a assinatura foi feita com
  outro CPF/CNPJ, o cartão salvo não pode ser usado nela ("O cartão salvo é de outro cadastro de
  pagador. Use outro cartão."), e o cartão salvo continua salvo.
- **Ambientes**: um cartão salvo em homologação (ambiente de testes) não existe em produção, e
  vice-versa.
- **PIX e boleto**: não mudam.

## Requirements *(mandatory)*

### Functional Requirements

**Salvar**

- **FR-001**: O formulário de cartão do checkout MUST ter a opção "Salvar este cartão para as próximas
  compras", desmarcada por padrão, em todos os fluxos com cartão: pacote de tokens, assinatura nova,
  upgrade e troca do cartão da assinatura.
- **FR-002**: Com a opção marcada e o pagamento aprovado ou em análise (apagado se a compra terminar sem pagamento), o sistema MUST guardar só a referência do
  cartão emitida pelo provedor, a bandeira, os 4 últimos dígitos e a data. Número, validade e código de
  segurança MUST continuar sem ser guardados nem registrados em log, como na feature 032.
- **FR-003**: A referência do cartão MUST ser guardada cifrada e nunca devolvida pela API, registrada
  em log ou enviada ao navegador. Para o usuário, o cartão salvo aparece só como bandeira e final.
- **FR-004**: Cada conta MUST ter no máximo um cartão salvo. Salvar outro substitui o anterior, com o
  aviso do cenário 5 da US1.

**Usar**

- **FR-005**: Com cartão salvo, o checkout com cartão MUST vir com o cartão salvo selecionado e
  oferecer "Usar outro cartão".
- **FR-006**: A compra com o cartão salvo MUST exigir uma ação explícita de confirmação, o botão "Pagar
  {valor} com {bandeira} •••• {final}", na etapa de pagamento depois da revisão do pedido.
- **FR-007**: A cobrança com o cartão salvo MUST seguir as mesmas regras da compra com cartão da
  feature 032: aplicação só na aprovação, histórico, emails, uma única cobrança por confirmação e
  idempotência.
- **FR-008**: Na recusa com o cartão salvo, o sistema MUST manter o cartão salvo, mostrar a mensagem do
  cenário 4 da US2 e abrir o formulário para outro cartão.
- **FR-009**: Só o dono do agente MUST poder pagar com o cartão salvo da própria conta, e só nos agentes
  de que é dono.

**Gerenciar**

- **FR-010**: "Minha conta" MUST mostrar o cartão salvo (bandeira, final, data) com "Remover cartão" e
  confirmação no próprio cartão, sem diálogo modal.
- **FR-011**: Remover o cartão MUST apagar a referência guardada. As assinaturas ativas não mudam.
- **FR-012**: Trocar o CPF/CNPJ de pagador da conta MUST remover o cartão salvo.
- **FR-013**: O histórico de compras MUST continuar mostrando "Cartão •••• {final}" nas compras pagas
  com o cartão salvo.
- **FR-014**: A documentação de pagamentos MUST ser atualizada: a regra "nenhum dado de cartão
  guardado" passa a "só a referência cifrada do cartão, a bandeira e o final, com consentimento".

### Key Entities

- **Cartão salvo**: pertence a uma conta (usuário). Tem a referência cifrada do provedor, a bandeira, os 4
  últimos dígitos, o cliente de pagamento a que está ligado e a data de criação. No máximo um por
  conta.
- **Compra** (já existe): passa a registrar se foi paga com o cartão salvo. Bandeira e final continuam
  como hoje.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Com o cartão salvo, uma compra de pacote de tokens sai em até 2 cliques depois da escolha
  do pacote (forma de pagamento já selecionada + confirmar), sem digitar nenhum dado.
- **SC-002**: 0 ocorrências de número, validade ou código de segurança do cartão, e 0 ocorrências da
  referência do cartão, em banco (exceto a referência cifrada), logs, respostas da API ou no navegador.
  A verificação é feita por teste automatizado.
- **SC-003**: 100% das compras com o cartão salvo geram no máximo uma cobrança por confirmação, mesmo com
  clique duplo.
- **SC-004**: Depois de remover o cartão, nenhuma compra nova consegue usá-lo.
- **SC-005**: Nenhum cartão é salvo sem a opção marcada pelo usuário.

## Assumptions

- O provedor de pagamento (Asaas) oferece a referência reutilizável do cartão, tanto na primeira
  cobrança quanto numa operação própria. Em produção, o recurso pode precisar ser habilitado pelo
  provedor. Isso será confirmado no Sandbox e com o suporte antes do lançamento; sem o recurso, a
  compra continua funcionando sem salvar (Edge Cases).
- A confirmação explícita (FR-006) basta como proteção contra compra acidental. Não pedimos o código de
  segurança de novo, porque a cobrança pela referência do provedor não o aceita.
- Um cartão por conta cobre o caso de uso atual. Vários cartões salvos ficam para depois.
- O cartão salvo é do usuário (conta), não do agente, porque os dados de pagador já são da conta
  (feature 032).
- Não há expiração automática do cartão salvo. Ele vale até ser removido, substituído ou recusado pelo
  emissor (e, mesmo recusado, continua salvo até o usuário removê-lo).
