# Feature Specification: Emails transacionais (MailerSend)

**Feature Branch**: `025-transactional-emails`
**Created**: 2026-12-06
**Status**: Draft
**Input**: User description: "implemente a skill dotnet-mailersend para implementar o envio de e-mail para: confirmar criação de conta; recuperação de senha; confirmar suspensão de agente; convite para administrar um agente; etc. Crie uma pasta com os templates dos emails"

## Contexto

Hoje o AvaBot não envia nenhum email:
- **Cadastro**: a conta é criada e já entra logada, sem confirmar o email (feature 016).
- **Senha esquecida**: não há recuperação. A tela de login diz "Esqueceu a senha? Fale com o
  suporte".
- **Convites**: geram um link que quem convida precisa copiar e enviar por conta própria (feature
  023).
- **Suspensão**: suspender um agente não avisa ninguém (feature 023).

Esta feature passa o AvaBot a enviar emails transacionais por um provedor de envio (MailerSend).
Os modelos dos emails ficam numa pasta própria do projeto, versionados, e podem ser editados sem
mexer na lógica.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Recuperar a senha esquecida (Priority: P1)

Quem esqueceu a senha clica em "Esqueci minha senha" no login e informa o email. Recebe um email com
um link de uso único e prazo curto, e com ele define uma senha nova, sem precisar do suporte.

**Why this priority**: hoje quem esquece a senha perde o acesso. É o email com mais impacto direto
e o que mais reduz pedidos ao suporte.

**Independent Test**: com uma conta existente, pedir a recuperação, abrir o link recebido, definir
uma senha nova e entrar com ela. A senha antiga deixa de funcionar.

**Acceptance Scenarios**:

1. **Given** uma conta ativa, **When** a pessoa pede a recuperação com o email dela, **Then** recebe
   um email com um link para definir a senha nova, válido por 1 hora.
2. **Given** um email que não tem conta, **When** alguém pede a recuperação, **Then** a tela mostra
   a mesma mensagem de sucesso ("se houver uma conta com este email, enviamos as instruções"), e
   nenhum email é enviado.
3. **Given** um link de recuperação já usado ou vencido, **When** é aberto, **Then** a tela diz que
   o link é inválido ou expirou e oferece pedir outro.
4. **Given** a senha redefinida pelo link, **When** a pessoa entra, **Then** só a senha nova
   funciona, e ela recebe um email avisando que a senha foi trocada.
5. **Given** vários pedidos seguidos para o mesmo email, **When** passam do limite, **Then** os
   pedidos extras são aceitos na tela, mas não geram mais emails dentro do intervalo de proteção.

---

### User Story 2 - Receber o convite por email (Priority: P1)

Quem convida alguém para administrar um agente continua recebendo o link para copiar, como hoje.
Agora, além disso, o convidado recebe um email com o nome do agente, quem convidou e o botão para
aceitar.

**Why this priority**: tira de quem convida o trabalho de enviar o link por conta própria. É o que
o usuário pediu na feature 023 e ficou de fora por falta de envio de email.

**Independent Test**: convidar um email, conferir que o email chega com o link certo e que aceitar
por ele funciona como pelo link copiado.

**Acceptance Scenarios**:

1. **Given** um membro convida `b@exemplo.com`, **When** o convite é criado, **Then**
   `b@exemplo.com` recebe um email com o nome do agente, o nome de quem convidou, a validade e o
   botão "Aceitar convite", que abre o mesmo link exibido no painel.
2. **Given** um convite pendente, **When** é renovado (convidar o mesmo email de novo), **Then** a
   validade é renovada e o email é reenviado com o mesmo link, que continua valendo, como na
   feature 023.
3. **Given** uma falha no envio, **When** o convite é criado, **Then** o convite e o link continuam
   valendo, e o painel avisa que o email não pôde ser enviado e que o link pode ser copiado.
4. **Given** um convite aceito, **When** o convidado entra no agente, **Then** quem convidou recebe
   um email avisando que o convite foi aceito.

---

### User Story 3 - Boas-vindas ao criar a conta (Priority: P2)

Ao criar a conta, a pessoa recebe um email de boas-vindas, com o link do painel e dicas para
criar o primeiro agente. É só um aviso: a conta já pode ser usada normalmente, sem confirmação.

**Why this priority**: dá um registro do cadastro e um ponto de partida. O cadastro funciona sem
ele, por isso fica atrás da US1 e da US2.

**Independent Test**: criar uma conta e conferir que o email de boas-vindas chega com o nome da
pessoa e o link do painel.

**Acceptance Scenarios**:

1. **Given** um cadastro novo, **When** a conta é criada, **Then** chega um email de boas-vindas
   com o nome da pessoa e o link do painel. A conta entra logada, como hoje.
2. **Given** uma falha no envio, **When** a conta é criada, **Then** o cadastro termina normalmente
   e a falha fica registrada.
3. **Given** contas criadas antes desta feature, **When** a feature entra no ar, **Then** nenhum
   email é enviado a elas.

---

### User Story 4 - Aviso de suspensão e reativação do agente (Priority: P2)

Quando o dono suspende ou reativa um agente, as pessoas com acesso a ele recebem um email com o
agente, quem fez a mudança e quando. É só um aviso: a suspensão continua imediata, como hoje, e
não depende de nenhuma confirmação por email.

**Why this priority**: os membros deixam de ser pegos de surpresa por um agente que parou de
atender, e o dono tem um registro. A suspensão já funciona sem isso.

**Independent Test**: suspender um agente com dois membros e conferir que os dois recebem o aviso.
Reativar e conferir o aviso de reativação.

**Acceptance Scenarios**:

1. **Given** um agente com dono e membros, **When** o dono o suspende, **Then** todos os membros,
   inclusive o dono, recebem um email dizendo que o agente foi suspenso, que parou de atender em
   todos os canais, que os dados foram mantidos e como reativar.
2. **Given** um agente suspenso, **When** o dono o reativa, **Then** os membros recebem um email
   dizendo que o agente voltou a atender.
3. **Given** uma falha no envio, **When** o agente é suspenso, **Then** a suspensão vale do mesmo
   jeito, e a falha fica registrada.

---

### User Story 5 - Outros avisos de acesso (Priority: P3)

Avisos curtos sobre mudanças de acesso. Cada um é enviado quando a ação acontece:

| Aviso | Quem recebe |
|---|---|
| Senha trocada (pela tela da conta ou pela recuperação) | o dono da conta |
| Removido de um agente | o membro removido |
| Um membro saiu do agente | o dono do agente |
| Convite aceito (US2) | quem convidou |

**Why this priority**: são complementos de segurança e de transparência. Nenhum fluxo principal
depende deles.

**Independent Test**: para cada aviso, executar a ação e conferir que o email chega a quem deve
recebê-lo, com o conteúdo certo.

**Acceptance Scenarios**:

1. **Given** uma troca de senha, **When** ela termina, **Then** o dono da conta recebe um aviso
   com data e hora e a orientação para recuperar a senha se não foi ele.
2. **Given** o dono remove um membro, **When** a remoção termina, **Then** o membro removido
   recebe um aviso com o nome do agente.
3. **Given** um membro sai do agente, **When** a saída termina, **Then** o dono recebe um aviso.

---

### User Story 6 - Modelos de email editáveis numa pasta do projeto (Priority: P2)

Todos os emails vêm de modelos guardados numa pasta própria do projeto. Cada modelo tem versão
visual e versão em texto puro, no visual do AvaBot (logo, cores, rodapé). Quem cuida do produto
ajusta textos e layout editando os modelos, sem mexer na lógica de envio.

**Why this priority**: o usuário pediu explicitamente. Sem os modelos, cada email ficaria espalhado
pelo código.

**Independent Test**: alterar o texto de um modelo, disparar o email correspondente e conferir que
o texto novo chega.

**Acceptance Scenarios**:

1. **Given** a pasta de modelos, **When** alguém a abre, **Then** encontra um modelo para cada
   email desta feature, cada um com o assunto, a versão visual e a versão em texto.
2. **Given** um modelo com um dado da pessoa (nome, nome do agente), **When** o email é montado,
   **Then** o dado aparece corretamente e nunca é interpretado como código. Um nome com `<script>`
   aparece como texto.
3. **Given** um modelo com um campo faltando, **When** o projeto é testado, **Then** o teste
   automatizado acusa o problema antes de chegar a produção.

---

### Edge Cases

- **Provedor de email fora do ar, sem cota ou sem configuração**:
  - nenhuma ação principal (cadastro, convite, suspensão, troca de senha) falha por causa do email.
    A falha é registrada, e a pessoa é avisada quando faz sentido (convite: "copie o link");
  - recuperação de senha: a tela mostra a mesma mensagem neutra, e a falha fica registrada para o
    suporte.
- **Ambiente sem envio configurado** (desenvolvimento local, testes): os emails não saem, mas o
  sistema registra que teria enviado, sem expor tokens no log.
- **Homologação**: os links dos emails apontam para `https://homolog.avabot.net`, nunca para
  produção.
- **Email digitado com maiúsculas ou espaços**: é normalizado, como no login.
- **Pedidos repetidos** de recuperação: há um limite por email e por intervalo, para não virar spam
  nem abuso de cota.
- **Conta desativada**: não recebe email de recuperação, e o pedido mostra a mesma mensagem neutra.
- **Agente com muitos membros**: o aviso de suspensão sai para cada membro individualmente. Um
  membro nunca vê o email dos outros.
- **Remetente**: os emails saem de um endereço do domínio do AvaBot, sem aceitar resposta, ou com
  um endereço de resposta de suporte, se configurado.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O sistema MUST enviar emails transacionais por um provedor de envio externo. A
  configuração (credencial e remetente) é própria de cada ambiente e nunca fica no repositório.
- **FR-002**: A tela de login MUST ter "Esqueci minha senha". O pedido de recuperação MUST:
  - responder sempre com a mesma mensagem neutra, exista ou não a conta;
  - enviar o link só para contas ativas.
- **FR-003**: O link de recuperação MUST:
  - ser de uso único e valer 1 hora;
  - invalidar os links anteriores da mesma conta quando um novo é gerado;
  - ser guardado de forma que um vazamento do banco não permita usá-lo.
- **FR-004**: Redefinir a senha pelo link MUST:
  - aplicar a mesma regra de senha do cadastro (mínimo de 8 caracteres);
  - invalidar o link;
  - liberar o bloqueio por tentativas de login daquele email;
  - enviar o aviso de senha trocada.
- **FR-005**: Pedidos de recuperação MUST ter limite por email: no máximo 3 emails por hora para o
  mesmo endereço.
- **FR-006**: Criar um convite (ou renovar um pendente) MUST enviar ao convidado um email com o
  agente, quem convidou, a validade e o link de aceite. O link copiável no painel continua existindo.
- **FR-007**: Uma falha no envio do convite MUST NOT desfazer o convite. O painel MUST informar se
  o email foi enviado ou não.
- **FR-008**: Aceitar um convite MUST avisar por email quem convidou.
- **FR-009**: Criar uma conta MUST enviar um email de boas-vindas, só de aviso: sem link de
  confirmação e sem qualquer restrição de uso da conta.
- **FR-010**: Os emails MUST ser apenas avisos, sem etapas de confirmação. A única exceção é a
  recuperação de senha, cujo link serve para definir a senha nova. Nenhuma ação (cadastro,
  suspensão, convite) espera um clique em email para valer.
- **FR-011**: Suspender ou reativar um agente MUST avisar por email todos os membros, incluindo o
  dono. A suspensão continua imediata.
- **FR-012**: O sistema MUST enviar os avisos da US5: senha trocada, membro removido (para o
  removido) e membro saiu (para o dono).
- **FR-013**: Todos os emails MUST vir de modelos guardados numa pasta própria do projeto, um por
  tipo de email. Cada modelo tem assunto, versão visual e versão em texto puro, no visual do
  AvaBot e em pt-BR.
- **FR-014**: Dados da pessoa ou do agente inseridos nos modelos MUST ser tratados como texto,
  nunca como código.
- **FR-015**: Os links dos emails MUST usar o endereço público do ambiente em que o sistema roda
  (produção ou homologação).
- **FR-016**: Uma falha de envio MUST NOT impedir a ação principal (exceto o que o FR-002 já
  define para a recuperação) e MUST ser registrada sem expor credenciais, tokens de link nem o
  conteúdo do email.
- **FR-017**: Cada email MUST ser enviado só ao seu destinatário. Avisos para vários membros são
  emails individuais.
- **FR-018**: A documentação MUST listar os emails, quando cada um é enviado, a pasta de modelos e
  como configurar o envio em cada ambiente.

### Key Entities

- **Modelo de email**: tipo (boas-vindas, recuperação, convite, suspensão etc.), assunto, versão
  visual, versão em texto e os campos que aceita (nome, agente, link, validade...).
- **Link de recuperação de senha**: conta, validade de 1 hora, uso único, guardado de forma
  irreversível.
- **Registro de envio**: tipo de email, destinatário, resultado (enviado ou falhou) e identificador
  do provedor. Serve para o suporte e não guarda o conteúdo do email.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Quem esqueceu a senha recupera o acesso sozinho em menos de 5 minutos, do pedido até
  entrar com a senha nova.
- **SC-002**: 100% dos pedidos de recuperação mostram a mesma resposta, exista ou não a conta.
- **SC-003**: O convidado recebe o email do convite em até 1 minuto, com um link que funciona igual
  ao link copiado.
- **SC-004**: 100% dos membros de um agente recebem o aviso quando ele é suspenso ou reativado.
- **SC-005**: Nenhuma ação principal (cadastro, convite, suspensão, troca de senha) deixa de
  funcionar por indisponibilidade do provedor de email.
- **SC-006**: Mudar o texto de um email exige editar só o modelo correspondente.
- **SC-007**: Pedidos de "fale com o suporte" por senha esquecida deixam de ser necessários. A
  mensagem sai da tela de login.

## Assumptions

- **Provedor**: MailerSend, conforme o pedido. A conta e o domínio de envio verificado
  (`avabot.net`) são providenciados pelo responsável. Sem eles, nada é enviado, e o sistema
  continua funcionando (FR-016).
- **Modelos**: ficam no próprio projeto, versionados, e o sistema monta o email antes de enviar.
  Não se usam modelos guardados no painel do provedor, porque o pedido é ter a pasta no projeto.
- **Idioma**: pt-BR, a mesma língua do painel.
- **Prazos**: recuperação em 1 hora; o convite mantém os 7 dias da feature 023.
- **Só avisos** (decisão do usuário, 2026-12-06): nenhum email confirma nada. O cadastro manda
  boas-vindas, sem confirmar o email, e a suspensão é imediata, com aviso aos membros.
- **Remetente**: algo como `AvaBot <nao-responda@avabot.net>`, configurável por ambiente.
- **Convite**: o email é um acréscimo. O link copiável continua, para quem quiser mandar por outro
  canal.
- **Fora do envio**: o chat público (visitantes dos agentes) não recebe email.

## Out of Scope

- Emails de marketing, newsletters ou envio em massa.
- Preferências de notificação (descadastrar avisos). Os avisos são transacionais e poucos.
- Notificações por outros canais (WhatsApp, Telegram, push).
- Confirmação do email da conta e confirmação de ações por email.
- Troca do email da conta.
- Edição dos modelos pelo painel.
