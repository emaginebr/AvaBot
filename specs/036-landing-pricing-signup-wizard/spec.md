# Feature Specification: Preços na página principal, cadastro com confirmação de e-mail e wizard do primeiro agente

**Feature Branch**: `036-landing-pricing-signup-wizard`
**Created**: 2026-12-09
**Status**: Draft
**Input**: User description: "Inclua a tabela de preço na página principal tb, a página está dando muita rolagem, diminua isso. Use o agente ux-designer. A página de cadastro na página principal deve mandar para um wizard que deve fazer o cadastro completo, confirmação de email e pagamento." Revisão do usuário: "A tabela de preço vai direcionar para o cadastro de usuário. A spec deve incluir o passo de confirmação de email no cadastro de usuário. Já dentro do dashboard, quando não existir nenhum agente vinculado à conta do usuário, entra em um wizard de cadastro do agente com as opções Dados Básicos → Selecionar Plano → Pagamento."

## Contexto

**Página principal.** Tem cinco seções longas (abertura, demonstração do WhatsApp, demonstração do
Telegram, recursos e personalização do agente), não tem tabela de preços e exige muita rolagem.

**Cadastro.** É um formulário simples (nome, e-mail e senha) que entra direto no painel, sem confirmar o
e-mail.

**Painel sem agente.** Quem não tem agente cai num painel vazio. O plano é de cada agente, então escolher
o plano e pagar só faz sentido depois que o agente existe.

**O que esta feature faz:**
1. Reorganiza a página principal: mais curta e com a tabela de preços, cujas ações levam ao cadastro.
2. Acrescenta ao cadastro a confirmação do e-mail por código.
3. No painel, quando a conta não tem nenhum agente vinculado, abre um wizard de criação do primeiro
   agente: **Dados básicos → Selecionar plano → Pagamento**.

O desenho das telas fica com o `ux-designer`.

## Clarifications

### Session 2026-12-09

- Q: O plano é de cada agente. Onde o plano é escolhido e pago? → A: o cadastro do usuário só cria a conta
  e confirma o e-mail. No painel, uma conta sem nenhum agente vinculado entra no wizard do agente (Dados
  básicos → Selecionar plano → Pagamento). A tabela de preços da página principal leva ao cadastro do
  usuário.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Página principal mais curta e com preços (Priority: P1)

O visitante entende o produto, vê os planos e os preços e chega ao cadastro sem rolar demais.

**Why this priority**: os preços são a informação que falta para decidir, e a página atual cansa antes do
fim.

**Independent Test**: abrir a página principal num notebook (1366×768) e num celular (390 px), contar as
telas de rolagem e conferir a tabela de preços contra os planos do painel.

**Acceptance Scenarios**:

1. **Given** a página principal, **When** o visitante a percorre, **Then** ela tem no máximo metade da
   rolagem atual e mantém o essencial: o que é o produto, os canais (WhatsApp e Telegram), os recursos, a
   personalização e os preços.
2. **Given** a seção de preços, **When** o visitante a vê, **Then**:
   - aparecem todos os planos ativos do catálogo, com nome, preço mensal, tokens incluídos e recursos;
   - a alternância mensal/anual mostra o preço anual com desconto;
   - o Max mostra o item "Personalizado" com a dica;
   - os dados vêm do mesmo catálogo do painel.
3. **Given** o cartão de um plano, **When** o visitante clica em "Começar com {plano}" ("Começar grátis"
   no Gratuito), **Then** vai para o cadastro de usuário, e o plano escolhido fica lembrado para o wizard
   do agente.
4. **Given** as demonstrações do WhatsApp e do Telegram, **When** a página é reorganizada, **Then** elas
   continuam disponíveis num formato compacto (por exemplo, uma seção com alternância), e não em duas
   seções inteiras.
5. **Given** o menu do topo, **When** o visitante clica em "Preços", **Then** a página rola até a tabela.

---

### User Story 2 - Cadastro com confirmação de e-mail (Priority: P1)

O cadastro passa a ter duas etapas:
1. **Conta**: nome, e-mail e senha.
2. **Confirme seu e-mail**: um código de 6 dígitos enviado por e-mail.

O painel só abre depois da confirmação.

**Why this priority**: garante e-mails válidos para cobranças, avisos e recuperação de senha.

**Independent Test**: criar uma conta com um e-mail real, receber o código, digitá-lo e entrar no painel.
Testar também o código errado, o reenvio e o login antes de confirmar.

**Acceptance Scenarios**:

1. **Given** a etapa "Conta", **When** o visitante envia nome, e-mail e senha válidos, **Then**:
   - a conta é criada com o e-mail não confirmado;
   - um código de 6 dígitos é enviado;
   - a tela "Confirme seu e-mail" mostra o endereço, com a opção "Trocar e-mail".
2. **Given** o código certo, **When** o visitante o digita, **Then** o e-mail fica confirmado e ele entra
   no painel.
3. **Given** um código errado ou vencido, **When** o visitante o digita, **Then**:
   - aparece "Código inválido ou vencido.";
   - "Reenviar código" fica disponível depois de 60 segundos;
   - depois de 5 tentativas erradas, só um código novo é aceito.
4. **Given** um e-mail já cadastrado, **When** o visitante tenta criar a conta, **Then** aparece "Este
   e-mail já tem conta. Entrar?", com o link para o login.
5. **Given** uma conta ainda não confirmada, **When** o visitante faz login, **Then** ele é levado à
   tela "Confirme seu e-mail" e não entra no painel antes de confirmar.
6. **Given** o cadastro aberto por um convite para um agente, **When** o e-mail é confirmado, **Then** o
   visitante volta ao convite para aceitá-lo, como hoje.

---

### User Story 3 - Wizard do primeiro agente no painel (Priority: P1)

Ao entrar no painel sem nenhum agente vinculado (nem como dono, nem como membro), o usuário cai no
wizard **"Crie seu agente"**:
1. **Dados básicos**: nome do agente e descrição curta. A imagem é opcional; pode usar as imagens
   prontas.
2. **Selecionar plano**: os planos do catálogo, com mensal/anual. Se o visitante veio de um cartão da
   página principal, esse plano já vem selecionado.
3. **Pagamento**: só nos planos pagos, pelo mesmo fluxo de pagamento do painel.

No fim, o usuário cai no painel do agente criado.

**Why this priority**: leva o usuário novo do cadastro ao agente funcionando e com o plano contratado.

**Independent Test**: com uma conta nova e confirmada, entrar no painel e conferir que o wizard abre.
Criar o agente com o Gratuito e chegar ao painel do agente. Repetir com o Pro no Sandbox até o plano
ativo.

**Acceptance Scenarios**:

1. **Given** uma conta sem nenhum agente vinculado, **When** o usuário entra no painel, **Then** o wizard
   "Crie seu agente" abre no lugar do painel, com as etapas numeradas Dados básicos, Selecionar plano e
   Pagamento.
2. **Given** a etapa "Dados básicos", **When** o usuário informa o nome (obrigatório) e avança, **Then** o
   agente é criado no Gratuito e o wizard segue para "Selecionar plano".
3. **Given** a etapa "Selecionar plano", **When** o usuário escolhe o Gratuito, **Then** o wizard termina
   sem pagamento e abre o painel do agente.
4. **Given** um plano pago, **When** o usuário avança, **Then**:
   - a etapa "Pagamento" usa o mesmo fluxo do checkout do painel (dados de pagador, PIX, boleto, cartão,
     cartão salvo e "Salvar este cartão", features 032 e 034);
   - o resumo mostra o preço do plano.
5. **Given** o cartão aprovado, **When** o pagamento é confirmado, **Then** o plano fica ativo e o usuário
   cai no painel do agente com "Tudo pronto! Seu plano {plano} está ativo.".
6. **Given** PIX ou boleto, **When** a cobrança é gerada, **Then**:
   - o wizard mostra o QR Code ou a linha digitável;
   - o usuário pode ir para o painel, onde o plano aparece como "Aguardando pagamento" até a confirmação.
7. **Given** o usuário sai no meio do wizard, **When** volta ao painel, **Then**:
   - se o agente ainda não foi criado, o wizard recomeça em "Dados básicos";
   - se o agente já existe, o usuário entra no painel normalmente, com o agente no Gratuito, e a página
     "Plano" oferece a contratação.
8. **Given** uma conta que já tem um agente (próprio ou como membro), **When** entra no painel, **Then** o
   wizard não aparece. Os agentes seguintes são criados pelo fluxo atual de "Meus agentes".

---

### Edge Cases

- **Plano lembrado da página principal**: vale só até o primeiro agente ser criado. Um plano inválido ou
  inativo é ignorado, e o Gratuito vem selecionado.
- **Usuário logado** que clica num plano da página principal:
  - sem agente, vai para o wizard com o plano selecionado;
  - com agente, vai para a página "Plano" do agente ativo.
- **Contas que existem antes desta feature**: são tratadas como confirmadas. Ainda não há clientes em
  produção.
- **E-mail que não chega**: "Reenviar código" (limite de 5 envios por hora) e "Trocar e-mail".
- **Membro que perde o acesso ao único agente**: volta a não ter agente vinculado e cai no wizard na
  próxima entrada.
- **Página principal no celular**: os preços ficam em cartões empilhados ou em carrossel, sem rolagem
  horizontal da página.

## Requirements *(mandatory)*

### Functional Requirements

**Página principal**

- **FR-001**: A página principal MUST ter uma seção de preços com os planos ativos do catálogo, com nome,
  preço mensal e anual (com desconto), tokens incluídos e recursos. Os dados vêm do mesmo catálogo do
  painel.
- **FR-002**: Cada plano MUST ter a ação "Começar com {plano}" ("Começar grátis" no Gratuito). A ação
  leva ao cadastro de usuário e guarda o plano escolhido para o wizard do agente.
- **FR-003**: A página principal MUST ter no máximo metade da altura de rolagem atual, nas larguras de
  1366 px e 390 px. As demonstrações de canal ficam compactas.
- **FR-004**: O menu do topo MUST ter o atalho "Preços".

**Cadastro e confirmação do e-mail**

- **FR-005**: O cadastro MUST criar a conta com o e-mail não confirmado e enviar um código de 6 dígitos,
  válido por 15 minutos.
- **FR-006**: A confirmação MUST:
  - aceitar só o código vigente;
  - bloquear o código depois de 5 tentativas erradas;
  - permitir reenvio depois de 60 segundos, com no máximo 5 envios por hora;
  - permitir trocar o e-mail antes de confirmar.
- **FR-007**: Uma conta com o e-mail não confirmado MUST NOT acessar o painel nem a API do painel. Ela só
  pode confirmar, reenviar o código, trocar o e-mail e sair. Depois do login, vai para a tela de
  confirmação.
- **FR-008**: As contas que existem antes desta feature MUST ser consideradas confirmadas.
- **FR-009**: O e-mail do código MUST seguir o padrão dos e-mails transacionais (feature 025).

**Wizard do primeiro agente**

- **FR-010**: Ao entrar no painel, uma conta confirmada sem nenhum agente vinculado (como dono ou como
  membro) MUST ver o wizard "Crie seu agente", com as etapas Dados básicos → Selecionar plano →
  Pagamento.
- **FR-011**: A etapa "Dados básicos" MUST pedir o nome do agente (obrigatório) e uma descrição curta
  (opcional). A imagem é opcional. Ao avançar, o agente MUST ser criado no Gratuito.
- **FR-012**: A etapa "Selecionar plano" MUST mostrar os planos do catálogo e o ciclo mensal ou anual,
  com o plano lembrado da página principal já selecionado.
- **FR-013**: Nos planos pagos, a etapa "Pagamento" MUST usar o mesmo fluxo e as mesmas regras de
  cobrança do checkout do painel. No Gratuito, a etapa é pulada.
- **FR-014**: O wizard MUST terminar no painel do agente criado, com o agente selecionado como ativo.
- **FR-015**: Contas que já têm agente MUST NOT ver o wizard. A criação de outros agentes continua pelo
  fluxo atual.

### Key Entities

- **Conta (usuário)**: ganha a situação do e-mail (confirmado ou não) e a data da confirmação.
- **Código de confirmação**: pertence a uma conta. Tem o código (guardado só como resumo, nunca em claro),
  a validade, as tentativas e os envios.
- **Plano escolhido na página principal**: guardado no navegador do visitante até o primeiro agente ser
  criado.
- **Agente, plano e pagamento**: os que já existem (features 028 e 032 a 035), sem mudança de regra.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A página principal fica com no máximo metade da altura de rolagem atual, no notebook e no
  celular.
- **SC-002**: 100% dos preços da página principal coincidem com os do painel, conferidos por teste
  automatizado contra o catálogo.
- **SC-003**: Nenhuma conta nova acessa o painel sem o e-mail confirmado.
- **SC-004**: Um usuário novo vai do cadastro ao agente criado no Gratuito em menos de 4 minutos,
  incluindo a confirmação do e-mail.
- **SC-005**: Um usuário que escolhe um plano pago no wizard do agente chega à cobrança gerada sem sair
  do wizard.

## Assumptions

- **Código, não link:** a confirmação é por um código de 6 dígitos digitado na própria tela, para o
  visitante não sair do fluxo.
- **Senha:** a regra continua a do cadastro atual.
- **Visual:** o ux-designer define a página principal reduzida, a seção de preços, a tela de confirmação
  e o wizard do agente. O frontend segue esse design.
- **E-mails:** o envio usa a fila e o provedor da feature 025, sem dependência nova.
- **Criação do agente:** o agente é criado já na etapa "Dados básicos", no Gratuito. Com isso, a etapa de
  pagamento reaproveita o checkout do painel, que é por agente. A troca para o plano pago segue as regras
  das features 032 a 035.
