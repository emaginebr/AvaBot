# UI Contract: Novos preços, consultoria no Max e tokens de IA com validade

**Feature**: 033-plan-prices-token-expiry

Textos em pt-BR. O `ux-designer` detalha o visual (`specs/033-plan-prices-token-expiry/design/`), e o
`frontend-react-developer` implementa.

---

## Cartões de plano (`PlanCard`, `PlanPicker`, resumo do checkout)

- Os preços vêm de `GET plans`, sem valor fixo no frontend.
- O rótulo de tokens muda de "por mês" para **"tokens a cada 30 dias"**.
- Com `consulting = true`, aparece na lista de recursos o item **"Consultoria personalizada"**, com o
  ícone de ajuda (`InfoTooltip`). A dica diz:
  > Um consultor da AvaBot acompanha a sua conta e adapta o agente às necessidades do seu negócio:
  > configuração, base de conhecimento, integrações e ajustes ao longo do uso.
- Onde falta espaço (resumo compacto), o rótulo é "Personalizável", com a mesma dica.
- **`InfoTooltip`**: um `button` com `aria-label="Saiba mais sobre {item}"` e `aria-describedby` para
  o balão.
  - Abre no hover, no foco e no toque; fecha com Esc, ao tirar o foco ou ao tocar fora.
  - Não pode ser cortado pelo cartão.

## Menu do agente

- **"Tokens de IA"** fica logo abaixo de "Modelos de IA", com rota `/admin/tokens`.
- Aparece para todos os membros quando há um agente selecionado, sem cadeado de plano.

## Página "Tokens de IA" (`/admin/tokens`)

`PageHeader`: "Tokens de IA", com o subtítulo "Saldo, validade e compra de tokens dos modelos da
AvaBot."

### Resumo (`TokenBalanceSummary`)

- Número grande: **"{availableTokens} tokens disponíveis"**.
- Duas linhas: "Do plano: {planTokens}" e "Comprados: {purchasedTokens}".
- "Próxima expiração: {tokens} em {dd/MM/yyyy HH:mm}", quando houver.
- "Próximo crédito do plano: {tokens} em {dd/MM/yyyy}", quando houver (plano anual).
- Selos de status:
  - `low`: "Saldo baixo";
  - `exhausted`: "Sem saldo: o agente não responde nos modelos da AvaBot".
- Agente com modelos próprios (`appliesToAgent = false`): nota "Este agente usa modelos próprios e não
  consome estes tokens."
- Plano sem tokens (`planPeriodTokens = 0`): nota "Este plano não inclui tokens. Compre tokens ou use
  modelos próprios."
- Linha "Consumo neste mês: {monthUsedTokens}". Quando houver bloqueios, mais "Mensagens bloqueadas:
  {n}".

### Comprar tokens

- Reaproveita o `TokenPacksCard`, com pacotes e preços da feature 032 e a nota "Válidos por 30 dias a
  partir da confirmação do pagamento."
- O botão leva ao checkout `/admin/plan/checkout?tipo=tokens&agente={id}&tokens={n}&origem=tokens`
  (novo valor `tokens` na lista fechada de `origem`; o "Voltar" do checkout retorna a `/admin/tokens`).
- Membro que não é o dono: sem botão, com a nota "Só o dono do agente pode comprar tokens."

### Tabela de lotes (`TokenLotsTable`)

Colunas:

| Coluna | Conteúdo |
|---|---|
| Origem | "Plano {planName}" ou "Compra" |
| Recebidos | `tokensGranted` |
| Usados | `tokensUsed` |
| Restantes | `tokensRemaining`; no expirado, "{tokensExpired} expirados" |
| Recebido em | `startsAt`, `dd/MM/yyyy` |
| Expira em | `expiresAt`, `dd/MM/yyyy HH:mm` |
| Situação | badge: Ativo, Esgotado, Expirado, Estornado, Substituído |

- As linhas com `expiringSoon` ganham o destaque "Expira em breve".
- Paginação de 20 linhas. No celular, a tabela vira cartões (padrão do `PurchaseHistoryTable`).
- Sem lotes: "Nenhum token recebido ainda."

## "Modelos de IA" (`/admin/ai-models`)

- Saem o `QuotaCard` e o `TokenPacksCard`.
- No modo AvaBot, entra um link discreto: "Saldo e compra de tokens em **Tokens de IA**", que leva a
  `/admin/tokens`.

## Dashboard

O cartão de tokens mostra `availableTokens` e a próxima expiração, com o link "Ver tokens" para
`/admin/tokens`.

## Página de plano (`/admin/plan`) e `SubscriptionCard`

- "Vence em {expiresOn}" substitui "Renova em".
- Com assinatura ativa, entra a nota "A próxima cobrança vence em {nextDueDate}. Pagando até essa
  data, o plano continua sem interrupção."
- O texto de atraso da feature 032 ("volta para o Gratuito em {graceEndsAt}") sai. Entra o aviso de
  conta congelada.

## Aviso de conta congelada (`FrozenPlanBanner`)

- Aparece no topo do layout do admin quando o agente selecionado tem `frozen = true`, em todas as
  páginas do agente.
- Texto: "**O plano {planName} venceu em {expiresOn}.** O agente está pausado e não responde em nenhum
  canal. Pague para reativar: configuração, base de conhecimento e tokens comprados continuam
  guardados."
- O dono vê o botão **"Pagar agora"**, que abre o checkout com `compra={pendingPurchaseId}` ou, sem
  cobrança aberta, a página de plano. Os outros membros veem "Peça ao dono do agente para pagar o
  plano."
- No chat de teste do painel, a resposta é a mensagem do contrato da API.
