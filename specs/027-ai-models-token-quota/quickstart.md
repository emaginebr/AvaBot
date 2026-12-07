# Quickstart: validar a feature 027

Pré-requisitos:
- API com a migração `AddAiModelsAndTokenQuota` aplicada;
- `AvaBotModels__ApiKey` com uma chave válida do Qwen (Model Studio);
- uma conta no painel.

## 1. Agente novo nos modelos da AvaBot (US1)

1. Crie um agente informando só o nome.
2. Abra "Modelos de IA" e confira o modo "Modelos da AvaBot", "Qwen · qwen-plus", o prompt padrão
   preenchido e um saldo de 1.000.000.
3. Converse pelo chat público e confira:
   - a resposta chegou;
   - `avabot_ai_usage` tem as linhas com `provider = 'qwen'` e `ai_mode = 1`;
   - o saldo do mês caiu pela soma de entrada e saída.

## 2. Modelos próprios (US2)

1. Escolha "Modelos próprios", Claude, `claude-sonnet-5-5`, informe a chave e use "Testar conexão"
   (deve dar sucesso). Depois salve.
2. Converse e confira que a resposta veio do Claude (`provider = 'claude'`, `ai_mode = 2`) e que o
   saldo **não** mudou.
3. Troque para Qwen, "Compatível com OpenAI", sem informar chave, e salve: deve ser recusado com
   "Informe a chave de API".
4. Repita com chave, e depois com "Compatível com Claude".
5. Confira que o cadastro do agente não mostra mais modelo, chave nem prompt.

## 3. Cota (US3)

1. Volte para "Modelos da AvaBot" e baixe a cota do mês no banco:

   ```sql
   UPDATE avabot_agent_token_balances SET quota_tokens = used_tokens + 500
   WHERE agent_id = :id AND period_start = date_trunc('month', now() - interval '3 hours');
   ```

2. Mande mensagens até esgotar. A resposta em andamento termina, e a seguinte mostra "Sistema não
   disponível no momento. Tente novamente mais tarde." no chat público, no chat do painel, no
   teste do agente (503), no Telegram e no MCP (`testar_agente`).
3. Confira `blocked_messages > 0` e o alerta de saldo esgotado em "Modelos de IA" e no dashboard.
4. Simule a virada do mês apagando a linha do mês e confira que o agente volta a responder com a
   cota cheia.

## 4. Chat no dashboard (US5)

1. Abra o painel com o agente selecionado e converse no cartão "Converse com o agente".
2. Em "Sessões", a conversa aparece com o selo "Painel".
3. Troque de agente: o chat recomeça com o novo agente.

## 5. Migração

Num banco copiado de produção (sem dados reais no Git), confira:

```sql
SELECT ai_mode, ai_provider, count(*) FROM avabot_agents GROUP BY 1, 2;
```

Os agentes com chave ficam em `(2, 1)`, os sem chave em `(1, null)`, e todos continuam
respondendo.

## 6. Documentos

Envie um `.md` num agente no modo AvaBot. O arquivo deve ser processado sem chave OpenAI, com os
trechos gravados sem embedding e nenhum débito de cota.
