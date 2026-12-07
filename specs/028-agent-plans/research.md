# Research: Planos dos agentes

Decisões técnicas da feature 028. Nenhuma dependência nova.

## R1 — Onde fica o catálogo de planos

**Decisão**: catálogo na configuração (`Plans` no `appsettings.json`, lido por `IOptions<PlansSettings>`),
no mesmo estilo do catálogo `AiModels` da feature 027. Cada plano tem uma chave estável (`free`,
`basic`, `pro`, `business`, `business_bi`, `max`) e o agente guarda só a chave.

- Campos por plano: `Key`, `Name`, `MonthlyPrice` (decimal, BRL), `AnnualDiscountPercent`,
  `MonthlyTokens`, `CustomBranding`, `Telegram`, `Whatsapp`, `PowerBI`, `Mcp`, `Active`, `Order`.
- Validação na subida (`ValidateOnStart`): chaves únicas e conhecidas; `free` e `max` existem e estão
  ativos; preços e tokens ≥ 0; desconto entre 0 e 100.
- Um plano **nunca sai** da configuração: retirar = `Active: false`. Agentes que já estão nele
  continuam com as regras; ele some do cadastro e da troca (FR-004).
- Uma chave desconhecida no banco (configuração quebrada) é tratada como `free` nas regras e gera log
  de erro, para nunca liberar mais do que o devido.

**Rationale**: não há pagamento nem tela de administração do catálogo nesta fase (spec, Assumptions);
ajustar preço ou tokens é editar a configuração do ambiente, sem migração. As permissões são poucas e
fixas (booleanos), então não precisam de tabela.

**Alternativas**: tabela `avabot_plans` semeada por migração (cada ajuste vira migração e exige FK e
seed por ambiente, sem ganho enquanto não houver administração); enum fixo no código (preço e tokens
mudariam só com deploy de código).

## R2 — Assinatura do agente e histórico

**Decisão**: colunas novas em `avabot_agents`: `plan_key`, `billing_cycle` (1 mensal, 2 anual),
`plan_started_at`, `plan_renews_at`. Histórico em `avabot_agent_plan_changes` (uma linha por escolha ou
troca: plano anterior, plano novo, ciclo, quem trocou, quando).

- Renovação: `plan_started_at` + 1 mês ou + 1 ano; informativa nesta fase (FR-012). Trocar o plano ou
  o ciclo recomeça a contagem.
- Só o dono (`owner_user_id`) troca o plano (FR-008), com a mesma checagem que hoje protege
  suspender e reativar.

**Rationale**: um plano por agente, lido em toda requisição que aplica regra; colunas no agente evitam
um JOIN a cada mensagem. O histórico atende FR-011 sem complicar a leitura.

**Alternativas**: tabela `avabot_agent_subscriptions` com linha vigente (mais um JOIN por mensagem e
regra de "uma vigente" para manter).

## R3 — Regras do plano num lugar só

**Decisão**: `IAgentPlanPolicy` em `Application` com `Get(agent)` (o plano efetivo) e
`Ensure(agent, PlanFeature)`, que lança `PlanFeatureUnavailableException(feature, planoAtual,
planoMínimo)`. `PlanFeature`: `CustomBranding`, `Telegram`, `Whatsapp`, `PowerBI`, `Mcp`.

- Mensagem única (FR-013): "O plano {atual} não inclui {recurso}. Disponível a partir do plano
  {mínimo}." O plano mínimo é o primeiro plano **ativo**, em `Order`, que inclui o recurso.
- API: os controllers convertem a exceção em **403** com o envelope `Result` e o código
  `plan_feature_unavailable` em `erros`.
- MCP: `McpErrorMapper` conhece a exceção e devolve a mesma mensagem.

**Pontos de aplicação**:

| Recurso | Configuração (recusa) | Uso em tempo de execução |
|---|---|---|
| Nome e imagem | `AgentService` (criar/editar), upload de imagem | nome e imagem **efetivos** (R5) |
| Telegram | `TelegramController` (setup, segredo), campos de Telegram do agente | `TelegramService.ProcessUpdateAsync` ignora a mensagem (responde 200 ao Telegram, sem resposta ao usuário) |
| WhatsApp | `WhatsappController`, `WhatsappAccessController` | `WhatsappService.ProcessWebhookAsync` ignora a mensagem |
| Power BI | `PowerBIController` (todas as operações de configuração) | `PowerBIToolProvider` não oferece as ferramentas |
| MCP | todas as ferramentas que operam um agente | — |

**Rationale**: as regras ficam testáveis num só serviço; os pontos de entrada só chamam `Ensure`. A
checagem em tempo de execução, e não apagar a configuração, é o que permite "desligar e guardar"
(FR-010, SC-004).

**Alternativas**: filtros de ação por atributo (não cobrem MCP nem os webhooks); desligar as
integrações na troca de plano (perderia a configuração ou exigiria reconfigurar).

## R4 — MCP

**Decisão**: as ferramentas que recebem um agente resolvem o agente por um helper comum
(`McpAgentAccess.ResolveAsync(agentId, caller)`) que, além de checar o membro, chama
`Ensure(agent, Mcp)`. Ficam fora da regra: `quem_sou_eu`, `listar_agentes` (mostra o plano de cada
agente, FR-015) e `criar_agente`, que passa a exigir o parâmetro `plano` (e `ciclo`, padrão mensal),
como o cadastro do painel (FR-005). Se o plano escolhido não inclui MCP, o agente é criado e a resposta
avisa que ele não poderá ser operado pelo MCP.

Trocar de plano e adicionar tokens avulsos **não** entram no MCP nesta fase: são ações do dono no
painel (FR-008).

## R5 — Nome e imagem efetivos

**Decisão**: o agente guarda sempre o nome e a imagem que o dono escolheu. O que aparece ao visitante
é o valor **efetivo**: se o plano não tem `CustomBranding`, nome "Ava" e imagem padrão.

- Agente criado no Gratuito: o nome gravado é "Ava" (o campo não é editável) e o slug sai de "Ava"
  (`ava`, `ava-2`...), pela geração de slug único que já existe.
- Descer para o Gratuito não apaga nada; ao subir de novo, nome e imagem anteriores voltam (spec, US3
  cenário 4). O slug não muda na troca de plano.
- No Gratuito, editar nome ou imagem é recusado (R3).

**Rationale**: não há perda de dados na troca; o endereço público do agente continua o mesmo.

## R6 — Imagem do agente

**Decisão**: tabela `avabot_agent_images` (uma linha por agente: `content` `bytea`, `content_type`,
`size_bytes`, `sha256`, `updated_at`).

- Upload `PUT agents/{id}/image` (multipart, só o dono, plano com `CustomBranding`), PNG, JPEG ou
  WebP, até 2 MB, conferido pelos bytes iniciais do arquivo (não pela extensão).
- Leitura pública `GET agents/{slug}/image`, com `ETag` = sha256 e `Cache-Control: public,
  max-age=300`; sem imagem ou sem `CustomBranding`, 404 e o frontend usa a imagem padrão.
- `chat-config` e `AgentInfo` ganham `displayName` e `imageUrl` (nulo = padrão).

**Rationale**: o projeto já guarda os documentos da base no PostgreSQL; não há storage de objetos na
infraestrutura. Uma imagem de até 2 MB por agente não pesa no banco.

**Alternativas**: S3/Spaces (infraestrutura e secret novos); disco do pod (perde-se a cada deploy).

## R7 — Tokens mensais por plano e troca no meio do mês

**Decisão**: a cota da linha do mês em `avabot_agent_token_balances` passa a vir do plano do agente
(`MonthlyTokens`), e não mais de `AvaBotModels:MonthlyTokenQuota`, que deixa de existir.

- Troca de plano: a linha do mês corrente recebe `quota_tokens` = cota do plano novo; o consumo do mês
  (`used_tokens`) fica. Saldo mensal = max(0, cota − consumo) (spec, Edge Cases).
- Gratuito e Basic: cota 0.

## R8 — Tokens avulsos

**Decisão**: coluna `extra_token_balance` (`bigint`, default 0) em `avabot_agents` e histórico em
`avabot_agent_token_packs` (tokens, quem adicionou, quando).

- Pacotes aceitos: 1.000.000, 5.000.000 e 10.000.000 (`Plans:TokenPacks` na configuração). Só o dono
  adiciona; crédito imediato (FR-018).
- Disponível = saldo mensal > 0 **ou** `extra_token_balance` > 0.
- Débito (FR-019), em duas instruções atômicas:
  1. `UPDATE avabot_agent_token_balances SET used_tokens = used_tokens + @t ... RETURNING
     used_tokens, quota_tokens`;
  2. excedente = min(@t, max(0, used − quota)); se > 0, `UPDATE avabot_agents SET extra_token_balance
     = extra_token_balance − @excedente`.
- O avulso não expira na virada do mês (fica no agente, fora da linha mensal). Como na 027, uma
  resposta já em andamento termina mesmo que o saldo acabe; o avulso pode ficar negativo por essa
  margem e o próximo pacote cobre.

**Rationale**: reaproveita a tabela e o `UPDATE` atômico da 027; nenhuma trava nova.

## R9 — Agentes existentes (Q3: A)

**Decisão**: a migração `AddAgentPlans` põe todos os agentes em `max`, ciclo mensal,
`plan_started_at` = data da migração, `plan_renews_at` = +1 mês, e registra uma linha de histórico
"migração" (sem usuário). A linha do mês corrente, se existir, passa a ter `quota_tokens` = 10.000.000.

## R10 — Frontend

**Decisão**:

- Cadastro do agente: seletor de planos em cartões (preço mensal/anual, o que inclui), alternância
  mensal/anual; no Gratuito o nome fica fixo "Ava".
- Página nova **Plano** (`/admin/plan`, menu com agente selecionado): plano atual, ciclo, renovação,
  comparação, troca com confirmação que lista o que será desligado, histórico.
- Componente `PlanLock` nas páginas de Telegram, WhatsApp, Power BI e chaves MCP: recurso bloqueado,
  plano mínimo e botão "Trocar plano".
- Modelos de IA e dashboard: saldo mensal e avulso separados; cartão de pacotes avulsos.
- Imagem: upload no cartão de identidade do agente; `AvatarBubble` e cabeçalhos do chat usam
  `imageUrl` ou a imagem padrão.
- Estado: store `usePlanStore` (catálogo) e hooks `useAgentPlan`, `useTokenPacks`.
