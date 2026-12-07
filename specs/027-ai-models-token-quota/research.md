# Research: Modelos de IA, cota mensal de tokens e chat no painel (027)

## R1. Como falar com três provedores

**Decision**: dois adaptadores de protocolo atrás de uma interface própria:
- **OpenAI-compatible**: o OpenAI SDK 2.10 que já está no projeto, com
  `OpenAIClientOptions.Endpoint` apontando para a URL do provedor. Atende a OpenAI (URL padrão) e o
  Qwen no modo "compatível com OpenAI".
- **Anthropic-compatible**: o SDK oficial da Anthropic para C# (`Anthropic` no NuGet, 13.17.0,
  `client.Messages.Create` / `CreateStreaming`). Atende o Claude (URL padrão da Anthropic) e o Qwen
  no modo "compatível com Claude" (`BaseUrl` trocada).

A escolha do adaptador vem do provedor e, no Qwen, do tipo de URL: OpenAI → OpenAI-compatible;
Claude → Anthropic-compatible; Qwen → o tipo escolhido.

**Rationale**:
- A interface atual (`IOpenAIService`) já usa tipos próprios (`ChatCompletionMessage`,
  `ChatToolDefinition`, `ChatToolCall`), e nenhum chamador conhece tipos da OpenAI. Basta trocar a
  implementação por um roteador.
- O SDK oficial da Anthropic cuida de streaming SSE, tool use, usage e erros tipados. Escrever o
  protocolo à mão com `HttpClient` duplicaria isso e erraria em detalhes (blocos de thinking,
  `stop_reason`).

**Alternatives considered**:
- `Microsoft.Extensions.AI` (`IChatClient`) para unificar tudo: já vem transitivamente pelo MCP,
  mas exigiria mais um pacote (`Microsoft.Extensions.AI.OpenAI`) e esconderia o usage por rodada que
  a feature 026 precisa.
- Só OpenAI-compatible para todos (Claude via camada de compatibilidade OpenAI): perde recursos e o
  usage detalhado do Claude, e a camada não é a forma recomendada de usar o Claude.

**Impacto na constitution**: o pacote `Anthropic` é dependência nova. Isso pede uma emenda MINOR na
tabela "Stack Tecnológica" (linha "Anthropic SDK | 13.x | Chat e tool calling com Claude e
endpoints compatíveis") e a troca de "OpenAI SDK — Chat, embeddings e tool calling" por "Chat e
tool calling em endpoints compatíveis com OpenAI". Veja Complexity Tracking no plano.

## R2. Detalhes do Claude (Messages API)

**Decision**:
- `max_tokens`: 4.096 nas respostas do chat e 512 na reescrita de busca (mesmos tetos de hoje).
- Não enviar `thinking`. Nos modelos atuais o thinking adaptativo é o padrão, e
  `{type: "disabled"}` dá erro 400 no Opus 5.5. A profundidade é controlada por
  `output_config.effort`: `low` no chat e na reescrita (resposta rápida e barata).
- `tool_choice` sempre `auto`. As formas forçadas (`any`/`tool`) dão 400 no Opus 5.5 e no Sonnet 5.5.
- No loop de ferramentas, devolver ao modelo **todos** os blocos da resposta, inclusive `thinking`
  com a assinatura, reconstruindo cada bloco como `*Param`. O SDK não tem `.ToParam()`.
- Tratar `stop_reason == "refusal"`: entregar a mensagem genérica de "não consigo ajudar com isso"
  e registrar o usage normalmente.
- Fallback server-side em recusa (`fallbacks: "default"`, beta `server-side-fallback-2026-07-01`):
  ligado só para o provedor Claude com URL oficial, nos modelos que o aceitam. Endpoints
  compatíveis, como o Qwen, não conhecem o parâmetro.
- Lista inicial de modelos Claude: `claude-sonnet-5-5` (padrão), `claude-opus-5-5`,
  `claude-haiku-5-5`, `claude-sonnet-5` e `claude-opus-5`.
- Usage por rodada: `usage.input_tokens`, `output_tokens`, `cache_read_input_tokens`. No
  streaming, o usage chega em `message_start` (entrada) e `message_delta` (saída acumulada).

## R3. Detalhes do Qwen

**Decision**:
- URLs padrão da Alibaba Cloud Model Studio, que a tela oferece pré-preenchidas e a pessoa pode
  trocar:
  - compatível com OpenAI: `https://dashscope-intl.aliyuncs.com/compatible-mode/v1`;
  - compatível com Claude: `https://dashscope-intl.aliyuncs.com/apps/anthropic`.
- Lista inicial de modelos: `qwen-plus` (padrão), `qwen3-max` e `qwen-flash`.
- **Revisão T063 (2026-12-07)**, conferida na documentação da Alibaba Cloud Model Studio: `qwen3-max` foi
  desativado em 10/10/2026; `qwen-plus` e `qwen-flash` saem em 01/03/2027. Catálogo passa a
  `qwen3.7-plus` (padrão da AvaBot), `qwen4-max`, `qwen3.8-flash`, mantendo `qwen-plus` e `qwen-flash`
  até a desativação. As URLs `.../compatible-mode/v1` e `.../apps/anthropic` estão corretas (domínio
  compartilhado legado, ainda ativo); o modo Anthropic aceita tool calling e `x-api-key`.
- A URL do Anthropic-compatible e os nomes dos modelos **precisam ser conferidos** na documentação
  do Model Studio durante a implementação. Por isso ficam na configuração (R6), não no código.
- O usage no streaming OpenAI-compatible depende de `stream_options.include_usage`, que o SDK 2.10
  já envia (feature 026, R2). Se o provedor não informar, os tokens ficam nulos e nada é debitado
  (FR-007 da 026).

## R4. Embeddings da base de conhecimento

**Decision**: parar de gerar embeddings no processamento de documentos. Os trechos são gravados com
o vetor vazio, caminho que já existe (`allowMissingEmbeddings`). Saem `GenerateEmbeddingAsync` e a
`MissingOpenAIKeyException` do fluxo de ingestão.

**Rationale**:
- Desde a feature 021 a busca é full-text e não usa os vetores.
- Qwen-chat e Claude não fazem embeddings com a mesma chave. Manter a geração obrigaria todo agente
  a ter uma chave OpenAI, o que contraria FR-021 e o modo "Modelos da AvaBot".
- Elimina um gasto sem uso (`KnowledgeIngestion` na feature 026).

**Alternatives considered**: gerar embeddings com uma chave OpenAI do sistema (custo sem uso);
manter só para agentes com chave OpenAI (dois comportamentos para o mesmo dado).

A coluna `embedding` continua na tabela e sai numa limpeza futura. O tipo de uso
`KnowledgeIngestion` continua no enum, para não renumerar.

## R5. Cota mensal: armazenamento, débito e renovação

**Decision**:
- Uma tabela de saldo por agente e mês (`avabot_agent_token_balances`), com a linha do mês criada
  sob demanda (`INSERT ... ON CONFLICT DO NOTHING`), carregando a cota padrão vigente nesse momento.
- **Renovação**: sem job. O "mês" é a chave da linha (1º dia do mês em Brasília, UTC−3 fixo, como
  na feature 026). Virou o mês, a próxima consulta cria a linha nova com a cota cheia. Uma mudança
  da cota na configuração vale a partir do mês seguinte, como pede a spec.
- **Verificação** (antes de cada chamada sujeita à cota): `used < quota`. Sem saldo, lança
  `TokenQuotaExceededException` sem chamar o provedor e incrementa `blocked_messages`.
- **Débito** (depois de cada rodada, no `finally` onde a 026 já registra o usage):
  `UPDATE ... SET used_tokens = used_tokens + @n` atômico, via `ExecuteUpdateAsync` num escopo de
  DI próprio. É síncrono e curto: garante que a próxima mensagem já vê o saldo novo (SC-004).
- **Sujeito à cota**: modo AvaBot e tipos `Chat`, `SearchRewrite` e `AgentTest`. O teste de
  conexão (FR-010) e o modo próprio nunca passam pela cota.

**Rationale**: a fila assíncrona da 026 grava em lotes, o que permitiria várias respostas depois de
o saldo zerar. O débito precisa ser imediato. Um `UPDATE` incremental evita corrida entre conversas
simultâneas.

**Alternatives considered**:
- Somar `avabot_ai_usage` a cada mensagem: consulta crescente e dependente da fila assíncrona.
- Job mensal para zerar saldos: mais uma peça móvel, sem ganho.

**Excesso**: uma resposta iniciada com saldo termina mesmo que ultrapasse (FR-019). Respostas
simultâneas que começaram com saldo também terminam. O excesso máximo é o das conversas em
andamento no instante em que o saldo zerou, o que é aceitável e fica documentado.

## R6. Configuração dos modelos da AvaBot e catálogo

**Decision**: duas seções no appsettings, lidas com `IOptions` e validadas na subida:

```json
"AiModels": {
  "OpenAI": { "BaseUrl": "https://api.openai.com/v1", "Models": ["gpt-5.4", "..."] },
  "Qwen":   { "OpenAICompatibleUrl": "https://dashscope-intl.aliyuncs.com/compatible-mode/v1",
              "AnthropicCompatibleUrl": "https://dashscope-intl.aliyuncs.com/apps/anthropic",
              "Models": ["qwen-plus", "qwen3-max", "qwen-flash"] },
  "Claude": { "BaseUrl": "https://api.anthropic.com", "Models": ["claude-sonnet-5-5", "..."] }
},
"AvaBotModels": {
  "Provider": "Qwen", "Model": "qwen-plus", "ApiFormat": "OpenAI", "BaseUrl": null,
  "ApiKey": "", "MonthlyTokenQuota": 1000000
}
```

- `AvaBotModels__ApiKey` é a **única** secret nova. Ela vem dos secrets do GitHub:
  `AVABOT_AI_API_KEY` em produção e `AVABOT_HOMOLOG_AI_API_KEY` em homologação, entregues como
  variável de ambiente pelo segredo do Kubernetes. Mexer no cluster e nos secrets exige confirmação
  do usuário (constitution).
- `BaseUrl` nulo usa a URL padrão do provedor e do formato no catálogo.
- Sem `ApiKey`, a API sobe, mas os agentes no modo AvaBot respondem "Sistema não disponível" e
  registram um erro no log (edge case da spec). A API não falha na subida, para não derrubar quem
  usa modelos próprios.

## R7. Prompt de sistema padrão

**Decision**: o texto padrão fica num recurso embutido
(`AvaBot.Application/Prompts/DefaultSystemPrompt.md`, mesmo padrão dos modelos de email da 025),
com sobrescrita opcional pela configuração (`AvaBotModels:DefaultSystemPrompt`). O agente novo
recebe uma **cópia** do texto, e mudar o padrão depois não altera os agentes existentes.
"Restaurar padrão" copia o texto vigente.

## R8. Migração dos agentes existentes

**Decision**: uma migração EF:
- `ai_mode = 2` (próprio) e `ai_provider = 1` (OpenAI) para quem tem `openai_api_key_encrypted`;
  `ai_mode = 1` (AvaBot) para os demais;
- renomeia `openai_api_key_encrypted` para `ai_api_key_encrypted`;
- `chat_model` é mantido. No modo AvaBot ele é ignorado, e passa a valer de novo se a pessoa voltar
  para "próprios" com OpenAI.

## R9. Chat no dashboard

**Decision**:
- Reaproveitar `ChatWindow` e o hook `useChat` do chat público, com o WebSocket atual e o parâmetro
  novo `channel=panel` (`AiUsageChannel.Panel`).
- A sessão é iniciada pelo endpoint atual de início de sessão, com nome e email do usuário logado,
  sem o formulário de coleta.
- `avabot_chat_sessions` ganha a coluna `channel` (anulável), preenchida pelo canal de origem. A
  lista de Sessões mostra "Painel" nessas conversas (FR-024).

## R10. Mensagem de sistema indisponível

**Decision**:
- Um texto único, em constante: "Sistema não disponível no momento. Tente novamente mais tarde."
- `TokenQuotaExceededException` e `AvaBotModelsNotConfiguredException` são tratadas onde hoje se
  trata a falta de chave: WebSocket, Telegram, WhatsApp, teste do agente (HTTP 503 com o envelope
  `Result`) e MCP (texto da ferramenta).
- O motivo ("saldo esgotado") aparece só no painel (FR-022).
