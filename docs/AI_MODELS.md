# Modelos de IA e cota de tokens

> Como os agentes escolhem o provedor de IA (modelos da AvaBot ou próprios), como a AvaBot é
> configurada em cada ambiente e como funciona o saldo de tokens (feature 027, ajustada pelas
> features 028 e 033: desde a 033, os tokens são lotes com validade, do plano e comprados, e ficam na
> página "Tokens de IA"; veja [PLANS.md](PLANS.md#tokens)).

**Created:** 2026-12-07
**Last Updated:** 2026-12-09

---

## Visão geral

Cada agente responde por um de dois modos, escolhidos no painel em **Modelos de IA**
(`/admin/ai-models`):

| Modo | Valor na API | Quem paga o provedor | Tokens |
|---|---|---|---|
| **Modelos da AvaBot** | `avabot` | a plataforma (chave do ambiente) | sim: lotes do plano (0 a 10.000.000 tokens a cada 30 dias) e lotes comprados, cada um com validade |
| **Modelos próprios** | `own` | o usuário (chave salva no agente) | não; o consumo só é medido |

Todo agente novo nasce no modo `avabot`, com o prompt de sistema padrão. O cadastro do agente não
tem mais modelo, chave nem prompt: tudo isso fica em **Modelos de IA**.

Desde a feature 033, **Modelos de IA** fica só com a escolha do modelo: o saldo e a compra de tokens
saíram de lá e foram para a página **Tokens de IA** (`/admin/tokens`), item do menu logo abaixo de
"Modelos de IA". No modo `avabot`, Modelos de IA mostra o link "Saldo e compra de tokens em Tokens de
IA".

### Provedores

| Provedor | Valor na API | Formato das chamadas | URL |
|---|---|---|---|
| OpenAI (ChatGPT) | `openai` | compatível com OpenAI (OpenAI SDK) | fixa, `AiModels:OpenAI:BaseUrl` |
| Qwen | `qwen` | **escolhido pelo usuário**: compatível com OpenAI (`apiFormat: "openai"`) ou com Claude (`apiFormat: "anthropic"`) | editável; pré-preenchida com a URL padrão do formato |
| Claude | `claude` | compatível com Claude (SDK `Anthropic`) | fixa, `AiModels:Claude:BaseUrl` |

O formato decide qual adaptador o `AiService` usa: `OpenAICompatible` (OpenAI SDK 2.10) ou
`AnthropicCompatible` (SDK oficial `Anthropic` 13.x). A URL do Qwen, quando informada, precisa ser
`https://` absoluta; vazia, vale a URL padrão do catálogo.

### Migração dos agentes existentes

A migração `AddAiModelsAndTokenQuota` não exige nenhuma ação dos donos:
- agentes com chave OpenAI salva passam para `own` / OpenAI, com o mesmo `chat_model` e a mesma
  chave (a coluna `openai_api_key_encrypted` foi renomeada para `ai_api_key_encrypted`);
- os demais passam para `avabot`;
- o prompt de sistema de cada agente é mantido.

### Fluxo de uma consulta

```mermaid
flowchart TD
    call([Consulta do agente: Chat, SearchRewrite, AgentTest]) --> resolve[IAiConnectionResolver monta a AiConnection]
    resolve --> mode{Modo do agente}
    mode -->|AvaBot| configured{AvaBotModels:ApiKey configurada?}
    configured -->|Não| notconf[AvaBotModelsNotConfiguredException]
    configured -->|Sim| metered{Tipo sujeito à cota?}
    metered -->|Sim| balance{Restante dos lotes ativos maior que zero?}
    balance -->|Não| blocked[blocked_messages + 1 e TokenQuotaExceededException]
    balance -->|Sim| format
    metered -->|Não| format
    mode -->|Próprio| format{Formato da API}
    format -->|OpenAICompatible| openai[Adaptador OpenAI SDK]
    format -->|AnthropicCompatible| anthropic[Adaptador Anthropic SDK]
    openai --> round[Cada rodada: grava avabot_ai_usage]
    anthropic --> round
    round --> debit{Modo AvaBot e tipo sujeito à cota?}
    debit -->|Sim| update[Debita entrada + saída dos lotes, pela expiração mais próxima]
    debit -->|Não| done([Resposta entregue])
    update --> done
    notconf --> unavailable([Sistema não disponível no momento. Tente novamente mais tarde.])
    blocked --> unavailable
```

Fonte editável: [`ai-models-flow.mmd`](ai-models-flow.mmd).

---

## Configuração

Duas seções do `appsettings` (`backend/AvaBot.API/appsettings.json`), lidas por `IOptions`:

- `AiModels` (`AiModelsSettings`): o catálogo da tela, com as URLs padrão e a lista de modelos de
  cada provedor. Nenhuma chave aqui.
- `AvaBotModels` (`AvaBotModelsSettings`): o provedor e o modelo dos modelos da AvaBot. Os tokens
  não ficam aqui: vêm do plano do agente (`Plans`) e das compras, com a validade da seção `Payments`
  (veja [PLANS.md](PLANS.md#tokens)).

```json
"AiModels": {
  "OpenAI": { "BaseUrl": "https://api.openai.com/v1", "Models": [ "gpt-5.4", "gpt-5.4-mini", "..." ] },
  "Qwen": {
    "OpenAICompatibleUrl": "https://dashscope-intl.aliyuncs.com/compatible-mode/v1",
    "AnthropicCompatibleUrl": "https://dashscope-intl.aliyuncs.com/apps/anthropic",
    "Models": [ "qwen3.7-plus", "qwen4-max", "qwen3.8-flash", "qwen-plus", "qwen-flash" ]
  },
  "Claude": { "BaseUrl": "https://api.anthropic.com", "Models": [ "claude-sonnet-5-5", "claude-opus-5-5", "..." ] }
},
"AvaBotModels": {
  "Provider": "Qwen",
  "Model": "qwen3.7-plus",
  "ApiFormat": "OpenAICompatible",
  "BaseUrl": "",
  "ApiKey": "",
  "EnableThinking": false
}
```

| Chave | Valores | Observação |
|---|---|---|
| `AvaBotModels:Provider` | `OpenAI`, `Qwen`, `Claude` | inicial: `Qwen` em todos os ambientes |
| `AvaBotModels:Model` | nome do modelo no provedor | inicial: `qwen3.7-plus` |
| `AvaBotModels:ApiFormat` | `OpenAICompatible`, `AnthropicCompatible` | só vale para o Qwen; OpenAI e Claude têm formato fixo |
| `AvaBotModels:BaseUrl` | URL `https://` | vazia: URL padrão do catálogo para o provedor e o formato |
| `AvaBotModels:ApiKey` | chave do provedor | **única secret**; nunca no `appsettings` versionado |
| `AvaBotModels:EnableThinking` | `true`, `false` | só Qwen (`enable_thinking`, formato compatível com OpenAI); padrão `false`. Ligado, cada resposta gasta centenas de tokens de raciocínio da cota |
| `AvaBotModels:DefaultSystemPrompt` | texto | opcional; sobrescreve o prompt padrão embutido |

`AvaBotModels:MonthlyTokenQuota` **foi removida** na feature 028. Se ainda estiver em algum
`appsettings` ou variável de ambiente, é ignorada: os tokens do plano de cada agente são
`MonthlyTokens` do plano dele (`Plans:Items`), creditados a cada período de 30 dias.

Uma lista de modelos alterada no catálogo não quebra nenhum agente: quem usa um modelo que saiu da
lista continua com ele, e a tela o mostra com o rótulo "(atual)". Isso não vale se o próprio
provedor desativar o modelo: aí a chamada falha até a pessoa escolher outro.

### Observações sobre o Qwen (Alibaba Cloud Model Studio)

- **Ciclo de vida dos modelos**: `qwen3-max` foi desativado pela Alibaba em 10/10/2026 e saiu do
  catálogo. `qwen-plus` e `qwen-flash` continuam na lista, mas saem em 01/03/2027; prefira
  `qwen3.7-plus`, `qwen4-max` ou `qwen3.8-flash`. Agentes com modelos próprios ainda em `qwen-plus`
  ou `qwen-flash` precisam trocar de modelo antes dessa data.
- **URLs**: `https://dashscope-intl.aliyuncs.com/compatible-mode/v1` (compatível com OpenAI) e
  `https://dashscope-intl.aliyuncs.com/apps/anthropic` (compatível com Claude) estão confirmadas e
  são as padrão do catálogo, mas pertencem ao domínio compartilhado legado. A Alibaba recomenda
  migrar para o endpoint do workspace,
  `https://{WorkspaceId}.ap-southeast-1.maas.aliyuncs.com/...`. Para usá-lo, ajuste
  `AiModels:Qwen:OpenAICompatibleUrl`/`AnthropicCompatibleUrl` (padrão da tela),
  `AvaBotModels:BaseUrl` (modelos da AvaBot) ou o campo URL do agente (modelos próprios).

### A chave da AvaBot (secret)

Só `AvaBotModels:ApiKey` é secret. Ela chega à API como a variável `AvaBotModels__ApiKey`:

| Ambiente | Origem da variável |
|---|---|
| Docker local (`docker-compose.yml`) | `AVABOT_MODELS_API_KEY` no `.env` |
| Produção (`docker-compose-prod.yml`, `.env.prod.example`) | `AVABOT_AI_API_KEY` |
| Homologação (`.env.homolog.example`) | `AVABOT_HOMOLOG_AI_API_KEY`, chave própria, diferente da de produção |

No cluster Kubernetes, o mapeamento dessas secrets nas pipelines `deploy-prod.yml` e
`deploy-homolog.yml` e no segredo do Kubernetes é a tarefa T062 da feature, feita pelo
`devops-engineer` com confirmação do usuário.

Sem a chave, a API sobe normalmente (quem usa modelos próprios não é afetado), mas os agentes no
modo `avabot` respondem a mensagem de indisponível e o catálogo informa `avabot.configured: false`.

### Como trocar o provedor da AvaBot

A troca é só de configuração, sem mudar código nem agentes:

1. No `appsettings.<Ambiente>.json` (ou por variáveis `AvaBotModels__*`), ajuste `Provider`,
   `Model` e, no Qwen, `ApiFormat` (e `BaseUrl`, se não for a padrão). Exemplo para Claude:
   `AvaBotModels__Provider=Claude` e `AvaBotModels__Model=claude-sonnet-5-5`.
2. Troque a secret da chave por uma chave do **novo** provedor.
3. Reinicie a API (ou publique pela pipeline do ambiente).

Os agentes no modo `avabot` passam a responder pelo novo provedor na próxima mensagem. O saldo não
muda: ele conta tokens, sem diferenciar o custo de cada modelo. Uma mudança em `MonthlyTokens` de um
plano (`Plans:Items`) só vale para os lotes criados nos próximos pagamentos confirmados; os lotes já
criados não mudam.

### Prompt de sistema padrão

- O texto padrão é o recurso embutido `backend/AvaBot.Application/Prompts/DefaultSystemPrompt.md`
  (lido por `DefaultSystemPrompt.Resolve`).
- `AvaBotModels:DefaultSystemPrompt`, quando preenchido, substitui o recurso.
- O agente novo recebe uma **cópia** do texto; mudar o padrão depois não altera os agentes
  existentes. "Restaurar padrão", na tela, copia o texto vigente.
- O prompt não pode ser vazio e tem no máximo 20.000 caracteres.

---

## Saldo de tokens

O saldo vale **só para agentes no modo `avabot`**. Agentes com modelos próprios nunca são debitados
nem bloqueados; o consumo deles continua medido (veja [TOKEN_USAGE.md](TOKEN_USAGE.md)).

Desde a feature 033, o saldo é feito de **lotes com validade** (`avabot_agent_token_lots`):
- **lotes do plano**: cada período pago de 30 dias credita a cota do plano (0 no Gratuito e no Basic,
  1 milhão no Pro, 3 milhões no Business, 5 milhões no Business + BI e 10 milhões no Max), que vence
  junto com o período;
- **lotes comprados**: cada pacote pago (1, 5 ou 10 milhões) vale 30 dias (720 horas) a partir da
  confirmação do pagamento;
- o consumo sai do lote ativo que **expira primeiro** (o do plano antes do comprado na mesma data).

A renovação no dia 1 do mês (feature 027) e o saldo avulso sem validade (feature 028) **deixaram de
existir**. Detalhes dos lotes, do período de 30 dias e da conta congelada em
[PLANS.md](PLANS.md#tokens).

### O que é cobrado

O `AiService` debita apenas as consultas do modo `avabot` destes tipos de uso (`AiService.IsMetered`):

| `AiUsageType` | Cobrado |
|---|---|
| `Chat` (resposta, inclusive as rodadas de ferramentas como o Power BI) | sim |
| `SearchRewrite` (reescrita da pergunta para a busca) | sim |
| `AgentTest` (teste do agente, `POST agents/{id}/test` e `testar_agente`) | sim |
| `KnowledgeIngestion` | não (os embeddings foram desligados, veja abaixo) |
| Teste de conexão de **Modelos de IA** (`POST agents/{id}/ai-config/test`) | não; fica registrado como `AgentTest`, sem débito |

### Débito e bloqueio

- **Verificação antes da chamada** (`TokenQuotaService.EnsureAvailableAsync`): se a soma do restante
  dos lotes ativos (liberados, não vencidos, não revogados) é zero, o provedor nem é chamado,
  `blocked_messages` do mês aumenta em 1 e a mensagem de indisponível é enviada.
- **Débito por rodada** (`TokenQuotaService.DebitAsync`): depois de cada rodada, os tokens de entrada
  + saída informados pelo provedor saem dos lotes ativos, numa transação com `FOR UPDATE`, em
  `ORDER BY expires_at, source, lot_id`. A próxima mensagem já vê o saldo novo. Tokens não informados
  pelo provedor não são debitados.
- **Excesso**: uma resposta que começou com saldo termina inteira, mesmo que passe do saldo. O
  excedente sai dos próximos lotes ativos; sem lotes, é **perdoado** (só um aviso no log), e o saldo
  **nunca fica negativo**.
- **Expiração**: um lote vencido deixa de contar e de ser consumido na hora, sem job.
- **Status** (`quota.status`): `exhausted` quando o disponível chega a zero; `low` quando o plano tem
  tokens e o disponível fica abaixo de 10% da cota do período (`TokenQuotaService.LowBalanceFraction`);
  senão `ok`.
- **Conta congelada**: com o plano pago vencido sem pagamento, o agente para em todos os canais antes
  mesmo da verificação de saldo (veja [PLANS.md](PLANS.md#conta-congelada)).
- Uma falha ao gravar o débito nunca derruba a resposta já entregue (só gera um aviso no log).

### Tabela `avabot_agent_token_balances`

Desde a feature 033, a tabela é só **estatística do mês do calendário** (Brasília), exibida em "Tokens
de IA" e no Dashboard. O saldo fica nos lotes.

| Coluna | Conteúdo |
|---|---|
| `agent_id` + `period_start` | chave primária; `period_start` é o dia 1 do mês em Brasília |
| `quota_tokens` | não é mais usada; gravada como 0 |
| `used_tokens` | tokens debitados no mês (`monthUsedTokens`) |
| `blocked_messages` | mensagens recusadas por falta de saldo no mês (`blockedMessages`) |
| `updated_at` | última alteração, em UTC |

A coluna `avabot_agents.extra_token_balance` (saldo avulso) foi removida. O histórico dos pacotes
continua em `avabot_agent_token_packs`, e cada pacote pago tem o seu lote.

### Onde o saldo aparece

- **Tokens de IA** (`/admin/tokens`): o saldo disponível ("Do plano" e "Comprados"), a próxima
  expiração, o próximo crédito do plano (anual), o consumo do mês, as mensagens bloqueadas, os selos
  "Saldo baixo" e "Sem saldo", a compra de pacotes (só o dono) e a tabela de lotes. Com modelos
  próprios, a página avisa que o agente não consome esses tokens.
- **Modelos de IA**: não mostra mais saldo nem compra. No modo `avabot`, só o link para Tokens de IA.
- **Dashboard**: o saldo disponível e a próxima expiração, com o link "Ver tokens" para
  `/admin/tokens`.
- O motivo do bloqueio ("sem saldo") aparece só no painel; o visitante vê apenas a mensagem
  genérica.

---

## Mensagem de indisponível

Sem saldo, ou sem a chave da AvaBot configurada, todos os canais respondem o mesmo texto
(`AiServiceUnavailable.Message`):

> Sistema não disponível no momento. Tente novamente mais tarde.

Os códigos internos (`AiServiceUnavailable.ErrorCode`) distinguem o motivo:
- `token_quota_exhausted`: o agente não tem mais tokens válidos (lotes esgotados ou vencidos);
- `avabot_models_not_configured`: falta `AvaBotModels:ApiKey` no ambiente.

| Canal | Comportamento |
|---|---|
| Site, widget e chat do painel (WebSocket `/ws/chat`) | envia `{ "type": "error", "message": "<texto>", "code": "<código>" }` e encerra a resposta; a conexão continua aberta |
| Telegram | o bot responde o texto na conversa; o motivo vai para o log |
| WhatsApp | o texto é enviado ao contato; o motivo vai para o log. Hoje não há provedor de WhatsApp na infraestrutura |
| MCP (`testar_agente`) | a ferramenta devolve o texto |
| Teste do agente (`POST agents/{id}/test`) | HTTP 503 com o envelope `Result`: `mensagem` com o texto e `erros: ["<código>"]` |
| Teste de conexão em Modelos de IA, modo `avabot` sem chave | `success: false` com o texto |

---

## API

Todas as rotas exigem JWT do painel; as rotas de agente exigem que o usuário seja membro (404 para
quem não é). Respostas no envelope `Result<T>`. **Nenhuma resposta devolve chave de API**, só
`hasApiKey`. Em produção e homologação, as rotas ficam sob `/api` (por exemplo,
`/api/ai/catalog`). Contrato completo em
[`specs/027-ai-models-token-quota/contracts/api.md`](../specs/027-ai-models-token-quota/contracts/api.md).

| Método | Rota | Descrição |
|---|---|---|
| GET | `ai/catalog` | provedores, modelos, URLs padrão do Qwen, provedor e modelo da AvaBot (`avabot.configured`) e o prompt padrão |
| GET | `agents/{id}/ai-config` | prompt, modo, provedor, modelo, `apiFormat`, `baseUrl`, `hasApiKey` e o bloco `quota` (mesmo formato de `token-quota`; a tela não o mostra mais) |
| PUT | `agents/{id}/ai-config` | salva a configuração; `apiKey` nova é cifrada, `removeApiKey` apaga a salva |
| POST | `agents/{id}/ai-config/test` | testa provedor, modelo, chave e URL sem salvar e sem consumir a cota (substitui `POST agents/{id}/openai/diagnose`) |
| GET | `agents/{id}/token-quota` | só o bloco `quota`, para "Tokens de IA" e o Dashboard. Formato novo na feature 033: `appliesToAgent`, `availableTokens`, `planTokens`, `purchasedTokens`, `nextExpiration`, `nextPlanCredit`, `planPeriodTokens`, `frozen`, `status`, `monthUsedTokens` e `blockedMessages`; os campos mensais e `extraTokens` saíram |
| GET | `agents/{id}/token-lots?page=1&pageSize=20` | lotes do agente para a tabela de "Tokens de IA" (feature 033, membros; veja [PLANS.md](PLANS.md#onde-o-saldo-aparece)) |
| GET / POST | `agents/{id}/token-packs` | histórico e compra de pacotes de tokens; cada pacote pago vira um lote de 30 dias (veja [PLANS.md](PLANS.md#tokens-comprados)) |

Regras do `PUT` (FluentValidation, 400 com `erros`):
- o modo `own` exige provedor, modelo da lista (ou o modelo atual do agente) e uma chave, nova ou já
  salva **do mesmo provedor**;
- o Qwen exige `apiFormat`;
- trocar de provedor sem informar chave apaga a chave salva, para que a chave de um provedor nunca
  seja enviada a outro.

Mudanças em rotas existentes:
- `POST agents` e `PUT agents/{id}` não recebem mais `systemPrompt`, `chatModel` nem a chave OpenAI.
- `AgentInfo` traz `aiMode`, `aiProvider` e `aiModel` efetivos (no modo `avabot`, os do sistema).
- `POST sessions/agents/{slug}` aceita `channel: "panel"` com JWT de membro.
- `GET sessions/agents/{agentId}` traz o `channel` de cada sessão.

### Ferramentas MCP

- `obter_modelos_ia`: devolve a configuração de IA do agente e o saldo de tokens, com `hasApiKey` e
  nunca a chave.
- `atualizar_modelos_ia`: altera `systemPrompt`, `mode`, `provider`, `model`, `apiFormat` e
  `baseUrl`. **Não aceita chave.** Passar para `own` sem chave já salva do mesmo provedor é recusado
  com "Informe a chave de API no painel, em Modelos de IA."
- `criar_agente` cria no modo `avabot` (`systemPrompt` opcional; vazio usa o padrão).
  `atualizar_agente` não altera mais modelo nem prompt.

Veja [MCP_SETUP.md](MCP_SETUP.md).

---

## Chat do agente no dashboard

O dashboard tem o cartão **"Converse com o agente"**, com o mesmo `ChatWindow` do chat público.

- Usa o WebSocket `/ws/chat` com `channel=panel` (`AiUsageChannel.Panel`).
- A sessão é iniciada com o nome e o email da conta logada, sem o formulário de coleta.
- As conversas ficam em `avabot_chat_sessions` com `channel = 5` e aparecem em **Sessões** com o
  selo "Painel".
- Gastam a cota como qualquer outro canal e recebem a mesma mensagem de indisponível.
- Trocar de agente abre uma conversa nova.

---

## Base de conhecimento: embeddings desligados

Desde esta feature, o processamento de documentos (`IngestionService`) **não gera mais
embeddings**: os trechos são gravados com o vetor vazio. A busca já era full-text desde a feature
021, e Qwen e Claude não geram embeddings com a mesma chave. Consequências:
- enviar um arquivo funciona em qualquer modo, sem chave OpenAI;
- a ingestão não consome nem é bloqueada pela cota;
- o tipo `KnowledgeIngestion` continua no enum, mas não recebe registros novos.

A coluna `embedding` continua na tabela e sai numa limpeza futura.

---

## Consultas SQL úteis

Mês corrente em Brasília (dia 1), usado nas consultas abaixo:

```sql
SELECT date_trunc('month', now() at time zone 'utc' - interval '3 hours')::date AS periodo;
```

Consumo e bloqueios do mês por agente (estatística; o saldo fica nos lotes):

```sql
SELECT a.agent_id, a.name, a.ai_mode,
       b.used_tokens, b.blocked_messages, b.updated_at
FROM avabot_agent_token_balances b
JOIN avabot_agents a ON a.agent_id = b.agent_id
WHERE b.period_start = date_trunc('month', now() at time zone 'utc' - interval '3 hours')::date
ORDER BY b.used_tokens DESC;
```

Agentes no modo AvaBot sem tokens válidos:

```sql
SELECT a.agent_id, a.name, a.plan_key
FROM avabot_agents a
WHERE a.ai_mode = 1
  AND NOT EXISTS (
        SELECT 1 FROM avabot_agent_token_lots l
        WHERE l.agent_id = a.agent_id
          AND l.revoked_at IS NULL
          AND l.starts_at <= now() at time zone 'utc'
          AND l.expires_at > now() at time zone 'utc'
          AND l.tokens_used < l.tokens_granted)
ORDER BY a.agent_id;
```

Saldo disponível por agente, do plano e comprado, em [PLANS.md](PLANS.md#consultas-sql-úteis).

Consumo do mês por modo, provedor e modelo (`ai_mode`: 1 AvaBot, 2 Próprio):

```sql
SELECT ai_mode, provider, model,
       SUM(COALESCE(input_tokens, 0))  AS entrada,
       SUM(COALESCE(output_tokens, 0)) AS saida,
       COUNT(*)                        AS consultas
FROM avabot_ai_usage
WHERE created_at >= date_trunc('month', now() at time zone 'utc' - interval '3 hours') + interval '3 hours'
GROUP BY 1, 2, 3
ORDER BY 1, 4 DESC;
```

Distribuição dos agentes por modo e provedor (`ai_provider`: 1 OpenAI, 2 Qwen, 3 Claude; nulo no
modo AvaBot):

```sql
SELECT ai_mode, ai_provider, count(*) FROM avabot_agents GROUP BY 1, 2 ORDER BY 1, 2;
```

Liberar tokens a um agente (uso operacional; registre o motivo). Desde a feature 033, mudar
`quota_tokens` não tem efeito: o ajuste é um lote manual, sem compra ligada, que segue a mesma regra de
validade (aqui, 30 dias). Prefira a compra pelo painel, que fica no histórico:

```sql
INSERT INTO avabot_agent_token_lots
       (agent_id, source, tokens_granted, tokens_used, starts_at, expires_at, created_at)
VALUES (:id, 2, 500000, 0,
        now() at time zone 'utc',
        now() at time zone 'utc' + interval '720 hours',
        now() at time zone 'utc');
```

---

## Referências

- Especificação: [`specs/027-ai-models-token-quota/spec.md`](../specs/027-ai-models-token-quota/spec.md)
- Decisões técnicas: [`research.md`](../specs/027-ai-models-token-quota/research.md)
- Modelo de dados: [`data-model.md`](../specs/027-ai-models-token-quota/data-model.md)
- Consumo de tokens: [TOKEN_USAGE.md](TOKEN_USAGE.md)
- Planos, lotes de tokens e conta congelada: [PLANS.md](PLANS.md)
- Tokens com validade e página "Tokens de IA":
  [`specs/033-plan-prices-token-expiry/spec.md`](../specs/033-plan-prices-token-expiry/spec.md)
