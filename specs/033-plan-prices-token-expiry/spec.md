# Feature Specification: Novos preços, consultoria no Max e tokens de IA com validade

**Feature Branch**: `033-plan-prices-token-expiry`
**Created**: 2026-12-09
**Status**: Draft
**Input**: User description: "Altere os planos para: Gratuito e Basic continuam; Pro R$ 490 → R$ 199; Business R$ 990 → R$ 399; Business + BI R$ 1.990 → R$ 990; Max R$ 2.500 ganha o item 'Personalizável' (um consultor atende a conta e adapta a ferramenta às necessidades do cliente), com texto melhorado e uma dica explicativa, só no Max. Tokens: tirar o saldo da tela 'Modelos de IA' e criar o item de menu 'Tokens de IA', abaixo de 'Modelos de IA', com o saldo e a compra de tokens; tokens com validade de 30 dias por compra, expirados saem do total; os tokens do plano renovam na virada mensal do plano, após a confirmação do pagamento; tabela com os tokens recebidos do plano e comprados e suas datas de expiração; consumir primeiro os tokens de expiração mais próxima."

## Clarifications

### Session 2026-12-09

- Q: Como contam o período do plano e a validade dos tokens? → A: Não há virada mensal. O plano e os
  tokens (do plano e comprados) valem 30 dias a partir da confirmação do pagamento. Exemplo: plano
  contratado em 09/12/2026 vence em 08/01/2027, e os tokens do plano também. Sem pagamento até
  08/01, a conta fica congelada e o saldo do plano não é adicionado. Com pagamento em 12/01, o plano
  vale 30 dias a partir de 12/01.
- Q: O que significa "conta congelada"? → A: O agente para de responder em todos os canais (site,
  widget, Telegram, WhatsApp, MCP). O painel continua acessível, com aviso e botão de pagar.
  Configuração, base de conhecimento e tokens comprados ficam guardados, e tudo volta no pagamento.
- Q: Como fica o plano anual com períodos de 30 dias? → A: O anual cobre 12 períodos de 30 dias
  (360 dias), pagos de uma vez com 20% de desconto. A cada 30 dias entra um lote novo do plano, que
  vence em 30 dias. No fim dos 360 dias vem a próxima cobrança anual.
- Q: O que acontece com as assinaturas e os saldos que já existem? → A: Nada. Ainda não há clientes em
  produção. Não há migração nem regra de transição, e o que precisar será ajustado à mão.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Ver os novos preços e a consultoria do Max (Priority: P1)

Quem escolhe ou troca o plano de um agente vê os preços novos: Pro por R$ 199, Business por R$ 399 e
Business + BI por R$ 990 ao mês. Gratuito, Basic e Max mantêm os preços atuais. No Max aparece um item
a mais, **"Consultoria personalizada"**, com um ícone de ajuda. Ao passar o mouse, tocar ou focar no
ícone, aparece a explicação: "Um consultor da AvaBot acompanha a sua conta e adapta o agente às
necessidades do seu negócio: configuração, base de conhecimento, integrações e ajustes ao longo do
uso." Nenhum outro plano mostra esse item.

**Why this priority**: o preço é o que o cliente paga. Os preços antigos não podem continuar sendo
cobrados, nem na assinatura nova nem na renovação.

**Independent Test**: abrir a escolha de plano no cadastro do agente, a página de plano e o checkout.
Conferir os valores mensais e anuais de cada plano, o item no Max com a dica e a ausência do item nos
demais. Assinar o Pro e conferir que a cobrança é de R$ 199.

**Acceptance Scenarios**:

1. **Given** a escolha de plano no ciclo mensal, **When** o dono vê os cartões, **Then** os preços são Gratuito R$ 0, Basic R$ 120, Pro R$ 199, Business R$ 399, Business + BI R$ 990 e Max R$ 2.500.
2. **Given** o ciclo anual, **When** o dono vê os cartões, **Then** cada plano pago mostra o preço mensal com o desconto anual vigente (20%) e o total do ano calculado sobre o preço novo.
3. **Given** o cartão do Max, **When** o usuário passa o mouse, toca ou foca (pelo teclado) o ícone de ajuda de "Consultoria personalizada", **Then** a explicação aparece e some ao sair; um leitor de tela também a anuncia.
4. **Given** os cartões de qualquer outro plano, **When** o usuário os vê, **Then** o item "Consultoria personalizada" não aparece.
5. **Given** o dono assina o Business, **When** a cobrança é criada, **Then** o valor é R$ 399 no mensal ou o total anual com desconto sobre R$ 399.

---

### User Story 2 - Tokens de IA em página própria, com saldo e compra (Priority: P1)

No menu do agente, logo abaixo de "Modelos de IA", aparece o item **"Tokens de IA"**. A página mostra
o saldo disponível do agente (o total de tokens válidos) e o botão para comprar mais tokens, que segue
para o checkout já existente. A página "Modelos de IA" deixa de mostrar o saldo e a compra de tokens
e fica só com a escolha do modelo. Ela passa a ter um link para "Tokens de IA" quando o agente usa os
modelos da AvaBot.

**Why this priority**: separa a configuração do modelo do controle de consumo e compra, e é a base
das tabelas da US3.

**Independent Test**: selecionar um agente, abrir "Tokens de IA" pelo menu, ver o saldo e iniciar a
compra de um pacote. Abrir "Modelos de IA" e confirmar que o saldo e a compra não estão mais lá.

**Acceptance Scenarios**:

1. **Given** um agente selecionado, **When** o usuário abre o menu, **Then** "Tokens de IA" aparece imediatamente abaixo de "Modelos de IA".
2. **Given** a página "Tokens de IA", **When** ela carrega, **Then** mostra o saldo disponível total, quanto vem do plano e quanto vem de compras, e a data da próxima expiração.
3. **Given** o dono na página, **When** escolhe um pacote e clica em comprar, **Then** segue para o checkout de tokens e, ao confirmar o pagamento, o saldo da página aumenta.
4. **Given** um membro que não é o dono, **When** abre a página, **Then** vê o saldo e as tabelas, mas não o botão de compra, com a nota "Só o dono do agente pode comprar tokens.".
5. **Given** a página "Modelos de IA", **When** carrega, **Then** não mostra o saldo nem a compra de tokens.
6. **Given** um agente que usa modelos próprios (chave do usuário), **When** abre "Tokens de IA", **Then** a página avisa que os tokens valem só para os modelos da AvaBot e que o agente não os consome hoje. O saldo e a compra continuam disponíveis.

---

### User Story 3 - Tokens com validade e consumo pela expiração mais próxima (Priority: P1)

Cada entrada de tokens vira um **lote** com data de expiração. Não há virada mensal: tudo vale **30
dias a partir da confirmação do pagamento**.
- **Compra de pacote**: o lote vale 30 dias a partir da confirmação do pagamento.
- **Plano e tokens do plano**: cada pagamento confirmado abre um **período de 30 dias** do plano e
  credita um lote com a quota do plano, que vence junto com o período. Exemplo: um plano contratado
  em 09/12/2026 vence em 08/01/2027, e os tokens dele também.
- **Sem pagamento até o vencimento**: a conta fica **congelada** e nenhum lote novo do plano entra.
  Quando o pagamento é confirmado (por exemplo, em 12/01), começa um período novo de 30 dias a partir
  dessa data, com um lote novo do plano.

Quando a data chega, o que sobrou do lote fica **expirado** e sai do saldo. O consumo sai sempre do
lote válido que **expira primeiro**. A página "Tokens de IA" tem a tabela de lotes, com origem,
recebidos, usados, restantes, data de recebimento, data de expiração e situação.

**Why this priority**: é a regra de negócio nova que muda o saldo, a cobrança percebida e o bloqueio
por falta de tokens.

**Independent Test**: comprar um pacote e conferir o lote com expiração 30 dias depois. Consumir
tokens com dois lotes e conferir que o de expiração mais próxima é usado primeiro. Avançar a data
além da expiração e conferir que o lote aparece como expirado e sai do total.

**Acceptance Scenarios**:

1. **Given** uma compra de 5 milhões confirmada em 10/01 às 14h, **When** a tabela é aberta, **Then** há um lote "Compra", 5.000.000 recebidos, expiração em 09/02 às 14h (30 dias depois) e situação "Ativo".
2. **Given** o dono contrata o Business e o pagamento é confirmado em 09/12/2026, **When** a tabela é aberta, **Then** há um lote "Plano Business" de 3.000.000 com vencimento em 08/01/2027, a mesma data de vencimento do plano.
3. **Given** um lote do plano que expira em 15/02 e um lote comprado que expira em 09/02, **When** o agente consome tokens, **Then** o consumo sai primeiro do lote de 09/02.
4. **Given** um lote que chega à data de expiração com 800.000 restantes, **When** a data passa, **Then** o lote fica "Expirado", mostra os 800.000 como expirados e o saldo disponível cai em 800.000.
5. **Given** um plano que vence em 08/01 sem pagamento confirmado, **When** a data passa, **Then** a conta fica congelada e nenhum lote novo do plano entra.
8. **Given** a conta congelada desde 08/01, **When** o pagamento é confirmado em 12/01, **Then** o plano volta a valer por 30 dias a partir de 12/01 (vence em 11/02), e entra um lote novo do plano com a quota cheia e o mesmo vencimento.
6. **Given** todos os lotes esgotados ou expirados, **When** chega uma mensagem a um agente que usa os modelos da AvaBot, **Then** o agente responde a mensagem de indisponível de hoje.
7. **Given** um lote esgotado pelo consumo, **When** a tabela é aberta, **Then** ele aparece como "Esgotado", com usados igual a recebidos.

---

### Edge Cases

- **Resposta que começa com saldo e passa do restante**: a resposta termina inteira (regra atual). O
  excedente sai dos próximos lotes válidos, em ordem de expiração. Se não houver mais lotes, o
  excedente é perdoado e o saldo fica em zero, nunca negativo.
- **Upgrade no meio do período** (assinatura nova com valor cheio): na confirmação, o lote do plano
  antigo é encerrado e começa um período novo de 30 dias, com um lote da quota cheia do plano novo e o
  mesmo vencimento. Os lotes comprados não mudam.
- **Downgrade agendado, cancelamento ou troca para o Gratuito**: o lote do plano em vigor continua até
  a própria expiração. Não entra lote novo do plano quando não há mais período pago. Os lotes
  comprados não mudam.
- **Conta congelada**: o agente não responde em nenhum canal, mesmo com lotes comprados ativos. O
  painel continua acessível. Ao pagar, tudo volta. O dono ainda pode cancelar a assinatura ou trocar
  para o Gratuito: nesse caso o agente sai do congelamento e passa a funcionar como Gratuito.
- **Plano anual**: o pagamento cobre 360 dias (12 períodos de 30). O lote do 2º período entra no dia
  seguinte ao vencimento do 1º, e assim por diante, sem cobrança. O congelamento só acontece se a
  cobrança anual seguinte não for paga até o fim do 12º período.
- **Pagamento antecipado**: pago antes do vencimento, o período novo começa no dia seguinte ao fim do
  período atual, sem perder dias. O lote do período novo entra quando esse período começa.
- **Vencimento sempre em 30 dias**: o vencimento é a data de início mais 30 dias (09/12 → 08/01), e o plano vale até o fim do dia do vencimento,
  qualquer que seja o tamanho do mês. A próxima cobrança acompanha o vencimento, e um pagamento
  atrasado desloca as cobranças seguintes.
- **Expiração e consumo no mesmo instante**: um lote cuja data de expiração já passou não é consumido,
  mesmo que a expiração ainda não tenha sido registrada.
- **Estorno de uma compra de tokens**: o que resta do lote é retirado e o lote aparece como "Estornado".
  O que já foi consumido não é cobrado de volta.
- **Plano sem tokens** (Gratuito e Basic): não há lotes do plano. A página mostra "Este plano não
  inclui tokens. Compre tokens ou use modelos próprios."
- **Plano retirado do catálogo**: o agente que já está nele continua recebendo a quota do plano
  gravado.

## Requirements *(mandatory)*

### Functional Requirements

**Planos e preços**

- **FR-001**: O catálogo MUST ter estes preços mensais: Gratuito R$ 0, Basic R$ 120, Pro R$ 199,
  Business R$ 399, Business + BI R$ 990 e Max R$ 2.500. O que cada plano inclui não muda, exceto pelo
  FR-003.
- **FR-002**: O preço anual MUST continuar derivado do mensal com o desconto anual vigente (20%), em
  todas as telas e nas cobranças.
- **FR-003**: Só o Max MUST exibir o item "Consultoria personalizada", com um ícone de ajuda que mostra
  a explicação. A explicação MUST abrir no mouse, no toque e no foco do teclado, e ser anunciada por
  leitores de tela.
- **FR-004**: O item "Consultoria personalizada" MUST ser informativo. Ele não libera nem bloqueia
  nada no sistema e não entra na lista de recursos perdidos ao descer de plano.
- **FR-005**: O item e os preços novos MUST aparecer em todos os lugares que mostram planos: escolha
  de plano no cadastro, página de plano, checkout e emails que citam valores.
- **FR-006**: Não há regra de transição. Assinaturas, saldos e compras existentes (só em homologação)
  não são migrados, e o que precisar será ajustado à mão.

**Página "Tokens de IA"**

- **FR-008**: O menu do agente MUST ter o item "Tokens de IA" imediatamente abaixo de "Modelos de IA",
  visível para todos os membros do agente.
- **FR-009**: A página MUST mostrar o saldo disponível (a soma do que resta nos lotes ativos), separado
  em "do plano" e "comprados", e a próxima data de expiração com o quanto expira nela.
- **FR-010**: A página MUST oferecer a compra de pacotes de tokens só ao dono. Ela usa o checkout
  existente, com os mesmos pacotes e preços de hoje.
- **FR-011**: A página "Modelos de IA" MUST deixar de mostrar o saldo e a compra de tokens. Quando o
  agente usa os modelos da AvaBot, ela MUST mostrar um link para "Tokens de IA".
- **FR-012**: A página MUST ter a tabela de lotes, do mais recente para o mais antigo e paginada, com:
  origem ("Plano {nome}" ou "Compra"), tokens recebidos, usados, restantes
  (ou expirados), data de recebimento, data de expiração e situação (Ativo, Esgotado, Expirado,
  Estornado).
- **FR-013**: A tabela MUST destacar os lotes ativos que expiram nos próximos 7 dias.
- **FR-014**: Os outros lugares que mostram o saldo de tokens (como o Dashboard) MUST mostrar o saldo
  disponível pelas regras novas e levar à página "Tokens de IA".

**Validade, crédito e consumo**

- **FR-015**: Cada compra de tokens confirmada MUST gerar um lote com a quantidade do pacote e
  expiração 30 dias (720 horas) depois da confirmação do pagamento.
- **FR-016**: Cada pagamento confirmado de um plano pago MUST abrir um período de 30 dias. O período
  começa na confirmação, ou no dia seguinte ao fim do período em vigor se o pagamento for antecipado,
  e vence 30 dias depois do início (09/12 → 08/01); o plano vale até o fim do dia do vencimento. Renovação paga até o vencimento: o período seguinte começa no dia do vencimento (08/01 → vence 07/02), e o lote novo libera quando o anterior expira. Nos planos com tokens, o início do período MUST
  creditar um lote com a quota do plano e o mesmo vencimento.
- **FR-017**: A renovação mensal do saldo (dia 1 do calendário) e a virada mensal pelo dia do mês MUST
  deixar de existir. O plano e os tokens seguem só os períodos de 30 dias do FR-016.
- **FR-016a**: No ciclo anual, um pagamento confirmado MUST cobrir 12 períodos seguidos de 30 dias (360
  dias), com o desconto anual vigente. Cada período MUST creditar um lote com a quota do plano e o
  vencimento do período, sem nova cobrança. A próxima cobrança anual MUST vencer no fim do 12º
  período.
- **FR-017a**: Sem pagamento confirmado até o vencimento, a conta MUST ficar congelada, e nenhum lote
  novo do plano entra. O pagamento confirmado depois MUST abrir um período novo de 30 dias a partir da
  confirmação, com um lote novo do plano.
- **FR-017c**: Com a conta congelada, o agente MUST parar de responder em todos os canais (site,
  widget, dashboard público, Telegram, WhatsApp e MCP), com uma mensagem de indisponível ao visitante.
  O painel MUST continuar acessível aos membros e mostrar o aviso "Plano vencido em {data}. Pague para
  reativar o agente." com o botão de pagamento (só para o dono). Configuração, base de conhecimento,
  integrações e lotes comprados MUST ficar guardados e voltar a funcionar na confirmação do pagamento.
  Os lotes comprados continuam vencendo nas próprias datas durante o congelamento. O congelamento
  substitui a tolerância de 7 dias com queda para o Gratuito da feature 032.
- **FR-017b**: A data de vencimento do plano MUST aparecer na página de plano e na página "Tokens de
  IA". A próxima cobrança MUST acompanhar esse vencimento.
- **FR-018**: Um lote cuja data de expiração passou MUST deixar de contar no saldo e de ser consumido.
  O que restava fica registrado como expirado.
- **FR-019**: O consumo MUST sair do lote ativo com a expiração mais próxima. Na mesma data de
  expiração, o lote do plano vem antes do comprado.
- **FR-020**: Uma resposta que começou com saldo MUST terminar inteira. O excedente sai dos próximos
  lotes ativos pela ordem do FR-019. Sem lotes, o excedente é perdoado e o saldo nunca fica negativo.
- **FR-021**: Sem saldo disponível, o agente nos modelos da AvaBot MUST responder a mensagem de
  indisponível de hoje, em todos os canais.
- **FR-022**: Na confirmação de um upgrade (ou de uma troca de mensal para anual), o lote do plano
  anterior MUST ser encerrado. Um período novo de 30 dias MUST começar, com um lote da quota cheia do
  plano novo.
- **FR-023**: O estorno de uma compra de tokens MUST retirar o que resta do lote correspondente e
  marcá-lo como estornado.

- **FR-025**: A documentação de planos, tokens e pagamentos MUST refletir os preços, o item do Max, a
  página nova e as regras de validade.

### Key Entities

- **Plano**: chave, nome, preço mensal, desconto anual, quota mensal de tokens, recursos e, só no Max,
  o destaque "Consultoria personalizada" com o texto explicativo.
- **Lote de tokens**: pertence a um agente e tem origem (plano ou compra), referência à compra ou ao
  período do plano que o gerou, tokens recebidos, usados e expirados, data de recebimento, data de
  expiração e situação (ativo, esgotado, expirado, estornado).
- **Consumo**: cada rodada de uso nos modelos da AvaBot desconta tokens de um ou mais lotes, pela ordem
  de expiração.
- **Assinatura e compra** (já existem): a confirmação do pagamento é o gatilho que cria os lotes.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% das cobranças novas de Pro, Business e Business + BI geradas depois da mudança usam
  os preços R$ 199, R$ 399 e R$ 990 (ou o anual derivado deles).
- **SC-002**: Em todas as telas com planos, só o Max mostra "Consultoria personalizada", e a explicação
  abre no mouse, no toque e no teclado.
- **SC-003**: O dono encontra o saldo e compra tokens a partir do menu em até 3 cliques, sem passar por
  "Modelos de IA".
- **SC-004**: Nenhum token expirado é consumido nem contado no saldo. Depois da data de expiração, o
  lote deixa de contar em até 1 minuto.
- **SC-005**: Em todo consumo com mais de um lote ativo, o lote debitado primeiro é o de expiração mais
  próxima.
- **SC-007**: A soma de recebidos, usados, restantes e expirados na tabela de lotes bate com o saldo
  exibido em 100% dos agentes.

## Assumptions

- O nome exibido do item é "Consultoria personalizada", com o rótulo curto "Personalizável" onde
  faltar espaço, e o texto da dica é o da US1. A contratação e o agendamento com o consultor acontecem
  fora do sistema.
- Os preços dos pacotes de tokens (por milhão, cotação fixa e mínimo de cobrança) não mudam. Só passam
  a ter validade.
- A validade de 30 dias conta da confirmação do pagamento, não da criação da cobrança, coerente com o
  crédito só na confirmação.
- O lote do plano e o período do plano vencem juntos, 30 dias depois do início do período, contando o
  primeiro dia (09/12 → 08/01). O lote comprado vale 30 dias a partir da confirmação do pagamento.
- Não há email de aviso de expiração nesta feature. A tabela destaca os lotes que expiram em até 7
  dias.
- Os lotes expirados, esgotados e estornados continuam visíveis na tabela como histórico.
- Agentes com modelos próprios continuam sem consumir tokens. Os lotes deles expiram normalmente se
  não forem usados.
- A cotação fixa, o desconto anual e o mínimo de cobrança continuam na configuração, como hoje.
