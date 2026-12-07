# Feature Specification: Consumo de tokens por consulta e no dashboard

**Feature Branch**: `026-token-usage-tracking`
**Created**: 2026-12-07
**Status**: Draft
**Input**: User description: "preciso que cada consulta ao openai (futuramente poderá usar outros modelos) tenha a quantidade de tokens gastos armazenada. Na tela do dashboard deve existir a quantidade de tokens gastos por período. Deve gerar um gráfico com esse gasto tb"

## Contexto

Cada pergunta feita a um agente gera uma ou mais consultas ao provedor de IA (hoje a OpenAI), e cada
consulta é cobrada pela quantidade de tokens de entrada e de saída. Uma pergunta pode gerar várias
consultas:
- a reescrita da pergunta para a busca na base;
- uma rodada por ferramenta usada, como uma consulta ao Power BI;
- a resposta final.

Além das perguntas, o processamento de documentos da base de conhecimento também consulta o
provedor.

Hoje o AvaBot lê o consumo de cada consulta só durante o teste do agente e no relatório de
calibração, e não guarda nada. Nas conversas reais (site, widget, Telegram) o consumo se perde, e o
dono do agente não tem como saber quanto gasta, em que dias, nem com qual agente.

Esta feature passa a registrar o consumo de **toda** consulta ao provedor de IA e mostra no
dashboard o total por período, com um gráfico. O registro não depende de um provedor específico:
quando o AvaBot passar a usar outros modelos ou provedores, o consumo deles entra no mesmo registro.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Registrar o consumo de cada consulta (Priority: P1)

Toda vez que o AvaBot consulta o provedor de IA, guarda quantos tokens a consulta gastou:
- entrada e saída;
- quando o provedor informar: a parte da entrada aproveitada do cache e os tokens de raciocínio.

Também guarda o agente, o provedor, o modelo, o tipo de uso e o momento da consulta. Quando a
consulta é parte de uma conversa, o registro fica ligado a ela.

**Why this priority**: sem o registro não existe dashboard. É também o que permite, depois,
conferir a fatura do provedor e investigar um gasto fora do normal.

**Independent Test**: fazer uma pergunta a um agente pelo chat e conferir que foram gravados os
registros de consumo daquela pergunta (um por consulta), com tokens de entrada e saída maiores que
zero, o agente certo, o modelo usado e o tipo de uso.

**Acceptance Scenarios**:

1. **Given** um agente ativo, **When** alguém faz uma pergunta pelo chat do site ou pelo widget,
   **Then** cada consulta feita ao provedor por causa dessa pergunta gera um registro de consumo,
   ligado ao agente e à conversa.
2. **Given** uma pergunta que usa ferramentas (por exemplo, Power BI) e por isso faz várias rodadas,
   **When** a resposta termina, **Then** há um registro por rodada, e a soma deles é o gasto da
   pergunta.
3. **Given** uma pergunta pelo Telegram ou pelo WhatsApp, **When** a resposta é gerada, **Then** o
   consumo é registrado da mesma forma, com o canal identificado.
4. **Given** o teste do agente no painel ou pela ferramenta `testar_agente` do MCP, **When** o teste
   roda, **Then** o consumo é registrado como uso de teste, separado do uso das conversas.
5. **Given** um documento enviado à base de conhecimento, **When** ele é processado, **Then** o
   consumo do processamento é registrado como uso da base de conhecimento, ligado ao agente.
6. **Given** uma consulta que falha ou é interrompida (a pessoa fecha o chat no meio da resposta),
   **When** o provedor já tinha informado o consumo, **Then** o consumo é registrado; quando o
   provedor não informou nada, não se inventa um valor.
7. **Given** uma falha ao gravar o registro de consumo, **When** a consulta acontece, **Then** a
   pessoa recebe a resposta normalmente; a falha fica só no log.

---

### User Story 2 - Ver o total de tokens do período no dashboard (Priority: P1)

No dashboard, o dono vê quantos tokens os seus agentes gastaram no período escolhido no seletor que
já existe (7, 14 ou 30 dias):
- o total;
- a divisão entre entrada e saída;
- a comparação com o período anterior de mesma duração.

**Why this priority**: é o pedido principal do usuário. Responde de imediato "quanto estou
gastando".

**Independent Test**: com consumo registrado em dias diferentes, abrir o dashboard, trocar o período
entre 7, 14 e 30 dias e conferir que o total exibido bate com a soma dos registros de cada período.

**Acceptance Scenarios**:

1. **Given** consumo registrado nos últimos 30 dias, **When** o dono abre o dashboard com o período
   de 14 dias, **Then** vê o total de tokens dos últimos 14 dias, dividido em entrada e saída.
2. **Given** o período trocado para 7 ou 30 dias, **When** o seletor muda, **Then** o total se
   atualiza para o novo período.
3. **Given** consumo no período anterior, **When** o total é exibido, **Then** aparece a variação
   em relação ao período anterior de mesma duração (por exemplo, "+12% em relação aos 14 dias
   anteriores").
4. **Given** nenhum consumo no período, **When** o dashboard abre, **Then** o cartão mostra zero e
   uma explicação curta, sem erro.
5. **Given** números grandes, **When** são exibidos, **Then** aparecem em formato legível no padrão
   brasileiro (por exemplo, "1,2 mi" ou "345 mil"), com o valor exato disponível ao passar o mouse
   ou tocar no número.

---

### User Story 3 - Ver o gráfico do gasto ao longo do período (Priority: P1)

Junto do total, o dashboard mostra um gráfico com o gasto de tokens por dia do período escolhido,
separando entrada e saída. Assim o dono identifica picos e tendências.

**Why this priority**: o usuário pediu o gráfico explicitamente; é o que mostra quando o gasto
aconteceu.

**Independent Test**: com consumo em dias diferentes, abrir o dashboard e conferir que o gráfico
tem uma barra (ou ponto) por dia do período, com os valores de cada dia iguais à soma dos registros
daquele dia, e que dias sem consumo aparecem com zero.

**Acceptance Scenarios**:

1. **Given** o período de 14 dias, **When** o gráfico é exibido, **Then** mostra os 14 dias, um por
   posição, incluindo os dias sem consumo (com zero).
2. **Given** um dia do gráfico, **When** o dono passa o mouse ou toca nele, **Then** vê a data e os
   tokens de entrada, de saída e o total daquele dia.
3. **Given** a troca de período, **When** o seletor muda, **Then** o gráfico passa a mostrar o
   novo período.
4. **Given** uma tela estreita (celular), **When** o dashboard abre, **Then** o gráfico continua
   legível, sem rolagem horizontal da página.

---

### User Story 4 - Saber qual agente e qual uso mais gastam (Priority: P2)

Abaixo do gráfico, o dono vê o consumo do período dividido:
- por agente, do maior para o menor;
- por tipo de uso: conversas, teste do agente e base de conhecimento.

**Why this priority**: depois de saber quanto gasta, a pergunta seguinte é "onde". Ajuda a decidir
se vale trocar o modelo de um agente ou revisar o tamanho das instruções. Não é necessário para o
primeiro uso.

**Independent Test**: com consumo em dois agentes e em tipos de uso diferentes, abrir o dashboard e
conferir que as divisões batem com os registros e somam o total do período.

**Acceptance Scenarios**:

1. **Given** dois ou mais agentes com consumo no período, **When** o dashboard abre, **Then** a lista
   por agente mostra cada um com o seu total e a sua fatia do total, do maior para o menor.
2. **Given** consumo de conversas, de teste e de base de conhecimento, **When** o dashboard abre,
   **Then** a divisão por tipo de uso mostra os três, somando o total do período.
3. **Given** um agente suspenso que teve consumo no período, **When** a lista é exibida, **Then** ele
   continua aparecendo com o consumo que teve.

---

### Edge Cases

- **Provedor sem informação de consumo**: se uma consulta terminar sem que o provedor informe os
  tokens, o registro é gravado com os tokens desconhecidos (não zero). Ele entra na contagem de
  consultas, mas não nos totais de tokens.
- **Resposta em streaming**: as respostas que chegam aos poucos também precisam ter o consumo
  registrado. O sistema pede ao provedor o consumo ao final da resposta.
- **Conversa interrompida**: quando a pessoa sai no meio da resposta, o consumo já informado é
  registrado; o que o provedor não informou não é estimado.
- **Fuso horário**: os dias do gráfico e do período seguem o fuso de Brasília (America/Sao_Paulo).
  Uma consulta às 23h30 de Brasília entra naquele dia, mesmo que já seja o dia seguinte em UTC.
- **Agentes compartilhados**: quem é membro de um agente (feature 023) vê no seu dashboard o
  consumo desse agente, como vê as conversas dele. Quem perde o acesso deixa de ver.
- **Muitos registros**: um agente movimentado gera milhares de registros por dia. O dashboard
  continua abrindo rápido com 90 dias de histórico nesse volume.
- **Modelos diferentes no mesmo período**: quando um agente troca de modelo, os registros antigos
  mantêm o modelo usado na época.
- **Calibração local**: o relatório de calibração (feature 015) roda fora da API, sem banco. Ele
  continua mostrando o consumo no próprio relatório e não grava registros.

## Requirements *(mandatory)*

### Functional Requirements

**Registro do consumo**

- **FR-001**: O sistema MUST registrar o consumo de toda consulta ao provedor de IA feita pela API.
  Isso inclui conversas (site, widget, Telegram, WhatsApp), reescrita da pergunta para a busca,
  rodadas de ferramentas, teste do agente (painel e MCP) e processamento de documentos da base de
  conhecimento.
- **FR-002**: Cada registro MUST guardar:
  - momento da consulta;
  - agente;
  - provedor (por exemplo, "openai");
  - modelo usado;
  - tipo de uso;
  - tokens de entrada e tokens de saída;
  - quando o provedor informar: tokens de entrada do cache e tokens de raciocínio;
  - duração da consulta.
- **FR-003**: Quando a consulta fizer parte de uma conversa, o registro MUST ficar ligado a ela e
  ao canal (site, widget, Telegram, WhatsApp).
- **FR-004**: Os tipos de uso MUST ser, no mínimo: conversa, reescrita da pergunta, teste do agente
  e base de conhecimento. O registro MUST aceitar tipos novos sem perder os antigos.
- **FR-005**: O registro MUST ser independente do provedor: provedor e modelo são campos de texto, e
  um provedor novo grava no mesmo registro, sem mudar o dashboard.
- **FR-006**: Uma falha ao gravar o consumo MUST NOT impedir nem atrasar de forma perceptível a
  resposta ao usuário; a falha vai para o log.
- **FR-007**: Quando o provedor não informar o consumo, o registro MUST marcar os tokens como
  desconhecidos, sem gravar zero e sem estimar.
- **FR-008**: O registro MUST NOT guardar o texto das perguntas, das respostas nem das instruções;
  só números e identificadores.

**Dashboard**

- **FR-009**: O dashboard MUST mostrar o total de tokens do período escolhido no seletor existente
  (7, 14 ou 30 dias), dividido em entrada e saída.
- **FR-010**: O dashboard MUST mostrar a variação percentual do total em relação ao período anterior
  de mesma duração. Quando o período anterior não tiver consumo, mostra só o total, sem
  porcentagem.
- **FR-011**: O dashboard MUST mostrar um gráfico com o consumo por dia do período, separado em
  entrada e saída, incluindo os dias sem consumo.
- **FR-012**: Cada dia do gráfico MUST mostrar, ao passar o mouse ou tocar, a data, os tokens de
  entrada, os de saída e o total.
- **FR-013**: O dashboard MUST mostrar o consumo do período por agente (do maior para o menor) e
  por tipo de uso.
- **FR-014**: Os dias MUST seguir o fuso America/Sao_Paulo.
- **FR-015**: Os números MUST seguir o padrão brasileiro, com abreviação legível para valores
  grandes e o valor exato acessível.
- **FR-016**: O gráfico MUST ser acessível: tem um resumo em texto (total, maior dia), as séries se
  distinguem por mais que a cor, e funciona no celular sem rolagem horizontal da página.

**Acesso**

- **FR-017**: Cada usuário MUST ver só o consumo dos agentes a que tem acesso (dono ou membro, como
  na feature 023). Um agente de outra conta nunca entra nos totais.
- **FR-018**: A consulta do consumo para o dashboard MUST exigir login; não há acesso anônimo.

### Key Entities

- **Registro de consumo**: uma consulta ao provedor de IA. Guarda:
  - momento, duração e agente;
  - provedor, modelo e tipo de uso;
  - a conversa e o canal, quando houver;
  - tokens de entrada, de saída, de entrada do cache e de raciocínio (os dois últimos opcionais).
  
  Não guarda texto. Pertence a um agente; quem vê o agente vê o consumo dele.
- **Resumo de consumo do período**: o que o dashboard mostra, calculado a partir dos registros:
  - o total e o total do período anterior;
  - a série por dia;
  - as divisões por agente e por tipo de uso.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% das consultas ao provedor feitas pela API, em todos os canais e tipos de uso,
  geram um registro de consumo.
- **SC-002**: O total de tokens exibido no dashboard para um período difere no máximo 1% do consumo
  informado pelo provedor no painel de uso dele, para o mesmo período e a mesma chave.
- **SC-003**: O dono responde "quanto meus agentes gastaram nos últimos 30 dias e em que dia foi o
  pico" em menos de 10 segundos ao abrir o dashboard, sem sair dele.
- **SC-004**: O tempo de resposta das conversas não aumenta de forma perceptível: no máximo 50 ms
  a mais por pergunta, em média.
- **SC-005**: O cartão de consumo do dashboard aparece em até 2 segundos com 90 dias de histórico e
  10 mil registros por dia.
- **SC-006**: Nenhum usuário vê consumo de agente a que não tem acesso (verificado por teste com
  duas contas).

## Assumptions

- **Tokens, não dinheiro**: a feature mostra quantidade de tokens. Valor em reais ou dólares fica de
  fora: os preços mudam por modelo e com o tempo, e cada agente usa a sua chave. O registro guarda
  provedor e modelo para permitir o cálculo do custo numa feature futura.
- **Começa do zero**: o consumo passado não existe em lugar nenhum e não é reconstruído. O dashboard
  mostra o consumo a partir da implantação.
- **Retenção**: os registros ficam guardados por tempo indeterminado. São só números, e permitem
  comparar meses. Uma limpeza por idade pode vir depois, se o volume pedir.
- **Período**: o dashboard reaproveita o seletor de 7, 14 e 30 dias que já existe. Períodos
  personalizados (datas livres) ficam fora desta versão.
- **Escopo do dashboard**: o cartão soma todos os agentes a que a pessoa tem acesso, como os demais
  números da página. A divisão por agente atende quem quer olhar um agente só. Uma tela própria de
  consumo por agente fica fora desta versão.
- **Sem limites nem alertas**: avisos de consumo alto e limites por agente ficam para uma feature
  futura.
- **Calibração**: o relatório de calibração continua com o próprio rastreamento de consumo e não
  grava registros, porque roda fora da API.
- **Provedor atual**: hoje só a OpenAI é usada. A feature não adiciona outro provedor; só garante que
  o registro e o dashboard não dependem dele.
