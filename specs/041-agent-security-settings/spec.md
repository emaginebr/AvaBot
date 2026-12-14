# Feature Specification: Segurança configurável por agente

**Feature Branch**: `041-agent-security-settings`
**Created**: 2026-12-14
**Status**: Draft
**Input**: User description: "Todos esses limites listados na tabela devem ser configuráveis por Agente. Deve criar um novo item no menu chamado Segurança no dashboard. O limite de tokens tb deve ir para a parte de segurança"

## Contexto

A feature 040 criou os limites de proteção do atendimento. Hoje eles valem iguais para todos os agentes e só mudam na configuração do servidor:

| Limite | Padrão atual |
|---|---|
| Perguntas por minuto, por conversa | 10 |
| Perguntas por conversa | 100 |
| Conversas novas por hora, da mesma origem | 20 |
| Conexões ao mesmo tempo, da mesma origem | 5 |
| Mensagens por minuto, por contato, no Telegram e no WhatsApp | 10 |

O teto diário de tokens e o resumo das perguntas bloqueadas ficam hoje no cartão "Proteção do atendimento", dentro da página "Tokens". Esta feature dá a cada agente os seus próprios valores para os cinco limites e junta tudo numa página nova, "Segurança".

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Ajustar os limites do atendimento do meu agente (Priority: P1)

O dono de um agente com muito movimento legítimo (por exemplo, um evento com centenas de visitantes da mesma rede de uma empresa) vê que conversas estão sendo recusadas. Ele abre "Segurança", aumenta as conversas novas por hora da mesma origem e salva. A partir daí, o atendimento desse agente usa o novo valor; os outros agentes continuam com os seus.

**Why this priority**: É o pedido central. Sem limites por agente, um valor que serve a um cliente bloqueia outro, e só um administrador do servidor consegue mudar.

**Independent Test**: Alterar um limite de um agente, repetir a ação que ele controla até passar do novo valor e conferir que a recusa só acontece depois dele, enquanto outro agente continua com o padrão.

**Acceptance Scenarios**:

1. **Given** um agente com o padrão de 20 conversas novas por hora, **When** o dono muda para 50 e salva, **Then** a mesma origem consegue abrir 50 conversas na hora e a 51ª é recusada.
2. **Given** dois agentes da mesma conta, **When** o dono muda o limite de perguntas por minuto só do agente A, **Then** o agente B continua com o padrão.
3. **Given** um limite alterado, **When** o dono clica em "Voltar ao padrão" nesse limite, **Then** o agente volta a usar o valor padrão do sistema e a tela indica que está no padrão.
4. **Given** um valor fora da faixa permitida (por exemplo, 0 ou acima do máximo), **When** o dono tenta salvar, **Then** o sistema recusa, explica a faixa e nada é gravado.
5. **Given** um membro que não é dono, **When** ele abre "Segurança", **Then** vê os valores, mas não consegue alterá-los.

---

### User Story 2 - Encontrar toda a segurança num lugar só (Priority: P1)

O dono quer entender por que um visitante foi bloqueado e quanto o atendimento já gastou hoje. Ele clica em "Segurança" no menu do painel e encontra, numa página só, os limites do atendimento, o teto diário de tokens com o consumo do dia e o resumo das perguntas bloqueadas.

**Why this priority**: O pedido explícito é ter o item "Segurança" no menu e levar o teto de tokens para lá. Hoje a proteção está escondida dentro da página de tokens.

**Independent Test**: Abrir o painel com um agente selecionado, clicar em "Segurança" e conferir que os três blocos aparecem e que o cartão de proteção não está mais em "Tokens".

**Acceptance Scenarios**:

1. **Given** um agente selecionado, **When** o usuário olha o menu do painel, **Then** existe o item "Segurança" no grupo do agente, logo depois de "Aparência".
2. **Given** a página "Segurança", **When** ela carrega, **Then** mostra os limites do atendimento, o teto diário de tokens (percentual, tokens do teto e consumo de hoje) e as perguntas bloqueadas de hoje e dos últimos 30 dias.
3. **Given** a página "Tokens", **When** ela carrega, **Then** não mostra mais o teto diário nem as perguntas bloqueadas; mostra um atalho para "Segurança".
4. **Given** nenhum agente selecionado, **When** o usuário abre "Segurança", **Then** vê o mesmo aviso de "selecione um agente" das demais páginas que dependem de agente.

---

### User Story 3 - Consultar os limites pelo assistente (Priority: P3)

Quem opera o agente por um assistente de IA (MCP) pergunta quais são os limites do agente e recebe os valores em uso, sem poder alterá-los por ali.

**Why this priority**: Conveniência; a alteração fica no painel, como o teto diário já faz.

**Independent Test**: Pedir os detalhes do agente pelo assistente e conferir que os cinco limites e o teto aparecem, com a indicação de padrão.

**Acceptance Scenarios**:

1. **Given** um agente com um limite alterado, **When** o assistente consulta o agente, **Then** recebe o valor alterado e os demais com a indicação de padrão.

---

### Edge Cases

- **Valor alterado no meio do uso**: o novo valor vale na ação seguinte e a contagem da janela atual (1 minuto ou 1 hora) recomeça do zero para o agente; nada já respondido é desfeito. O total de perguntas por conversa não recomeça, porque é contado pelas mensagens gravadas.
- **Valor aumentado com um bloqueio em andamento**: quem foi recusado volta a ser atendido assim que o novo valor comportar a ação.
- **Mudança do padrão do sistema**: agentes que estão "no padrão" passam a usar o novo padrão; agentes com valor próprio não mudam.
- **Agente sem plano com cota mensal**: o teto diário continua usando a base de 1.000.000 de tokens, como na feature 040.
- **Edição simultânea**: dois donos não existem; se a mesma pessoa salva em duas abas, vale o último salvamento.
- **Agente suspenso**: a página continua visível e editável; os limites só passam a valer quando o atendimento volta.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: Cada agente MUST ter valor próprio, opcional, para cada um dos cinco limites: perguntas por minuto por conversa, perguntas por conversa, conversas novas por hora da mesma origem, conexões ao mesmo tempo da mesma origem e mensagens por minuto por contato no Telegram e no WhatsApp.
- **FR-002**: Sem valor próprio, o agente MUST usar o padrão do sistema, que continua sendo o atual.
- **FR-003**: Os limites MUST ser aplicados por agente: o uso de um agente não consome o limite de outro, inclusive o de conexões ao mesmo tempo.
- **FR-004**: Os limites MUST aceitar só números inteiros dentro destas faixas, e não podem ser desligados:

  | Limite | Mínimo | Máximo |
  |---|---|---|
  | Perguntas por minuto, por conversa | 1 | 60 |
  | Perguntas por conversa | 10 | 1.000 |
  | Conversas novas por hora, da mesma origem | 1 | 500 |
  | Conexões ao mesmo tempo, da mesma origem | 1 | 50 |
  | Mensagens por minuto, por contato | 1 | 60 |

- **FR-005**: Um valor novo MUST valer para todas as ações seguintes do agente em até 1 minuto, sem reiniciar o serviço.
- **FR-006**: Só o dono do agente MUST poder alterar os limites e o teto diário; os membros MUST poder ver.
- **FR-007**: O painel MUST ter o item de menu "Segurança", no grupo do agente, logo depois de "Aparência", disponível só com um agente selecionado.
- **FR-008**: A página "Segurança" MUST mostrar os cinco limites (valor em uso, se é o padrão e a faixa permitida), com "Salvar" e "Voltar ao padrão" para cada limite.
- **FR-009**: O teto diário de tokens (percentual, tokens do teto, consumo de hoje e aviso de teto atingido) e o resumo das perguntas bloqueadas MUST passar da página "Tokens" para a página "Segurança", com as mesmas regras da feature 040.
- **FR-010**: A página "Tokens" MUST deixar de mostrar esses blocos e MUST ter um atalho para "Segurança".
- **FR-011**: A consulta do agente pelo assistente (MCP) MUST trazer os cinco limites em uso e o teto, indicando quais estão no padrão, só para leitura.
- **FR-012**: Toda alteração de limite ou do teto MUST ficar registrada com quem alterou, quando e os valores antes e depois.
- **FR-013**: O tamanho máximo da pergunta (2.000 caracteres) MUST continuar igual para todos os agentes.

### Key Entities

- **Limites de segurança do agente**: os cinco valores opcionais do agente; vazio significa "usar o padrão".
- **Padrões do sistema**: os valores que valem para quem não definiu o seu; mudam só na configuração do servidor.
- **Registro de alteração**: agente, quem alterou, quando, qual limite (ou o teto) e os valores antes e depois.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: O dono altera qualquer limite do seu agente em menos de 1 minuto, a partir do painel, sem pedir nada a um administrador.
- **SC-002**: 100% das alterações valem em até 1 minuto e só para o agente alterado.
- **SC-003**: Nenhum valor fora da faixa permitida é gravado.
- **SC-004**: A partir do menu, o dono chega à página "Segurança" em 1 clique e encontra nela os limites, o teto diário e as perguntas bloqueadas.
- **SC-005**: Agentes que não mexeram nos limites mantêm exatamente o comportamento atual.

## Assumptions

- **Quem altera**: só o dono, como já acontece com o teto diário (feature 040).
- **Faixas**: os mínimos impedem desligar a proteção; os máximos cobrem usos legítimos de muito movimento sem abrir espaço para esgotar os tokens. O teto diário continua sendo a proteção final de custo.
- **Sem restrição por plano**: todos os planos podem ajustar os limites dentro das faixas.
- **Tamanho da pergunta**: não estava na tabela e continua global.
- **Conexões ao mesmo tempo**: passa a ser contado por agente e origem (hoje é só por origem), para que um agente não esgote o limite de outro.
- **Registro de alteração**: guardado para consulta do suporte, sem tela nova nesta feature.
- **Assistente (MCP)**: só leitura, como o teto diário.
