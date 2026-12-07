# Research: Consumo de tokens por consulta e no dashboard (026)

Levantamento feito no código em 2026-12-07 (branch `026-token-usage-tracking`).

## Onde o AvaBot consulta o provedor hoje

Todas as consultas passam por `IOpenAIService` (`backend/AvaBot.Infra/AppServices/OpenAIService.cs`):

| Método | Quem chama | Tipo de uso (spec) |
|---|---|---|
| `StreamChatCompletionAsync` | `ChatService.ProcessMessageAsync` (sem Power BI) | conversa |
| `StreamChatCompletionWithToolsAsync` (uma rodada por volta do laço) | `ChatService.ProcessMessageAsync` (com Power BI) | conversa |
| `ChatCompletionAsync` | `ChatService.BuildSearchQueryAsync` (reescrita, chat e teste) | reescrita da pergunta |
| `ChatCompletionAsync` / `ChatCompletionWithToolsAsync` | `ChatService.TestMessageAsync` (painel, MCP, calibração) | teste do agente |
| `GenerateEmbeddingAsync` | `IngestionService` (um por trecho) | base de conhecimento |

`ProcessMessageAsync` é chamado por `ChatWebSocketHandler` (site e widget, mesmo endpoint
`/ws/chat/{slug}`), `TelegramService` e `WhatsappService`. `TestMessageAsync` é chamado por
`AgentController` (painel), `ConversationTools` (MCP) e pela calibração (`AvaBot.Calibration`,
fora da API, com repositórios locais).

## R1 — Onde capturar o consumo

**Decision**: Capturar dentro do `OpenAIService`, logo após cada chamada ao provedor (cada rodada),
e entregar a um registrador (`IAiUsageRecorder`). Quem chama informa o contexto com um objeto
`AiUsageContext`: tipo de uso, canal e sessão. O agente já é parâmetro de todos os métodos.

**Rationale**: só o `OpenAIService` vê o `usage` de cada rodada. No laço de ferramentas, o
`ChatService` não sabe quantas rodadas houve. Um provedor futuro implementa o mesmo contrato e
registra do mesmo jeito (FR-005).

**Alternatives considered**:
- Registrar no `ChatService`: perde as rodadas internas do laço de ferramentas e o processamento de
  documentos.
- `DelegatingHandler` no `HttpClient` do SDK lendo o JSON da resposta: em streaming o `usage` vem no
  último evento SSE, e o handler teria de reler o fluxo. Frágil e acoplado ao formato da OpenAI.

## R2 — Consumo em streaming

**Decision**: Ler `StreamingChatCompletionUpdate.Usage` no último pedaço de cada rodada em streaming.

**Rationale**: o SDK OpenAI 2.10 já envia `stream_options.include_usage = true` em toda chamada em
streaming (`s_includeUsageStreamOptions`, conferido no `OpenAI.dll` 2.10.0 do cache NuGet). Não é
preciso mudar as opções.

Se a pessoa sair no meio da resposta, o pedaço final não chega. A rodada é então registrada com os
tokens desconhecidos (nulos), conforme FR-007. O registro acontece num `finally` ao redor do
`await foreach`, então também cobre o cancelamento.

**Alternatives considered**: estimar os tokens com um tokenizador local. Foi rejeitada porque a spec
proíbe estimar e porque exigiria uma dependência nova (tiktoken).

## R3 — Consumo dos embeddings

**Decision**: Trocar `embeddingClient.GenerateEmbeddingAsync(text)` por
`GenerateEmbeddingsAsync([text])`. Esse método devolve `OpenAIEmbeddingCollection.Usage`
(`InputTokenCount`); o método de item único não expõe o consumo.

O registro é feito com `operation = embedding` e `output_tokens = 0`. Os embeddings não têm saída,
então o zero aqui é um valor conhecido, não desconhecido.

**Observação fora do escopo**: depois da feature 021, a busca é por texto (`tsvector`) e os
embeddings gravados em `avabot_knowledge_chunks.embedding` não são usados na busca. É um gasto que o
novo registro vai mostrar. Avaliar parar de gerá-los numa feature própria.

## R4 — Gravação sem atrasar a resposta

**Decision**: Usar uma fila em memória limitada (`System.Threading.Channels`, capacidade 10.000),
com `TryWrite`. Se a fila estiver cheia, o registro é descartado com aviso no log.

Um `BackgroundService` (`AiUsageWriterBackgroundService`) esvazia a fila em lotes de até 200
registros, com escopo próprio de DI (`IServiceScopeFactory`) e um `SaveChanges` por lote. É o
mesmo padrão da fila de emails (feature 025, `EmailQueue`).

**Rationale**:
- FR-006 e SC-004: a conversa não espera o banco.
- O `AvaBotContext` é scoped e compartilhado com o fluxo do chat. Um `SaveChanges` no meio da
  resposta gravaria também alterações pendentes de outro trecho.
- O lote reduz as idas ao banco quando há muitas rodadas.

**Trade-off aceito**: registros na fila se perdem se a API reiniciar. O volume é pequeno (segundos de
consumo) e o impacto é só no relatório.

**Alternatives considered**:
- Gravar inline com outro `DbContext`: soma a latência do banco a cada rodada.
- Tabela de agregados por dia: perde o detalhe por consulta pedido na spec (FR-002).

## R5 — Calibração

**Decision**: A calibração (`AvaBot.Calibration`) registra um `NullAiUsageRecorder`, que não faz
nada. O relatório dela continua usando o `ChatCompletionTrace`.

**Rationale**: a calibração roda sem banco (spec, Assumptions).

## R6 — Canal da conversa

**Decision**: Usar o enum `AiUsageChannel` com os valores `Web` (1), `Widget` (2), `Telegram` (3),
`Whatsapp` (4), `Panel` (5) e `Mcp` (6).

O site e o widget usam o mesmo WebSocket. Para separá-los, o widget passa a enviar `&channel=widget`
na URL (`useChatWidget.ts`), e a ausência do parâmetro vale `Web`. O valor é só um rótulo de
relatório, não dá acesso a nada, então não precisa ser confiável.

O teste do agente usa `Panel` (pelo `AgentController`) ou `Mcp` (pelo `ConversationTools`). A base de
conhecimento grava o canal nulo.

**Alternatives considered**: guardar o canal na `ChatSession`. Exigiria migração e mudança em vários
pontos de criação de sessão, para um dado que só o consumo usa agora.

## R7 — Dia em America/Sao_Paulo

**Decision**: Agregar no banco por dia local com `CreatedAt.AddHours(-3).Date`. O Npgsql traduz isso
para `date_trunc('day', created_at - interval '3 hours')`. O deslocamento fica numa constante
(`AiUsageQueryService.BrasiliaOffsetHours`).

**Rationale**:
- O Brasil não tem horário de verão desde 2019, então São Paulo é UTC−3 fixo.
- `created_at` é gravado em UTC sem timezone, padrão do projeto.
- A tradução de `TimeZoneInfo` para SQL no EF não é garantida.

**Alternatives considered**: `AT TIME ZONE 'America/Sao_Paulo'` com SQL cru. Funciona, mas foge do
LINQ do projeto. Fica como saída se o horário de verão voltar.

## R8 — Consulta do dashboard

**Decision**: Usar um único endpoint `GET usage/summary?days={7|14|30}`.

O repositório agrupa no banco por (dia local, agente, tipo de uso), na janela de `2 × days` dias
(período atual mais o anterior), e devolve no máximo `60 × agentes × 4` linhas. O serviço monta em
memória o total, a variação, a série diária com os dias vazios preenchidos e as divisões por agente e
por tipo.

O isolamento é feito com um `JOIN` em `avabot_agent_members` pelo usuário logado (FR-017). Um índice
`(agent_id, created_at)` atende o filtro.

**Rationale**:
- Com 10 mil registros por dia, ler os registros crus de 60 dias (600 mil linhas) não cabe em 2 s.
  O `GROUP BY` sobre o índice cabe (SC-005).
- O dashboard atual calcula as métricas no cliente a partir das listagens. Para tokens, isso exigiria
  baixar os registros, o que é inviável.

**Alternatives considered**:
- Um endpoint por bloco (total, série, divisões): três idas ao banco para a mesma janela.
- Visão materializada: complexidade sem necessidade neste volume.

## R9 — Gráfico no frontend

**Decision**: Reaproveitar o `ChannelChart` (SVG próprio, barras empilhadas, dica no hover e no
foco, `ResizeObserver`), com as séries "Entrada" e "Saída". Ele ganha uma prop opcional
`formatValue`, para o eixo e a dica abreviarem valores grandes ("1,2 mi"). O padrão continua
`fmtInt`. Nenhuma biblioteca de gráficos é adicionada.

**Rationale**: o componente já atende FR-012 e FR-016 (rótulo por barra para leitor de tela,
descrição em texto, foco por teclado) e o layout no celular. A constitution não inclui biblioteca de
gráficos.

## R10 — Provedor e modelo

**Decision**:
- `provider`: texto, `"openai"` hoje, numa constante do `OpenAIService`.
- `model`: o modelo pedido (o `ChatModel` do agente ou `OpenAI:EmbeddingModel`), não o
  identificador versionado que a resposta devolve.

**Rationale**: o dono reconhece o nome que configurou, e o agrupamento por modelo fica estável. Um
provedor novo grava o próprio nome sem migração (FR-005).
