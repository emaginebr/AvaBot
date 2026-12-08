# Research: MCP por agente

## R1. Um catálogo único de funções do agente (MCP e chat do painel)

**Decision**: As 38 ferramentas que hoje vivem em `AvaBot.API/Mcp/Tools/*` passam a ser **funções do
agente** em `AvaBot.Application/Services/AgentFunctions/`. Cada função declara: nome (o mesmo de hoje,
ex.: `listar_documentos`), título, descrição, JSON Schema dos parâmetros (sem `agentId`), se é só
leitura, se é **irreversível** (FR-011), recurso de plano exigido (Telegram, WhatsApp, Power BI) e se é
exclusiva do dono. O código de cada uma recebe um `AgentFunctionContext` (agente já resolvido, usuário
que age, origem) e os argumentos em `JsonElement`, e devolve o mesmo DTO de hoje.

Dois adaptadores usam o catálogo:
- **MCP**: uma subclasse de `McpServerTool` (`AgentFunctionMcpTool`) por função, registrada com
  `WithTools(IEnumerable<McpServerTool>)` do `ModelContextProtocol.AspNetCore` 2.2.0 (API conferida no
  pacote). `ProtocolTool` vem do catálogo; `InvokeAsync` resolve o agente pelo token e chama o runner.
- **Chat do painel**: um `AgentFunctionToolset` com `ChatToolDefinition` (o tipo que o Power BI já usa
  no `ChatService`) e `ExecuteAsync(ChatToolCall)`.

**Rationale**: Uma só fonte de verdade para nome, descrição, validação e regras (plano, dono,
credenciais); o chat não pode chamar classes da camada API (Clean Architecture), e duplicar 38 funções
divergiria rápido.

**Alternatives considered**:
- Manter as classes `[McpServerToolType]` e invocá-las do chat por um gateway na API: exigiria montar
  `RequestContext` com um `McpServer` falso e inverter dependência Application → API.
- Duplicar só as funções mais usadas no chat: contradiz "todas as funções" (spec).

## R2. Token do agente: tabela nova e corte das chaves de conta

**Decision**: Tabela nova `avabot_agent_mcp_tokens` (agente, nome, hash SHA-256, prefixo de 8
caracteres, quem criou, situação, datas). Valor `avabot_agt_` + 32 bytes base64url (54 caracteres),
gerado e comparado como em `McpAccessKey` hoje. O handler de autenticação MCP passa a aceitar só esse
formato; um valor com o prefixo antigo `avabot_mcp_` é recusado com a mensagem de FR-012.

A migração `AgentScopedMcp` **remove** a tabela `avabot_mcp_access_keys`, junto com entidade,
repositório, service, controller, validador e telas.

**Rationale**: Q3 = A (as chaves de conta param na implantação). Prefixo diferente permite a mensagem
específica sem consultar a tabela antiga. Manter a tabela só para recusar seria código morto.

**Alternatives considered**: Converter cada chave de conta em tokens por agente: impossível sem o valor
em claro (só há o hash) e contrário à decisão Q3.

## R3. Em nome de quem a função age

**Decision**:
- **Token**: o agente vem do token; os services, que exigem um usuário membro, recebem o
  `OwnerUserId` do agente (o dono é sempre membro, feature 023). As funções exclusivas do dono
  (`definir_agente_ativo`) **não** entram no catálogo do token (FR-008). Autoria registrada no log de
  uso (FR-015) como "token {nome}".
- **Chat do painel**: o usuário da sessão do painel (R5), que precisa continuar membro; regras de dono
  aplicadas normalmente pelos services.

**Rationale**: Não exige reescrever a checagem de membro de todos os services; FR-007 (token vale mesmo
que o criador saia) fica garantido porque não depende de quem criou.

**Alternatives considered**: Um "usuário de sistema" por agente: muda o modelo de membros e polui as
listas de membros.

## R4. Plano

**Decision**: `IAgentPlanPolicy.Ensure(agent, Mcp)` no runner, para as duas origens (Q1 = A). No chat
do painel, sem MCP no plano, o toolset não é montado e o prompt recebe uma linha dizendo que a gestão
pelo chat exige o plano Business; o modelo responde com essa explicação. Recursos específicos
(Telegram, WhatsApp, Power BI) continuam exigidos por função, como hoje.

## R5. Segurança do chat do painel

**Decision**: Hoje o WebSocket do chat não autentica: `channel=panel` só rotula consumo. Para executar
funções de gestão:
1. `avabot_chat_sessions` ganha `panel_user_id` (preenchido só por `POST sessions` com canal painel,
   que já exige JWT de membro).
2. O WebSocket, para sessões com `panel_user_id`, exige o JWT do usuário no parâmetro `access_token`
   (navegador não envia header em WebSocket), valida com os mesmos parâmetros do JwtBearer e confere
   que o `sub` é o `panel_user_id`. Sem isso, a conexão é recusada (401).
3. Antes de cada mensagem, o usuário precisa continuar membro do agente; se não for, as funções não
   são oferecidas.
4. O toolset só é montado quando a **sessão gravada** é do canal painel com `panel_user_id`, nunca pelo
   parâmetro `channel` da URL.

**Rationale**: Sem isso, qualquer pessoa com um `sessionId` (sequencial) poderia administrar o agente
pelo WebSocket. SC-004.

**Alternatives considered**: Exigir o `resumeToken` da sessão: protege a sessão, mas não confirma que
o usuário continua membro; o JWT faz as duas coisas.

## R6. Confirmação de alterações irreversíveis (FR-011)

**Decision**: Imposta no servidor, não só no prompt. Funções marcadas como irreversíveis
(`remover_documento`, `remover_contato_whatsapp`, `rejeitar_solicitacao_whatsapp`,
`desvincular_dataset_powerbi`), quando chamadas no chat do painel:
- 1ª chamada: não executa; grava uma confirmação pendente (função + argumentos normalizados + rodada do
  usuário) em `IMemoryCache` por sessão (10 min) e devolve ao modelo
  `{ "requiresConfirmation": true, "summary": "Remover o documento politica.md" }`. O prompt instrui
  a pedir confirmação com esse resumo.
- Só executa numa rodada **posterior** do usuário (a mensagem seguinte), com a mesma função e os mesmos
  argumentos; a confirmação é de uso único e expira na rodada seguinte se não for usada (mudar de
  assunto → descartada).

Pelo token (assistente externo) não há confirmação: o cliente MCP já tem a própria aprovação de
ferramentas, e as anotações `destructiveHint` passam a ser enviadas.

**Rationale**: O modelo poderia chamar a função duas vezes na mesma rodada; a regra de "rodada
posterior" garante que um humano respondeu entre o pedido e a execução.

## R7. Registro de uso (FR-015)

**Decision**: Tabela `avabot_agent_function_logs` (agente, função, origem, token, usuário, sucesso,
erro resumido até 500 caracteres, horário), gravada pelo runner. Sem argumentos nem resultados (podem
ter conteúdo de documentos). Limpeza diária dos registros com mais de 90 dias por um
`BackgroundService`. Leitura paginada na área MCP do agente.

## R8. Limite de rodadas no chat

**Decision**: As funções do agente usam o mesmo laço de ferramentas do `ChatService` que o Power BI
usa; os dois toolsets são combinados quando ambos existem. Limite de chamadas por mensagem:
`AgentFunctions:MaxCallsPerMessage` (padrão 8).

## R9. Interface

**Decision**: Página nova **MCP** (`/admin/mcp`, item "MCP" no menu do agente, com a trava de plano
da feature 028): instruções de conexão, tokens do agente (criar, copiar uma vez, revogar) e registro
de uso. "Minha conta" troca a seção de chaves por um aviso com link (FR-016). O chat flutuante envia o
JWT no `access_token` do WebSocket.
