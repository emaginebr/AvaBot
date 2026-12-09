# PlanCards: especificação

Componente compartilhado entre a seção **Preços** da página principal e a etapa **Selecionar plano** do
wizard "Crie seu agente". Mockup: [`index.html`](index.html) (estados) e
[`plan-cards.js`](plan-cards.js) (as classes exatas de cada cartão). Textos e regras:
[`contracts/ui.md`](../../contracts/ui.md).

- **Base**: o `PlanCard` do painel (`frontend/src/components/admin/plans/PlanCard.tsx`) e o
  `planFormat.ts`. O visual do cartão é o mesmo do painel: `rounded-[14px]`, borda `gray-200`, nome em
  `font-brand`, texto em `font-ui`, tokens em `bg-ava-50`, recursos com check `text-ok` ou "—".
- **Fontes**: os cartões usam `font-ui`/`font-brand` também na página principal (que usa DM Sans e
  Instrument Serif). Assim o cartão é idêntico nos dois lugares. O `<div>` que envolve os cartões leva
  `font-ui`.
- **Nada novo** em cor, fonte ou sombra.

## 1. Onde fica

`frontend/src/components/plans/PlanCards.tsx` (fora de `admin/`, porque a página pública também usa).
Ele compõe o `PlanCard` existente, que ganha os modos novos descritos abaixo. O `CycleToggle` ganha a
variante do selo "economize X%".

## 2. Props

```ts
interface PlanCardsProps {
  plans: PlanInfo[] | undefined          // GET /plans, já filtrado por ativos e na ordem do catálogo
  status: 'loading' | 'error' | 'ready'
  onRetry: () => void                    // "Tentar de novo"
  cycle: BillingCycle
  onCycleChange: (cycle: BillingCycle) => void
  mode: 'start' | 'select'
  /** start: clique em "Começar com {Plano}". Quem usa grava avabot.signupPlan e navega. */
  onStart?: (planKey: string) => void
  /** select */
  selectedKey?: string
  onSelect?: (planKey: string) => void
  /** select: a seleção atual veio do avabot.signupPlan (mostra o selo "Escolhido no site"). */
  rememberedKey?: string | null
  /** 'carousel' no celular (padrão nos dois usos). */
  layout?: 'carousel' | 'grid'
  /** id do título da seção (aria-labelledby da lista). */
  labelledBy?: string
}
```

O `PlanCards` não renderiza o título da seção; recebe o `CycleToggle` pronto no topo à direita.
Quem usa (página principal ou wizard) decide o título.

## 3. Cartão

As linhas usam `grid-rows-subgrid`. Assim nome, preço, tokens, recursos e ação ficam alinhados entre os
cartões, como no painel.

| Linha | Conteúdo | Classes principais |
|-------|----------|--------------------|
| Selo (sobre a borda) | "Recomendado" (`RECOMMENDED_PLAN_KEY`); no wizard, "Escolhido no site" | `absolute -top-[11px] left-3`, pílula `TAG` do `PlanCard` |
| 1. Nome | `plan.name` | `font-brand text-base font-semibold text-ink pt-1` |
| 2. Preço | `formatPlanPrice(plan, cycle)`: valor, "/mês", nota, mensal riscado e economia no anual | igual ao `PlanCard` |
| 3. Tokens | `formatPlanTokens(plan.monthlyTokens)` | `rounded-[9px] bg-ava-50 text-ava-800` (sem tokens: `bg-gray-50 text-ink-3`) |
| 4. Recursos | os 5 `PLAN_FEATURES` (check ou "—") e, no Max, "Personalizado" com a dica | `border-t border-gray-100 pt-2.5 text-[12.5px]` |
| 5. Ação (só `start`) | link-botão "Começar com {Plano}" ou "Começar grátis" | recomendado: primário `bg-ava-600`; os outros: secundário com borda |

**Selo sobre a borda.** No painel o selo ocupa uma linha própria. Aqui ele fica sobre a borda superior
do cartão, o que economiza ~32 px por cartão. A lista ganha `pt-3`, para que o selo não seja cortado
pelo `overflow-x-auto` do carrossel. O mesmo ajuste pode ir ao painel depois, mas não é obrigatório.

**Cartão recomendado** (`start`): borda `ava-300`, sombra `shadow-[0_18px_40px_-24px_rgb(31_69_241/0.55)]`
e botão primário. Os outros têm botão secundário.

**"Personalizado" (Max)**: `CONSULTING_LABEL` + `InfoTooltip` com `CONSULTING_TIP`, como no painel. O
botão da dica tem 24 px (32 px com `pointer-coarse`). A dica abre com hover e com foco, e fecha com Esc
(comportamento do `InfoTooltip`).

**Rótulo longo**: "Começar com Business + BI" quebra em 2 linhas no cartão de 174 px. O botão usa
`leading-tight` e `min-h-10`, e a linha da ação é `self-end`, então os botões continuam alinhados.

## 4. Modos

### `start` (página principal)
- O botão é um `<a>` (`Link`) com `aria-describedby` apontando para o preço.
- O clique chama `onStart(plan.key)`. Quem usa:
  1. grava `avabot.signupPlan = { planKey, billingCycle, savedAt }`;
  2. navega conforme a sessão: visitante → `/register?plano={key}&ciclo={cycle}`; logado sem agente →
     `/admin/comecar`; logado com agente → `/admin/plan`.
- O `href` do link já é o destino do visitante, para funcionar com o botão do meio e "abrir em nova aba".

### `select` (wizard)
- O mesmo `mode="select"` do `PlanCard`: rádio `name="planKey"` no canto superior direito e `<label>`
  cobrindo o cartão. A seleção usa `has-checked:border-ava-500 has-checked:bg-ava-50`.
- Grupo: `role="radiogroup"` com `aria-labelledby` no título da etapa. As setas mudam a seleção
  (comportamento nativo do rádio).
- Selo "Escolhido no site" (`bg-ava-600 text-white`) enquanto `selectedKey === rememberedKey`.

## 5. Ciclo (CycleToggle)

- O mesmo `SegmentedControl` do painel: "Mensal | Anual".
- No `PlanCards`, o selo do anual diz **"economize {X}%"**, como no contrato. O painel continua com
  "−20%". O `CycleToggle` ganha a prop `discountLabel?: 'short' | 'long'` (padrão `short`).
- `X` = `annualDiscountOf(plans)`. Com 0, só "Anual".
- Região viva: "Mostrando preços do ciclo anual." / "…mensal." (já existe).

## 6. Preço com centavos

O `formatMoney` atual usa `minimumFractionDigits: 0` e escreve "R$ 159,2" quando o valor tem centavos
(Pro anual: 199 × 0,8 = 159,20). **Recomendação**: duas casas quando houver centavos ("R$ 159,20") e
nenhuma quando o valor for inteiro ("R$ 199"). O mockup já mostra assim. Se o `frontend-react-developer`
mudar o `formatMoney`, o painel acompanha, e o teste do SC-002 compara com o mesmo formatador.

## 7. Estados

| Estado | Visual | A11y |
|--------|--------|------|
| Carregando | 4 cartões-esqueleto (`animate-shimmer`, `motion-reduce:animate-none`), com as mesmas 5 linhas | `aria-busy="true"` na lista; `role="status"` "Carregando os planos…" |
| Erro | Faixa `border-err-line bg-err-bg`: "Não foi possível carregar os planos." + botão "Tentar de novo" | `role="alert"`; o foco fica onde estava |
| Pronto | cartões | lista `aria-label="Planos"`; recursos com texto `sr-only` ": incluído" / ": não incluído" |
| Vazio (catálogo sem ativos) | trata como erro | — |

## 8. Layout responsivo

| Largura | `layout="carousel"` (página principal e wizard) |
|---------|------------------------------------------------|
| < 768 | Carrossel: `grid grid-flow-col auto-cols-[minmax(248px,80%)] grid-rows-[repeat(5,auto)] overflow-x-auto snap-x snap-mandatory scroll-px-5 -mx-5 px-5 pt-3 scrollbar-none`; cada cartão `snap-start` |
| 768–1023 | Grade de 3 colunas (2 linhas de cartões), `gap-y-5` para caber o selo sobre a borda |
| ≥ 1024 | Grade de 6 colunas (`lg:grid-cols-6`), como o `@4xl:grid-cols-6` do `PlanPicker` |

- **Rolagem horizontal só na lista**: o `-mx-5 px-5` deixa o cartão encostar na borda da tela sem criar
  rolagem na página (a seção tem a mesma margem `px-5`).
- **Controles do carrossel** (só no celular, ficam fora do `PlanCards` na página principal e dentro do
  wizard): botões redondos de 44 px "Plano anterior" / "Próximo plano" e o texto vivo "Plano X de 6"
  (`aria-live="polite"`). A posição sai de `Math.round(scrollLeft / (larguraDoCartão + 12))`.
- **Começo do carrossel**: no Gratuito, na página principal. No wizard, o cartão selecionado é rolado
  para a vista ao abrir (`scrollIntoView({ inline: 'start', block: 'nearest' })`, sem animação com
  `prefers-reduced-motion`).
- O `scroll-behavior: smooth` dos botões respeita `prefers-reduced-motion`.

## 9. Testes (para o `frontend-react-developer`)

- **SC-002**: renderizar `PlanCards` com o catálogo do `GET /plans` e comparar o preço de cada plano com o
  `formatPlanPrice` usado no painel, nos 2 ciclos.
- O Max mostra "Personalizado"; os outros não.
- Rótulos: "Começar grátis" só no plano de preço 0.
