# Design: Tokens de IA, consultoria no Max e conta congelada

Feature 033 (novos preços, consultoria no Max e tokens de IA com validade). Textos e comportamento vêm
de [`contracts/ui.md`](../contracts/ui.md); campos, de [`contracts/api.md`](../contracts/api.md). Onde
este documento repete um texto, ele é o mesmo do contrato. O que este documento acrescenta ao contrato
está marcado como **(complemento de design)**.

- **Direção visual**: *painel editorial-flat* do AvaBot, a mesma da feature 032
  ([`032-asaas-payments/design/plan-wizard/spec.md`](../../032-asaas-payments/design/plan-wizard/spec.md)):
  cartões brancos `rounded-2xl` com borda `gray-200` e `shadow-card`, títulos em `font-brand`
  (Bricolage Grotesque), texto em `font-ui` (Geist), números em `font-ui-mono` com `tabular-nums`,
  acento azul `ava-*`, estados com `ok`/`warn`/`err`. **Nenhuma cor, fonte, sombra ou animação nova.**
- **Stack**: React 19 + Vite 8 + Tailwind 4 (`@theme` em `frontend/src/index.css`), kit próprio em
  `frontend/src/components/admin/ui`. Não há shadcn neste projeto; o único componente novo de kit é o
  `InfoTooltip`, que segue o padrão dos demais.
- **Mockups** (Tailwind 4 pelo CDN com o mesmo `@theme`, então as classes valem para o código):
  - [`tokens-page.html`](tokens-page.html): página "Tokens de IA" (dono com lotes; membro com plano sem
    tokens e tabela vazia), desktop e celular;
  - [`frozen-and-tooltip.html`](frozen-and-tooltip.html): `FrozenPlanBanner` (dono e membro), página de
    plano com "Vence em" e o cartão do Max com a dica aberta, mais uma demonstração interativa da dica.

---

## 1. Decisões

| # | Decisão | Motivo |
|---|---------|--------|
| D1 | Página em duas faixas: no `xl`, resumo (5 frações) ao lado da compra (7 frações); abaixo, a tabela de lotes na largura toda. Abaixo de `xl`, tudo empilhado na ordem resumo → compra → lotes. | O saldo é a primeira pergunta; a compra é a ação; a tabela é a auditoria. |
| D2 | O resumo é um cartão próprio (`TokenBalanceSummary`), não o `QuotaCard`. Sem barra de progresso. | O saldo agora é soma de lotes com validades diferentes; uma barra "usado do mês" mentiria. A composição aparece como dois números (plano / comprados) com uma barra empilhada decorativa (`aria-hidden`). |
| D3 | O `TokenPacksCard` é reaproveitado com três props novas: `origin` (`'ia' \| 'tokens'`), `showRecent` (some a lista "Últimos pacotes" nesta página) e textos novos. | A tabela de lotes já mostra as compras; a lista repetiria a informação. |
| D4 | Situação do lote sempre como `StatusBadge` (ícone + texto). "Expira em breve" é um segundo selo (tom `orange`) na célula "Expira em", e a linha ganha fundo âmbar claro. | Nunca só cor (FR de acessibilidade); o selo explica o fundo. |
| D5 | No celular a tabela vira cartões pelo próprio `DataTable` (coluna `main` = Origem + Situação). A coluna "Situação" fica `max-md:hidden` para não repetir. | Mesmo padrão do `PurchaseHistoryTable`. |
| D6 | `InfoTooltip` desenhado num **portal** com `position: fixed`, calculado a partir do botão, com inversão para baixo e limite de 8px nas laterais. | O `PlanCard` está num grid que pode rolar no eixo X; o balão não pode ser cortado (contrato). |
| D7 | `FrozenPlanBanner` é uma faixa de largura total entre o `AdminNavbar` e o `<main>`, tom `err`, não dispensável. | Aparece em todas as páginas do agente e precisa ser o primeiro conteúdo depois da navegação. |
| D8 | Na página de plano, o atraso some do `SubscriptionCard` (o texto de tolerância sai) e o aviso fica só no banner. O cartão de plano atual marca "Vence em" com o selo "Vencido". | Um aviso só, sem repetir o mesmo texto duas vezes na tela. |

---

## 2. Página "Tokens de IA" (`/admin/tokens`)

### 2.1 Estrutura

```
<PageHeader agentName title="Tokens de IA" description="Saldo, validade e compra de tokens dos modelos da AvaBot." />
<div class="flex flex-col gap-5">
  <div class="grid grid-cols-1 gap-5 xl:grid-cols-[minmax(0,5fr)_minmax(0,7fr)] xl:items-start">
    <TokenBalanceSummary agentId />          // §2.2
    <TokenPacksCard agentId origin="tokens" showRecent={false} />   // §2.3
  </div>
  <TokenLotsCard agentId />                 // Card + TokenLotsTable, §2.4
</div>
```

- Sem agente selecionado: a rota segue a guarda das demais páginas do agente (o item do menu fica
  desabilitado, como em "Modelos de IA").
- Menu: item `{ id: 'tokens-ia', label: 'Tokens de IA', to: '/admin/tokens', icon: 'database',
  requiresAgent: true }`, logo abaixo de "Modelos de IA", sem `feature` (sem cadeado). O ícone
  `database` já existe no `AdminIcon` e diferencia o item do `spark` de "Modelos de IA".

### 2.2 `TokenBalanceSummary`

Fonte: `GET agents/{id}/token-quota`.

**Props**: `{ agentId: number }` (carrega pelo hook) **ou** `{ quota: TokenQuotaInfo }` (puro); o
frontend escolhe. Os estados abaixo valem para as duas formas.

**Marcação**: `Card as="section" aria-labelledby="tokens-saldo-titulo"` com `CardHeader`
`icon="database" title="Saldo de tokens"` (complemento de design: título do cartão).

| Bloco | Conteúdo e classes |
|-------|--------------------|
| Número grande | `<p class="m-0 flex flex-wrap items-baseline gap-x-2">` com `<strong class="font-brand text-[34px] leading-none font-semibold tracking-[-0.02em] tabular-nums text-ink">{availableTokens}</strong>` e `<span class="text-[14px] text-ink-3">tokens disponíveis</span>`. Lido como uma frase: "4.200.000 tokens disponíveis". |
| Selo de status | Logo abaixo do número, `mt-2`. `low` → `StatusBadge tone="warn" label="Saldo baixo"`. `exhausted` → `StatusBadge tone="err" label="Sem saldo: o agente não responde nos modelos da AvaBot"` com `className="whitespace-normal text-left"` (o texto pode quebrar no celular). `ok` → nenhum selo (complemento de design: o "Disponível" verde do `QuotaCard` sai, para o selo aparecer só quando há algo a fazer). |
| Barra de composição | `aria-hidden="true"`, `mt-4 flex h-2 overflow-hidden rounded-full bg-gray-100`, dois segmentos com `flex-grow` proporcional: plano `bg-ava-600`, comprados `bg-ava-300`. Some quando `availableTokens = 0`. |
| Do plano / Comprados | `<dl class="mt-3 grid grid-cols-2 gap-2.5">`, cada item `rounded-xl border border-gray-200 px-3 py-2.5`: `<dt class="flex items-center gap-1.5 text-[12px] text-ink-3">` com um quadradinho `h-2 w-2 rounded-[3px]` da cor do segmento e o rótulo; `<dd class="m-0 mt-0.5 font-ui-mono text-[15px] font-semibold tabular-nums">`. Textos: "Do plano: {planTokens}" e "Comprados: {purchasedTokens}" — no `dt` vai "Do plano"/"Comprados", no `dd` o número; o leitor de tela lê "Do plano 1.200.000". |
| Datas | `<ul class="m-0 mt-3 flex list-none flex-col gap-1.5 p-0 text-[13px] text-ink-2">`, cada `li` com ícone `h-4 w-4 text-ink-3`: `clock` → "Próxima expiração: **{tokens}** em {dd/MM/yyyy HH:mm}" (só com `nextExpiration`); `refresh` → "Próximo crédito do plano: **{tokens}** em {dd/MM/yyyy}" (só com `nextPlanCredit`). Datas em `font-ui-mono tabular-nums`. |
| Notas | `Alert tone="info"`, `mt-3`, uma de cada vez, com prioridade: (1) `appliesToAgent = false` → "Este agente usa modelos próprios e não consome estes tokens."; (2) `planPeriodTokens = 0` → "Este plano não inclui tokens. Compre tokens ou use modelos próprios." |
| Mês | `CardSection` com `<p class="m-0 flex flex-wrap gap-x-4 gap-y-1 text-[12.5px] text-ink-2">`: "Consumo neste mês: **{monthUsedTokens}**" e, se `blockedMessages > 0`, "Mensagens bloqueadas: **{n}**" (o segundo em `text-err` no número, com o texto ao lado: a cor não é a única pista). |

**Formatos**: tokens inteiros com `Intl.NumberFormat('pt-BR')` ("4.200.000"), como o `formatTokens`
atual. Datas: `expiresAt` em `dd/MM/yyyy HH:mm` no fuso local; `startsAt` do próximo crédito em
`dd/MM/yyyy`.

**Estados**:

| Estado | Visual |
|--------|--------|
| Carregando | `LoadingState label="Carregando saldo…" rows={3}` dentro do cartão. |
| Erro | `ErrorState title="Não foi possível carregar o saldo." description={erro} onRetry`. |
| `ok` | Como acima, sem selo. |
| `low` | Selo "Saldo baixo". |
| `exhausted` | Selo de erro; número grande em `text-err`; barra some. |
| `appliesToAgent = false` | Números continuam visíveis (o saldo existe), mais a nota. Sem selo de status (não se aplica). |
| `frozen = true` | Nada muda no cartão; o aviso fica no `FrozenPlanBanner` (§5). |

**Acessibilidade**: o cartão é uma `section` rotulada; o selo é texto; a barra é decorativa e a mesma
informação está nos números. Nenhuma região viva (o dado não muda sozinho na página).

### 2.3 Compra (`TokenPacksCard` reaproveitado)

Alterações no componente (o restante continua o da feature 032):

| Prop / texto | Antes | Agora |
|--------------|-------|-------|
| `CardHeader.title` | "Tokens avulsos" | "Comprar tokens" |
| `CardHeader.icon` | `plus` | `card` |
| `CardHeader.subtitle` | "Somam ao saldo e são usados depois dos tokens do plano. Não vencem." | "Válidos por 30 dias a partir da confirmação do pagamento." |
| `aria-label` da lista | "Pacotes de tokens avulsos" | "Pacotes de tokens" |
| Nota de membro | "Só o dono do agente pode comprar tokens avulsos." | "Só o dono do agente pode comprar tokens." (`Alert tone="info" icon="lock"`, em vez de texto solto, para destacar que não há botão) |
| `origin` (novo) | `'ia'` fixo | `'tokens'` nesta página. O link é `checkoutUrl({ tipo: 'tokens', agente, tokens, origem: 'tokens' })` → `/admin/plan/checkout?tipo=tokens&agente={id}&tokens={n}&origem=tokens`. |
| `showRecent` (novo, padrão `true`) | — | `false` nesta página: some o `CardSection` "Últimos pacotes". |

- Membro: os cartões de pacote aparecem com o preço e **sem** botão (como hoje), mais a nota.
- `CheckoutOrigin` ganha `tokens`: `backTo = { to: '/admin/tokens', label: 'Tokens de IA' }` e o
  botão final "Voltar para Tokens de IA" → `/admin/tokens` (tabela §2.2 do design da 032).
- Pacote indisponível e pagamento desligado: iguais à 032 (fundo `gray-50`, motivo visível, botão
  desabilitado com `title` no `span`).

### 2.4 `TokenLotsTable`

Fonte: `GET agents/{id}/token-lots?page&pageSize=20`.

**Invólucro** (complemento de design): `Card as="section" aria-labelledby="tokens-lotes-titulo"` com
`CardHeader icon="clock" title="Tokens recebidos" subtitle="Cada lote vale até a data de expiração.
O consumo usa primeiro o lote que expira antes."`. A tabela usa `DataTable` com `flush` (encosta nas
bordas do cartão) e `caption="Lotes de tokens"`.

**Props**: `{ lots: TokenLotListState }` no formato do `PurchaseListState` (`items`, `total`, `page`,
`pageSize`, `setPage`, `loading`, `refreshing`, `error`, `reload`).

**Colunas**:

| `key` | Cabeçalho | `kind` / alinhamento | Célula |
|-------|-----------|----------------------|--------|
| `origin` | Origem | `main` | Ícone `h-4 w-4` em quadrado `h-7 w-7 rounded-lg` (`card` em `bg-ava-50 text-ava-700` para o plano; `plus` em `bg-gray-100 text-ink-2` para a compra) + `<b class="font-semibold">` "Plano {planName}" ou "Compra". No celular, à direita do título, o selo da situação (`md:hidden`). |
| `granted` | Recebidos | direita, `nowrap` | `font-ui-mono tabular-nums` `{tokensGranted}` |
| `used` | Usados | direita, `nowrap` | `font-ui-mono tabular-nums` `{tokensUsed}` |
| `remaining` | Restantes | direita, `nowrap` | `active`/`exhausted`: `{tokensRemaining}` em `font-semibold text-ink` (0 em `text-ink-3`). `expired`: "{tokensExpired} expirados" em `text-ink-3`. `refunded`/`replaced`: "{tokensRevoked} retirados" em `text-ink-3` (complemento de design: o contrato só define o expirado; sem isso a soma de SC-007 não fecha na tela). |
| `startsAt` | Recebido em | `nowrap` | `font-ui-mono text-[12.5px] tabular-nums text-ink-2`, `dd/MM/yyyy`. |
| `expiresAt` | Expira em | `nowrap` | `font-ui-mono text-[12.5px] tabular-nums text-ink-2`, `dd/MM/yyyy HH:mm`. Com `expiringSoon`: abaixo (desktop) ou ao lado (celular), `StatusBadge tone="orange" icon="clock" label="Expira em breve"`. |
| `status` | Situação | `className="max-md:hidden"` | Selo da tabela abaixo. |

**Selos de situação** (`LOT_BADGES: Record<TokenLotStatus, { label, tone, icon }>`):

| `status` | Texto | `tone` | Ícone |
|----------|-------|--------|-------|
| `active` | Ativo | `ok` | `check` |
| `exhausted` | Esgotado | `idle` | `down` |
| `expired` | Expirado | `warn` | `clock` |
| `refunded` | Estornado | `err` | `refresh` |
| `replaced` | Substituído | `info` | `up` |

Status desconhecido: `StatusBadge tone="idle" label={status}` (mesma regra do histórico de compras).

**Destaque "Expira em breve"**: `rowClassName={(row) => row.expiringSoon ? 'bg-[#fffaf0] hover:bg-[#fff4de] max-md:border-[#f3d79b]' : undefined}`. As cores são as do `Alert tone="warn"` (`#f3d79b`, `warn-bg`), já usadas no kit. O selo carrega o significado; o fundo só ajuda a achar a linha.

**Paginação**: `Pagination label="Paginação dos lotes de tokens" summary="{first}–{last} de {total}"`,
20 por página, Anterior/Próxima desabilitados nos limites e durante `refreshing` (a tabela fica com
`opacity-60` e `aria-busy`). Com `total ≤ 20`, a paginação continua visível com os dois botões
desabilitados (mesmo comportamento do histórico de compras).

**Celular** (abaixo de `md`): cada linha vira um cartão `rounded-xl border` (do `DataTable`). Título:
origem + selo de situação; depois, linhas "Recebidos", "Usados", "Restantes", "Recebido em", "Expira em"
com o rótulo à esquerda e o valor à direita. O lote que expira em breve ganha a borda âmbar.

**Estados**:

| Estado | Visual |
|--------|--------|
| Carregando | `LoadingState label="Carregando lotes…" rows={4}` |
| Erro sem itens | `ErrorState title="Não foi possível carregar os lotes." description={erro} onRetry` |
| Erro com itens (troca de página) | mantém a página atual e mostra `Alert tone="err" live` acima da tabela com "Tentar de novo" |
| Vazio | `EmptyState icon="database" title="Nenhum token recebido ainda."` |

**Acessibilidade**: `caption` só para leitor de tela; cabeçalhos `th scope="col"`; números alinhados à
direita com `tabular-nums`; os selos sempre com texto. No celular, os rótulos do `DataTable` dão o
contexto de cada número.

---

## 3. `InfoTooltip` (`frontend/src/components/admin/ui/InfoTooltip.tsx`)

**Props**:

| Prop | Tipo | Uso |
|------|------|-----|
| `label` | `string` | Nome do item ("Consultoria personalizada", "Personalizável"). Vira `aria-label="Saiba mais sobre {label}"`. |
| `children` | `ReactNode` | Conteúdo do balão (texto curto, sem links nem botões). |
| `placement` | `'top' \| 'bottom'` | Preferência, padrão `top`. Inverte se não couber. |
| `className` | `string` | Ajustes no botão. |

**Marcação**:

```html
<button type="button" class="… " aria-label="Saiba mais sobre Consultoria personalizada"
        aria-describedby="dica-consultoria-max" data-state="closed|open">
  <AdminIcon name="info" class="h-3.5 w-3.5" />
</button>
<!-- portal em document.body -->
<div id="dica-consultoria-max" role="tooltip" data-state="closed">…texto…</div>
```

- `id` do balão com `useId()`. O balão fica no DOM mesmo fechado (`hidden` não; usar
  `data-state="closed"` + `invisible opacity-0`), para o `aria-describedby` sempre resolver.
- **Botão**: `relative z-10 -my-1 inline-grid h-6 w-6 flex-none place-items-center rounded-full
  text-ink-3 hover:bg-ava-50 hover:text-ava-700 focus-visible:outline-2 focus-visible:outline-offset-1
  focus-visible:outline-ava-600 data-[state=open]:bg-ava-50 data-[state=open]:text-ava-700
  pointer-coarse:after:absolute pointer-coarse:after:-inset-2.5 pointer-coarse:after:content-['']`.
  O pseudo-elemento leva a área de toque a 44×44 sem mexer no alinhamento da linha.
- **Balão**: `fixed z-50 w-max max-w-[min(280px,calc(100vw-16px))] rounded-xl bg-ink px-3 py-2.5
  text-[12.5px] leading-[1.45] font-normal text-white shadow-pop` + seta `h-2 w-2 rotate-45 bg-ink`
  posicionada no centro do botão. Entrada `animate-modal-fade` com `motion-reduce:animate-none`.
  O fundo `ink` (#0f1430) com texto branco dá contraste de 17:1.

**Comportamento**:

| Gatilho | Efeito |
|---------|--------|
| `pointerenter` com `pointerType === 'mouse'` | abre depois de 120 ms |
| `pointerleave` do botão **e** do balão | fecha depois de 150 ms (o mouse pode ir até o balão: WCAG 1.4.13 "hoverable") |
| `focus` (teclado) | abre na hora. Foco vindo de `pointerdown` no próprio botão não abre: quem decide é o clique (senão o toque abriria no foco e fecharia no clique) |
| `blur` | fecha |
| clique / toque | alterna; se o balão foi aberto pelo hover, o primeiro clique o mantém aberto; `preventDefault` + `stopPropagation` para não marcar o rádio do `PlanCard` nem seguir o `label` que cobre o cartão |
| `pointerdown` fora do botão e do balão | fecha |
| `Esc` (no documento, enquanto aberto) | fecha sem mover o foco; `stopPropagation` para não fechar o drawer do menu junto |
| rolar ou redimensionar | recalcula a posição (`scroll` com `capture: true` e `resize`) |

Só um `InfoTooltip` aberto por vez (um evento `infotooltip:open` no `window`, ou um store mínimo).

**Posicionamento sem corte**: com o `getBoundingClientRect()` do botão, centra o balão no eixo X,
limita a `8px` das bordas da janela e coloca acima (`top = rect.top - altura - 8`). Se `top < 8`,
inverte para baixo (`rect.bottom + 8`) e move a seta. Como o balão está no `body` com `fixed`, nenhum
`overflow` de cartão ou grid o corta.

**Leitor de tela**: o foco no botão anuncia "Saiba mais sobre Consultoria personalizada, botão" e, como
descrição, o texto do balão. Não usar `aria-expanded` (padrão de tooltip, não de disclosure).

---

## 4. Planos

### 4.1 Rótulo de tokens

`formatPlanTokens` passa a devolver "{n} de tokens a cada 30 dias" (ex.: "3 milhões de tokens a cada 30
dias"; abaixo de 1 milhão, "500 mil tokens a cada 30 dias"). Sem tokens, continua "Sem tokens
incluídos". Vale para `PlanCard`, `PlanPicker` e o passo 1 do checkout. No `CurrentPlanCard`, o rótulo
do terceiro bloco muda de "Tokens do mês" para "Tokens a cada 30 dias".

### 4.2 Item "Consultoria personalizada" no `PlanCard`

- Só com `plan.consulting === true`. Nos outros planos o item **não aparece** (nem como "—").
- Último `li` da lista "Recursos do {plano}", depois de MCP:

```html
<li class="flex items-center gap-2 font-medium text-ava-800">
  <AdminIcon name="check" class="h-3.5 w-3.5 text-ok" />
  <span>Consultoria personalizada<span class="sr-only">: incluído</span></span>
  <InfoTooltip label="Consultoria personalizada">
    Um consultor da AvaBot acompanha a sua conta e adapta o agente às necessidades do seu negócio:
    configuração, base de conhecimento, integrações e ajustes ao longo do uso.
  </InfoTooltip>
</li>
```

- `font-medium text-ava-800` diferencia o item sem um selo novo; o check verde segue o padrão dos
  recursos incluídos.
- A linha de recursos está numa linha do subgrid; o item a mais só aumenta essa linha em todos os
  cartões (os botões continuam alinhados no rodapé).
- No modo `select` (rádio com `label` cobrindo o cartão), o botão da dica tem `relative z-10`, fica
  acima do `label` e não marca o plano (§3).
- `consulting` não entra em `PLAN_FEATURES` nem em `gained`/`lostFeatures`: é informativo.

### 4.3 "Personalizável" no resumo compacto do checkout

No bloco "Plano escolhido" do `CheckoutPlanStep`, ao lado da pílula de tokens, quando o plano tem
`consulting`:

```html
<div class="mt-1.5 flex flex-wrap items-center gap-1.5">
  <p class="m-0 w-fit rounded-[9px] bg-white px-2.5 py-1 text-[12.5px] font-medium text-ava-800">10 milhões de tokens a cada 30 dias</p>
  <p class="m-0 inline-flex items-center gap-1 rounded-[9px] bg-white py-1 pr-1 pl-2.5 text-[12.5px] font-medium text-ava-800">
    Personalizável
    <InfoTooltip label="Personalizável">…mesmo texto da dica…</InfoTooltip>
  </p>
</div>
```

O mesmo vale para qualquer outro lugar estreito que liste o plano (ex.: resumo do pedido no celular).

---

## 5. `FrozenPlanBanner`

**Onde**: em `AdminLayout`, dentro da coluna de conteúdo, entre `<AdminNavbar>` e `<main>`. Renderiza
quando há agente selecionado e `plan.frozen === true` (de `GET agents/{id}/plan`). Em todas as rotas do
agente, inclusive `/admin/plan` e o checkout.

**Props**: `{ planName: string; expiresOn: string; isOwner: boolean; payHref: string }`, onde
`payHref = pendingPurchaseId ? purchaseCheckoutUrl(compra=pendingPurchaseId, agente, origem='plano') :
'/admin/plan'`.

**Marcação e classes**:

```html
<section aria-labelledby="plano-congelado-titulo"
  class="border-b border-err-line bg-err-bg text-[#8a1a12]">
  <div class="mx-auto flex max-w-[1440px] flex-wrap items-center gap-x-4 gap-y-2.5 px-4 py-3 sm:px-8">
    <span aria-hidden="true" class="grid h-8 w-8 flex-none place-items-center rounded-[10px] bg-white text-err">
      <AdminIcon name="power" class="h-[18px] w-[18px]" />
    </span>
    <p class="m-0 min-w-0 flex-[1_1_420px] text-[13.5px] leading-[1.5]">
      <strong id="plano-congelado-titulo" class="font-semibold">O plano {planName} venceu em {expiresOn}.</strong>
      O agente está pausado e não responde em nenhum canal. Pague para reativar: configuração, base de
      conhecimento e tokens comprados continuam guardados.
    </p>
    <!-- dono -->
    <ButtonLink to={payHref} variant="primary" size="sm" icon="card" class="max-sm:w-full">Pagar agora</ButtonLink>
    <!-- membro -->
    <p class="m-0 inline-flex items-center gap-1.5 text-[12.5px] font-medium max-sm:w-full">
      <AdminIcon name="lock" class="h-3.5 w-3.5" />Peça ao dono do agente para pagar o plano.
    </p>
  </div>
</section>
```

- `expiresOn` em `dd/MM/yyyy` (data de Brasília vinda da API; formatar sem converter fuso).
- Contraste: `#8a1a12` sobre `err-bg` (#fdeceb) ≈ 8,6:1.
- **Sem `role="alert"`**: o layout persiste entre rotas, então o banner não é anunciado a cada
  navegação. Ele é uma região rotulada pelo próprio título, a primeira depois do cabeçalho; quem usa
  leitor de tela chega a ela pela lista de regiões ou pela ordem de leitura.
- **Não dispensável** (sem "x"): some sozinho quando o plano é pago ou trocado para o Gratuito (o
  `useAgentPlan` recarrega na conclusão do checkout).
- No checkout da própria cobrança (`/admin/plan/checkout?compra={pendingPurchaseId}`), o botão "Pagar
  agora" some e fica só o texto (o usuário já está pagando).
- Celular: o texto ocupa a largura toda e o botão vai para a linha de baixo em largura total
  (`max-sm:w-full`, altura mínima 44px do `Button size="sm"` com `pointer-coarse`).

---

## 6. Página de plano (`/admin/plan`)

### 6.1 `CurrentPlanCard`

- O bloco "Renova em {renewsAt}" vira **"Vence em"** com `expiresOn` (`dd/MM/yyyy`). No Gratuito
  (`expiresOn = null`): "—".
- Com `frozen`: ao lado da data, `<span class="ml-1.5 rounded-full bg-err-bg px-2 py-px text-[11px]
  font-semibold text-err">Vencido</span>` (complemento de design). O bloco ganha
  `border-err-line/60`.
- "Tokens do mês" → "Tokens a cada 30 dias" (§4.1).

### 6.2 `SubscriptionCard`

- Assinatura ativa: abaixo dos dados, `<p class="m-0 mt-3 text-[12.5px] text-ink-2">`: "A próxima
  cobrança vence em {nextDueDate}. Pagando até essa data, o plano continua sem interrupção."
- Sai o `overdueText` ("Pagamento em atraso desde … Pague até … para manter o plano.") e a constante
  `OVERDUE_GRACE_DAYS`. Com `frozen`, o selo do cartão fica `StatusBadge tone="err" label="Em atraso"`
  e o aviso é o `FrozenPlanBanner` no topo.

---

## 7. Pontos de entrada relacionados

- **Modelos de IA**: no modo AvaBot, `<p class="m-0 text-[13px] text-ink-2">Saldo e compra de tokens em
  <Link class="font-medium text-ava-700 underline-offset-[3px] hover:underline">Tokens de IA</Link></p>`
  no lugar do `QuotaCard` e do `TokenPacksCard`.
- **Dashboard** (`TokenBalanceCard`): número `availableTokens`, linha "Próxima expiração: {tokens} em
  {dd/MM/yyyy HH:mm}" quando houver, e o link "Ver tokens" → `/admin/tokens`.

---

## 8. Checklist de acessibilidade

- [ ] Contraste ≥ 4,5:1 em todos os textos (selos do kit, `ink-3` sobre branco = 5,9:1, balão 17:1,
      banner 8,6:1).
- [ ] Situação dos lotes e "Expira em breve" sempre com texto; cor só reforça.
- [ ] `InfoTooltip` alcançável por Tab, descrito por `aria-describedby`, fecha com Esc, hoverable e
      persistente (WCAG 1.4.13), área de toque de 44×44.
- [ ] Nenhuma animação além do `fade` do balão, desligado com `prefers-reduced-motion`.
- [ ] Tabela com `caption`, `th scope="col"`; no celular, rótulos visíveis em cada valor.
- [ ] Botões "Pagar agora" e "Comprar" com no mínimo 44px de altura em toque.
