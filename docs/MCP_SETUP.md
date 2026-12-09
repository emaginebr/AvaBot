# MCP para assistentes de IA

> Como conectar o Claude, o Cursor, o VS Code ou outro assistente compatível com MCP (Model Context Protocol) a um agente do AvaBot, para que ele configure e inspecione o agente por conversa. E como o próprio agente usa as mesmas funções no chat do painel.

**Created:** 2026-10-12
**Last Updated:** 2026-12-09

---

## O que é

O AvaBot expõe um **servidor MCP remoto** no mesmo endereço da API. Desde a feature 029, o acesso é **por agente**: cada token pertence a um agente e só opera aquele agente. Um assistente conectado com o token ajusta o prompt e o modelo de IA, lê as conversas e os logs de consulta Power BI, faz perguntas de teste, configura datasets e schema do Power BI, registra o webhook do Telegram, cuida do controle de acesso do WhatsApp e mantém a base de conhecimento.

As mesmas funções ficam disponíveis para o **próprio agente no chat do painel** (seção 6): quem está logado no dashboard pede "adicione este documento" ou "mostre as últimas conversas" e o agente executa sobre si mesmo.

Regras que valem sempre, por construção:

- **O token opera só o agente dele.** As ferramentas não recebem `agentId` e nenhuma resposta traz dados de outro agente.
- **Agentes não são excluídos.** Suspender e reativar são ações do dono, feitas no painel ou no chat do painel; o token não faz isso.
- **Nenhuma função lê ou grava credenciais**: chave de API do modelo, Directory ID, App ID e segredo do Power BI, token do bot do Telegram, segredo do webhook e token do WhatsApp. As respostas trazem apenas "configurado / não configurado". Uma chamada que inclua um desses campos é recusada por inteiro e nada é gravado.
- **Plano com MCP.** O MCP só funciona nos planos Business, Business + BI e Max (feature 028; veja [PLANS.md](PLANS.md)).

Não é preciso instalar nada no servidor: só o endereço e um token do agente.

> Diagrama dos dois caminhos (token e chat do painel) até a execução das funções: [`agent-mcp-flow.mmd`](agent-mcp-flow.mmd).

---

## 1. Criar o token do agente

1. Entre no painel, selecione o agente e abra o item **MCP** do menu do agente (`/admin/mcp`).
2. Em **Tokens do agente**, clique em **Criar token** e dê um nome (1 a 100 caracteres; ex.: `Claude do notebook`).
3. Copie o valor exibido. **Ele aparece uma única vez**: depois, a tela mostra só o início do valor, e o caminho é revogar e criar outro.

Detalhes:

- O token tem o formato `avabot_agt_` seguido de 43 caracteres. Só o hash é guardado no banco.
- Cada agente tem **no máximo 10 tokens ativos**. Acima disso, a criação é recusada com "Limite de 10 tokens ativos por agente.". O contador aparece na tela ("3 de 10 tokens ativos").
- Qualquer membro do agente cria, vê e revoga os tokens do agente. A lista mostra nome, início do valor, quem criou, data de criação, último uso e situação.
- O token pertence ao agente, não a quem o criou: ele **continua valendo** se o criador deixar o agente. A coluna "Criado por" ajuda os outros membros a decidir se revogam.
- Crie um token por assistente ou por máquina, para revogar um sem afetar os outros.
- Se o plano do agente não inclui o MCP, a página mostra só a trava do plano ("O plano Basic não inclui o MCP. Disponível a partir do plano Business.") e não é possível criar tokens.

### Endereço do servidor

O endereço aparece na própria página MCP (campo **Endereço do servidor MCP**, com botão de copiar). Ele é montado a partir de `App:PublicUrl` + `/api/mcp`.

| Ambiente | Endereço |
|---|---|
| Produção | `https://avabot.net/api/mcp` |
| Homologação | `https://homolog.avabot.net/api/mcp` |
| Desenvolvimento local (API direta) | `http://localhost:5000/mcp` |

Toda requisição leva o cabeçalho `Authorization: Bearer <token>`. O token do painel (JWT) **não** funciona no MCP, e o token do agente **não** funciona nas rotas do painel.

---

## 2. Chaves antigas da conta (`avabot_mcp_`)

Até a feature 028, a chave MCP era da **conta** (criada em "Minha conta", prefixo `avabot_mcp_`) e valia para todos os agentes de que a pessoa era membro. **Essas chaves deixaram de funcionar na implantação da feature 029.** Uma chamada com elas recebe `401`:

```json
{ "sucesso": false, "mensagem": "Esta chave não vale mais: o MCP agora é por agente. Crie um token na área MCP do agente." }
```

"Minha conta" não cria mais chaves: a seção virou um aviso com link para a página MCP do agente. Para voltar a usar o assistente, crie um token em cada agente que ele deve operar e troque o valor na configuração do cliente (um servidor MCP por agente, com nomes diferentes, se quiser operar vários).

---

## 3. Conectar o assistente

A página MCP do agente mostra os exemplos abaixo com o endereço do ambiente já preenchido. Troque `<token>` pelo valor do token.

### Claude Code

```bash
claude mcp add --transport http avabot https://avabot.net/api/mcp --header "Authorization: Bearer <token>"
```

Rode na pasta do projeto ou use `--scope user` para valer em todos os projetos. Confira com `claude mcp list`.

### Claude Desktop

Arquivo `claude_desktop_config.json` (**Configurações > Desenvolvedor > Editar configuração**). Requer Node.js: o `mcp-remote` faz a ponte entre o Claude Desktop e o servidor remoto, e o cabeçalho vai por variável de ambiente.

```json
{
  "mcpServers": {
    "avabot": {
      "command": "npx",
      "args": ["-y", "mcp-remote", "https://avabot.net/api/mcp", "--header", "Authorization:${AUTH_HEADER}"],
      "env": { "AUTH_HEADER": "Bearer <token>" }
    }
  }
}
```

Reinicie o Claude Desktop depois de salvar. O assistente pede confirmação na primeira vez que usa cada ferramenta.

### Cursor

Arquivo `.cursor/mcp.json` (projeto) ou `~/.cursor/mcp.json` (global):

```json
{
  "mcpServers": {
    "avabot": {
      "url": "https://avabot.net/api/mcp",
      "headers": { "Authorization": "Bearer <token>" }
    }
  }
}
```

### VS Code

Arquivo `.vscode/mcp.json` do workspace:

```json
{
  "servers": {
    "avabot": {
      "type": "http",
      "url": "https://avabot.net/api/mcp",
      "headers": { "Authorization": "Bearer <token>" }
    }
  }
}
```

### Outros clientes

Qualquer cliente MCP que aceite transporte **Streamable HTTP** com cabeçalho personalizado funciona: informe a URL do servidor e `Authorization: Bearer <token>`.

### Primeira pergunta

Pergunte ao assistente: **"quem sou eu no AvaBot?"**. Ele chama `quem_sou_eu` e responde com o agente do token (id, nome, slug, plano e recursos do plano) e o nome do token usado. Se responder que o token é inválido, confira se copiou o valor inteiro e se o endereço termina em `/mcp`.

---

## 4. Ferramentas disponíveis

O catálogo tem 37 funções; o token expõe **36** (todas menos `definir_agente_ativo`). Os nomes e o comportamento são os mesmos de antes, mas **nenhuma recebe `agentId`**: todas operam o agente do token.

| Grupo | Ferramenta | O que faz |
|---|---|---|
| Agente | `quem_sou_eu` | Agente do token (id, nome, slug, plano, recursos) e nome do token |
| | `obter_agente` | Detalhes do agente, incluindo prompt, modelo e indicadores de credencial |
| | `atualizar_agente` | Atualização parcial (nome, descrição, coleta de dados, nome do bot); renomear regenera o slug |
| Modelos de IA | `obter_modelos_ia` | Prompt de sistema, modo (AvaBot ou próprio), provedor, modelo, se há chave salva e saldo de tokens do mês |
| | `atualizar_modelos_ia` | Prompt de sistema, modo, provedor e modelo; não aceita chave de API |
| Conversas | `listar_sessoes` | Sessões paginadas, mais recentes primeiro, com canal e contagem de mensagens |
| | `listar_mensagens` | Mensagens de uma sessão em ordem, com papel visitante/agente |
| | `listar_consultas_bi` | Logs de consulta Power BI, com filtro `status` = success, error ou timeout |
| | `testar_agente` | Pergunta de teste com rastro completo; não cria sessão |
| Power BI | `obter_powerbi` | Ligado, credencial configurada, último teste, datasets |
| | `definir_powerbi_ativo` | Liga ou desliga (ligar exige credencial e schema) |
| | `testar_conexao_powerbi` | Teste de conexão por etapa |
| | `listar_workspaces_powerbi` | Workspaces e datasets disponíveis |
| | `listar_datasets_powerbi` | Datasets vinculados |
| | `vincular_dataset_powerbi` | Vincula um dataset |
| | `atualizar_dataset_powerbi` | Nome e descrição do dataset |
| | `desvincular_dataset_powerbi` | Remove o vínculo (irreversível) |
| | `gerar_schema_powerbi` | Lê tabelas, colunas e medidas do Power BI |
| | `obter_schema_powerbi` | Devolve o schema gravado |
| | `descrever_schema_powerbi` | Grava descrições de tabelas, colunas e medidas |
| Canais | `obter_telegram` | Nome do bot, bot configurado, webhook registrado |
| | `registrar_webhook_telegram` | Registra o webhook com o token já informado no painel |
| | `obter_whatsapp` | Status da conexão do WhatsApp |
| Acesso ao WhatsApp | `obter_acesso_whatsapp` | Modo de acesso, frases prontas e contadores |
| | `atualizar_acesso_whatsapp` | Modo (1 = todos, 2 = só autorizados) e frases; parcial, com `restoreDefaults` |
| | `listar_contatos_whatsapp` | Contatos autorizados |
| | `adicionar_contato_whatsapp` | Autoriza um contato (nome e telefone) |
| | `atualizar_contato_whatsapp` | Edita nome e telefone |
| | `remover_contato_whatsapp` | Remove um contato (irreversível) |
| | `listar_solicitacoes_whatsapp` | Pedidos de acesso (filtro: pendente, aprovada, rejeitada) |
| | `aprovar_solicitacao_whatsapp` | Aprova um pedido e cria o contato |
| | `rejeitar_solicitacao_whatsapp` | Rejeita um pedido pendente (irreversível) |
| Base | `listar_documentos` | Documentos da base com situação de processamento |
| | `adicionar_documento` | Adiciona um documento de texto (Markdown, até 10 MB) |
| | `reprocessar_documento` | Reprocessa um documento |
| | `remover_documento` | Remove um documento (irreversível) |

As quatro irreversíveis (`remover_documento`, `remover_contato_whatsapp`, `rejeitar_solicitacao_whatsapp`, `desvincular_dataset_powerbi`) são anunciadas ao cliente com `destructiveHint: true`; a aprovação fica a cargo do próprio cliente MCP.

Listas são paginadas (`page`, `pageSize`); o assistente pede as próximas páginas. As consultas Power BI feitas por perguntas de teste entram no log de consultas do agente, como no teste do painel.

### Ferramentas que saíram

| Ferramenta | Motivo |
|---|---|
| `listar_agentes` | O token opera um único agente |
| `criar_agente` | Criar agente é ação da conta, feita no painel |
| `definir_agente_ativo` | Exclusiva do dono; o token não representa uma pessoa. Continua no painel e no chat do painel (só para o dono) |

### Plano

- **Plano sem MCP** (Gratuito, Basic, Pro): a listagem de ferramentas continua respondendo, para o cliente conectar, mas toda chamada devolve erro com a mensagem padrão do plano, que cita o plano mínimo (Business). Os tokens **não são apagados**: voltam a valer se o plano voltar a incluir o MCP.
- **Recursos por função**: as funções de Telegram, WhatsApp e Power BI exigem também o recurso no plano, como no painel.

---

## 5. O que o assistente não pode fazer

| Operação | Onde fazer |
|---|---|
| Criar, excluir, suspender ou reativar um agente | Painel (suspender e reativar: só o dono; agentes não são excluídos) |
| Operar outro agente | Crie um token na página MCP daquele agente |
| Informar, trocar ou remover a chave de API do modelo | Painel, Modelos de IA |
| Informar Directory ID, App ID ou segredo do Power BI | Painel, Agentes > (agente) > Power BI |
| Informar o token do bot do Telegram ou regenerar o segredo do webhook | Painel, Agentes > (agente) > Telegram |
| Parear o WhatsApp (QR code) ou desconectar | Painel, Agentes > (agente) > WhatsApp |
| Enviar arquivos binários para a base | Painel, Base de conhecimento (só `.md`) |
| Trocar de plano ou pagar o plano vencido | Painel, Plano (dono) |
| Comprar tokens | Painel, Tokens de IA (dono) |
| Gerenciar membros, convites e tokens | Painel |

Quando o assistente precisa de uma credencial, ele responde com a orientação de onde informá-la no painel.

---

## 6. O agente no chat do painel

No dashboard, com o agente selecionado, o chat flutuante conversa com o próprio agente pelo canal **Painel**. Nesse canal o agente tem as funções do MCP sobre si mesmo, executadas com as permissões de quem está logado.

Quando as funções existem:

- **Só para membros logados.** A sessão do painel guarda quem a abriu (`panel_user_id`) e o WebSocket exige o JWT da pessoa no parâmetro `access_token` (`/ws/chat/{slug}?sessionId=...&channel=panel&access_token=<JWT>`); o `sub` do JWT precisa ser o dono da sessão, senão a conexão é recusada com `401`. Antes de cada mensagem o sistema confere se a pessoa continua membro do agente.
- **Só com plano que inclui o MCP.** Nos demais planos o chat continua só conversando; se a pessoa pedir uma ação de gestão, o agente explica que o plano não inclui o MCP e cita o plano mínimo.
- **Nunca em conversas públicas.** Site, widget, Telegram e WhatsApp não recebem as funções; o toolset só é montado pela sessão gravada do painel, nunca pelo parâmetro `channel` da URL.

O que muda em relação ao token:

- São **36 funções**: as do token, menos `testar_agente` (evita o agente conversar consigo mesmo), mais `definir_agente_ativo`, que só executa se a pessoa for o dono (para os demais membros a função responde "Só o dono do agente pode fazer isso.").
- **Confirmação das irreversíveis.** Antes de `remover_documento`, `remover_contato_whatsapp`, `rejeitar_solicitacao_whatsapp` ou `desvincular_dataset_powerbi`, o agente descreve o que vai fazer (ex.: "Remover o documento politica.md") e pede confirmação. A regra é imposta no servidor: a função só executa numa mensagem **seguinte** da pessoa, com a mesma função e os mesmos argumentos. A confirmação vale para uma única ação, expira em 10 minutos e é descartada se a pessoa mudar de assunto. Consultas e alterações reversíveis são executadas direto.
- Até **8 funções por mensagem** (`AgentFunctions:MaxCallsPerMessage`).
- Enquanto uma função roda, o chat mostra uma linha discreta ("Adicionando documento…"), alimentada pelas mensagens `{ "type": "function", "name": "...", "status": "running" | "done" | "error" }` do WebSocket.
- As rodadas que usam funções consomem tokens do agente como qualquer outra rodada (features 026 e 027); sem saldo, o chat responde a mensagem de saldo esgotado.

Exemplos de pedidos: "quantos documentos você tem na base?", "adicione este texto como documento faq-entregas.md", "mostre as últimas conversas", "ligue o Power BI", "aprove o pedido de acesso da Maria".

---

## 7. Revogar um token

Na página MCP do agente, clique em **Revogar** no token e confirme ("Revogar o token X? Assistentes que o usam perdem o acesso na hora."). A próxima requisição com ele recebe `401` "Token inválido ou revogado."; não há cache. O token continua na lista como revogado, com a data. Qualquer membro do agente pode revogar qualquer token do agente.

A lista mostra o **último uso** de cada token, útil para descobrir tokens esquecidos.

---

## 8. Registro de uso

Toda função executada, pelo token ou pelo chat do painel, gera uma linha no **Registro de uso** da página MCP do agente (`GET /agents/{id}/mcp-logs`): data, função, origem ("Token: nome do token" ou "Chat do painel: pessoa") e resultado (ok ou erro, com a mensagem resumida). Chamadas recusadas (credencial nos argumentos, plano sem MCP, ação exclusiva do dono) também entram, como erro.

- Argumentos e resultados **não** são gravados (podem ter conteúdo de documentos).
- Os registros ficam na tabela `avabot_agent_function_logs` e são apagados depois de **90 dias** por uma limpeza diária.

Além disso, cada `tools/call` do MCP gera uma linha no log técnico da API (leituras em `Debug`, escritas em `Information`), sem argumentos e sem o valor do token:

```
MCP tool=atualizar_agente agentId=12 mcpTokenId=3 sucesso=True durationMs=48
```

---

## 9. Deploy

O servidor MCP usa Streamable HTTP sem estado: qualquer instância da API atende qualquer requisição, sem afinidade de sessão. As respostas de `tools/call` podem vir em `text/event-stream`, então o proxy que publica a API precisa, para `/api/mcp`:

- repassar a resposta **sem buffer** (`proxy_buffering off` no nginx, ou equivalente);
- timeout de leitura de pelo menos **120 s**, porque uma pergunta de teste pode demorar o mesmo que no painel.

O WebSocket do chat do painel passa a carregar o JWT na query string (`access_token`); o proxy não deve registrar query strings de `/ws/chat` em log.

Nenhuma variável de ambiente nova é obrigatória (`AgentFunctions:MaxCallsPerMessage` é opcional, padrão 8). A migração **`AgentScopedMcp`**, aplicada na subida da API, cria `avabot_agent_mcp_tokens` e `avabot_agent_function_logs`, adiciona `panel_user_id` em `avabot_chat_sessions` e **remove a tabela das chaves por conta**, por isso as chaves `avabot_mcp_` param de valer na implantação.

---

## 10. Depuração sem assistente

Com `curl` (API local):

```bash
curl -s http://localhost:5000/mcp \
  -H "Authorization: Bearer <token>" \
  -H "Content-Type: application/json" -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"quem_sou_eu","arguments":{}}}'
```

Com o MCP Inspector: `npx @modelcontextprotocol/inspector`, transporte "Streamable HTTP", URL do servidor e o cabeçalho `Authorization`.

Respostas de erro de negócio vêm com `isError: true` e a mensagem em português no `content`. Erros de autenticação vêm como `401` com o envelope `{"sucesso":false,"mensagem":"..."}`:

| Mensagem | Causa |
|---|---|
| `Token inválido ou revogado.` | Token ausente, errado ou revogado, sem distinção |
| `Esta chave não vale mais: o MCP agora é por agente. Crie um token na área MCP do agente.` | Chave antiga da conta (`avabot_mcp_`) |
