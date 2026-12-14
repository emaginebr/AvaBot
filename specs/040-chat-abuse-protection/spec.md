# Feature Specification: Proteção das conversas contra abuso e esgotamento de tokens

**Feature Branch**: `040-chat-abuse-protection`
**Created**: 2026-12-13
**Status**: Draft
**Input**: User description: "Verifique questões de seguranças referente as conversar com o bot. Existe um rate limit? O sistema limita a quantidade de sessões para uma conta? E se o sistema sofre um ataque que ficar mantando perguntas sem sequencia? o ataque irá drenar todos os tokens?"

## Diagnóstico (situação atual, 2026-12-13)

Levantamento feito no código antes desta spec. Responde às perguntas do pedido e motiva os requisitos.

| Pergunta | Hoje |
|----------|------|
| Existe rate limit nas conversas? | **Não.** Nenhum limite de ritmo no chat do site (início de sessão, retomada, conversa em tempo real), na configuração pública do agente nem nos webhooks do Telegram e do WhatsApp. Os únicos limites existentes protegem login, redefinição de senha e confirmação de e-mail. |
| Há limite de sessões por conta/agente/visitante? | **Não.** Qualquer pessoa cria quantas sessões quiser em um agente ativo, sem verificação humana. Os dados de contato pedidos pelo agente só precisam estar preenchidos. |
| Perguntas em sequência drenam os tokens? | **Sim.** O único freio é o saldo mensal do agente: quando acaba, o chat para para **todos** os visitantes até a renovação ou a compra de tokens. Não há teto diário, por sessão ou por visitante. Com chave de IA própria do dono, não há freio nenhum e o custo vai direto para a conta do dono no provedor. O dono só vê o alerta de saldo baixo dentro do painel. |
| Tamanho de pergunta e resposta | Sem limite explícito. No chat do site, mensagens acima de ~4 KB derrubam a conexão por acidente; no Telegram e no WhatsApp não há limite. A resposta tem teto em um provedor de IA e nenhum no outro. |

Falhas mais graves encontradas, além da falta de limites:

1. **Acesso a conversa alheia**: a conversa em tempo real aceita o número de qualquer sessão pública, de qualquer agente, sem conferir a que agente ela pertence nem pedir o código de retomada. Os números são sequenciais. Quem tentar números consegue fazer o agente responder com o histórico da conversa de outra pessoa, gravar mensagens nela e encerrá-la.
2. **Webhook do WhatsApp sem autenticação**: qualquer pessoa que conheça o endereço pode simular mensagens recebidas, fazendo a IA responder (consumindo tokens) e enviando mensagens do número do cliente para qualquer telefone.
3. Conexões simultâneas ilimitadas, inclusive várias na mesma sessão processando mensagens em paralelo.
4. Nada registra a origem das conversas (endereço de rede, navegador, site), o que impede investigar um ataque.

## Clarifications

### Session 2026-12-13

- Q: Qual é a base do teto diário para agentes com chave de IA própria? → A: A mesma dos demais: 10% da cota mensal de tokens do plano do agente, ajustável pelo dono.
- Q: O dono pode desligar o teto diário? → A: Não. O teto sempre existe; o dono ajusta entre 1% e 100% da cota mensal de tokens do plano.
- Q: A correção da falha de conversa alheia sai antes do resto da feature? → A: Sim. A US1 é uma entrega própria (homologação e produção) antes das demais histórias.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Conversa de um visitante só é acessível a ele (Priority: P1)

O visitante que conversa com o agente no site tem a garantia de que ninguém mais lê, continua ou encerra a sua conversa, e o dono do agente tem a garantia de que suas conversas não são acessadas por outros agentes ou por terceiros.

**Why this priority**: É vazamento de dados pessoais (nome, e-mail, telefone e conteúdo da conversa) explorável hoje por qualquer pessoa, sem conta. Tem prioridade sobre o custo e é publicada sozinha, antes do resto da feature.

**Independent Test**: Abrir uma conversa no agente A, guardar o número da sessão e tentar conectar-se a ela (a) pelo agente B, (b) pelo agente A sem o código de retomada. As duas tentativas devem ser recusadas, sem nenhuma mensagem trocada.

**Acceptance Scenarios**:

1. **Given** uma sessão pública do agente A, **When** alguém se conecta à conversa em tempo real informando essa sessão pelo endereço do agente B, **Then** a conexão é recusada e nada é gravado na sessão.
2. **Given** uma sessão pública do agente A, **When** alguém se conecta pelo agente A informando a sessão sem o código de retomada correto, **Then** a conexão é recusada.
3. **Given** o visitante dono da sessão, com o código de retomada guardado no navegador, **When** ele recarrega a página ou volta mais tarde, **Then** continua a conversa normalmente.
4. **Given** uma sessão já encerrada, **When** alguém tenta enviar mensagens nela, **Then** é recusado.

---

### User Story 2 - Webhook do WhatsApp só aceita mensagens do provedor (Priority: P1)

O dono do agente tem a garantia de que só mensagens realmente recebidas pelo seu número de WhatsApp acionam a IA e geram respostas.

**Why this priority**: Hoje qualquer pessoa pode usar o número do cliente para enviar mensagens a terceiros e consumir tokens, com risco de banimento do número e de danos à reputação do cliente.

**Independent Test**: Enviar ao webhook do WhatsApp uma mensagem simulada sem a credencial do provedor: nenhuma resposta é enviada e nenhum token é consumido. Repetir com a credencial correta: o fluxo normal acontece.

**Acceptance Scenarios**:

1. **Given** um agente com WhatsApp configurado, **When** o webhook recebe uma chamada sem a credencial do provedor (ou com credencial errada), **Then** a chamada é descartada sem chamar a IA nem enviar mensagem, e o descarte é registrado.
2. **Given** uma chamada legítima do provedor, **When** ela chega ao webhook, **Then** a mensagem é processada como hoje.

---

### User Story 3 - Limites de ritmo por visitante impedem rajadas de perguntas (Priority: P1)

Quando alguém (pessoa ou robô) dispara perguntas em sequência ou cria sessões em massa, o sistema desacelera essa origem e só ela, mantendo o agente disponível para os demais visitantes e preservando o saldo de tokens.

**Why this priority**: É a resposta direta à pergunta "o ataque irá drenar todos os tokens?". Sem limites de ritmo, um único robô esgota o saldo do mês em minutos e tira o agente do ar para todos.

**Independent Test**: Simular uma origem enviando perguntas acima do limite: a partir do limite, as perguntas são recusadas com aviso de "aguarde" e não consomem tokens. Ao mesmo tempo, outra origem conversa normalmente.

**Acceptance Scenarios**:

1. **Given** uma sessão no chat do site, **When** o visitante envia mais de 10 perguntas em 1 minuto, **Then** as excedentes são recusadas com uma mensagem amigável pedindo para aguardar, sem chamar a IA.
2. **Given** uma mesma origem, **When** ela tenta abrir mais de 20 sessões em 1 hora no mesmo agente, **Then** as novas sessões são recusadas até a janela passar.
3. **Given** uma mesma sessão, **When** ela atinge 100 perguntas, **Then** a sessão não aceita mais perguntas e o visitante é orientado a iniciar uma nova conversa mais tarde.
4. **Given** um chat do Telegram ou um número de WhatsApp, **When** ele envia mais de 10 mensagens em 1 minuto, **Then** as excedentes não acionam a IA, e o contato recebe no máximo um aviso de "aguarde" por janela.
5. **Given** uma origem limitada, **When** outra origem conversa com o mesmo agente, **Then** a outra conversa não é afetada.
6. **Given** uma pergunta recusada por limite, **Then** nenhum token é debitado do agente.

---

### User Story 4 - Teto diário de consumo do canal público e aviso ao dono (Priority: P2)

O dono do agente define (ou recebe por padrão) um teto de tokens que as conversas públicas podem consumir por dia. Ao atingir o teto, o agente responde aos visitantes que está indisponível no momento, sem tocar no resto do saldo do mês. O dono é avisado por e-mail quando o saldo fica baixo, quando acaba e quando o teto diário é atingido.

**Why this priority**: Os limites por origem (US3) não impedem um ataque distribuído (muitas origens). O teto diário garante que o pior caso de um dia ruim custe uma fração conhecida do saldo do mês, e o e-mail permite reagir sem precisar abrir o painel.

**Independent Test**: Definir um teto diário baixo, consumir até ele pelo chat do site e verificar que (a) novas perguntas públicas recebem a mensagem de indisponibilidade, (b) o chat de teste do painel continua funcionando, (c) o dono recebe um e-mail, (d) no dia seguinte o canal público volta a responder.

**Acceptance Scenarios**:

1. **Given** um agente com teto diário configurado, **When** as conversas públicas (site, Telegram e WhatsApp) do dia atingem o teto, **Then** novas perguntas públicas recebem a mensagem de indisponibilidade e não consomem tokens até a virada do dia.
2. **Given** o teto diário atingido, **When** o dono ou um membro testa o agente pelo painel, **Then** o teste continua funcionando enquanto houver saldo no mês.
3. **Given** um agente sem teto configurado pelo dono, **Then** vale o teto padrão de 10% do saldo mensal do plano por dia.
4. **Given** o saldo do agente abaixo de 10%, esgotado ou o teto diário atingido, **Then** o dono recebe um e-mail para cada um desses eventos, no máximo um e-mail por tipo de evento por dia.
5. **Given** um agente que usa a chave de IA do próprio dono, **Then** o teto diário também se aplica, com o mesmo padrão (10% da cota mensal de tokens do plano) e medido pelos tokens consumidos, para proteger a conta do dono no provedor.

---

### User Story 5 - Limites de tamanho e de conexões (Priority: P2)

Perguntas enormes e conexões em massa não conseguem inflar o custo nem derrubar o serviço.

**Why this priority**: Uma pergunta gigante custa tanto quanto dezenas de perguntas normais e escapa do limite por número de perguntas. Conexões em massa esgotam recursos do servidor.

**Independent Test**: Enviar uma pergunta acima do tamanho máximo (recusada com aviso claro, sem derrubar a conversa); abrir mais conexões simultâneas que o permitido a partir de uma origem (as excedentes são recusadas).

**Acceptance Scenarios**:

1. **Given** qualquer canal, **When** o visitante envia uma pergunta com mais de 2.000 caracteres, **Then** ela é recusada com uma mensagem dizendo o limite, sem chamar a IA e sem encerrar a conversa.
2. **Given** qualquer provedor de IA, **Then** cada resposta tem um teto de tamanho, igual para todos os provedores.
3. **Given** uma mesma origem, **When** ela tenta manter mais de 5 conversas em tempo real abertas ao mesmo tempo, **Then** as excedentes são recusadas.
4. **Given** uma mesma sessão, **When** uma segunda conexão tenta usá-la enquanto a primeira está aberta, **Then** a nova conexão substitui a anterior (que é encerrada) e as mensagens nunca são processadas em paralelo na mesma sessão.

---

### User Story 6 - Rastro de abuso para o dono e para a operação (Priority: P3)

O dono vê no painel quantas perguntas foram bloqueadas por limite e por teto, por canal e por dia. A operação do AvaBot consegue identificar a origem de um ataque.

**Why this priority**: Não impede o ataque, mas permite perceber, investigar e ajustar os limites.

**Independent Test**: Provocar bloqueios por limite e verificar que aparecem no painel do agente e que a sessão guarda a origem.

**Acceptance Scenarios**:

1. **Given** perguntas bloqueadas por limite de ritmo, tamanho ou teto diário, **Then** o painel do agente mostra o total do dia e dos últimos 30 dias, separado por motivo e por canal.
2. **Given** uma nova sessão pública, **Then** ela guarda a origem (endereço de rede real do visitante, navegador e site onde o widget está), visível só para a operação.
3. **Given** os registros do sistema, **Then** eles não guardam o conteúdo das conversas nem dados de contato dos visitantes.

### Edge Cases

- **Visitantes atrás do mesmo endereço de rede** (empresa, escola, operadora móvel): os limites por origem precisam de folga para não bloquear um escritório inteiro. O limite por sessão (10 perguntas/min) é o principal; o limite de sessões por origem (20/h) é mais folgado.
- **Endereço de rede forjado**: a origem só pode ser lida do cabeçalho preenchido pelo proxy de entrada do AvaBot; cabeçalhos enviados pelo próprio cliente são ignorados.
- **Teto diário muda no meio do dia**: vale o novo valor imediatamente; se o consumo do dia já passou dele, o canal público para até a virada.
- **Virada do dia**: o "dia" segue o fuso de Brasília (America/Sao_Paulo).
- **Teto diário maior que o saldo restante**: vale o que acabar primeiro.
- **Pergunta em andamento quando o teto é atingido**: a resposta em curso termina; o excedente dessa resposta é tolerado, como já acontece hoje com o saldo.
- **Sessões antigas abertas antes da mudança**: continuam retomáveis pelo navegador do visitante que tem o código de retomada; conexões sem o código passam a ser recusadas.
- **Chat de teste do painel**: não sofre os limites de ritmo por visitante nem o teto diário público, mas continua limitado pelo saldo do mês e pelo tamanho da pergunta.
- **WhatsApp no modo restrito**: as frases prontas para não autorizados continuam limitadas a uma por hora, como hoje; o limite novo vale para os contatos autorizados e para o modo aberto.
- **Mensagens de aviso**: "aguarde", "pergunta muito longa" e "indisponível no momento" são textos fixos e curtos, sem chamar a IA e sem consumir tokens.

## Requirements *(mandatory)*

### Functional Requirements

**Isolamento das conversas**

- **FR-001**: O sistema MUST recusar a conexão a uma sessão pública que não pertence ao agente do endereço usado.
- **FR-002**: O sistema MUST exigir o código de retomada da sessão para conectar-se a uma sessão pública existente; sem o código correto, a conexão é recusada.
- **FR-003**: O sistema MUST recusar mensagens em sessões de outro agente ou sem a credencial de retomada. *(Revisado na implementação: o encerramento é gravado a cada desconexão, inclusive ao recarregar a página, então recusar sessões encerradas quebraria a retomada; o limite de 100 perguntas por conversa cobre o abuso de sessões longas.)*
- **FR-004**: O sistema MUST permitir no máximo uma conexão ativa por sessão; uma nova conexão encerra a anterior.

**Autenticidade dos webhooks**

- **FR-005**: O webhook do WhatsApp MUST aceitar apenas chamadas que apresentem a credencial combinada com o provedor para aquele agente; as demais são descartadas sem chamar a IA nem enviar mensagens.
- **FR-006**: O webhook do Telegram MUST continuar exigindo a credencial secreta já existente.

**Limites de ritmo**

- **FR-007**: O sistema MUST limitar cada sessão do chat do site a 10 perguntas por minuto e 100 perguntas no total.
- **FR-008**: O sistema MUST limitar cada origem a 20 novas sessões por hora em um mesmo agente.
- **FR-009**: O sistema MUST limitar cada chat do Telegram e cada número de WhatsApp a 10 mensagens por minuto que acionam a IA.
- **FR-010**: O sistema MUST limitar cada origem a 5 conversas em tempo real abertas ao mesmo tempo.
- **FR-011**: Os limites de ritmo MUST ser aplicados antes de qualquer chamada à IA, e mensagens recusadas MUST NOT consumir tokens.
- **FR-012**: Quando um limite é atingido, o visitante MUST receber uma mensagem curta e fixa dizendo para aguardar (ou para iniciar nova conversa, no caso do total por sessão), no máximo uma vez por janela de limite nos canais de mensagem.
- **FR-013**: Os valores dos limites de ritmo MUST ser ajustáveis pela operação do AvaBot sem nova versão do sistema; os valores desta spec são os padrões.

**Tamanho**

- **FR-014**: O sistema MUST recusar perguntas com mais de 2.000 caracteres em todos os canais, com mensagem informando o limite, sem encerrar a conversa.
- **FR-015**: O sistema MUST aplicar o mesmo teto de tamanho de resposta a todos os provedores de IA.
- **FR-016**: Uma mensagem malformada ou acima do tamanho MUST NOT derrubar a conversa em tempo real.

**Teto diário e avisos ao dono**

- **FR-017**: Cada agente MUST ter um teto diário de tokens para o canal público (site, Telegram e WhatsApp somados); o padrão é 10% do saldo mensal do plano.
- **FR-018**: O dono MUST poder alterar o teto diário no painel, entre 1% e 100% da cota mensal de tokens do plano, ou voltar ao padrão. O teto MUST NOT poder ser desligado.
- **FR-019**: Atingido o teto diário, perguntas públicas MUST receber a mensagem de indisponibilidade sem consumir tokens até a virada do dia (fuso de Brasília); o chat de teste do painel MUST continuar funcionando enquanto houver saldo no mês.
- **FR-020**: O teto diário MUST valer também para agentes com chave de IA própria do dono, medido pelos tokens consumidos, com o mesmo padrão dos demais: 10% da cota mensal de tokens do plano do agente.
- **FR-021**: O sistema MUST enviar e-mail ao dono quando o saldo fica abaixo de 10%, quando o saldo se esgota e quando o teto diário é atingido, no máximo um e-mail por tipo de evento por dia, sem expor detalhes técnicos.

**Rastro**

- **FR-022**: Cada sessão pública MUST guardar a origem (endereço de rede real, navegador e site do widget), lida de forma que o visitante não consiga forjá-la, visível apenas para a operação.
- **FR-023**: O sistema MUST contar as perguntas bloqueadas por motivo (ritmo, tamanho, teto diário, saldo) e por canal, e o painel do agente MUST mostrar os totais do dia e dos últimos 30 dias.
- **FR-024**: Os registros do sistema MUST NOT gravar o conteúdo das conversas, prompts completos nem dados de contato dos visitantes.

### Key Entities

- **Sessão de chat** (existente): ganha a origem da conversa (endereço de rede, navegador, site) e passa a ser vinculada obrigatoriamente a um agente e a um código de retomada para reconexão.
- **Teto diário do agente**: valor de tokens por dia para o canal público, definido pelo dono ou padrão do plano.
- **Consumo diário público do agente**: tokens consumidos no dia pelo canal público, comparados ao teto.
- **Bloqueio**: contagem de perguntas recusadas por agente, dia, canal e motivo.
- **Aviso ao dono**: registro de qual e-mail de saldo/teto já foi enviado no dia, para não repetir.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: 100% das tentativas de conectar-se a uma sessão de outro agente ou sem o código de retomada são recusadas.
- **SC-002**: 100% das chamadas ao webhook do WhatsApp sem credencial válida são descartadas sem consumo de tokens nem envio de mensagens.
- **SC-003**: Um robô único disparando perguntas sem parar consome no máximo o equivalente a 10 perguntas por minuto por sessão, e no máximo 2.000 perguntas por hora a partir de uma origem.
- **SC-004**: Mesmo sob ataque distribuído, o consumo público de um agente em um dia nunca passa do teto diário mais a resposta em andamento; no padrão, um dia de ataque consome no máximo cerca de 10% do saldo do mês.
- **SC-005**: Durante um ataque de uma origem, visitantes legítimos de outras origens conversam sem bloqueio nem lentidão perceptível.
- **SC-006**: O dono recebe o e-mail de teto atingido ou de saldo esgotado em até 5 minutos do evento.
- **SC-007**: Nenhuma mensagem recusada por limite, tamanho ou teto aparece como consumo de tokens.
- **SC-008**: Visitantes legítimos (até 10 perguntas por minuto, perguntas de até 2.000 caracteres) não percebem nenhuma mudança.

## Assumptions

- **Base do teto nos planos sem cota mensal** (Gratuito e Basic, que só usam chave própria): o teto diário é calculado sobre 1.000.000 de tokens (configurável em `ChatLimits.CapBaseTokensWithoutPlanQuota`), porque 10% de zero bloquearia todo o atendimento.
- **Origem** é o endereço de rede real do visitante, informado pelo proxy de entrada do AvaBot. Visitantes atrás do mesmo endereço compartilham os limites por origem, por isso eles são folgados.
- **Verificação humana (captcha)** fica fora do escopo: os limites de ritmo, o teto diário e os avisos cobrem o risco de esgotamento sem atrito para o visitante e sem dependência de um serviço externo. Pode ser uma feature futura se o rastro (US6) mostrar ataques distribuídos frequentes.
- **Lista de sites permitidos para o widget** fica fora do escopo: a origem declarada pelo navegador é fácil de forjar fora dele, então não protege contra robôs; o teto diário é a proteção efetiva.
- O mínimo do teto diário configurável é 1% da cota mensal do plano, para o dono não desligar o canal por engano; o máximo é 100%, e não há opção "sem teto" (em dias de campanha, o dono sobe o teto).
- **Ordem de entrega**: a US1 (isolamento das conversas) sai primeiro, como entrega própria em homologação e produção, antes do resto da feature, porque a falha expõe dados pessoais em produção hoje. As demais histórias seguem depois.
- A "credencial do provedor" do WhatsApp segue o mecanismo do provedor de WhatsApp que for usado; hoje o WhatsApp está desligado em produção, então a correção precisa estar pronta antes de religá-lo.
- O e-mail ao dono reaproveita os e-mails transacionais existentes e vai para o dono do agente (não para todos os membros).
- O chat de teste do painel é acessado só por pessoas autenticadas com acesso ao agente, por isso fica fora dos limites por visitante e do teto diário público.
- Limites de ritmo podem ser contados na memória de cada instância do servidor; com mais de uma instância, o limite efetivo por origem pode ser multiplicado pelo número de instâncias, o que é aceitável enquanto o teto diário (contado de forma global) for o freio final.
