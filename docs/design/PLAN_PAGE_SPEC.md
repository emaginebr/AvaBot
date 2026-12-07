# Página Plano: especificação de implementação (feature 028)

- **Para**: `frontend-react-developer`
- **De**: `ux-designer`
- **Mockup**: [`PLAN_PAGE_PROPOSTA.html`](PLAN_PAGE_PROPOSTA.html). Abra no navegador e use a barra escura
  para trocar o estado (dono, membro, plano retirado, cadastro), a tela (desktop ou celular 390 px)
  e os modais. Parâmetros de URL: `?state=member|retired|create`, `&cycle=annual`, `&view=mobile`,
  `&demo=basic|free|max`, `&pick=pro`.
- **Contratos que continuam valendo**: `specs/028-agent-plans/contracts/ui.md` (textos e regras) e
  `contracts/api.md` (dados). Esta especificação **não muda a API** e **não cria dependências nem
  tokens de tema**: usa só `ava-*`, `ink*`, `ok/warn/err`, `shadow-*` e as fontes de
  `frontend/src/index.css` (`font-brand`, `font-ui`, `font-ui-mono`).
- **Build**: Vite 8 + React 19 + Tailwind 4, confirmado em `frontend/`.

---

## 1. Diagnóstico da tela atual

| # | Problema | Onde |
|---|----------|------|
| 1 | O resumo "Plano atual" mostra só nome, ciclo e datas. Não diz o que o plano inclui nem o valor, e o selo "Ativo" não acrescenta informação. | `PlanPage` → `Card` "Plano atual" |
| 2 | O aviso "Nesta fase não há cobrança" aparece no subtítulo, perto de "renovação", e parece uma ressalva de erro. | `CardHeader subtitle` |
| 3 | Os 6 planos ficam numa grade de 3 colunas e 2 linhas. Para comparar, é preciso subir e descer. As linhas (preço, tokens, recursos) não se alinham entre os cartões, porque o preço anual tem uma linha a mais. | `PlanCards` `xl:grid-cols-3` |
| 4 | O cartão inteiro é o botão (`aria-pressed`). Um clique abre a troca na hora, não existe uma ação visível e `aria-pressed` comunica um "liga/desliga", não "trocar para". | `PlanCards` `<button>` |
| 5 | Para o membro, os cartões ficam `disabled:opacity-70`. O contraste cai abaixo de 4,5:1 e a tela parece quebrada. | `PlanCards disabled` |
| 6 | No anual, "R$ 392/mês" e "cobrado R$ 4.704/ano" não mostram o preço de origem nem a economia. O rótulo "Anual (20% de desconto)" é longo e quebra o controle no celular. | `formatPlanPrice`, `SegmentedControl` |
| 7 | Para mudar só o ciclo do plano atual, é preciso clicar no próprio cartão "Atual" com outro ciclo marcado, um caminho que ninguém descobre. | `handleSelect` |
| 8 | O plano recomendado não tem destaque. Com o plano retirado, o atual some da grade sem explicação. | `PlanCards` |
| 9 | A confirmação é um parágrafo corrido: os recursos perdidos ficam no meio do texto, sem a mudança de tokens nem o saldo do mês (`monthlyRemainingAfter`, que a API já devolve). | `useConfirm` em `handleSelect` |
| 10 | O histórico não mostra se a troca subiu ou desceu de plano. | `historyColumns` |

## 2. Direção visual

**"Comparação editorial plana"**: flat, com hierarquia tipográfica forte (Bricolage nos nomes e
preços, Geist no corpo) e um único bloco de cor saturada, o resumo do plano atual no gradiente
`ava-600 → ava-900` que a tela já usa. O resto fica branco com bordas `gray-200`. A cor de destaque
`ava` marca só o "plano atual" e o "recomendado". Verde (`ok`) aparece só em "incluído" e
"economia", e vermelho (`err`) só no que será desligado. A marca não muda.

## 3. Estrutura de componentes

```
pages/admin/PlanPage.tsx                       (orquestra; sem JSX de cartão)
└─ PlanContent
   ├─ CurrentPlanCard          components/admin/plans/CurrentPlanCard.tsx     NOVO
   ├─ Card "Trocar plano" / "Planos disponíveis"
   │  ├─ CycleToggle           components/admin/plans/CycleToggle.tsx         NOVO (embrulha SegmentedControl)
   │  └─ PlanPicker            components/admin/plans/PlanPicker.tsx          NOVO (substitui PlanCards)
   │     └─ PlanCard           components/admin/plans/PlanCard.tsx            NOVO (apresentação)
   ├─ Card "Histórico"         (DataTable existente; colunas ajustadas)
   └─ confirmDialog            (useConfirm existente) + PlanChangeSummary    NOVO (conteúdo do message)
```

`PlanCards.tsx` sai. O cadastro do agente passa a usar `PlanPicker` (seção 10).

### 3.1 Mapeamento para o kit admin

| Parte | Kit | Observação |
|-------|-----|------------|
| Cabeçalho | `PageHeader` | sem mudança (`agentName`, `title`, `description`) |
| Resumo do plano atual | `Card` com `className="grid overflow-hidden p-0 md:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)]"` | sem `CardHeader`: o título é o nome do plano |
| Selo de plano retirado | `StatusBadge tone="warn" label="Plano retirado"` | o selo "Ativo" deixa de existir |
| Aviso de plano retirado | `Alert tone="warn"` | texto do contrato |
| Aviso de membro | `Alert tone="info" icon="lock"` | |
| Ciclo | `SegmentedControl` (dentro de `CycleToggle`) | o rótulo do anual leva um selo "−20%" |
| Cartões de plano | `PlanCard` (novo, `<li>`) | não usa `RadioCardGroup`, que tem só 2 colunas e um layout fixo, mas segue o mesmo padrão `has-checked` no modo seleção |
| Ação do cartão | `Button size="sm"`, `variant="primary"` (recomendado ou troca de ciclo) e `"secondary"` (os demais), prop `loading` | |
| Confirmação | `useConfirm` + `ConfirmDialog` (já é `alertdialog`, com foco em Cancelar) | o `message` recebe `<PlanChangeSummary>` |
| Histórico | `Card` + `CardHeader` + `DataTable` + `EmptyState` | |
| Carregamento e erro | `LoadingState`, `ErrorState`, `NoAgentState` | sem mudança |
| Toast | `sonner` | sem mudança |

## 4. Especificação por bloco

### 4.1 `CurrentPlanCard`

Props: `plan: AgentPlanInfo`, `planInfo: PlanInfo | null` (do catálogo; `null` quando o plano foi
retirado), `catalog: PlanInfo[] | undefined`.

> **Atenção, plano retirado**: `GET /plans` só traz planos ativos. Quando `planActive=false`, o
> catálogo não tem preço, tokens nem recursos do plano atual. Nesse caso, use
> `selectedAgent.features` (já vem em `AgentInfo`) para "Inclui/Não inclui" e omita o preço e os
> tokens, ou mostre "—". Não invente valores. Se o backend puder incluir `monthlyTokens` e
> `monthlyPrice` em `AgentPlanInfo`, fica melhor, mas isso é opcional e é assunto do `dotnet-developer`.

**Coluna esquerda** (o bloco de cor):

- Wrapper: `relative overflow-hidden bg-[linear-gradient(135deg,var(--color-ava-600),var(--color-ava-900))] px-[22px] pt-[22px] pb-5 text-white`.
  Um círculo decorativo `aria-hidden` (`absolute -right-20 -bottom-28 h-64 w-64 rounded-full bg-white/[0.07]`).
- Kicker: `<p>` "Plano atual" com `text-[11px] font-semibold tracking-[0.08em] uppercase text-white/70`.
- Linha do nome: `flex flex-wrap items-center gap-2.5 mt-1`
  - `<h2 id="plano-atual-titulo" tabIndex={-1}>` com o nome: `font-brand text-[30px] leading-[1.1] font-semibold tracking-[-0.02em] focus:outline-none`.
  - Selo do ciclo: `rounded-full bg-white/15 px-2.5 py-[3px] text-xs font-medium` com "Mensal" ou "Anual".
  - Plano retirado: `<StatusBadge tone="warn" label="Plano retirado" />`.
- Preço de referência: `mt-3.5 flex flex-wrap items-baseline gap-1.5`, o valor em
  `font-brand text-[22px] font-semibold tabular-nums` ("R$ 990/mês", ou "R$ 792/mês" no anual) e
  "valor de referência" em `text-[13px] text-white/80`. Gratuito: "Grátis".
- Métricas: `<dl class="mt-[18px] grid grid-cols-2 gap-2.5 sm:grid-cols-3">`, cada item em
  `rounded-xl border border-white/15 bg-white/10 px-3 py-[9px]`. `dt` em `text-[11.5px] text-white/70`
  e `dd` em `mt-0.5 text-sm font-semibold`, com as datas em `font-ui-mono tabular-nums`.
  - "Desde" → `formatDate(startedAt)`
  - "Renova em" → `formatDate(renewsAt)`
  - "Tokens do mês" → `formatTokenAmount(monthlyTokens)` ou "Nenhum"

**Coluna direita**: `flex flex-col gap-3.5 px-[22px] py-5`

- `<h3>` "Inclui" (`text-xs font-semibold tracking-[0.06em] uppercase text-ink-3`) e
  `<ul class="mt-2 flex flex-wrap gap-1.5">` com os chips
  `inline-flex items-center gap-1.5 rounded-full border border-[#b6e3cf] bg-ok-bg px-2.5 py-1 text-[12.5px] text-[#075a3f]`,
  ícone `check` 13 px.
- `<h3>` "Não inclui" (só se houver algum) e os chips
  `rounded-full border border-dashed border-gray-200 bg-white text-ink-3`, ícone `lock`, rótulo e
  `<small class="text-[11.5px]">· a partir do {minimumPlanFor(...).name}</small>`.
- Plano retirado: `<Alert tone="warn">` com o texto da seção 6.
- Aviso de cobrança (ao pé, `mt-auto`): `flex items-start gap-2.5 rounded-xl border border-gray-100 bg-gray-50 px-3 py-[11px] text-[12.5px] text-ink-2`,
  ícone `info` em `text-ava-700`, com o início em negrito (texto na seção 6). É um aviso neutro,
  **nunca** `Alert warn`, para não parecer erro.

Abaixo de `md`, as colunas empilham (`grid-cols-1`).

### 4.2 `CycleToggle`

Embrulha `SegmentedControl<BillingCycle>`, passado como `actions` do `CardHeader` (fica à direita
no desktop e embaixo do título no celular, pelo `flex-wrap` do `CardHeader`).

- Opção mensal: "Mensal".
- Opção anual: `Anual` + selo `−{discount}%` + `<span className="sr-only"> de desconto</span>`.
  O selo usa `rounded-full px-[7px] py-px text-[11px] font-semibold`, com `bg-ok-bg text-ok` quando
  o anual não está ativo e `bg-white/20 text-white` quando está (decida pelo `cycle` no
  `CycleToggle`). Quando `discount === 0`, só "Anual".
- Logo abaixo do cabeçalho, uma região `sr-only aria-live="polite"` anuncia
  "Mostrando preços do ciclo anual." ou "Mostrando preços do ciclo mensal." quando o ciclo muda.

### 4.3 `PlanPicker` e `PlanCard`

```ts
type PlanPickerMode = 'change' | 'select' | 'readonly'

interface PlanPickerProps {
  plans: PlanInfo[]
  cycle: BillingCycle
  mode: PlanPickerMode
  /** change/readonly: plano e ciclo atuais do agente (null se o plano foi retirado). */
  current?: { planKey: string; billingCycle: BillingCycle; features: PlanFeatures } | null
  /** select: plano marcado; change: ignorado. */
  selectedKey?: string | null
  /** select: muda a seleção; change: pede a troca (abre o preview e a confirmação). */
  onChoose?: (planKey: string) => void
  /** change: plano com o preview ou a troca em andamento. */
  busyKey?: string | null
  label: string              // "Planos" | "Escolha o plano do agente"
  describedBy?: string       // select: id do erro
  invalid?: boolean          // select
}
```

**Grade** (container query: a largura útil depende da sidebar, não da viewport):

```
<div class="@container">
  <ul class="m-0 grid list-none grid-cols-1 gap-2.5 p-0 @xl:grid-cols-2 @3xl:grid-cols-3 @4xl:grid-cols-6" aria-label={label}>
```

- `@4xl` = 56rem (896 px). Com a sidebar de 224 px, as 6 colunas aparecem a partir de cerca de
  1200 px de viewport. Entre 768 e 896 px de largura útil ficam 3 colunas, de 576 a 768 px ficam 2 e
  abaixo disso, 1.
- No modo `select`, o `<ul>` fica dentro de `<fieldset class="m-0 min-w-0 border-0 p-0">` com
  `<legend class="sr-only">{label}</legend>`. Os rádios nativos dão a navegação por setas.

**Cartão** (`<li>`), com subgrid para alinhar as linhas entre os cartões:

```
row-span-6 grid grid-rows-subgrid gap-y-2.5 relative min-w-0 rounded-[14px] border bg-white p-3.5
transition-[border-color,box-shadow] motion-reduce:transition-none
```

- Sem linha de ação (`readonly` e `select`): `row-span-5`.
- Estado normal: `border-gray-200 hover:border-ava-200 hover:shadow-card-hover`.
- Atual (só no modo `change` e `readonly`, e quando o plano está ativo):
  `border-ava-500 shadow-[inset_0_0_0_1px_var(--color-ava-500)] bg-[linear-gradient(180deg,var(--color-ava-50),#fff_55%)]`.
- Recomendado (e não atual): `border-ava-300`.
- Selecionado (`select`): `has-checked:border-ava-500 has-checked:bg-ava-50 has-checked:shadow-[inset_0_0_0_1px_var(--color-ava-500)]`.
- Erro (`select` + `invalid`): `border-err-line`.
- Foco (`select`): `has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-ava-600`.

As linhas do subgrid, na ordem:

1. **Selos** (`flex min-h-[22px] flex-wrap items-start gap-[5px]`), em
   `inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[11px] leading-normal font-semibold`:
   - "Plano atual": `bg-ava-600 text-white`, ícone `check` 11 px.
   - Ciclo do atual diferente do exibido: "no mensal" ou "no anual", `bg-gray-100 text-ink-2`.
   - "Recomendado": `border border-ava-200 bg-white text-ava-700`, ícone `spark` 11 px.
2. **Nome**: `<h3 id="plano-{key}-nome" class="font-brand text-base leading-tight font-semibold tracking-[-0.01em] text-ink">`.
3. **Preço** (`flex flex-col gap-0.5`, `id="plano-{key}-preco"`):
   - Gratuito: `<strong>Grátis</strong>` e a nota "Sem custo". No anual, um espaçador `aria-hidden`
     no lugar do preço riscado.
   - Mensal: `<strong>R$ 490</strong><span>/mês</span>` e a nota "ou R$ 392/mês no anual".
   - Anual: o preço riscado `<s>R$ 490</s>`, com `<span class="sr-only">Antes </span>` antes dele,
     em `text-xs text-ink-3 decoration-[1.5px] font-ui-mono`; depois `<strong>R$ 392</strong><span>/mês</span>`,
     a nota "R$ 4.704 por ano" e o selo "Economia de R$ 1.176"
     (`self-start mt-[3px] rounded-md bg-ok-bg px-1.5 py-px text-[11.5px] font-medium text-ok`).
   - Valor: `font-brand text-[22px] leading-[1.1] font-semibold tracking-[-0.02em] tabular-nums`;
     "/mês" e as notas em `text-[12.5px]`/`text-xs text-ink-3`.
4. **Tokens**: `self-start rounded-[9px] px-2.5 py-1.5 text-[12.5px] font-medium` com
   `formatPlanTokens(...)`; `bg-ava-50 text-ava-800` (ou `bg-white` no atual/selecionado) e,
   sem tokens, `bg-gray-50 text-ink-3`.
5. **Recursos**: `<ul class="flex flex-col gap-1.5 border-t border-gray-100 pt-2.5 text-[12.5px]" aria-label="Recursos do {nome}">`.
   - Incluído: `text-ink`, ícone `check` 14 px `text-ok`, e `<span class="sr-only">: incluído</span>`.
   - Não incluído: `text-ink-3`, um `—` `aria-hidden` com `w-3.5 text-center`, e `<span class="sr-only">: não incluído</span>`.
   - Ganho em relação ao atual (só no modo `change`): `font-semibold`, e o sr-only vira
     ": incluído, novo em relação ao plano atual".
6. **Ação** (só no modo `change`, `self-end`):
   - Atual, no mesmo ciclo: `<p class="flex min-h-10 items-center justify-center gap-1.5 rounded-xl bg-ava-100 text-[13px] font-medium text-ava-800 pointer-coarse:min-h-11">` com o ícone `check` e "Plano em uso". **Não é botão.**
   - Atual, em outro ciclo: `Button variant="primary" size="sm" className="w-full"` com "Mudar para anual" ou "Mudar para mensal".
   - Outros planos: `Button size="sm" className="w-full"`, `variant="primary"` se for o
     recomendado e `"secondary"` nos demais, com o texto visível "Escolher",
     `aria-label="Escolher o plano {nome}"` e `aria-describedby="plano-{key}-preco"`.
   - `busyKey === key` liga o `loading` do `Button`. Enquanto houver um `busyKey`, os outros botões
     ficam `disabled`.

**Modo `select`**: um `<input type="radio" name="planKey">` em
`absolute top-3.5 right-3.5 h-[18px] w-[18px] accent-ava-600`, com `aria-describedby="plano-{key}-preco"`,
mais um `<label>` que cobre o cartão (`absolute inset-0 rounded-[14px] cursor-pointer`) com
`<span class="sr-only">Plano {nome}</span>`. Assim, clicar em qualquer ponto do cartão marca o plano.

**Modo `readonly`** (membro): os cartões ficam com **opacidade e contraste normais**. Só a linha de
ação some. Nada de `disabled` nem `opacity-70`.

**Rodapé da grade** (`mt-3.5 flex flex-wrap gap-x-4 gap-y-2 text-[12.5px] text-ink-3`):
a legenda "✓ incluído", "— não incluído" e a nota sobre tokens avulsos (seção 6).

### 4.4 Plano recomendado

O backend não tem um campo para isso. Crie uma constante no frontend, em `planFormat.ts`:

```ts
/** Plano com o selo "Recomendado" (decisão de produto; não vem da API). */
export const RECOMMENDED_PLAN_KEY = 'business'
```

Regras: o selo aparece só se o plano estiver no catálogo **e** não for o plano atual. No cadastro,
aparece sempre. Se o produto quiser outro plano, basta trocar a constante.

### 4.5 Confirmação (`PlanChangeSummary` dentro do `useConfirm`)

O fluxo continua igual: clicar → `preview(planKey, cycle)` → `confirm(...)` → `change(...)`.
Só muda o conteúdo do `message`:

```ts
interface PlanChangeSummaryProps {
  lost: PlanFeature[]            // preview.lostFeatures
  gained: PlanFeature[]          // calculado no cliente: no destino e não no atual
  toFree: boolean
  fromTokens: number | null      // tokens do plano atual (null se retirado)
  newMonthlyTokens: number       // preview.newMonthlyTokens
  monthlyRemainingAfter: number  // preview.monthlyRemainingAfter
  referencePrice: string         // "R$ 120/mês" ou "Grátis"
}
```

Layout, dentro do `description` do `Modal` (já é uma `div`, então aceita listas):
`<span class="mt-3 flex flex-col gap-3">` com:

1. **Serão desligados** (só se `lost.length`): `rounded-xl border border-err-line bg-err-bg px-3.5 py-3`,
   `<b class="mb-1.5 block text-[13px] font-semibold text-[#8a1a12]">` e
   `<ul class="flex flex-col gap-[5px] text-[#8a1a12]">`, cada item com o ícone `x` 14 px.
2. **Passa a incluir** (só se `gained.length`): o mesmo layout em `border-[#b6e3cf] bg-ok-bg text-[#075a3f]`, ícone `check`.
3. **Gratuito** (`toFree`): `flex gap-2 text-[12.5px] text-[#8a1a12]`, ícone `alert`, com o texto da seção 6.
4. **Números** (`<dl class="grid grid-cols-[auto_1fr] gap-x-3.5 gap-y-1.5 rounded-xl border border-gray-200 px-3.5 py-2.5">`,
   `dt` em `text-[12.5px] text-ink-3`, `dd` em `text-[13px] font-medium text-ink`):
   - "Tokens do mês": "3 milhões → Sem tokens incluídos". A seta fica `aria-hidden` e o leitor de
     tela recebe `<span class="sr-only"> para </span>`.
   - "Saldo do plano neste mês": `<span class="font-ui-mono tabular-nums">{formatTokenAmount(monthlyRemainingAfter)}</span> depois da troca`.
   - "Valor de referência": `referencePrice`.
5. **Tranquilização** (só se `lost.length`): `flex gap-2 text-[12.5px] text-ink-2`, ícone `shield` `text-ok`.

Opções do `confirm`:

| | Com perdas | Sem perdas |
|---|---|---|
| `title` | "Trocar para o plano {nome}{ciclo}?" | igual |
| `tone` | `'danger'` | `'primary'` |
| `icon` / `iconTone` | `'card'` / padrão (`err`) | `'card'` / `'ava'` |
| `confirmLabel` | "Trocar para {nome}" | "Trocar para {nome}" |

Na troca só de ciclo, `{ciclo}` vira " (anual)" ou " (mensal)" e o `confirmLabel` vira
"Mudar para anual" ou "Mudar para mensal".

A linha "A troca vale na hora. Nesta fase não há cobrança." abre o `message` em todas as variantes,
em `text-ink-2`, antes dos blocos.

Depois do sucesso: `toast.success('Plano alterado para {nome}.')`, `setCycle(null)`, `loadAgents()`,
e o foco vai para `#plano-atual-titulo` (`h2` com `tabIndex={-1}`), para que quem usa leitor de tela
ouça o plano novo.

### 4.6 Histórico

As colunas do contrato continuam (Data, De, Para, Ciclo, Por). Os ajustes:

- **De**: sem plano de origem, mostre `<StatusBadge tone="idle" label={REASON_LABELS[reason]} />`
  ("Criação" ou "Migração") no lugar do texto cinza.
- **Para**: o nome em negrito e, antes dele, o ícone de direção, que se compara pela ordem no catálogo:
  `up` em `text-ok` (subiu) ou `down` em `text-warn` (desceu), mais
  `<span class="sr-only"> (subiu)</span>` ou `(desceu)`. Sem ícone quando a origem é nula ou um
  plano retirado. Os ícones `up`, `down`, `spark`, `shield`, `lock`, `card` e `check` já existem no `AdminIcon`.
- No celular, o `DataTable` já vira cartões. Não precisa mudar nada.

## 5. Funções a acrescentar em `planFormat.ts`

```ts
/** Economia do anual em reais (0 no Gratuito). */
export const annualSavings = (plan: PlanInfo) => Math.max(0, plan.monthlyPrice * 12 - plan.annualTotalPrice)

/** Recursos que o destino inclui e o atual não. */
export const gainedFeatures = (from: PlanFeatures, to: PlanFeatures): PlanFeature[] =>
  PLAN_FEATURES.filter((f) => to[f] && !from[f])

/** 'up' | 'down' | null, pela ordem do catálogo. */
export const planDirection = (plans: PlanInfo[], fromKey: string | null, toKey: string) => { … }
```

`formatPlanPrice` passa a devolver
`{ main, unit, strike, note, savings }` (ou crie um `formatPlanPriceParts` e mantenha o antigo
enquanto houver uso), porque o cartão precisa das partes separadas para a tipografia.

## 6. Textos exatos (pt-BR)

| Chave | Texto |
|-------|-------|
| Kicker do resumo | Plano atual |
| Selo de ciclo | Mensal · Anual |
| Selo de plano retirado | Plano retirado |
| Rótulo do preço | valor de referência |
| Métricas | Desde · Renova em · Tokens do mês |
| Tokens zero (métrica) | Nenhum |
| Títulos dos recursos | Inclui · Não inclui |
| Chip "não inclui" | {Recurso} · a partir do {Plano} |
| Aviso de cobrança | **Nesta fase não há cobrança.** As trocas valem na hora, e a renovação é só uma data de referência. |
| Alert de plano retirado (resumo) | Este plano foi retirado do catálogo. O agente continua com as regras dele, mas ao trocar não será possível voltar para ele. |
| Alert de plano retirado (grade) | O plano **{nome}** não está mais no catálogo, por isso não aparece abaixo. |
| Título do cartão (dono) | Trocar plano |
| Subtítulo (dono) | Compare e escolha. A troca vale na hora; recursos que saem do plano são desligados e as configurações ficam guardadas. |
| Título do cartão (membro) | Planos disponíveis |
| Subtítulo (membro) | Compare o que cada plano inclui. |
| Alert de membro | Só o dono do agente pode trocar o plano. Peça ao dono se este agente precisar de outro plano. |
| Ciclo | Mensal · Anual −20% (sr: "de desconto") |
| Região viva do ciclo | Mostrando preços do ciclo anual. · Mostrando preços do ciclo mensal. |
| Selos do cartão | Plano atual · no mensal · no anual · Recomendado |
| Preço do Gratuito | Grátis · Sem custo |
| Nota do mensal | ou R$ 392/mês no anual |
| Notas do anual | R$ 4.704 por ano · Economia de R$ 1.176 |
| Tokens | 1 milhão de tokens/mês · Sem tokens incluídos (já existentes) |
| Ações | Escolher · Mudar para anual · Mudar para mensal · Plano em uso |
| aria-label da ação | Escolher o plano {nome} |
| Legenda | incluído · não incluído · Tokens avulsos ficam em Modelos de IA e não mudam com a troca de plano. |
| Título da confirmação | Trocar para o plano {nome}? · Trocar para o plano {nome} (anual)? |
| Abertura da confirmação | A troca vale na hora. Nesta fase não há cobrança. |
| Blocos da confirmação | Serão desligados · Passa a incluir |
| Gratuito | O agente passará a se chamar Ava, com a imagem padrão. |
| Números | Tokens do mês · Saldo do plano neste mês · {n} depois da troca · Valor de referência |
| Tranquilização | As configurações ficam guardadas e voltam se você mudar de plano de novo. Tokens avulsos não mudam. |
| Botões | Cancelar · Trocar para {nome} · Mudar para anual · Mudar para mensal |
| Toast | Plano alterado para {nome}. |
| Histórico | Histórico · Escolhas e trocas de plano do agente. · Data · De · Para · Ciclo · Por · Criação · Migração · Sistema · Nenhuma troca registrada |
| Cadastro: subtítulo do cartão | Escolha o que o agente pode usar. Dá para trocar depois na página Plano. |
| Cadastro: aviso | Nesta fase não há cobrança: o plano vale assim que você salvar. (contrato) |
| Cadastro: erro | Escolha um plano. (contrato) |

## 7. Estados

| Estado | Comportamento |
|--------|---------------|
| Sem agente | `NoAgentState purpose="ver e trocar o plano"` (como hoje). |
| Carregando o plano | `LoadingState rows={3} rowClassName="h-24"` (como hoje). |
| Erro no plano | `ErrorState` com "Tentar de novo" (como hoje). |
| Catálogo carregando ou com erro | O resumo aparece com os dados de `AgentPlanInfo` e `agent.features`, e só o cartão da grade mostra `LoadingState`/`ErrorState`. |
| Dono, plano ativo | Resumo, grade no modo `change` e histórico. |
| Dono, ciclo exibido diferente do atual | O cartão atual ganha o selo "no mensal"/"no anual" e o botão "Mudar para {ciclo}". O preview e a confirmação seguem o fluxo normal. |
| Membro (`canChange=false`) | Título "Planos disponíveis", `Alert info lock` e grade `readonly`, legível e sem ações. O ciclo continua alternável (só para comparar). |
| Plano retirado | Selo `warn` e `Alert` no resumo, `Alert` na grade e nenhum cartão "atual". Todos os planos mostram "Escolher". "Inclui/Não inclui" vêm de `agent.features`. |
| Preview em andamento | O `Button` do cartão fica `loading` e os outros, `disabled`. |
| Preview ou troca com falha | `toast.error(mensagem)` (como hoje). |
| Histórico vazio | `EmptyState icon="clock" title="Nenhuma troca registrada"`. |

## 8. Responsivo

- O resumo empilha abaixo de `md`. As métricas usam `grid-cols-2` até `sm` e `grid-cols-3` a partir dele.
- A grade usa container queries (`@container`, `@xl/@3xl/@4xl`), com 1, 2, 3 ou 6 colunas. O subgrid
  mantém preço, tokens e recursos alinhados em qualquer número de colunas.
- No celular, o `CycleToggle` desce para baixo do título por conta do `flex-wrap` do `CardHeader`. Os
  botões têm 44 px (`pointer-coarse:min-h-11`, já no kit).
- A confirmação vira uma folha inferior abaixo de `md`, com os botões empilhados e "Cancelar" embaixo
  (o `Modal` já faz isso).
- O histórico já vira cartões no `DataTable`.

## 9. Acessibilidade (obrigatório)

1. **Contraste**: nada de `opacity` para indicar "indisponível". Os pares de texto usados (`ink-3` em
   branco, `ok` em `ok-bg`, `ava-800` em `ava-100`, `#8a1a12` em `err-bg`, `white/70` em `ava-600`)
   ficam todos ≥ 4,5:1. O `text-white/70` só vale sobre a ponta `ava-600`/`ava-700` do gradiente
   (kicker e `dt`). Não use alfa abaixo de 70% para texto.
2. **Cor nunca sozinha**: "Plano atual" e "Recomendado" são selos com texto, "incluído" tem ícone e
   texto sr-only, a direção no histórico tem sr-only e a economia é texto.
3. **Semântica**: os cartões ficam em `<ul>`/`<li>` com `<h3>` por plano. O resumo é uma `section`
   com `h2`. No modo `change`, a ação é um `<button>` real; no `select`, um rádio nativo em
   `fieldset`/`legend`. **Remova `aria-pressed` dos cartões.**
4. **Nome acessível das ações**: "Escolher o plano Pro" + `aria-describedby` do preço. "Plano em uso"
   é texto, não um botão desabilitado.
5. **Preço riscado**: `<s>` com "Antes" em sr-only, porque o leitor de tela não anuncia o risco.
6. **Foco**: o anel `outline-2 outline-offset-2 outline-ava-600` do kit e, no `select`,
   `has-focus-visible` no cartão. Depois da troca, o foco vai para `#plano-atual-titulo`. Ao trocar o
   ciclo, o foco fica no botão do segmento.
7. **Região viva** anunciando o ciclo; o toast do sonner já é `status`.
8. **Movimento**: só transições de borda e sombra, com `motion-reduce:transition-none`. O `Modal`
   já respeita `motion-safe`.
9. **Alvos de toque** ≥ 44 px em `pointer: coarse` (kit).

## 10. Cadastro do agente (`AgentForm.tsx`): reaproveitar?

**Sim.** Troque `PlanCards` por `PlanPicker mode="select"`:

- Usa o mesmo `CycleToggle` como `actions` do `CardHeader` do cartão "Plano".
- `selectedKey={formData.planKey}`, `onChoose={handleSelectPlan}`, `label="Escolha o plano do agente"`,
  `describedBy`/`invalid` para o erro "Escolha um plano.".
- Nenhum plano pré-selecionado (contrato). O selo "Recomendado" aparece no Business.
- O rádio nativo dá a navegação por setas e o comportamento de formulário, e o cartão ganha
  `has-checked`, o mesmo padrão do `RadioCardGroup`.
- O resto do contrato continua: Gratuito desabilita o Nome ("Ava") e esconde o upload, e o aviso de
  cobrança fica abaixo da grade.

Assim, preço, tokens e recursos aparecem iguais nas duas telas, e o `PlanCards.tsx` pode ser apagado.

## 11. Fora do escopo

- Nenhuma mudança em `PlanLock`, `TokenPacksCard` ou `QuotaCard`.
- Nenhuma dependência, cor ou fonte nova no `@theme`.
- Mudanças de API são opcionais (preço e tokens do plano retirado em `AgentPlanInfo`) e cabem ao
  `dotnet-developer`, se o produto quiser.

## 12. Checklist de aceite

- [ ] No desktop (≥ 1200 px de viewport), os 6 planos ficam numa linha, com preço, tokens e recursos alinhados.
- [ ] No anual: preço riscado, valor por mês, total do ano e economia em todos os planos pagos.
- [ ] O plano atual tem o selo "Plano atual" e "Plano em uso". No outro ciclo, aparece "Mudar para {ciclo}".
- [ ] "Recomendado" só fora do plano atual.
- [ ] O membro vê os cartões sem perda de contraste e sem botões, com o `Alert` de permissão.
- [ ] Com o plano retirado, aparecem o selo e os dois `Alert`, e nenhum cartão fica marcado como atual.
- [ ] A confirmação de downgrade lista os recursos desligados, a mudança de tokens, o saldo e a tranquilização; no Gratuito, também o aviso do nome Ava.
- [ ] Depois da troca: toast, recarga do agente e foco no título do resumo.
- [ ] O histórico mostra a direção com ícone e sr-only.
- [ ] O cadastro do agente usa `PlanPicker mode="select"` com rádios nativos.
- [ ] `npm test` e `npm run lint` passam.
