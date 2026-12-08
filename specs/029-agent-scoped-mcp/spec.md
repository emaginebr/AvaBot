# Feature Specification: MCP por agente

**Feature Branch**: `029-agent-scoped-mcp`
**Created**: 2026-12-07
**Status**: Draft
**Input**: User description: "Alterações no MCP: o MCP não deve mais ser ligado à conta do usuário,
agora ele deve ser ligado ao agente. Então eu crio um token de acesso para o agente e não para o
usuário. Quem usa o token está vinculado ao agente e não ao usuário. O agente deve poder acessar o
próprio MCP. Ao acessar o agente dentro do dashboard, ele deve ter acesso a todas as funções do MCP
desse agente."

## Visão geral

Hoje o acesso pelo MCP é da **conta do usuário**: a chave é criada em "Minha conta", vale para todos
os agentes de que o usuário participa, e cada função recebe qual agente operar.

Com esta mudança, o acesso passa a ser do **agente**:

- **Token do agente**: o token é criado na área do agente e só opera aquele agente. Quem conecta um
  assistente de IA com esse token não precisa (nem consegue) escolher outro agente, e o acesso não
  depende de quem criou o token continuar no agente.
- **O próprio agente usa o MCP**: na conversa do painel (o chat flutuante do dashboard), o agente pode
  executar as funções do MCP sobre si mesmo. Quem está no painel pode, conversando, pedir "adicione
  este documento", "mostre as últimas conversas" ou "ligue o Power BI", e o agente faz.

## Clarifications

### Session 2026-12-07

- Q: As funções do MCP no chat do painel exigem plano com MCP? → A: Sim. Sem MCP no plano (Gratuito,
  Basic, Pro), o chat do painel só conversa; regra única para token e chat.
- Q: Alterações pedidas no chat do painel precisam de confirmação? → A: O agente pede confirmação na
  conversa antes de alterações irreversíveis; o resto executa direto.
- Q: O que acontece com as chaves MCP por conta existentes? → A: Deixam de funcionar na implantação.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Criar um token de acesso do agente (Priority: P1)

Um membro do agente abre a área MCP do agente no painel, cria um token com um nome ("Claude do
Rodrigo"), copia o valor exibido uma única vez e configura o assistente de IA com ele. A partir daí,
o assistente opera só aquele agente.

**Why this priority**: É a base da mudança: sem o token por agente, não existe MCP ligado ao agente.

**Independent Test**: Criar um token no agente A, conectar um cliente MCP e conferir que as funções
operam o agente A sem informar qual agente, e que nada do agente B aparece.

**Acceptance Scenarios**:

1. **Given** um membro de um agente com plano que inclui MCP, **When** ele cria um token com um nome,
   **Then** o valor completo aparece uma única vez, com instruções de conexão, e a lista de tokens do
   agente passa a mostrá-lo (nome, início do valor, quem criou, quando, último uso).
2. **Given** um token do agente A, **When** um assistente de IA chama qualquer função, **Then** a
   função opera o agente A, sem pedir nem aceitar a indicação de outro agente.
3. **Given** um token do agente A, **When** o assistente tenta ler ou alterar dados de outro agente,
   **Then** não há caminho para isso: as funções não recebem agente e as respostas só trazem dados do
   agente A.
4. **Given** um token ativo, **When** um membro o revoga, **Then** a próxima chamada com ele é recusada
   como "token inválido ou revogado".
5. **Given** um agente cujo plano não inclui MCP, **When** um membro abre a área MCP, **Then** vê a
   trava do plano (feature 028) e não consegue criar tokens.

---

### User Story 2 - O agente usa o próprio MCP na conversa do painel (Priority: P1)

No dashboard, com o agente selecionado, o membro abre o chat flutuante e pede, em linguagem natural,
ações de gestão do agente: listar documentos, adicionar um texto à base, ver as últimas conversas,
consultar o Power BI configurado, aprovar um pedido de acesso do WhatsApp. O agente executa as funções
do MCP sobre si mesmo e responde com o resultado.

**Why this priority**: É o segundo pedido explícito ("ao acessar o agente dentro do dashboard, ele deve
ter acesso a todas as funções do MCP desse agente") e entrega valor sem nenhuma configuração externa.

**Independent Test**: No chat do painel do agente A, pedir "quantos documentos você tem na base?" e
"adicione o texto X como documento Y", e conferir que a resposta reflete os dados do agente A e que o
documento aparece na tela Base de conhecimento.

**Acceptance Scenarios**:

1. **Given** o chat do painel do agente A, **When** o membro pede uma informação de gestão (documentos,
   conversas, configuração), **Then** o agente usa a função correspondente e responde com os dados do
   agente A.
2. **Given** o chat do painel, **When** o membro pede uma alteração (ex.: atualizar a descrição),
   **Then** a alteração é feita no agente A e aparece nas telas do painel.
3. **Given** o chat do painel, **When** o membro pede uma ação exclusiva do dono (ex.: suspender o
   agente) e ele não é o dono, **Then** o agente explica que só o dono pode fazer isso.
4. **Given** uma conversa pública (site, widget, Telegram, WhatsApp), **When** o visitante pede ações
   de gestão, **Then** o agente não tem essas funções e responde só com a base de conhecimento.
5. **Given** a troca de agente no dashboard, **When** o membro conversa com o novo agente, **Then** as
   funções operam o novo agente.

---

### User Story 3 - Passagem das chaves por conta para tokens por agente (Priority: P2)

Quem já usa o MCP com uma chave da conta precisa continuar sabendo o que fazer: a área de chaves da
conta deixa de criar chaves e orienta a criar tokens nos agentes.

**Why this priority**: Evita que integrações existentes quebrem sem aviso.

**Independent Test**: Com uma chave de conta criada antes da mudança, conferir o comportamento definido
em FR-012 e a orientação exibida em "Minha conta".

**Acceptance Scenarios**:

1. **Given** um usuário com chaves de conta, **When** ele abre "Minha conta", **Then** vê que o MCP
   agora é por agente, com link para a área MCP de cada agente.
2. **Given** uma chave de conta criada antes da mudança, **When** um assistente a usa, **Then** a
   chamada é recusada com a orientação de criar um token na área MCP do agente.

---

### Edge Cases

- **Membro removido**: quem criou o token deixa o agente; o token continua valendo, porque pertence ao
  agente. A lista mostra quem criou, para que os outros membros decidam revogar.
- **Agente suspenso**: as funções de gestão pelo token continuam (como no painel); o atendimento ao
  público continua suspenso.
- **Plano sem MCP** (após descer de plano): chamadas com tokens existentes são recusadas com a
  mensagem do plano; os tokens não são apagados e voltam a valer se o plano voltar a incluir MCP. O
  chat do painel perde as funções e só conversa (FR-010).
- **Confirmação pendente**: se a pessoa muda de assunto em vez de confirmar, a ação não é executada;
  uma confirmação nunca vale para outra ação.
- **Token de um agente em outro agente**: não existe; o token só conhece o próprio agente.
- **Funções que não fazem sentido para um agente**: criar agente e listar agentes da conta saem do MCP
  por token (FR-005).
- **Recursão no chat do painel**: a função "testar agente" não fica disponível ao próprio agente
  dentro do chat (evita o agente conversar consigo mesmo).
- **Ações exclusivas do dono pelo token**: o token não representa uma pessoa; suspender e reativar
  ficam só no painel (FR-008).
- **Consumo**: as rodadas do chat do painel que usam funções consomem tokens do agente como qualquer
  outra rodada (features 026/027); sem saldo, o chat responde a mensagem de saldo esgotado.
- **Credenciais**: nem o token nem o chat do painel leem ou gravam credenciais (chave do modelo,
  Power BI, Telegram, WhatsApp); continuam só "configurado/não configurado".

## Requirements *(mandatory)*

### Functional Requirements

**Token do agente**

- **FR-001**: Membros do agente MUST poder criar tokens de acesso MCP na área do agente, com um nome
  (1 a 100 caracteres); o valor completo é exibido uma única vez e só o hash é guardado.
- **FR-002**: Cada agente MUST ter no máximo 10 tokens ativos; acima disso, a criação é recusada com
  "Limite de 10 tokens ativos por agente.".
- **FR-003**: A lista de tokens do agente MUST mostrar nome, início do valor, quem criou, data de
  criação, último uso e situação; membros podem revogar qualquer token do agente.
- **FR-004**: Toda chamada com um token MUST operar exclusivamente o agente do token; as funções não
  recebem a indicação de agente e nenhuma resposta traz dados de outro agente.
- **FR-005**: O conjunto de funções do MCP por token MUST ser o atual menos as funções de conta
  (listar agentes, criar agente); "quem sou eu" passa a descrever o agente do token (nome, plano,
  recursos do plano) e o nome do token.
- **FR-006**: Chamadas com token de agente cujo plano não inclui MCP MUST ser recusadas com a mensagem
  padrão do plano (feature 028); os tokens permanecem e voltam a valer quando o plano volta a incluir
  MCP.
- **FR-007**: O token MUST continuar válido independentemente de quem o criou continuar membro; só a
  revogação o invalida.
- **FR-008**: Ações exclusivas do dono (suspender e reativar o agente) MUST NOT estar disponíveis pelo
  token.

**O agente usa o próprio MCP**

- **FR-009**: Na conversa do painel (canal Painel), o agente MUST ter disponíveis as funções do MCP
  sobre si mesmo — as mesmas do token (FR-005), exceto "testar agente" — executadas com as permissões
  da pessoa logada (ações exclusivas do dono só para o dono).
- **FR-010**: As funções do MCP no chat do painel MUST existir só quando o plano do agente inclui MCP
  (Business, Business + BI e Max). Nos demais planos o chat do painel só conversa; pedido de gestão
  recebe a explicação de que o plano não inclui o MCP e o plano mínimo.
- **FR-011**: No chat do painel, antes de uma alteração irreversível — remover documento, remover
  contato do WhatsApp, rejeitar pedido de acesso do WhatsApp, desvincular dataset do Power BI — o
  agente MUST descrever o que vai fazer e só executar depois que a pessoa confirmar na conversa;
  consultas e alterações reversíveis são executadas direto. A confirmação vale só para aquela ação.
- **FR-013**: Conversas públicas (site, widget, Telegram, WhatsApp) MUST NOT ter acesso às funções do
  MCP.
- **FR-014**: Nem o token nem o chat do painel MUST ler ou gravar credenciais; as respostas mostram só
  "configurado/não configurado".
- **FR-015**: Cada função executada pelo chat do painel ou pelo token MUST ficar registrada com o
  agente, a origem (token, com seu nome, ou chat do painel, com a pessoa) e o horário, para consulta
  na área MCP do agente.

**Passagem**

- **FR-012**: As chaves MCP por conta existentes MUST deixar de funcionar na implantação: chamadas com
  elas são recusadas com "Esta chave não vale mais: o MCP agora é por agente. Crie um token na área
  MCP do agente.". A lista delas some do painel.
- **FR-016**: "Minha conta" MUST deixar de criar chaves MCP e explicar que o acesso agora é por agente,
  com link para a área MCP de cada agente.

### Key Entities

- **Token de acesso do agente**: pertence a um agente; nome, início do valor, hash, quem criou, datas
  de criação, último uso e revogação, situação.
- **Registro de uso do MCP**: agente, função executada, origem (token ou chat do painel), autor (nome
  do token ou pessoa), sucesso ou erro, horário.
- **Chave MCP da conta** (existente): passa a ser legada; tratada conforme FR-012.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um membro cria um token e conecta um assistente de IA ao agente em menos de 3 minutos,
  sem informar o agente em nenhuma chamada.
- **SC-002**: Em 100% dos testes, um token do agente A não lê nem altera nenhum dado do agente B.
- **SC-003**: No chat do painel, pedidos de gestão comuns (listar documentos, ver conversas, adicionar
  um documento, atualizar a descrição) são concluídos na primeira tentativa em pelo menos 9 de 10
  casos.
- **SC-004**: Nenhuma conversa pública consegue executar uma função de gestão.
- **SC-005**: Revogar um token o invalida na chamada seguinte (sem atraso perceptível).
- **SC-006**: Nenhuma resposta do MCP ou do chat do painel contém credenciais.

## Assumptions

- Quem pode criar e revogar tokens: qualquer membro do agente (feature 023: membros têm acesso total,
  menos suspender/reativar e gerir membros).
- O token segue o formato e a segurança das chaves atuais (valor aleatório longo, só o hash guardado,
  exibido uma vez); o endereço do servidor MCP continua o mesmo.
- A regra de plano da feature 028 continua e vale também para o chat do painel: MCP só em planos com
  MCP (Business, Business + BI e Max).
- O corte das chaves de conta na implantação é aceito pelo usuário; a comunicação aos usuários é feita
  fora do sistema.
- O chat do painel é o chat flutuante do dashboard (canal Painel), já autenticado com a pessoa logada.
- As funções existentes mantêm nomes e comportamento, só deixam de receber o agente.
- O registro de uso guarda os últimos 90 dias.
- Não há mudança no atendimento ao público nem nas integrações (Telegram, WhatsApp, Power BI).
