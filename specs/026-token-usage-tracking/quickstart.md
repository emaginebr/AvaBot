# Quickstart: validar o consumo de tokens (026)

Pré-requisitos:
- API e banco locais rodando (Docker via WSL, skill `wsl-docker`);
- um agente com chave OpenAI configurada;
- login no painel.

A migração `AddAiUsage` é aplicada na subida da API.

## 1. Registro de uma conversa (US1)

1. Abra o chat do agente (`/chat/<slug>`) e faça uma pergunta. Depois faça uma segunda pergunta, de
   continuação, para gerar também a reescrita da busca.
2. Consulte o banco:
   ```sql
   SELECT usage_type, channel, model, operation, input_tokens, output_tokens, chat_session_id
   FROM avabot_ai_usage ORDER BY ai_usage_id DESC LIMIT 10;
   ```
3. O esperado:
   - linhas `usage_type = 1` (Chat) e `2` (SearchRewrite), com `channel = 1` (Web);
   - a sessão da conversa preenchida;
   - tokens maiores que zero.
4. Repita pelo widget: o canal deve ser `2`.

## 2. Ferramentas, teste e base de conhecimento (US1)

- **Ferramentas**: com o Power BI ligado no agente, uma pergunta que consulta dados gera várias
  linhas `Chat` para a mesma sessão, uma por rodada.
- **Teste do agente no painel**: gera linhas `usage_type = 3` com `channel = 5`. Pelo MCP
  (`testar_agente`), o canal é `6`.
- **Base de conhecimento**: enviar um documento gera linhas `usage_type = 4`,
  `operation = 'embedding'` e `output_tokens = 0`.

## 3. Interrupção (US1, cenário 6)

Feche a aba no meio de uma resposta longa. A rodada aparece com `input_tokens` e `output_tokens`
nulos, e a API não registra erro.

## 4. Dashboard (US2, US3, US4)

1. Abra `/admin`. O cartão "Consumo de tokens" mostra o total do período, a divisão entre entrada e
   saída e o gráfico por dia.
2. Troque o período entre 7, 14 e 30 dias. Os números e o gráfico mudam.
3. Confira o total com o banco:
   ```sql
   SELECT SUM(COALESCE(input_tokens,0) + COALESCE(output_tokens,0))
   FROM avabot_ai_usage
   WHERE created_at >= (date_trunc('day', now() at time zone 'utc' - interval '3 hours') - interval '13 days') + interval '3 hours';
   ```
4. Passe o mouse sobre um dia (ou navegue com Tab). A dica mostra a data, a entrada, a saída e o
   total.

## 5. Isolamento (FR-017, SC-006)

Entre com outra conta, que não seja membro do agente. O cartão não mostra o consumo dele. Pela API:

```bash
curl -H "Authorization: Bearer <token da outra conta>" "http://localhost:5000/usage/summary?days=14"
```

O total deve ser zero, ou só o consumo dos agentes dessa conta.

## 6. Testes automatizados

```bash
cd backend && dotnet test AvaBot.Tests
cd frontend && npm test && npm run lint
```

Os testes de API (`AvaBot.Tests.API`) precisam de banco e rodam no ambiente com Docker.
