# Feature Specification: Aparência do agente configurada no painel e código de instalação

**Feature Branch**: `039-widget-appearance-embed`
**Created**: 2026-12-11
**Status**: Draft
**Input**: User description: "A exibição do agente: na página de edição do agente; deve exibir uma box com o código que deve ser copiado e colado na página onde o agente será instalado; incluir as novas imagens; quem define a aparência são essas configurações, no código HTML não deve ter nenhuma configuração; sempre deve ser definido na tela de configuração do agente; deve ter a opção de exibir o avatar maior, menor ou uma imagem redonda; deve ter a opção de incluir um botão para fechar o agente; deve ter uma opção de definir uma cor para o chat, atualmente está um azul."

## Contexto

Hoje o agente aparece num site pelo código de instalação, que traz a aparência no próprio HTML:
mensagem do balão, cor, imagem e endereços da API. Quem quer mudar a cor ou a imagem precisa editar o
site, e o painel não mostra em lugar nenhum qual código copiar. A cor padrão do chat é um azul fixo.

Esta feature leva toda a aparência para o painel. O código de instalação passa a ser só a
identificação do agente, e o que o visitante vê vem sempre das configurações salvas no agente.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Copiar o código de instalação no painel (Priority: P1)

O dono do agente abre a página de edição do agente e encontra uma caixa "Instalar no seu site" com o
código pronto. Ele clica em "Copiar", cola o código no HTML do site e o agente aparece, com a
aparência configurada no painel.

**Why this priority**: sem saber o que colar, o cliente não consegue colocar o agente no site. É o
caminho principal para o produto gerar valor.

**Independent Test**: abrir a edição de um agente, copiar o código da caixa, colá-lo numa página HTML
em branco e abrir a página: o agente aparece e conversa.

**Acceptance Scenarios**:

1. **Given** um agente ativo, **When** o dono abre a página de edição, **Then** vê a caixa com o código
   de instalação e um botão "Copiar".
2. **Given** a caixa de código, **When** o dono clica em "Copiar", **Then** o código vai para a área de
   transferência e aparece a confirmação "Código copiado".
3. **Given** o código copiado, **When** ele é colado numa página e a página é aberta, **Then** o agente
   aparece com a aparência salva no painel.
4. **Given** o código de instalação, **When** alguém o lê, **Then** ele contém apenas a identificação do
   agente: nenhuma cor, imagem, mensagem, tamanho ou endereço técnico.

---

### User Story 2 - Definir a aparência no painel (Priority: P1)

Na mesma página, o dono escolhe a cor do chat, o estilo do avatar (grande, pequeno ou redondo), se o
visitante pode fechar o agente, a mensagem do balão e a imagem (incluindo as novas imagens prontas).
Uma prévia mostra o resultado. Ao salvar, os sites onde o agente já está instalado passam a mostrar a
nova aparência sem que o código do site seja mexido.

**Why this priority**: é a regra central pedida: a aparência é definida sempre no painel, e nunca no
site.

**Independent Test**: com o agente já instalado numa página, trocar a cor e o estilo do avatar no
painel, salvar e recarregar a página: a aparência nova aparece sem alterar a página.

**Acceptance Scenarios**:

1. **Given** um agente sem aparência configurada, **When** o visitante abre o site, **Then** vê a
   aparência padrão de hoje (avatar grande, cor azul atual, sem botão de fechar).
2. **Given** o dono escolhe uma cor, **When** salva, **Then** o botão do chat, o cabeçalho, as mensagens do
   visitante e os destaques usam essa cor, e o texto sobre ela continua legível.
3. **Given** o dono escolhe o estilo "Grande", "Pequeno" ou "Redondo", **When** o visitante abre o site,
   **Then** o avatar aparece nesse estilo: "Grande" é a ilustração atual; "Pequeno" é a mesma
   ilustração em tamanho reduzido; "Redondo" é a imagem recortada em círculo, como um botão.
4. **Given** o dono ligou "Permitir fechar o agente", **When** o visitante clica no botão de fechar do
   avatar, **Then** o avatar e o balão somem da página e não voltam enquanto o visitante navegar no
   site naquela visita.
5. **Given** "Permitir fechar o agente" desligado, **When** o visitante vê o avatar, **Then** não há botão
   de fechar.
6. **Given** a galeria de imagens, **When** o dono abre a escolha da imagem, **Then** vê todas as imagens
   prontas ativas (Ava, Bia, Lia, Zoe, Leo, Kai, Davi e Gui).
7. **Given** qualquer alteração, **When** o dono ainda não salvou, **Then** a prévia já mostra o
   resultado e nada muda nos sites.
8. **Given** o dono salvou, **When** um visitante abre o site em até 5 minutos, **Then** vê a aparência
   nova.

---

### User Story 3 - Sites já instalados continuam funcionando (Priority: P2)

Um cliente que já colou o código antigo, com cor e imagem no HTML, não precisa fazer nada: o agente
continua aparecendo, agora com a aparência definida no painel.

**Why this priority**: evita quebrar sites de clientes que já usam o agente.

**Independent Test**: abrir uma página com o código antigo (com cor e mensagem no HTML) depois da
mudança: o agente aparece com a aparência do painel, e não com a do HTML.

**Acceptance Scenarios**:

1. **Given** um site com o código antigo, **When** a página é aberta, **Then** o agente aparece e funciona.
2. **Given** o código antigo informa cor, mensagem ou imagem, **When** a página é aberta, **Then** esses
   valores são ignorados e vale o que está salvo no painel.

---

### Edge Cases

- **Agente suspenso, congelado ou inexistente**: o código instalado não mostra nada no site (como hoje)
  e não deixa erro visível para o visitante.
- **Cor inválida ou com pouco contraste**: o painel só aceita cores válidas e escolhe sozinho o texto
  claro ou escuro sobre a cor, para manter a leitura.
- **Plano sem marca personalizada**: a imagem continua sendo a padrão, como hoje; a galeria aparece
  bloqueada com o aviso do plano.
- **Estilo "Redondo" com imagem enviada pelo dono**: a imagem é recortada em círculo, centralizada.
- **Celular**: os três estilos se adaptam à tela pequena e não cobrem o conteúdo principal do site.
- **Visitante fecha o agente e recarrega a página na mesma visita**: o agente continua fechado; numa
  nova visita, volta a aparecer.
- **Agente aberto em conversa quando é fechado**: fechar o avatar também fecha a janela de conversa.
- **Página com o código colado duas vezes**: o agente aparece uma vez só.
- **Copiar sem permissão da área de transferência**: o código fica selecionado para cópia manual, com
  a mensagem "Selecione e copie o código".

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: A página de edição do agente MUST ter uma seção "Aparência e instalação" com a caixa do
  código de instalação, o botão "Copiar" e as opções de aparência.
- **FR-002**: O código de instalação MUST conter apenas a identificação do agente e o carregamento do
  agente; nenhuma opção de aparência ou endereço técnico.
- **FR-003**: O agente exibido no site MUST usar sempre a aparência salva no painel; parâmetros de
  aparência presentes no HTML MUST ser ignorados.
- **FR-004**: O dono MUST poder escolher a cor principal do chat; o padrão é o azul atual.
- **FR-005**: O texto sobre a cor escolhida MUST ficar legível (claro ou escuro, escolhido
  automaticamente).
- **FR-006**: O dono MUST poder escolher o estilo do avatar entre "Grande" (padrão, igual ao atual),
  "Pequeno" e "Redondo".
- **FR-007**: O dono MUST poder ligar ou desligar "Permitir fechar o agente" (padrão: desligado).
- **FR-008**: Com o fechar ligado, o visitante MUST poder esconder o avatar e o balão; eles MUST ficar
  escondidos até o fim daquela visita ao site.
- **FR-009**: O dono MUST poder editar a mensagem do balão (padrão "Olá! Como posso ajudar?"), com
  limite de 120 caracteres.
- **FR-010**: A galeria de imagens MUST mostrar todas as imagens prontas ativas, incluindo as novas
  (Lia, Zoe, Leo, Kai, Davi e Gui), mantendo as regras de plano da imagem.
- **FR-011**: A página MUST mostrar uma prévia com a cor, o estilo do avatar, o botão de fechar e a
  mensagem antes de salvar.
- **FR-012**: Depois de salvar, os sites instalados MUST refletir a nova aparência em até 5 minutos,
  sem alteração no código do site.
- **FR-013**: Sites com o código antigo MUST continuar funcionando.
- **FR-014**: Só quem pode editar o agente MUST poder alterar a aparência; o código de instalação MUST
  ser visível a todos os membros.
- **FR-015**: A aparência pública do agente MUST expor só o necessário para exibi-lo (nome, imagem,
  cor, estilo, mensagem e se pode fechar), sem dados da conta ou do plano.

### Key Entities

- **Aparência do agente**: cor principal, estilo do avatar (grande, pequeno, redondo), permitir fechar
  e mensagem do balão. Pertence ao agente e tem valores padrão iguais à aparência atual.
- **Código de instalação**: texto gerado a partir da identificação do agente; não guarda nada.
- **Imagem pronta**: já existe; ganha as seis novas opções na galeria.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Um dono de agente instala o agente num site em menos de 2 minutos, só copiando e
  colando o código da página de edição.
- **SC-002**: 100% das opções de aparência são definidas no painel; o código de instalação não tem
  nenhuma opção de aparência.
- **SC-003**: Depois de salvar, a nova aparência aparece no site em até 5 minutos, sem mexer no site.
- **SC-004**: 100% dos sites com o código antigo continuam mostrando o agente depois da mudança.
- **SC-005**: Para qualquer cor escolhida, o texto do chat mantém contraste legível (mínimo 4,5:1).
- **SC-006**: Os três estilos de avatar e o botão de fechar funcionam em computador e celular.

## Assumptions

- **Onde fica**: a seção entra na página de edição do agente existente, junto da escolha de imagem.
- **Padrões**: um agente sem configuração mantém exatamente a aparência de hoje (avatar grande, azul
  atual, sem botão de fechar, mensagem atual).
- **Fechar o agente**: vale para a visita atual do visitante (até ele fechar a aba/navegador); não há
  opção de "nunca mais mostrar".
- **Plano**: imagem e nome seguem a regra atual de marca personalizada (Basic em diante). Cor, estilo
  do avatar, botão de fechar e mensagem ficam liberados para todos os planos.
- **Permissão**: alterar a aparência segue a mesma permissão de editar os dados do agente; o código de
  instalação é só leitura.
- **Compatibilidade**: o código antigo continua carregando; os parâmetros de aparência dele são
  ignorados sem aviso ao visitante.
- **Página de chat própria** (`avabot.net/chat/...`): também passa a usar a cor escolhida; o estilo
  do avatar e o fechar valem só para o agente instalado em sites.
- **Fora do escopo**: posição do avatar na tela, fontes, temas escuros e mais de uma cor.
