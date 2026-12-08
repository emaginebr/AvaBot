# Research: Emails e histórico de compras de planos e tokens

## R1. Onde guardar as compras

- **Decision**: tabela nova `avabot_agent_purchases`, ligada ao **agente** (`agent_id`, FK
  `fk_agent_purchase_agent`), com uma linha por troca de plano ou compra de tokens. Ela guarda os valores
  da época:
  - tipo, planos de origem e de destino (chave e nome), ciclo e tokens;
  - valor e moeda;
  - situação do pagamento, autor e data.
- **Rationale**:
  - Q3 pede o relacionamento com o agente.
  - A cobrança futura precisa de uma linha por compra com valor e situação. Uma tabela única evita juntar
    duas tabelas (`avabot_agent_plan_changes` e `avabot_agent_token_packs`) em cada listagem paginada.
  - As tabelas da feature 028 continuam como estão: o histórico de planos ainda serve à criação e à
    migração, e os pacotes, ao saldo.
- **Alternatives considered**:
  - Colunas de valor e situação nas duas tabelas atuais, com `UNION` na leitura: a paginação entre as duas
    fica cara, e a cobrança precisaria mexer em dois lugares.
  - Tabela por conta (`user_id`): contraria a Q3.

## R2. Carga inicial (FR-011)

- **Decision**: a migração `AddAgentPurchases` copia para `avabot_agent_purchases`:
  - as trocas de `avabot_agent_plan_changes` com `reason = Changed`, com o tipo calculado pela ordem
    dos planos;
  - os pacotes de `avabot_agent_token_packs`.

  Nos dois casos, `amount` fica nulo ("—"), e `payment_status` fica `not_charged`. A criação e a
  migração (`reason` `Created`/`Migration`) não entram.
- **Rationale**: assim o histórico já aparece completo no primeiro dia. A ordem dos planos é fixa
  (Gratuito 1 … Max 6), então o SQL usa um `CASE` com as chaves.
- **Alternatives considered**: deixar o histórico começar vazio, o que contraria o cenário 6 da US3.

## R3. Valor da compra

- **Decision**:
  - **Troca de plano**: `amount` = `MonthlyPrice` no ciclo mensal, ou `AnnualTotalPrice` no anual,
    tirado do catálogo no momento da troca; moeda `BRL`.
  - **Gratuito**: valor 0.
  - **Pacote de tokens**: `amount` nulo (Q2 = B).
  - **Tela**: valor nulo aparece como "—", e valor numérico em `R$ 1.234,00`.
- **Rationale**: é o preço que o dono viu ao confirmar a troca. Guardar o valor da época atende ao
  cenário 2 da US3.

## R4. Classificação

- **Decision**: o `type` é um destes:
  - `upgrade`: ordem do destino maior que a da origem;
  - `downgrade`: ordem menor;
  - `cycle_change`: mesmo plano, outro ciclo;
  - `token_pack`: compra de tokens.

  Um plano retirado do catálogo usa a ordem guardada na definição, que continua existindo com
  `Active = false`.

## R5. Emails

- **Decision**: dois modelos novos na feature 025, com envio pela fila (`Enqueue`, nunca lança: FR-006):
  - **`plan-changed`**, com os campos `userName`, `agentName`, `changeLabel`, `fromPlan`, `toPlan`,
    `cycleLabel`, `amountLabel`, `featuresSummary`, `actorName`, `changedAt`, `planUrl` e
    `purchasesUrl`.
    - `changeLabel`: "Upgrade de plano", "Downgrade de plano" ou "Troca de ciclo".
    - `featuresSummary`: frase pronta. Exemplos: "Recursos liberados: WhatsApp e MCP." / "Recursos
      desligados: Telegram. As configurações continuam guardadas e voltam se você mudar de plano de
      novo." / "Os recursos do plano não mudam.".
  - **`tokens-purchased`**, com os campos `userName`, `agentName`, `tokensLabel`, `extraBalanceLabel`,
    `actorName`, `purchasedAt`, `planUrl` e `purchasesUrl`.

  Os dois trazem a frase fixa "Nenhuma cobrança foi feita." no corpo.
  - O destinatário é só o dono (Q1 = A). Hoje o dono é quem faz a ação, então o email vai para o usuário
    da ação, buscado por `IUserRepository`.
  - Os links novos no `EmailLinkBuilder` são `Plan()` → `/admin/plan` e `Purchases()` → `/admin/purchases`.
- **Rationale**: o renderizador não tem condicionais (README dos modelos). Por isso o tipo da troca e a
  frase dos recursos chegam prontos, em vez de virarem três modelos quase iguais.
- **Alternatives considered**: três modelos (`plan-upgraded`, `plan-downgraded`, `plan-cycle-changed`)
  triplicariam o texto.

## R6. Atomicidade

- **Decision**: a linha de compra é gravada na mesma operação da troca e da compra, depois do
  `UpdateAsync`, do `AddAsync` da troca e do pacote. O email vai para a fila só depois de tudo gravado.
  Uma falha ao gravar a compra derruba a ação, porque o histórico precisa estar completo (SC-002). Uma
  falha no email não derruba nada.

## R7. Histórico na tela (Q3 = C)

- **Decision**:
  - `GET /agents/{id}/purchases?page&pageSize`: para membros do agente.
  - `GET /me/purchases?agentId&page&pageSize`: compras de todos os agentes de que o usuário é membro
    hoje, com o nome do agente; `agentId` opcional filtra.
  - Paginação de 20, da mais recente para a mais antiga, com índice `(agent_id, created_at desc)`.
- **Frontend**:
  - a página de plano troca o cartão "Histórico" pelo histórico de compras do agente;
  - página nova `/admin/purchases` ("Compras"), no grupo da conta, ao lado de "Minha conta".
