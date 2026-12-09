/*
 * Mockup do PlanCards (feature 036). Só para os protótipos HTML: monta os cartões com as MESMAS
 * classes Tailwind que o componente React deve usar (ver pricing/spec.md). Não é código de produção.
 *
 * Catálogo copiado de backend/AvaBot.API/appsettings.json (Plans.Items) em 2026-12-09.
 * Na aplicação os dados vêm de GET /plans; nada aqui é fonte de preço.
 */
(() => {
  const PLANS = [
    { key: 'free', name: 'Gratuito', monthlyPrice: 0, discount: 0, tokens: 0, f: [0, 0, 0, 0, 0], consulting: false },
    { key: 'basic', name: 'Basic', monthlyPrice: 120, discount: 20, tokens: 0, f: [1, 0, 0, 0, 0], consulting: false },
    { key: 'pro', name: 'Pro', monthlyPrice: 199, discount: 20, tokens: 1_000_000, f: [1, 1, 0, 0, 0], consulting: false },
    { key: 'business', name: 'Business', monthlyPrice: 399, discount: 20, tokens: 3_000_000, f: [1, 1, 1, 0, 1], consulting: false },
    { key: 'business_bi', name: 'Business + BI', monthlyPrice: 990, discount: 20, tokens: 5_000_000, f: [1, 1, 1, 1, 1], consulting: false },
    { key: 'max', name: 'Max', monthlyPrice: 2500, discount: 20, tokens: 10_000_000, f: [1, 1, 1, 1, 1], consulting: true },
  ]
  // PLAN_FEATURES / PLAN_FEATURE_LABELS (frontend/src/types/plan.ts), na mesma ordem.
  const FEATURES = ['Nome e imagem', 'Telegram', 'WhatsApp', 'Power BI', 'MCP']
  const RECOMMENDED = 'business' // RECOMMENDED_PLAN_KEY (planFormat.ts)
  const CONSULTING_TIP =
    'Um consultor da AvaBot acompanha a sua conta e adapta o agente às necessidades do seu negócio: configuração, base de conhecimento, integrações e ajustes ao longo do uso.'

  const money = new Intl.NumberFormat('pt-BR', { minimumFractionDigits: 0, maximumFractionDigits: 2 })
  const dec = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 1 })
  // Centavos sempre com 2 casas ("R$ 159,20", não "R$ 159,2"); inteiros sem casas. Ver pricing/spec.md §6.
  const brl = (v) => `R$ ${Number.isInteger(v) ? money.format(v) : money.format(v).replace(/,(\d)$/, ',$10')}`
  const tokensLabel = (t) => {
    if (t <= 0) return 'Sem tokens incluídos'
    if (t >= 1_000_000) {
      const m = t / 1_000_000
      return `${dec.format(m)} ${m < 2 ? 'milhão' : 'milhões'} de tokens a cada 30 dias`
    }
    return `${dec.format(t / 1000)} mil tokens a cada 30 dias`
  }
  // formatPlanPrice (planFormat.ts)
  const price = (p, cycle) => {
    if (p.monthlyPrice <= 0) return { main: 'Grátis', unit: null, strike: null, note: 'Sem custo', savings: null }
    const annualMonthly = Math.round(p.monthlyPrice * (1 - p.discount / 100) * 100) / 100
    const annualTotal = Math.round(annualMonthly * 12 * 100) / 100
    if (cycle === 'annual')
      return {
        main: brl(annualMonthly),
        unit: '/mês',
        strike: brl(p.monthlyPrice),
        note: `${brl(annualTotal)} por ano`,
        savings: `Economia de ${brl(p.monthlyPrice * 12 - annualTotal)}`,
      }
    return { main: brl(p.monthlyPrice), unit: '/mês', strike: null, note: `ou ${brl(annualMonthly)}/mês no anual`, savings: null }
  }

  const TAG = 'inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[11px] leading-normal font-semibold whitespace-nowrap'
  const ico = (id, cls) => `<svg class="i ${cls}" aria-hidden="true"><use href="#i-${id}"/></svg>`

  const card = (p, o) => {
    const pr = price(p, o.cycle)
    const rec = p.key === RECOMMENDED
    const sel = o.mode === 'select' && o.selected === p.key
    const id = `${o.idPrefix}-${p.key}`
    const startLabel = p.monthlyPrice <= 0 ? 'Começar grátis' : `Começar com ${p.name}`
    const border = rec ? 'border-ava-300' : 'border-gray-200'
    return `
<li class="relative grid min-w-0 snap-start grid-rows-subgrid ${o.mode === 'start' ? 'row-span-5' : 'row-span-4'} gap-y-2.5 rounded-[14px] border ${border} bg-white p-3.5 transition-[border-color,box-shadow] hover:border-ava-200 hover:shadow-card-hover motion-reduce:transition-none ${
      rec && o.mode === 'start' ? 'shadow-[0_18px_40px_-24px_rgb(31_69_241/0.55)]' : ''
    } ${
      o.mode === 'select'
        ? 'has-checked:border-ava-500 has-checked:bg-ava-50 has-checked:shadow-[inset_0_0_0_1px_var(--color-ava-500)] has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-ava-600'
        : ''
    }">
  ${
    o.mode === 'select'
      ? `<input type="radio" name="${o.idPrefix}-planKey" id="${id}-radio" value="${p.key}" ${sel ? 'checked' : ''} aria-describedby="${id}-preco" class="absolute top-3.5 right-3.5 m-0 h-[18px] w-[18px] accent-ava-600 focus-visible:outline-none">
  <label for="${id}-radio" class="absolute inset-0 cursor-pointer rounded-[14px]"><span class="sr-only">Plano ${p.name}</span></label>`
      : ''
  }
  ${
    rec || (sel && o.remembered)
      ? `<div class="pointer-events-none absolute -top-[11px] left-3 flex gap-[5px]">
    ${rec ? `<span class="${TAG} border border-ava-200 bg-white text-ava-700">${ico('spark', 'h-[11px] w-[11px]')}Recomendado</span>` : ''}
    ${sel && o.remembered ? `<span class="${TAG} bg-ava-600 text-white">${ico('check', 'h-[11px] w-[11px]')}Escolhido no site</span>` : ''}
  </div>`
      : ''
  }
  <h3 id="${id}-nome" class="m-0 pt-1 ${o.mode === 'select' ? 'pr-7' : ''} font-brand text-base leading-tight font-semibold tracking-[-0.01em] text-ink">${p.name}</h3>
  <div id="${id}-preco" class="flex flex-col gap-0.5">
    ${
      pr.strike
        ? `<span class="text-xs text-ink-3"><span class="sr-only">Antes </span><s class="font-ui-mono decoration-[1.5px]">${pr.strike}</s></span>`
        : o.cycle === 'annual'
          ? '<span aria-hidden="true" class="text-xs">&nbsp;</span>'
          : ''
    }
    <span class="flex flex-wrap items-baseline gap-[3px]"><strong class="font-brand text-[22px] leading-[1.1] font-semibold tracking-[-0.02em] text-ink tabular-nums">${pr.main}</strong>${
      pr.unit ? `<span class="text-[12.5px] text-ink-3">${pr.unit}</span>` : ''
    }</span>
    ${pr.note ? `<span class="text-xs text-ink-3">${pr.note}</span>` : ''}
    ${pr.savings ? `<span class="mt-[3px] self-start rounded-md bg-ok-bg px-1.5 py-px text-[11.5px] font-medium text-ok">${pr.savings}</span>` : ''}
  </div>
  <p class="m-0 self-start rounded-[9px] px-2.5 py-1.5 text-[12.5px] font-medium ${p.tokens > 0 ? (sel ? 'bg-white text-ava-800' : 'bg-ava-50 text-ava-800') : 'bg-gray-50 text-ink-3'}">${tokensLabel(p.tokens)}</p>
  <ul aria-label="Recursos do ${p.name}" class="m-0 flex list-none flex-col gap-1.5 border-t border-gray-100 p-0 pt-2.5 text-[12.5px]">
    ${FEATURES.map((label, i) =>
      p.f[i]
        ? `<li class="flex items-center gap-2 text-ink">${ico('check', 'h-3.5 w-3.5 text-ok')}<span>${label}<span class="sr-only">: incluído</span></span></li>`
        : `<li class="flex items-center gap-2 text-ink-3"><span aria-hidden="true" class="w-3.5 text-center leading-none">—</span><span>${label}<span class="sr-only">: não incluído</span></span></li>`,
    ).join('')}
    ${
      p.consulting
        ? `<li class="flex items-center gap-2 font-medium text-ava-800">${ico('check', 'h-3.5 w-3.5 text-ok')}<span>Personalizado<span class="sr-only">: incluído</span></span>
      <span class="group/tip relative z-10 inline-flex">
        <button type="button" aria-describedby="${id}-tip" class="grid h-6 w-6 place-items-center rounded-full text-ink-3 hover:bg-ava-50 hover:text-ava-700 focus-visible:outline-2 focus-visible:outline-offset-1 focus-visible:outline-ava-600 pointer-coarse:h-8 pointer-coarse:w-8"><span class="sr-only">Sobre: Personalizado</span>${ico('info', 'h-3.5 w-3.5')}</button>
        <span role="tooltip" id="${id}-tip" class="invisible absolute right-0 bottom-[calc(100%+6px)] w-64 rounded-xl bg-ink px-3 py-2.5 text-[12px] leading-snug font-normal text-white opacity-0 shadow-pop transition-opacity group-hover/tip:visible group-hover/tip:opacity-100 group-focus-within/tip:visible group-focus-within/tip:opacity-100">${CONSULTING_TIP}</span>
      </span></li>`
        : ''
    }
  </ul>
  ${
    o.mode === 'start'
      ? `<div class="self-end"><a href="#" data-plan="${p.key}" aria-describedby="${id}-preco" class="inline-flex min-h-10 w-full items-center justify-center rounded-xl px-3 py-2 text-center text-[13px] leading-tight font-semibold transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 pointer-coarse:min-h-11 ${
          rec
            ? 'bg-ava-600 text-white shadow-ava hover:bg-ava-700'
            : 'border border-gray-200 bg-white text-gray-800 hover:border-ava-200 hover:bg-ava-50 hover:text-ava-800'
        }">${startLabel}</a></div>`
      : ''
  }
</li>`
  }

  const skeleton = () => `
<li aria-hidden="true" class="grid min-w-0 grid-rows-subgrid row-span-5 gap-y-3 rounded-[14px] border border-gray-200 bg-white p-3.5">
  <span class="h-5 w-20 rounded-md bg-[linear-gradient(90deg,#f1f3f8_25%,#e6e9f2_50%,#f1f3f8_75%)] bg-[length:200%_100%] animate-shimmer motion-reduce:animate-none"></span>
  <span class="h-12 w-32 rounded-md bg-[linear-gradient(90deg,#f1f3f8_25%,#e6e9f2_50%,#f1f3f8_75%)] bg-[length:200%_100%] animate-shimmer motion-reduce:animate-none"></span>
  <span class="h-8 w-full rounded-[9px] bg-[linear-gradient(90deg,#f1f3f8_25%,#e6e9f2_50%,#f1f3f8_75%)] bg-[length:200%_100%] animate-shimmer motion-reduce:animate-none"></span>
  <span class="h-32 w-full rounded-md bg-[linear-gradient(90deg,#f1f3f8_25%,#e6e9f2_50%,#f1f3f8_75%)] bg-[length:200%_100%] animate-shimmer motion-reduce:animate-none"></span>
  <span class="h-10 w-full rounded-xl bg-[linear-gradient(90deg,#f1f3f8_25%,#e6e9f2_50%,#f1f3f8_75%)] bg-[length:200%_100%] animate-shimmer motion-reduce:animate-none"></span>
</li>`

  /** Lista dos cartões. `layout`: 'carousel' (página principal: carrossel no celular) ou 'grid' (wizard). */
  const listClasses = (layout) =>
    layout === 'carousel'
      ? 'm-0 list-none p-0 grid grid-flow-col auto-cols-[minmax(248px,80%)] grid-rows-[repeat(5,auto)] gap-x-3 overflow-x-auto overscroll-x-contain snap-x snap-mandatory scroll-px-5 -mx-5 px-5 pt-3 pb-2 scrollbar-none md:mx-0 md:grid-flow-row md:auto-cols-auto md:grid-cols-3 md:gap-2.5 md:gap-y-5 md:overflow-visible md:px-0 md:pb-0 lg:grid-cols-6'
      : 'm-0 list-none p-0 pt-3 grid grid-cols-1 gap-x-2.5 gap-y-5 sm:grid-cols-2 md:grid-cols-3 lg:grid-cols-6'

  const render = (root, o) => {
    const opts = { mode: 'start', cycle: 'monthly', layout: 'carousel', state: 'ready', idPrefix: 'pc', ...o }
    root.dataset.cycle = opts.cycle
    if (opts.state === 'error') {
      root.innerHTML = `
<div role="alert" class="flex flex-wrap items-center gap-3 rounded-2xl border border-err-line bg-err-bg px-4 py-3.5 text-[13.5px] text-[#8a1a12]">
  ${ico('alert', 'h-[18px] w-[18px]')}
  <p class="m-0 min-w-0 flex-1">Não foi possível carregar os planos.</p>
  <button type="button" class="inline-flex min-h-10 items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3.5 text-[13px] font-medium text-gray-700 hover:bg-gray-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 pointer-coarse:min-h-11">${ico('refresh', 'h-4 w-4')}Tentar de novo</button>
</div>`
      return
    }
    const items = opts.state === 'loading' ? [0, 1, 2, 3].map(skeleton).join('') : PLANS.map((p) => card(p, opts)).join('')
    root.innerHTML = `<ul ${opts.state === 'loading' ? 'aria-busy="true" aria-label="Carregando os planos"' : `aria-label="Planos"`} class="${listClasses(opts.layout)}">${items}</ul>${
      opts.state === 'loading' ? '<p class="sr-only" role="status">Carregando os planos…</p>' : ''
    }`
  }

  window.AvaPlanCards = { PLANS, render, price, brl }
})()
