# Consumo de tokens

A feature 026 grava o consumo de tokens de cada consulta que o AvaBot faz ao provedor de IA (hoje a
OpenAI). No painel, o consumo aparece no cartão **Consumo de tokens** do dashboard.

## O que é registrado

Cada rodada de consulta ao provedor gera uma linha na tabela `avabot_ai_usage`. Uma pergunta pode
gerar várias rodadas:
- a reescrita da pergunta para a busca;
- uma rodada por ferramenta usada, como o Power BI;
- a resposta final.

| Campo | Conteúdo |
|---|---|
| `agent_id` | agente cuja chave fez a consulta |
| `chat_session_id` | conversa, quando houver |
| `usage_type` | 1 Conversa, 2 Reescrita da busca, 3 Teste do agente, 4 Base de conhecimento |
| `channel` | 1 Site, 2 Widget, 3 Telegram, 4 WhatsApp, 5 Painel, 6 MCP; vazio na base de conhecimento |
| `provider` / `model` | ex.: `openai` / `gpt-4o-mini` (o modelo configurado no agente) |
| `operation` | `chat` ou `embedding` |
| `input_tokens` / `output_tokens` | tokens de entrada e de saída |
| `cached_input_tokens` / `reasoning_tokens` | parte da entrada vinda do cache e tokens de raciocínio, quando o provedor informa |
| `duration_ms` / `created_at` | duração da rodada e momento da consulta, em UTC |

### O que não é registrado

- Nenhum texto: perguntas, respostas e instruções não entram na tabela.
- Tokens que o provedor não informou ficam **vazios**, nunca zero nem estimados. Isso acontece, por
  exemplo, quando a pessoa fecha o chat no meio da resposta. Essas linhas contam como consulta, mas
  não somam tokens.
- O relatório de calibração (`AvaBot.Calibration`) roda fora da API e não grava nada. O consumo dele
  continua no próprio relatório.

### Site e widget

O site e o widget usam o mesmo WebSocket. O widget envia `channel=widget` na URL; sem esse parâmetro,
a consulta conta como site.

## Como a gravação funciona

A conversa não espera o banco:
1. cada consulta põe o registro numa fila em memória (até 10.000 itens);
2. um serviço em segundo plano grava a fila em lotes de até 200 registros.

Consequências:
- se a API reiniciar, os registros que ainda estavam na fila se perdem (alguns segundos de
  consumo);
- se a fila encher, o registro é descartado com um aviso no log;
- uma falha ao gravar nunca afeta a resposta ao usuário.

## Dashboard

O cartão segue o seletor de período do topo (7, 14 ou 30 dias) e mostra:
- o total do período, a divisão entre entrada e saída e a variação sobre o período anterior de mesma
  duração;
- um gráfico com o consumo por dia (entrada e saída empilhadas), inclusive nos dias sem consumo;
- a divisão por agente (os 5 maiores, mais "Outros") e por tipo de uso.

Regras do cartão:
- Os dias são contados no horário de Brasília (UTC−3).
- Entram os agentes de que o usuário é membro, inclusive os suspensos que tiveram consumo no período.

### API

`GET /usage/summary?days=7|14|30` exige login (JWT do painel). Qualquer outro período responde 400.
O contrato completo está em
[`specs/026-token-usage-tracking/contracts/api.md`](../specs/026-token-usage-tracking/contracts/api.md).

## Consultas úteis

Últimos registros:

```sql
SELECT created_at, agent_id, usage_type, channel, model, operation,
       input_tokens, output_tokens, cached_input_tokens, reasoning_tokens
FROM avabot_ai_usage
ORDER BY ai_usage_id DESC
LIMIT 20;
```

Consumo por dia de Brasília e agente nos últimos 30 dias:

```sql
SELECT date_trunc('day', created_at - interval '3 hours')::date AS dia,
       agent_id,
       SUM(COALESCE(input_tokens, 0))  AS entrada,
       SUM(COALESCE(output_tokens, 0)) AS saida,
       COUNT(*)                        AS consultas
FROM avabot_ai_usage
WHERE created_at >= now() at time zone 'utc' - interval '30 days'
GROUP BY 1, 2
ORDER BY 1 DESC, 4 DESC;
```

Rodadas de uma conversa:

```sql
SELECT created_at, usage_type, input_tokens, output_tokens, duration_ms
FROM avabot_ai_usage
WHERE chat_session_id = :id
ORDER BY ai_usage_id;
```

## Observação: embeddings não usados

Desde a feature 021, a busca na base de conhecimento é por texto (PostgreSQL full-text). Mesmo assim,
o processamento de documentos ainda gera um embedding por trecho, que é gravado e não é usado na
busca. Esse gasto aparece no cartão como **Base de conhecimento**. Parar de gerar os embeddings fica
para uma feature própria.
