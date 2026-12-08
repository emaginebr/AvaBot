# Feature Specification: Imagens prontas para o agente

**Feature Branch**: `030-agent-preset-images`
**Created**: 2026-12-08
**Status**: Draft
**Input**: User description: "Na pasta existem algumas imagens de agentes, uma mulher oriental (Ava) e uma loira (Bia). Na imagem do agente deve dar algumas opções fixas para o usuário escolher, começe com essas duas"

## Contexto

Hoje a imagem do agente (feature 028) tem dois estados:
- sem imagem, o chat mostra a imagem padrão da AvaBot;
- com imagem, o dono enviou um arquivo próprio, e isso só vale em planos com personalização.

O repositório já tem fotos prontas de duas personagens:
- **Ava**: mulher oriental, em `agent_input/ava/fotos` e `frontend/public/ava*.png`;
- **Biia**: em `agent_input/biia/fotos` (19 fotos) e `frontend/public/biia*.png`. As fotos mostram uma mulher
  ruiva; na galeria ela aparece como **"Bia"** (Q1 = A).

Esta feature acrescenta uma galeria de imagens prontas para o dono escolher, sem precisar ter uma foto
própria.

## Clarifications

### Session 2026-12-08

- Q: A "Bia" é loira, mas as fotos da Biia são de uma ruiva; que imagem e nome usar? → A: as fotos da
  Biia (ruiva), com o nome "Bia".
- Q: As imagens prontas dependem do plano? → A: sim, só em planos com personalização, como a imagem
  própria.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Escolher uma imagem pronta para o agente (Priority: P1)

O dono do agente abre o cartão de identidade do agente. Ao lado do envio de arquivo, vê as imagens
prontas (Ava e Bia) e escolhe uma com um clique. A imagem escolhida passa a aparecer no chat do site, no
widget e no painel.

**Why this priority**: é o pedido central. Quem não tem uma foto própria passa a ter uma imagem
profissional para o agente em segundos.

**Independent Test**: escolher "Bia" num agente, abrir o chat público dele e ver a foto da Bia no
cabeçalho e nas mensagens.

**Acceptance Scenarios**:

1. **Given** um agente sem imagem, **When** o dono escolhe "Ava" na galeria, **Then** a prévia mostra a
   Ava, a opção fica marcada como selecionada e o chat público passa a mostrar a Ava.
2. **Given** um agente com a Ava escolhida, **When** o dono escolhe "Bia", **Then** a imagem troca para a
   Bia em todos os lugares onde o agente aparece.
3. **Given** um agente com uma imagem própria enviada, **When** o dono escolhe uma imagem pronta, **Then**
   ele confirma a troca. A imagem pronta passa a valer e a imagem própria é descartada.
4. **Given** um agente com uma imagem pronta, **When** o dono envia um arquivo próprio, **Then** o arquivo
   passa a valer e nenhuma imagem pronta fica marcada.
5. **Given** um agente com uma imagem pronta, **When** o dono clica em "Remover", **Then** o agente volta
   à imagem padrão.

---

### User Story 2 - Ver qual imagem está em uso (Priority: P2)

Membros do agente que não são donos veem a imagem atual e qual opção está em uso, mas não podem
trocá-la.

**Why this priority**: evita confusão na equipe, mas o valor principal já está na história 1.

**Independent Test**: entrar como membro não dono e confirmar que a galeria aparece sem ação de troca.

**Acceptance Scenarios**:

1. **Given** um membro não dono, **When** abre o cartão do agente, **Then** vê a imagem atual e o nome da
   opção ("Ava", "Bia" ou "Imagem própria"), sem botões de troca.

---

### User Story 3 - Acrescentar novas imagens prontas depois (Priority: P3)

A equipe da AvaBot acrescenta novas personagens à galeria sem mudar o funcionamento: basta publicar a
nova imagem no catálogo.

**Why this priority**: o pedido diz "comece com essas duas", então a galeria vai crescer.

**Independent Test**: incluir uma terceira imagem no catálogo e vê-la na galeria sem outra alteração.

**Acceptance Scenarios**:

1. **Given** uma imagem nova no catálogo, **When** o dono abre a galeria, **Then** ela aparece como
   opção.
2. **Given** uma imagem retirada do catálogo e ainda em uso por um agente, **When** o chat do agente
   abre, **Then** ele continua mostrando a imagem até o dono escolher outra.

### Edge Cases

- **Imagem pronta retirada do catálogo**: os agentes que a usam continuam com ela (ver US3).
- **Plano rebaixado**: o agente volta à imagem padrão quando o plano perde a personalização, como já
  acontece com a imagem própria. A escolha fica guardada e volta a valer se o plano recuperar o recurso.
- **Agente suspenso**: o chat público não mostra imagem, como hoje.
- **Escolha repetida**: escolher a opção que já está em uso não muda nada e não gera aviso de erro.
- **Duas pessoas trocando ao mesmo tempo**: vale a última escolha.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: O sistema MUST oferecer um catálogo fixo de imagens prontas, começando com **Ava** (mulher
  oriental) e **Bia** (as fotos da personagem Biia, uma mulher ruiva, exibidas com o nome "Bia"; Q1 = A).
- **FR-002**: Cada imagem pronta MUST ter um nome exibido e uma imagem quadrada, recortada no rosto, que
  funcione no tamanho pequeno do chat.
- **FR-003**: O dono do agente MUST poder escolher uma imagem pronta no mesmo lugar onde hoje envia a
  imagem própria, com a opção em uso marcada.
- **FR-004**: A imagem pronta escolhida MUST aparecer em todos os lugares onde a imagem do agente aparece
  hoje: chat do site, widget, chat do painel e listas de agentes.
- **FR-005**: O agente MUST ter, no máximo, uma imagem em uso: a padrão, uma pronta ou uma própria.
  Escolher uma pronta descarta a própria, depois de confirmação; enviar uma própria desmarca a pronta.
- **FR-006**: "Remover" MUST voltar o agente à imagem padrão, tanto com imagem pronta quanto com imagem
  própria.
- **FR-007**: Só o dono MUST poder trocar a imagem; os demais membros veem a imagem e a opção em uso.
- **FR-008**: A escolha de imagem pronta MUST exigir um plano com personalização, como o envio de imagem
  própria (Q2 = B). Sem esse recurso no plano, o dono vê a galeria travada com o aviso do plano mínimo, e o
  chat usa a imagem padrão.
- **FR-009**: Novas imagens prontas MUST poder entrar no catálogo sem mudar o funcionamento; uma imagem
  retirada continua valendo para os agentes que já a usam.
- **FR-010**: Trocar a imagem MUST atualizar o chat aberto na próxima vez que ele carregar a imagem, sem
  mostrar a imagem antiga por causa de cache.

### Key Entities

- **Imagem pronta**: personagem do catálogo da AvaBot, com identificador estável, nome exibido, imagem e
  indicação de se está disponível para novas escolhas.
- **Imagem do agente**: a escolha de cada agente. É uma de três: padrão (nenhuma), imagem pronta (aponta
  para o catálogo) ou imagem própria (arquivo enviado, como hoje).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: O dono troca a imagem do agente por uma imagem pronta em até 2 cliques e em menos de 10
  segundos.
- **SC-002**: Depois da troca, 100% dos lugares que mostram a imagem do agente exibem a nova imagem na
  próxima vez que forem abertos.
- **SC-003**: A galeria começa com 2 opções, Ava e Bia, e uma terceira pode entrar sem mudar o fluxo de
  escolha.
- **SC-004**: Nenhum membro não dono consegue trocar a imagem.

## Assumptions

- A foto usada de cada personagem é o retrato de rosto já usado no site: `ava-foto.png` e
  `biia-foto.png`. A equipe pode trocar o arquivo depois sem mudar a escolha dos agentes.
- A imagem padrão de quem não escolheu nada continua a mesma de hoje.
- O envio de imagem própria continua igual: tipos, limite de 2 MB e regra de plano da feature 028.
- Escolher a imagem pelo MCP ou pelo chat do painel fica fora desta feature; pode vir depois como uma
  função do agente.
- O catálogo é mantido pela equipe da AvaBot; usuários não acrescentam imagens prontas.
