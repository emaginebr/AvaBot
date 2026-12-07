# Feature Specification: Planos dos agentes

**Feature Branch**: `028-agent-plans`
**Created**: 2026-12-07
**Status**: Draft
**Input**: User description: "Criação de planos: ao criar um agente, deverá escolher um plano. Plano
gratuito (agente sempre se chama Ava, não altera a imagem, não recebe tokens, pode usar modelo próprio
ou da AvaBot comprando tokens avulsos, sem Telegram, WhatsApp, Power BI e MCP); Plano Basic R$ 120/mês
(nome e imagem livres, não recebe tokens, pode usar modelo próprio, sem Telegram, WhatsApp, Power BI e
MCP); Plano Max R$ 2.500/mês (nome e imagem livres, recebe tokens, pode usar modelo próprio, integra
Telegram, WhatsApp, Power BI e MCP). Crie mais planos no meio do caminho; a integração com Power BI
aumenta R$ 1.000. Crie descontos para pagamento anual. Não será implementado pagamento agora: ativou o
plano, já fica funcionando."

## Visão geral

Cada agente passa a ter um **plano**. O plano define o que o agente pode fazer: personalizar nome e
imagem, receber tokens mensais dos modelos da AvaBot e usar as integrações (Telegram, WhatsApp, Power
BI e MCP). O usuário escolhe o plano ao criar o agente e pode trocá-lo depois. Nesta fase não há
cobrança: o preço é exibido, mas escolher ou trocar o plano vale na hora.

### Catálogo de planos

| Plano | Mensal | Anual (por mês) | Nome e imagem | Tokens da AvaBot por mês | Telegram | WhatsApp | MCP | Power BI |
|---|---|---|---|---|---|---|---|---|
| Gratuito | R$ 0 | R$ 0 | fixos ("Ava" e imagem padrão) | 0 | não | não | não | não |
| Basic | R$ 120 | R$ 96 | livres | 0 | não | não | não | não |
| Pro | R$ 490 | R$ 392 | livres | 1.000.000 | sim | não | não | não |
| Business | R$ 990 | R$ 792 | livres | 3.000.000 | sim | sim | sim | não |
| Business + BI | R$ 1.990 | R$ 1.592 | livres | 5.000.000 | sim | sim | sim | sim |
| Max | R$ 2.500 | R$ 2.000 | livres | 10.000.000 | sim | sim | sim | sim |

Os planos Pro, Business e Business + BI são os "planos no meio do caminho" (clarificação Q1: A). O Business + BI é o Business com a integração Power BI, que soma R$ 1.000
ao preço mensal. O desconto anual é de 20% (equivale a pagar R$ 96/mês no Basic, por exemplo).

Todos os planos podem usar **modelos próprios** (a chave de API do usuário, sem consumir tokens da
AvaBot) e **modelos da AvaBot** (consumindo o saldo de tokens do agente). Qualquer plano pode receber
**tokens avulsos** para os modelos da AvaBot.

## Clarifications

### Session 2026-12-07

- Q: Quais planos ficam entre o Basic e o Max? → A: Pro R$ 490 (Telegram), Business R$ 990
  (Telegram, WhatsApp, MCP) e Business + BI R$ 1.990 (Business com Power BI, +R$ 1.000).
- Q: Quantos tokens mensais cada plano pago recebe? → A: Pro 1 milhão, Business 3 milhões,
  Business + BI 5 milhões, Max 10 milhões; Gratuito e Basic, zero.
- Q: Que plano recebem os agentes existentes? → A: todos ficam no Max.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Escolher o plano ao criar o agente (Priority: P1)

Ao criar um agente, o usuário vê os planos lado a lado (preço mensal e anual, o que cada um inclui),
escolhe um plano e o ciclo de cobrança (mensal ou anual) e conclui o cadastro. O agente nasce com as
regras do plano escolhido. No Gratuito, o nome do agente é "Ava" e o campo de nome não é editável.

**Why this priority**: sem plano no cadastro, nenhuma outra regra da feature tem onde se apoiar.

**Independent Test**: criar um agente em cada plano e conferir, na tela do agente, o plano exibido, o
nome (fixo "Ava" no Gratuito) e o saldo de tokens do mês.

**Acceptance Scenarios**:

1. **Given** um usuário logado na tela de novo agente, **When** ele abre o cadastro, **Then** vê todos
   os planos ativos com preço mensal, preço anual com desconto e a lista do que cada um inclui.
2. **Given** o plano Gratuito selecionado, **When** o usuário conclui o cadastro, **Then** o agente é
   criado com o nome "Ava" e a imagem padrão, sem campo de nome editável.
3. **Given** o plano Basic selecionado e um nome informado, **When** o usuário conclui o cadastro,
   **Then** o agente é criado com o nome informado e saldo de tokens do mês igual a zero.
4. **Given** um plano com tokens mensais, **When** o agente é criado, **Then** o saldo do mês corrente
   já é o valor do plano.
5. **Given** nenhum plano selecionado, **When** o usuário tenta concluir, **Then** o cadastro é recusado
   com a mensagem "Escolha um plano.".

---

### User Story 2 - Regras do plano aplicadas em todo o produto (Priority: P1)

O sistema impede, em todos os pontos de entrada (painel, API e ferramentas MCP), o que o plano não
permite: mudar nome ou imagem no Gratuito, configurar Telegram, WhatsApp ou Power BI e gerenciar o
agente pelo MCP quando o plano não inclui. No painel, o que não está no plano aparece bloqueado, com o
nome do plano que libera o recurso e um atalho para trocar de plano.

**Why this priority**: o plano só tem valor se as regras forem cumpridas; é o que separa os preços.

**Independent Test**: com um agente Basic, tentar configurar Telegram pelo painel e pela API e alterar o
agente por uma ferramenta MCP; as três tentativas são recusadas com a mesma explicação.

**Acceptance Scenarios**:

1. **Given** um agente no plano Gratuito, **When** o usuário tenta alterar o nome ou a imagem, **Then**
   a alteração é recusada com "O plano Gratuito não permite alterar o nome nem a imagem do agente.".
2. **Given** um agente cujo plano não inclui Telegram, **When** o usuário abre a página do Telegram,
   **Then** vê o recurso bloqueado com "Disponível a partir do plano Pro" e o botão "Trocar plano".
3. **Given** um agente cujo plano não inclui WhatsApp ou Power BI, **When** o usuário tenta configurar
   pela API, **Then** a resposta é recusada com uma mensagem que cita o plano necessário.
4. **Given** um agente cujo plano não inclui MCP, **When** uma ferramenta MCP tenta ler ou alterar esse
   agente, **Then** a ferramenta responde que o plano do agente não inclui o MCP; a listagem de agentes
   pelo MCP mostra o agente com o plano, sem permitir operá-lo.
5. **Given** um agente no plano Max, **When** o usuário configura Telegram, WhatsApp, Power BI e MCP,
   **Then** tudo funciona como hoje.

---

### User Story 3 - Trocar o plano de um agente (Priority: P2)

O dono do agente abre "Plano" no painel, vê o plano atual, o ciclo e a data de renovação, compara com
os outros planos e troca. A troca vale na hora, sem pagamento. Ao subir de plano, os recursos são
liberados e o saldo de tokens do mês passa a ser o do plano novo. Ao descer de plano, o sistema avisa o
que será desligado e pede confirmação.

**Why this priority**: sem troca de plano, um agente criado errado ou que cresceu fica preso.

**Independent Test**: subir um agente de Basic para Max e conferir que Telegram fica liberado e o saldo
muda; descer de volta e conferir o aviso e o desligamento das integrações.

**Acceptance Scenarios**:

1. **Given** um agente Basic, **When** o dono troca para o Max, **Then** as integrações ficam liberadas
   imediatamente e o saldo do mês passa a ser a cota do Max menos o que já foi consumido no mês.
2. **Given** um agente Max com Telegram e Power BI configurados, **When** o dono escolhe o Basic,
   **Then** o painel lista o que será desligado (Telegram, WhatsApp, Power BI, MCP) e só troca após a
   confirmação.
3. **Given** a troca para um plano sem uma integração já configurada, **When** a troca é confirmada,
   **Then** a integração para de funcionar (o bot do Telegram deixa de responder, o WhatsApp para, as
   ferramentas de Power BI saem do chat), mas a configuração fica guardada para quando o plano voltar.
4. **Given** um agente Max com nome e imagem próprios, **When** o dono troca para o Gratuito, **Then** o
   aviso informa que o agente passará a se chamar "Ava" com a imagem padrão; após confirmar, o nome e
   a imagem do agente mudam, e os anteriores voltam se ele sair do Gratuito.
5. **Given** um membro do agente que não é o dono, **When** ele abre "Plano", **Then** vê o plano atual
   mas não pode trocá-lo.

---

### User Story 4 - Comprar tokens avulsos (Priority: P2)

Quando o agente usa os modelos da AvaBot, o dono pode adicionar um pacote de tokens avulsos. Sem
pagamento nesta fase, o pacote é creditado na hora. Os tokens avulsos se somam ao saldo e são usados
depois dos tokens mensais do plano.

**Why this priority**: é o único jeito de os planos Gratuito e Basic usarem os modelos da AvaBot.

**Independent Test**: num agente Gratuito com saldo zero, adicionar um pacote e conversar no chat do
dashboard; a resposta sai e o saldo avulso diminui.

**Acceptance Scenarios**:

1. **Given** um agente Gratuito nos modelos da AvaBot sem saldo, **When** alguém conversa com ele,
   **Then** recebe "Sistema não disponível no momento. Tente novamente mais tarde." (regra da feature
   027).
2. **Given** a tela de Modelos de IA de um agente, **When** o dono escolhe um pacote de tokens e
   confirma, **Then** o saldo avulso aumenta na hora e o histórico registra o pacote, a data e quem
   adicionou.
3. **Given** um agente com saldo mensal e saldo avulso, **When** ele responde, **Then** o consumo sai
   primeiro do saldo mensal e só depois do avulso.
4. **Given** a virada do mês, **When** o saldo mensal é renovado, **Then** o saldo avulso que sobrou
   continua disponível.

---

### User Story 5 - Imagem do agente (Priority: P3)

Nos planos pagos, o dono envia uma imagem para o agente. Ela aparece no chat do site, no widget, no
chat do dashboard e na lista de agentes. No Gratuito, todos os agentes usam a imagem padrão da Ava.

**Why this priority**: personalização visível ao visitante; depende do plano, mas não bloqueia o resto.

**Independent Test**: enviar uma imagem num agente Basic e conferir que ela aparece no chat público.

**Acceptance Scenarios**:

1. **Given** um agente Basic, **When** o dono envia uma imagem PNG, JPG ou WebP de até 2 MB, **Then** a
   imagem passa a aparecer no chat do agente.
2. **Given** um arquivo de outro tipo ou maior que 2 MB, **When** o dono envia, **Then** o envio é
   recusado com a mensagem do limite.
3. **Given** um agente sem imagem enviada, **When** o chat abre, **Then** aparece a imagem padrão.

---

### Edge Cases

- Vários agentes Gratuitos na mesma conta se chamam "Ava"; o endereço público de cada um continua único.
- Troca de plano no meio do mês: o saldo mensal passa a ser a cota do plano novo menos o consumo do mês
  até ali (nunca negativo). Descer de plano não devolve nem cobra nada nesta fase.
- Troca do ciclo (mensal ↔ anual) sem mudar de plano: só muda o ciclo e a data de renovação.
- Um plano é retirado do catálogo: os agentes que já estão nele continuam com as mesmas regras, mas o
  plano não aparece mais para novos agentes nem para troca.
- Mudança de preço no catálogo não altera nada nos agentes existentes nesta fase (não há cobrança).
- Agente com Power BI configurado indo para um plano sem Power BI no meio de uma conversa: a conversa
  em andamento termina sem as ferramentas de Power BI a partir da próxima mensagem.
- Agente que usa modelos próprios não consome tokens; o plano não limita o uso dos modelos próprios.
- Chave MCP de um usuário com agentes em planos diferentes: a chave opera só os agentes cujo plano
  inclui MCP.

## Requirements *(mandatory)*

### Functional Requirements

**Catálogo**

- **FR-001**: O sistema MUST manter um catálogo de planos com, para cada plano: nome, preço mensal,
  percentual de desconto anual, tokens mensais dos modelos da AvaBot, se permite personalizar nome e
  imagem, e se inclui Telegram, WhatsApp, Power BI e MCP.
- **FR-002**: O catálogo inicial MUST ter os planos da tabela "Catálogo de planos".
- **FR-003**: O preço anual exibido MUST ser o preço mensal com o desconto anual aplicado (20% no
  catálogo inicial), mostrado como valor por mês e total do ano.
- **FR-004**: Planos MUST poder ser retirados do catálogo sem afetar os agentes que já estão neles.

**Cadastro e troca**

- **FR-005**: Criar um agente MUST exigir a escolha de um plano e de um ciclo (mensal ou anual).
- **FR-006**: No plano Gratuito, o nome do agente MUST ser sempre "Ava" e a imagem MUST ser a padrão.
- **FR-007**: A escolha ou troca de plano MUST valer imediatamente, sem pagamento.
- **FR-008**: Só o dono do agente MUST poder escolher ou trocar o plano; membros veem o plano atual.
- **FR-009**: Ao descer de plano, o sistema MUST listar o que será desligado e exigir confirmação.
- **FR-010**: Recursos desligados por troca de plano MUST parar de funcionar, mas a configuração MUST
  ficar guardada e voltar a valer se o agente voltar a um plano que inclua o recurso.
- **FR-011**: O sistema MUST registrar o histórico de planos do agente (plano, ciclo, data de início e
  quem trocou).
- **FR-012**: Cada agente MUST ter uma data de renovação conforme o ciclo (um mês ou um ano a partir da
  ativação); nesta fase ela é informativa.

**Regras de uso**

- **FR-013**: As regras do plano MUST valer no painel, na API e nas ferramentas MCP, com a mesma
  mensagem de recusa citando o plano mínimo que libera o recurso.
- **FR-014**: Telegram, WhatsApp e Power BI MUST só poder ser configurados e usados por agentes cujo
  plano os inclui; fora do plano, o bot do Telegram e o WhatsApp não respondem e o chat não oferece as
  ferramentas de Power BI.
- **FR-015**: Ferramentas MCP MUST só operar agentes cujo plano inclui MCP; a listagem MUST mostrar
  todos os agentes da conta com o plano de cada um.
- **FR-016**: No painel, recursos fora do plano MUST aparecer bloqueados com o plano mínimo e um atalho
  para trocar de plano.

**Tokens**

- **FR-017**: A cota mensal de tokens de cada agente (feature 027) MUST vir do plano; planos sem tokens
  têm cota zero.
- **FR-018**: O dono MUST poder adicionar pacotes de tokens avulsos a qualquer agente, creditados na
  hora; os pacotes disponíveis são 1 milhão, 5 milhões e 10 milhões de tokens.
- **FR-019**: O consumo MUST sair primeiro do saldo mensal e depois do avulso; o saldo avulso MUST não
  expirar na virada do mês.
- **FR-020**: Sem saldo mensal nem avulso, o agente nos modelos da AvaBot MUST responder "Sistema não
  disponível" (comportamento da feature 027).
- **FR-021**: O painel MUST mostrar separadamente o saldo mensal, o saldo avulso e o histórico de
  pacotes adicionados.

**Imagem**

- **FR-022**: Nos planos que permitem, o dono MUST poder enviar uma imagem (PNG, JPG ou WebP, até 2 MB)
  e removê-la.
- **FR-023**: A imagem do agente (ou a padrão) MUST aparecer no chat do site, no widget, no chat do
  dashboard e nas listas de agentes.

**Agentes existentes**

- **FR-024**: Na implantação, todos os agentes existentes MUST receber o plano Max, com ciclo mensal e
  renovação um mês após a implantação; o saldo do mês corrente passa a ser a cota do Max menos o
  consumo do mês até ali.

### Key Entities

- **Plano**: item do catálogo; nome, preço mensal, desconto anual, tokens mensais, permissões (nome e
  imagem, Telegram, WhatsApp, Power BI, MCP), ativo ou retirado, ordem de exibição.
- **Assinatura do agente**: o plano atual do agente, ciclo (mensal ou anual), data de início e de
  renovação; uma por agente, com histórico das anteriores.
- **Pacote de tokens avulsos**: quantidade, data e quem adicionou; soma ao saldo avulso do agente.
- **Saldo do agente**: saldo mensal (renovado pelo plano) e saldo avulso (acumulado), por agente.
- **Imagem do agente**: arquivo de imagem do agente; ausente = imagem padrão.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um usuário cria um agente escolhendo o plano em menos de 2 minutos.
- **SC-002**: 100% das tentativas de usar um recurso fora do plano são recusadas, no painel, na API e
  no MCP, com a mesma mensagem.
- **SC-003**: Uma troca de plano passa a valer em menos de 5 segundos, sem intervenção da equipe.
- **SC-004**: Depois de descer e voltar de plano, 100% das configurações de integração voltam a
  funcionar sem serem refeitas.
- **SC-005**: Um pacote de tokens avulsos é creditado e usável na mensagem seguinte.
- **SC-006**: Nenhum agente existente perde uma integração em uso no dia da implantação.

## Assumptions

- Não há pagamento, nota fiscal, cobrança recorrente nem bloqueio por falta de pagamento nesta fase;
  os preços são exibidos para quando a cobrança existir.
- O desconto anual é de 20% para todos os planos pagos.
- O plano é por agente (não por conta). Não há limite de agentes Gratuitos por conta.
- Pacotes de tokens avulsos: 1, 5 e 10 milhões de tokens, sem preço exibido nesta fase.
- Os nomes, preços e permissões dos planos ficam num catálogo que a equipe pode ajustar sem mudar o
  produto; a tela de administração do catálogo fica fora do escopo (ajuste por configuração).
- O nome "Ava" e a imagem padrão do Gratuito são os da marca AvaBot.
- A descrição, o prompt de sistema, a base de conhecimento e a coleta de dados do visitante não
  dependem do plano.
- O limite de tokens continua valendo só para os modelos da AvaBot (feature 027).

## Dependencies

- Feature 027: cota mensal de tokens, modelos da AvaBot e "Sistema não disponível".
- Feature 023: dono e membros do agente (quem pode trocar o plano).
- Feature 017: ferramentas MCP e chaves de acesso.
