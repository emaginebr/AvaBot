# Feature Specification: Modelos de IA, cota mensal de tokens e chat no painel

**Feature Branch**: `027-ai-models-token-quota`
**Created**: 2026-12-07
**Status**: Draft
**Input**: User description: "Melhorias nos agentes de IA: no dashboard, uma área separada chamada 'Modelos de IA', para onde vai o que hoje está no cadastro do agente (modelo, chave e prompt de sistema, que deve vir com um texto padrão ao criar o agente). O usuário pode usar os modelos da AvaBot ou modelos próprios: OpenAI (lista de modelos e chave de API, como hoje), Qwen (lista de modelos, chave de API e URL compatível com OpenAI ou com Claude) e Claude (lista de modelos e chave de API). Os modelos da AvaBot vêm de configurações do sistema, que podem usar OpenAI, Qwen ou Claude; inicialmente Qwen em todos os ambientes, podendo ser alterado. Só as chaves de API ficam como secrets. Os agentes têm uma cota fixa de tokens por mês, inicialmente 1k tokens; cada uso é debitado do saldo do agente e, sem saldo, o sistema responde com erro de sistema não disponível. Exibir o chat do agente na página do dashboard."

## Contexto

Hoje cada agente guarda, no próprio cadastro, o modelo da OpenAI, a chave da OpenAI e o prompt de
sistema. Não existe modelo fornecido pela plataforma: sem a chave do usuário, o agente não responde.
Desde a feature 026, todo uso de IA já é medido em tokens por agente, mas não há limite.

Esta feature:
- separa a configuração de IA do cadastro do agente, numa área própria do painel;
- permite que o agente use os modelos da AvaBot (sem chave do usuário) ou modelos próprios de três
  provedores;
- limita o uso dos modelos da AvaBot a uma cota mensal de tokens por agente;
- coloca uma conversa com o agente no próprio painel.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Agente pronto para conversar com os modelos da AvaBot (Priority: P1)

Uma pessoa cria um agente informando só o nome (e, se quiser, a descrição e os dados que o chat
pede ao visitante). O agente já nasce usando os modelos da AvaBot e com um prompt de sistema
padrão, então responde na hora, sem que ela precise ter conta ou chave em nenhum provedor de IA.

**Why this priority**: tira a maior barreira de entrada (ter e colar uma chave da OpenAI) e é a
base para a cota de tokens e para a área "Modelos de IA".

**Independent Test**: criar um agente novo só com o nome e conversar com ele pelo chat público.
A resposta vem do modelo configurado no sistema para a AvaBot.

**Acceptance Scenarios**:

1. **Given** uma pessoa logada, **When** ela cria um agente informando só o nome, **Then** o agente
   é salvo com o modo "Modelos da AvaBot" e com o prompt de sistema padrão preenchido.
2. **Given** um agente recém-criado no modo "Modelos da AvaBot", **When** um visitante manda uma
   mensagem no chat, **Then** o agente responde usando o provedor e o modelo definidos nas
   configurações do sistema.
3. **Given** as configurações do sistema trocadas de Qwen para Claude, **When** um agente no modo
   "Modelos da AvaBot" recebe uma mensagem, **Then** ele passa a responder pelo novo provedor sem
   nenhuma mudança no cadastro do agente.

---

### User Story 2 - Área "Modelos de IA" com modelos próprios (Priority: P1)

No painel há uma área nova, "Modelos de IA", do agente selecionado. Nela a pessoa edita o prompt de
sistema e escolhe entre "Modelos da AvaBot" e "Modelos próprios". Em "Modelos próprios" ela escolhe
o provedor e preenche os campos dele:
- **OpenAI (ChatGPT)**: modelo (da lista) e chave de API, como funciona hoje;
- **Qwen**: modelo (da lista), chave de API, o tipo de endereço (compatível com OpenAI ou
  compatível com Claude) e a URL;
- **Claude**: modelo (da lista) e chave de API.

O cadastro do agente deixa de ter esses campos.

**Why this priority**: preserva quem já usa a própria chave da OpenAI e abre Qwen e Claude. Sem
esta área, não há onde mudar o prompt depois que ele sai do cadastro.

**Independent Test**: num agente existente, abrir "Modelos de IA", escolher "Modelos próprios",
selecionar Claude, informar modelo e chave, salvar e conversar com o agente. A resposta vem do
Claude com a chave do usuário.

**Acceptance Scenarios**:

1. **Given** o agente selecionado, **When** a pessoa abre "Modelos de IA", **Then** ela vê o prompt
   de sistema, o modo atual e, se for "Modelos próprios", o provedor, o modelo e se há chave salva
   (nunca a chave em si).
2. **Given** o modo "Modelos próprios" com o provedor OpenAI, **When** a pessoa salva modelo e
   chave, **Then** o agente responde pela OpenAI com essa chave, como hoje.
3. **Given** o provedor Qwen, **When** a pessoa informa modelo, chave, o tipo "compatível com
   OpenAI" (ou "compatível com Claude") e a URL, **Then** o agente responde por esse endereço,
   usando o formato escolhido.
4. **Given** o provedor Claude, **When** a pessoa salva modelo e chave, **Then** o agente responde
   pelo Claude.
5. **Given** "Modelos próprios" com um provedor sem chave salva, **When** a pessoa tenta salvar,
   **Then** o painel pede a chave e não salva.
6. **Given** uma chave já salva, **When** a pessoa salva de novo sem preencher a chave, **Then** a
   chave salva é mantida. Ela também pode remover a chave salva.
7. **Given** a pessoa troca de provedor, **When** salva, **Then** a chave do provedor anterior não
   é usada pelo novo provedor.
8. **Given** a tela de cadastro/edição do agente, **When** aberta, **Then** ela não mostra mais
   modelo, chave nem prompt de sistema, e indica que eles ficam em "Modelos de IA".
9. **Given** a pessoa quer conferir a chave, **When** ela usa "Testar conexão", **Then** o painel
   informa se o provedor aceitou a chave e o modelo, sem gastar a cota da AvaBot.

---

### User Story 3 - Cota mensal de tokens por agente (Priority: P1)

Cada agente no modo "Modelos da AvaBot" tem uma cota de tokens por mês (inicialmente 1 milhão). Cada resposta, reescrita de
busca e teste debita do saldo os tokens que gastou. Quando o saldo acaba, o agente para de usar a
IA até a renovação e quem conversa recebe a mensagem de sistema não disponível. A cota se renova
no início de cada mês.

**Why this priority**: os modelos da AvaBot são pagos pela plataforma. Sem limite, um único agente
pode gerar custo ilimitado.

**Independent Test**: dar a um agente um saldo baixo, conversar até esgotá-lo e confirmar que a
próxima mensagem recebe a mensagem de sistema não disponível em todos os canais.

**Acceptance Scenarios**:

1. **Given** um agente novo, **When** ele é criado, **Then** o saldo do mês é a cota padrão do
   sistema (inicialmente 1.000.000 de tokens).
2. **Given** um agente com saldo, **When** ele responde a uma mensagem, **Then** os tokens de
   entrada e de saída dessa resposta (e da reescrita de busca, se houver) são debitados do saldo.
3. **Given** um agente sem saldo, **When** chega uma mensagem pelo site, widget, Telegram,
   WhatsApp, teste do agente ou MCP, **Then** o modelo não é chamado e quem enviou recebe
   "Sistema não disponível no momento. Tente novamente mais tarde." (ou equivalente do canal).
4. **Given** um agente que esgotou o saldo em um mês, **When** começa o mês seguinte (horário de
   Brasília), **Then** o saldo volta à cota e o agente volta a responder.
5. **Given** uma resposta em andamento quando o saldo chega a zero, **When** ela termina, **Then**
   ela é entregue inteira; o saldo pode ficar negativo por essa última resposta, e a próxima
   mensagem já é bloqueada.
6. **Given** um agente no modo "Modelos próprios", **When** ele responde, **Then** nada é
   debitado nem bloqueado: a cota vale só para os modelos da AvaBot (quem usa a própria chave paga
   o provedor diretamente). O consumo continua medido pela feature 026.

---

### User Story 4 - Saldo visível no painel (Priority: P2)

Na área "Modelos de IA" e no dashboard, a pessoa vê a cota do mês, quanto já foi usado, o saldo e
quando ele renova. Quando o saldo está baixo ou esgotado, o painel avisa.

**Why this priority**: sem ver o saldo, o bloqueio parece defeito.

**Independent Test**: com um agente que gastou parte da cota, abrir "Modelos de IA" e o dashboard
e conferir cota, uso, saldo e data de renovação.

**Acceptance Scenarios**:

1. **Given** um agente no modo "Modelos da AvaBot", **When** a pessoa abre "Modelos de IA",
   **Then** vê a cota mensal, o uso no mês, o saldo e a data da próxima renovação.
2. **Given** saldo abaixo de 10% da cota, **When** a pessoa abre o painel, **Then** vê um aviso de
   saldo baixo; com saldo esgotado, vê um aviso de que o agente não está respondendo.

---

### User Story 5 - Conversar com o agente no dashboard (Priority: P2)

O dashboard mostra o chat do agente selecionado, para a pessoa conversar com ele sem sair do
painel nem abrir o link público.

**Why this priority**: encurta o ciclo "ajusto o prompt, testo a resposta".

**Independent Test**: com um agente selecionado, abrir o dashboard, mandar uma pergunta no chat e
receber a resposta no mesmo lugar.

**Acceptance Scenarios**:

1. **Given** um agente selecionado, **When** a pessoa abre o dashboard, **Then** vê o chat desse
   agente, com a mesma experiência do chat público (respostas aparecendo aos poucos e
   formatação).
2. **Given** a pessoa troca o agente selecionado, **When** o dashboard recarrega, **Then** o chat
   passa a ser do novo agente, numa conversa nova.
3. **Given** as conversas feitas pelo dashboard, **When** a pessoa abre "Sessões", **Then** elas
   aparecem como as demais conversas do agente e gastam a cota como qualquer outra.
4. **Given** um agente sem saldo, **When** a pessoa usa o chat do dashboard, **Then** recebe a
   mesma mensagem de sistema não disponível.

---

### Edge Cases

- **Agentes existentes**: os que têm chave da OpenAI salva passam para "Modelos próprios" com
  OpenAI, o mesmo modelo e a mesma chave, e seguem respondendo como hoje. Os que não têm chave
  passam para "Modelos da AvaBot". O prompt de sistema de cada agente é mantido.
- **Configuração do sistema incompleta**: se o provedor da AvaBot não tiver chave configurada no
  ambiente, os agentes no modo "Modelos da AvaBot" respondem com a mensagem de sistema não
  disponível, e o erro fica no log, sem expor detalhes ao visitante.
- **Provedor fora do ar ou chave recusada** (modelos próprios): o visitante recebe a mensagem de
  erro genérica de hoje; tokens não informados não são debitados.
- **Modelo retirado da lista**: um agente cujo modelo saiu da lista continua usando-o até a pessoa
  escolher outro; a tela mostra o modelo atual mesmo fora da lista.
- **Ferramentas (Power BI)**: um agente com Power BI ativo continua consultando os dados com
  qualquer provedor que suporte ferramentas. Se o modelo escolhido não suportar, a tela avisa ao
  salvar.
- **Processamento de documentos** da base de conhecimento: não pode depender da chave da OpenAI do
  agente, já que agentes sem OpenAI passam a existir; enviar um arquivo funciona em qualquer modo.
- **Prompt de sistema vazio**: não é aceito; a tela oferece restaurar o texto padrão.
- **Alteração da cota padrão do sistema**: vale para a renovação seguinte de todos os agentes; o
  mês em curso não muda.
- **Vários membros do mesmo agente**: todos veem e editam "Modelos de IA"; a cota é do agente, não
  da pessoa.
- **Agente suspenso**: não responde, como hoje, e não consome cota.

## Requirements *(mandatory)*

### Functional Requirements

**Área "Modelos de IA"**
- **FR-001**: O painel MUST ter uma área "Modelos de IA", por agente selecionado, acessível pelo
  menu, com o prompt de sistema, o modo (AvaBot ou próprios) e a configuração do provedor.
- **FR-002**: O cadastro/edição do agente MUST deixar de ter modelo, chave e prompt de sistema.
- **FR-003**: Todo agente novo MUST nascer no modo "Modelos da AvaBot" com o prompt de sistema
  padrão do sistema, sem que a pessoa precise informar nada além do nome.
- **FR-004**: A pessoa MUST poder restaurar o prompt de sistema padrão a qualquer momento.

**Modelos próprios**
- **FR-005**: No modo "Modelos próprios", a pessoa MUST escolher um provedor entre OpenAI (ChatGPT),
  Qwen e Claude.
- **FR-006**: Para cada provedor, a pessoa MUST escolher o modelo numa lista mantida pelo sistema.
- **FR-007**: Para cada provedor, a pessoa MUST informar uma chave de API. A chave MUST ser
  guardada cifrada e nunca devolvida ao painel, à API ou ao MCP; a tela só mostra "chave salva".
- **FR-008**: Para Qwen, a pessoa MUST informar também a URL do serviço e o tipo dela: compatível
  com OpenAI ou compatível com Claude.
- **FR-009**: Salvar sem chave (nova ou já salva) MUST ser recusado no modo "Modelos próprios".
- **FR-010**: A pessoa MUST poder testar a conexão (chave, modelo e URL) antes de salvar, sem
  consumir a cota da AvaBot.

**Modelos da AvaBot (configuração do sistema)**
- **FR-011**: O sistema MUST ter, por ambiente, a configuração dos modelos da AvaBot: provedor
  (OpenAI, Qwen ou Claude), modelo, URL e tipo (quando Qwen) e a chave do provedor.
- **FR-012**: O provedor inicial dos modelos da AvaBot MUST ser Qwen em todos os ambientes, e MUST
  poder ser trocado só pela configuração, sem mudar código nem os agentes.
- **FR-013**: Na configuração do sistema, só as chaves de API MUST ficar como secrets; provedor,
  modelo, URL, tipo, cota padrão e prompt padrão ficam na configuração comum do ambiente.
- **FR-014**: O painel MUST mostrar, no modo "Modelos da AvaBot", qual provedor e modelo estão em
  uso, sem expor a chave.

**Cota mensal de tokens**
- **FR-015**: Cada agente MUST ter uma cota mensal de tokens, cujo valor inicial vem da
  configuração do sistema, com valor inicial de **1.000.000 (1 milhão) de tokens por mês**.
- **FR-016**: A cota MUST valer só para agentes no modo "Modelos da AvaBot"; agentes com modelos
  próprios MUST NOT ser debitados nem bloqueados por ela.
- **FR-016a**: Cada uso de IA sujeito à cota MUST debitar do saldo do agente os tokens de entrada e
  de saída informados pelo provedor (os mesmos medidos pela feature 026).
- **FR-017**: Antes de chamar o modelo, o sistema MUST verificar o saldo; sem saldo, MUST NOT
  chamar o modelo e MUST responder "Sistema não disponível no momento. Tente novamente mais
  tarde." em todos os canais (site, widget, Telegram, WhatsApp, chat do painel, teste do agente e
  MCP).
- **FR-018**: A cota MUST renovar no primeiro dia de cada mês, no horário de Brasília, sem
  acumular saldo do mês anterior.
- **FR-019**: Uma resposta já iniciada MUST ser concluída mesmo que ultrapasse o saldo; o excesso
  fica registrado e a mensagem seguinte é bloqueada.
- **FR-020**: Mensagens bloqueadas por falta de saldo MUST ficar registradas (agente, canal e
  momento), para o dono saber quantas mensagens deixaram de ser respondidas.
- **FR-021**: O processamento de documentos da base de conhecimento MUST NOT ser bloqueado nem
  debitado pela cota.

**Visibilidade**
- **FR-022**: "Modelos de IA" e o dashboard MUST mostrar a cota do mês, o uso, o saldo, a data de
  renovação e as mensagens bloqueadas no mês, com aviso de saldo baixo (abaixo de 10%) e de saldo
  esgotado.

**Chat no dashboard**
- **FR-023**: O dashboard MUST mostrar o chat do agente selecionado, com a experiência do chat
  público.
- **FR-024**: As conversas do chat do dashboard MUST ser registradas como as demais (aparecem em
  "Sessões", identificadas como vindas do painel) e MUST seguir a mesma regra de cota.

**Migração e compatibilidade**
- **FR-025**: Os agentes existentes MUST ser migrados sem intervenção: com chave da OpenAI salva →
  "Modelos próprios" / OpenAI com o mesmo modelo e chave; sem chave → "Modelos da AvaBot". O
  prompt de sistema MUST ser preservado.
- **FR-026**: As ferramentas do agente (Power BI) MUST continuar funcionando com qualquer provedor
  e modelo que suporte ferramentas.
- **FR-027**: O MCP MUST continuar sem ler nem gravar chaves; as ferramentas de agente que hoje
  tratam modelo e prompt MUST refletir a nova organização (prompt, modo, provedor e modelo, sem
  chaves).
- **FR-028**: O registro de consumo da feature 026 MUST passar a gravar o provedor real de cada
  consulta (openai, qwen ou claude) e se ela usou os modelos da AvaBot ou próprios.

### Key Entities

- **Configuração de IA do agente**: prompt de sistema, modo (AvaBot ou próprios) e, nos modelos
  próprios, provedor, modelo, URL e tipo (Qwen) e a chave cifrada. Uma por agente.
- **Provedor de IA**: OpenAI, Qwen ou Claude, cada um com a lista de modelos oferecidos e os
  campos que exige (URL e tipo só no Qwen).
- **Configuração dos modelos da AvaBot**: por ambiente; provedor, modelo, URL/tipo, chave (secret),
  cota mensal padrão e prompt de sistema padrão.
- **Saldo mensal do agente**: agente, mês de referência, cota do mês, tokens usados e mensagens
  bloqueadas.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Uma pessoa sem conta em nenhum provedor de IA cria um agente e recebe a primeira
  resposta dele em menos de 2 minutos, informando só o nome.
- **SC-002**: 100% dos agentes existentes continuam respondendo depois da migração, sem nenhuma
  ação dos donos.
- **SC-003**: Trocar o provedor dos modelos da AvaBot (ex.: Qwen → Claude) leva só uma mudança de
  configuração e uma reinicialização, sem mudar nenhum agente.
- **SC-004**: Nenhuma chamada a modelo da AvaBot acontece para um agente sem saldo; o consumo de um
  agente no mês nunca passa da cota em mais do que uma resposta.
- **SC-005**: Configurar um modelo próprio (provedor, modelo, chave e teste de conexão) leva menos
  de 3 minutos.
- **SC-006**: Nenhuma chave de API aparece em respostas da API, no painel, no MCP ou nos logs.
- **SC-007**: A pessoa consegue mandar uma mensagem ao agente e ver a resposta sem sair do
  dashboard.

## Clarifications

### Session 2026-12-07

- Q: A cota mensal vale só para os modelos da AvaBot ou também para modelos próprios? → A: Só para
  os modelos da AvaBot.
- Q: Valor inicial da cota mensal por agente? → A: 1.000.000 (1 milhão) de tokens ("1k" do pedido
  era abreviação).

## Assumptions

- "Dashboard" na descrição é o painel administrativo: "Modelos de IA" entra no menu do painel, ao
  lado de "Meus agentes" e "Configurações", e o chat aparece na página inicial do painel.
- A configuração dos modelos da AvaBot fica no ambiente (appsettings + secrets), não numa tela: o
  AvaBot não tem perfil de administrador da plataforma.
- A cota padrão vale igual para todos os agentes; cota diferente por agente, compra de tokens
  extras e planos pagos ficam fora desta feature.
- A cota conta os tokens de entrada e de saída somados, sem diferenciar o custo de cada modelo.
- A lista de modelos de cada provedor é mantida pelo sistema (configuração), sem consulta ao
  provedor em tempo real.
- O Qwen é acessado por um endereço compatível (OpenAI ou Claude); o tipo escolhido define o
  formato das chamadas.
- O texto padrão do prompt de sistema é genérico (assistente cordial, que responde com base na
  base de conhecimento e admite quando não sabe), em português, e pode ser alterado na
  configuração.
- A mensagem de bloqueio é a mesma em todos os canais e não revela que o motivo é falta de saldo
  para o visitante; o motivo aparece só no painel.
- A medição de tokens da feature 026 é a fonte do débito.

## Out of Scope

- Tela de administração da plataforma para trocar o provedor da AvaBot ou a cota padrão.
- Cobrança, planos e compra de tokens adicionais.
- Outros provedores além de OpenAI, Qwen e Claude.
- Escolha de modelo diferente por canal ou por tipo de uso.
