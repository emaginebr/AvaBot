# Feature Specification: Agentes compartilhados, convites e suspensão

**Feature Branch**: `023-agent-members-invites`
**Created**: 2026-12-06
**Status**: Draft
**Input**: User description: "Melhorias nos usuários: hoje cada agente pertence a um usuário; um agente
passa a ter N usuários, todos com acesso total; um usuário convida outro pelo email, escolhendo o
agente, e o convite gera um link copiável (nada é enviado por email); opção de suspender o agente
(deixa de funcionar, mas os dados continuam no banco); o agente mantém um dono, e só ele suspende;
a exclusão de agente, se existir, sai; o máximo permitido é suspender."

## Situação atual (levantamento)

- Cada agente tem **um único dono** (feature 016). Só o dono vê e gerencia o agente, no painel e
  pelas chaves MCP dele (feature 017). Outro usuário recebe "não encontrado".
- **A exclusão existe**: o botão "Excluir agente" fica no painel, na lista e nas configurações. A
  exclusão apaga de vez o agente com documentos, base de conhecimento, conversas e configurações. O
  MCP já não exclui.
- **A ativação/desativação existe**: o painel e a ferramenta MCP `definir_agente_ativo` alternam o
  agente entre ativo e inativo. Um agente inativo para de atender no site, no widget, no Telegram e
  no WhatsApp. Hoje quem faz isso é o dono, porque só ele tem acesso.

Esta feature transforma a desativação em **suspensão**, exclusiva do dono. Também remove a exclusão
e abre o agente para vários usuários.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Vários usuários gerenciam o mesmo agente (Priority: P1)

Uma pessoa que é membro de um agente vê esse agente na sua lista e o gerencia com acesso total, como
o dono faria: configurações, documentos, conversas, canais e Power BI. Isso vale para o painel e
para as chaves MCP dela. Os agentes que ela criou continuam sendo dela, como dona e primeira membro.

**Why this priority**: É a mudança estrutural que as demais histórias pressupõem. Sem ela, o convite
não tem efeito.

**Independent Test**: Associe um segundo usuário a um agente existente. Entre com esse usuário e
confira que o agente aparece na lista e que todas as telas e ações do agente funcionam, exceto
suspender.

**Acceptance Scenarios**:

1. **Given** um agente com dono A e membro B, **When** B abre a lista de agentes, **Then** o agente
   aparece, indicando que o dono é A.
2. **Given** B membro do agente, **When** B edita o prompt, envia um documento ou configura o
   Telegram, **Then** a ação é salva como se o dono a fizesse.
3. **Given** B membro do agente, **When** B usa uma chave MCP dele para listar e alterar agentes,
   **Then** o agente compartilhado aparece e pode ser alterado.
4. **Given** um usuário C sem vínculo com o agente, **When** C tenta acessá-lo pelo painel ou pelo
   MCP, **Then** recebe "não encontrado", como hoje.
5. **Given** agentes criados antes da feature, **When** a feature entra em produção, **Then** cada
   agente tem o dono atual como único membro, e ninguém perde nem ganha acesso.

---

### User Story 2 - Convidar outro usuário por link (Priority: P1)

Um membro do agente informa o email da pessoa e escolhe para qual agente é o convite. O sistema gera
um link de convite, que o membro copia e manda pelo canal que preferir. Nenhum email é enviado. Quem
recebe abre o link, entra (ou cria a conta) com aquele email e aceita o convite. A partir daí passa a
ser membro do agente.

**Why this priority**: É como o compartilhamento acontece na prática. Sem convite, só um ajuste
direto no banco daria acesso a mais alguém.

**Independent Test**: Como membro, gere um convite para um email e copie o link. Abra o link numa
sessão sem login, crie a conta com esse email, aceite e confira que o agente aparece na lista.

**Acceptance Scenarios**:

1. **Given** um membro do agente, **When** ele informa um email válido e escolhe o agente, **Then** o
   sistema gera um link de convite exibido com um botão de copiar, e nenhum email sai.
2. **Given** um link de convite válido, **When** quem o abre já está logado com o email convidado,
   **Then** vê o nome do agente e quem convidou, e ao aceitar vira membro.
3. **Given** um link de convite válido aberto sem login, **When** a pessoa entra ou cria a conta com o
   email convidado, **Then** volta ao convite e pode aceitá-lo.
4. **Given** um link aberto por uma conta com email diferente do convidado, **When** essa conta tenta
   aceitar, **Then** o aceite é recusado com uma mensagem clara.
5. **Given** um convite já aceito, cancelado ou expirado, **When** alguém abre o link, **Then** vê que
   o convite não é mais válido, sem detalhes do agente.
6. **Given** um membro, **When** ele abre a área de membros do agente, **Then** vê os convites
   pendentes (email, quem convidou, validade). Pode copiar o link de novo ou cancelar cada um.

---

### User Story 3 - Dono suspende e reativa o agente (Priority: P2)

O dono suspende o agente quando quer que ele pare de atender. O agente para de responder no site, no
widget, no Telegram e no WhatsApp, mas tudo continua guardado: documentos, conversas, configurações e
membros. O dono pode reativá-lo depois. Os outros membros veem que o agente está suspenso, mas não
podem suspender nem reativar.

**Why this priority**: Substitui a desativação atual com uma regra de permissão nova. É necessária
para retirar a exclusão sem deixar o dono sem saída.

**Independent Test**: Como dono, suspenda o agente. Confira que o chat público e os bots não
respondem e que os dados continuam no painel. Como membro não dono, confira que a opção não está
disponível. Reative como dono.

**Acceptance Scenarios**:

1. **Given** o dono de um agente ativo, **When** ele suspende o agente, **Then** o agente para de
   atender em todos os canais e aparece como "Suspenso" para todos os membros.
2. **Given** um agente suspenso, **When** um visitante abre o chat ou manda mensagem no
   Telegram/WhatsApp, **Then** o comportamento é o mesmo de hoje para agente inativo.
3. **Given** um membro que não é o dono, **When** ele tenta suspender ou reativar, pelo painel ou pelo
   MCP, **Then** a ação é recusada com a mensagem "Só o dono do agente pode suspendê-lo".
4. **Given** um agente suspenso, **When** o dono o reativa, **Then** ele volta a atender com os mesmos
   dados de antes.
5. **Given** um agente suspenso, **When** um membro abre o painel, **Then** ainda consegue ver e editar
   o agente; só o atendimento público fica parado.

---

### User Story 4 - Exclusão de agente deixa de existir (Priority: P2)

Nenhum usuário, nem o dono, consegue mais excluir um agente. O botão sai do painel e a operação deixa
de existir no sistema. O máximo que se faz é suspender.

**Why this priority**: Com vários usuários, um membro poderia apagar o trabalho de todos. É um pedido
explícito.

**Independent Test**: Confira que não há opção de excluir na lista nem nas configurações do agente, e
que nenhum caminho do sistema remove um agente.

**Acceptance Scenarios**:

1. **Given** qualquer usuário, **When** ele abre a lista ou as configurações de um agente, **Then**
   não há opção de excluir.
2. **Given** uma tentativa direta de excluir um agente pelo sistema, **When** ela é feita, **Then** a
   operação não existe e o agente continua intacto.

---

### User Story 5 - Gerenciar membros (Priority: P3)

Na área de membros do agente, qualquer membro vê a lista de quem tem acesso (nome, email, dono
marcado). O dono pode remover um membro. Um membro que não é o dono pode sair do agente.

**Why this priority**: Complementa o convite. Sem isso, um acesso dado por engano não teria como ser
revogado.

**Independent Test**: Com um agente de dois membros, confira a lista. Como dono, remova o outro
membro e confira que o agente sumiu da lista dele. Repita com o membro saindo por conta própria.

**Acceptance Scenarios**:

1. **Given** um agente com membros, **When** qualquer membro abre a área de membros, **Then** vê
   todos, com o dono identificado.
2. **Given** o dono, **When** ele remove um membro, **Then** esse membro perde o acesso imediatamente,
   no painel e no MCP.
3. **Given** um membro que não é o dono, **When** ele sai do agente, **Then** perde o acesso e o
   agente continua com os demais.
4. **Given** o dono, **When** ele tenta sair do agente ou ser removido, **Then** a ação é recusada,
   porque o agente precisa sempre de um dono.
5. **Given** um membro que não é o dono, **When** ele tenta remover outro membro, **Then** a ação é
   recusada.

---

### Edge Cases

- **Convite para quem já é membro**: o sistema recusa e avisa que a pessoa já tem acesso.
- **Dois convites pendentes para o mesmo email e agente**: não se cria um segundo. O sistema devolve
  o pendente, renovando a validade.
- **Email convidado diferente em maiúsculas/minúsculas ou com espaços**: a comparação ignora
  maiúsculas e espaços nas pontas.
- **Convite gerado por quem depois deixa de ser membro**: o convite pendente continua válido. Quem
  concede o acesso é o agente, não a pessoa.
- **Agente suspenso**: convites podem ser gerados e aceitos normalmente, porque a suspensão afeta só
  o atendimento.
- **Usuário desativado**: não aceita convites, não acessa agentes e não conta como membro ativo, como
  hoje no login.
- **Link adulterado ou inexistente**: mesma resposta de "convite inválido", sem revelar se o agente ou
  o email existem.
- **Sessões e canais em andamento quando o agente é suspenso**: as próximas mensagens já recebem o
  comportamento de agente inativo.

## Requirements *(mandatory)*

### Functional Requirements

**Membros**

- **FR-001**: Um agente MUST ter um conjunto de membros (um ou mais usuários) e exatamente um dono,
  que é sempre membro.
- **FR-002**: Todo membro MUST ter acesso total ao agente no painel e no MCP: ver, editar
  configurações, documentos, conversas, canais, Power BI e convidar. A única exceção é suspender ou
  reativar.
- **FR-003**: Usuários que não são membros MUST continuar recebendo "não encontrado" para o agente,
  como hoje.
- **FR-004**: Quem cria um agente MUST se tornar o dono e o primeiro membro dele.
- **FR-005**: Na entrada da feature, cada agente existente MUST ter o dono atual como único membro,
  sem mudar quem acessa o quê.
- **FR-006**: A lista de agentes MUST mostrar, para cada agente, se o usuário é o dono ou membro.
- **FR-007**: Qualquer membro MUST poder ver a lista de membros do agente (nome, email, dono
  identificado) e os convites pendentes.
- **FR-008**: Só o dono MUST poder remover um membro. Um membro que não é o dono MUST poder sair do
  agente. O dono MUST NOT poder sair nem ser removido.

**Convites**

- **FR-009**: Um membro MUST poder criar um convite informando o email da pessoa e escolhendo o
  agente entre os agentes de que é membro.
- **FR-010**: O convite MUST gerar um link exibido para cópia. O sistema MUST NOT enviar email.
- **FR-011**: O link MUST conter um código aleatório e não adivinhável. O código MUST NOT ficar
  legível no banco: guarda-se uma impressão para localizar o convite e uma cópia cifrada, para o
  membro poder copiar o link de novo enquanto o convite estiver pendente.
- **FR-012**: O convite MUST valer por 7 dias e ser de uso único. Qualquer membro do agente MUST
  poder cancelá-lo enquanto estiver pendente.
- **FR-013**: O aceite MUST exigir login com uma conta ativa cujo email seja o convidado (ignorando
  maiúsculas e espaços). Sem login, a página do convite MUST levar ao login ou ao cadastro e voltar
  ao convite depois.
- **FR-014**: Convites inválidos (inexistentes, expirados, cancelados ou já aceitos) MUST mostrar a
  mesma mensagem genérica, sem revelar o agente nem o email.
- **FR-015**: O sistema MUST recusar convites para quem já é membro e MUST NOT criar convites
  pendentes duplicados para o mesmo email e agente (FR-012 renova o existente).

**Suspensão e exclusão**

- **FR-016**: A ativação/desativação atual MUST passar a se chamar "suspender" e "reativar" no painel
  e no MCP, e MUST ser permitida só ao dono do agente.
- **FR-017**: Um agente suspenso MUST parar de atender em todos os canais (site, widget, Telegram,
  WhatsApp), como o agente inativo de hoje, e MUST manter todos os dados e membros.
- **FR-018**: Um agente suspenso MUST continuar visível e editável pelos membros no painel e no MCP,
  com o estado "Suspenso" indicado.
- **FR-019**: A exclusão de agente MUST ser removida do painel (lista e configurações) e do sistema.
  Nenhum caminho MUST apagar um agente.
- **FR-020**: As instruções do MCP para assistentes de IA MUST deixar de dizer que a exclusão é feita
  no painel e passar a dizer que agentes não são excluídos, só suspensos pelo dono.

### Key Entities

- **Agente**: ganha a noção de membros. Mantém o dono e o estado (ativo ou suspenso).
- **Membro do agente**: vínculo entre um usuário e um agente, com a data de entrada e quem convidou
  (quando veio de um convite).
- **Convite**: agente, email convidado, quem convidou, código (guardado de forma não reversível),
  validade, situação (pendente, aceito, cancelado, expirado), quem aceitou e quando.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um membro gera e copia um link de convite em menos de 30 segundos, a partir da área de
  membros.
- **SC-002**: Uma pessoa sem conta vai do link do convite ao agente na própria lista em menos de 2
  minutos.
- **SC-003**: 100% das ações disponíveis ao dono, exceto suspender/reativar e remover membros, também
  funcionam para um membro convidado.
- **SC-004**: Depois da suspensão, 100% das mensagens novas nos canais públicos recebem o tratamento
  de agente inativo, e 100% dos dados do agente continuam disponíveis no painel.
- **SC-005**: Zero agentes podem ser excluídos por qualquer caminho do sistema após a feature.
- **SC-006**: Após a migração, todos os agentes existentes têm exatamente um membro (o dono atual), e
  nenhum usuário perde nem ganha acesso.

## Assumptions

- Não há níveis de acesso além de "dono" e "membro". Os papéis com permissões finas ficam para depois.
- A transferência de posse (trocar o dono) está fora do escopo.
- O convite funciona para emails com ou sem conta. Quem não tem conta usa o cadastro aberto que já
  existe (feature 016).
- Os convites ficam no painel, não no MCP: as ferramentas MCP não criam nem aceitam convites. As
  ferramentas existentes passam a enxergar os agentes compartilhados.
- A validade de 7 dias é um padrão razoável e pode virar configuração depois.
- O atendimento de um agente suspenso segue exatamente o comportamento atual de agente inativo. Nada
  muda nas mensagens dos canais.
- Recursos por usuário que não são do agente, como as chaves MCP, continuam pessoais.
