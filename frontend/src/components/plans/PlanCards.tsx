import { useEffect, useRef, useState } from 'react'
import type { MouseEvent } from 'react'
import { Link } from 'react-router-dom'
import type { BillingCycle, PlanInfo } from '../../types/plan'
import { PLAN_FEATURE_LABELS, PLAN_FEATURES } from '../../types/plan'
import AdminIcon from '../admin/AdminIcon'
import InfoTooltip from '../admin/ui/InfoTooltip'
import { cx } from '../admin/ui/cx'
import {
  CONSULTING_LABEL,
  CONSULTING_TIP,
  RECOMMENDED_PLAN_KEY,
  formatPlanPrice,
  formatPlanTokens,
} from '../admin/plans/planFormat'
import { usePrefersReducedMotion } from '../../hooks/useMediaPreferences'

export type PlanCardsStatus = 'loading' | 'error' | 'ready'

interface PlanCardsProps {
  /** `GET /plans`: só os ativos, na ordem do catálogo. */
  plans: PlanInfo[] | undefined
  status: PlanCardsStatus
  /** "Tentar de novo". */
  onRetry: () => void
  cycle: BillingCycle
  /** `start` (página principal: "Começar com {Plano}") ou `select` (wizard: rádio). */
  mode: 'start' | 'select'
  /** start: clique em "Começar com {Plano}". Quem usa grava `avabot.signupPlan` e navega. */
  onStart?: (planKey: string) => void
  /** start: `href` do botão (destino do visitante), para o botão do meio e "abrir em nova aba". */
  startHrefOf?: (planKey: string) => string
  /** select */
  selectedKey?: string | null
  onSelect?: (planKey: string) => void
  /** select: plano que veio do `avabot.signupPlan` (selo "Escolhido no site" enquanto selecionado). */
  rememberedKey?: string | null
  /** id do título (aria-labelledby do grupo). */
  labelledBy?: string
  /** Prefixo dos ids (dois `PlanCards` na mesma página não colidem). */
  idPrefix?: string
}

const TAG = 'inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[11px] leading-normal font-semibold whitespace-nowrap'
/** Espaço entre os cartões do carrossel (`gap-x-3`). */
const CAROUSEL_GAP = 12

const listClasses = (mode: 'start' | 'select') =>
  cx(
    'm-0 grid list-none gap-x-3 p-0',
    // Celular: carrossel com snap; só a lista rola de lado (o -mx-5 px-5 encosta o cartão na borda).
    'grid-flow-col auto-cols-[minmax(248px,80%)] overflow-x-auto overscroll-x-contain snap-x snap-mandatory scroll-px-5 -mx-5 px-5 pt-3 pb-2 scrollbar-none',
    mode === 'start' ? 'grid-rows-[repeat(5,auto)]' : 'grid-rows-[repeat(4,auto)]',
    // A partir de md: grade de 3 colunas (2 linhas de cartões) e de 6 no desktop.
    'md:mx-0 md:auto-cols-auto md:grid-flow-row md:grid-cols-3 md:gap-x-2.5 md:gap-y-5 md:overflow-visible md:px-0 md:pb-0 lg:grid-cols-6',
  )

const SkeletonBlock = ({ className }: { className: string }) => (
  <span
    className={cx(
      'block animate-shimmer rounded-md bg-[linear-gradient(90deg,#f1f3f8_25%,#e6e9f2_50%,#f1f3f8_75%)] bg-[length:200%_100%] motion-reduce:animate-none',
      className,
    )}
  />
)

interface CardProps {
  plan: PlanInfo
  cycle: BillingCycle
  mode: 'start' | 'select'
  idPrefix: string
  selected: boolean
  remembered: boolean
  onStart?: (planKey: string) => void
  startHref?: string
  onSelect?: (planKey: string) => void
}

/** Cartão de um plano: o mesmo visual do `PlanCard` do painel, com o selo sobre a borda (design/pricing §3). */
const PlanCardsItem = ({ plan, cycle, mode, idPrefix, selected, remembered, onStart, startHref, onSelect }: CardProps) => {
  const price = formatPlanPrice(plan, cycle)
  const id = `${idPrefix}-${plan.key}`
  const priceId = `${id}-preco`
  const recommended = plan.key === RECOMMENDED_PLAN_KEY
  const startLabel = plan.monthlyPrice <= 0 ? 'Começar grátis' : `Começar com ${plan.name}`

  const handleStart = (event: MouseEvent<HTMLAnchorElement>) => {
    // Botão do meio, Ctrl/⌘ + clique: o navegador abre o href (destino do visitante) numa aba nova.
    if (event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return
    event.preventDefault()
    onStart?.(plan.key)
  }

  return (
    <li
      data-plan={plan.key}
      className={cx(
        'relative grid min-w-0 snap-start grid-rows-subgrid gap-y-2.5 rounded-[14px] border bg-white p-3.5',
        'transition-[border-color,box-shadow] hover:border-ava-200 hover:shadow-card-hover motion-reduce:transition-none',
        mode === 'start' ? 'row-span-5' : 'row-span-4',
        recommended ? 'border-ava-300' : 'border-gray-200',
        recommended && mode === 'start' && 'shadow-[0_18px_40px_-24px_rgb(31_69_241/0.55)]',
        mode === 'select' &&
          cx(
            'has-checked:border-ava-500 has-checked:bg-ava-50 has-checked:shadow-[inset_0_0_0_1px_var(--color-ava-500)]',
            'has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-ava-600',
          ),
      )}
    >
      {mode === 'select' && (
        <>
          <input
            type="radio"
            name={`${idPrefix}-planKey`}
            id={`${id}-radio`}
            value={plan.key}
            checked={selected}
            onChange={() => onSelect?.(plan.key)}
            aria-describedby={priceId}
            className="absolute top-3.5 right-3.5 z-[1] m-0 h-[18px] w-[18px] accent-ava-600 focus-visible:outline-none"
          />
          <label htmlFor={`${id}-radio`} className="absolute inset-0 cursor-pointer rounded-[14px]">
            <span className="sr-only">Plano {plan.name}</span>
          </label>
        </>
      )}

      {/* Selos sobre a borda: não ocupam uma linha do cartão. */}
      {(recommended || (selected && remembered)) && (
        <div className="pointer-events-none absolute -top-[11px] left-3 flex gap-[5px]">
          {recommended && (
            <span className={cx(TAG, 'border border-ava-200 bg-white text-ava-700')}>
              <AdminIcon name="spark" className="h-[11px] w-[11px]" />
              Recomendado
            </span>
          )}
          {selected && remembered && (
            <span className={cx(TAG, 'bg-ava-600 text-white')}>
              <AdminIcon name="check" className="h-[11px] w-[11px]" />
              Escolhido no site
            </span>
          )}
        </div>
      )}

      {/* 1. Nome */}
      <h3
        id={`${id}-nome`}
        className={cx(
          'm-0 pt-1 font-brand text-base leading-tight font-semibold tracking-[-0.01em] text-ink',
          mode === 'select' && 'pr-7',
        )}
      >
        {plan.name}
      </h3>

      {/* 2. Preço */}
      <div id={priceId} className="flex flex-col gap-0.5">
        {price.strike ? (
          <span className="text-xs text-ink-3">
            <span className="sr-only">Antes </span>
            <s className="font-ui-mono decoration-[1.5px]">{price.strike}</s>
          </span>
        ) : (
          cycle === 'annual' && (
            <span aria-hidden="true" className="text-xs">
              &nbsp;
            </span>
          )
        )}
        <span className="flex flex-wrap items-baseline gap-[3px]">
          <strong className="font-brand text-[22px] leading-[1.1] font-semibold tracking-[-0.02em] text-ink tabular-nums">
            {price.main}
          </strong>
          {price.unit && <span className="text-[12.5px] text-ink-3">{price.unit}</span>}
        </span>
        {price.note && <span className="text-xs text-ink-3">{price.note}</span>}
        {price.savings && (
          <span className="mt-[3px] self-start rounded-md bg-ok-bg px-1.5 py-px text-[11.5px] font-medium text-ok">
            {price.savings}
          </span>
        )}
      </div>

      {/* 3. Tokens */}
      <p
        className={cx(
          'm-0 self-start rounded-[9px] px-2.5 py-1.5 text-[12.5px] font-medium',
          plan.monthlyTokens > 0 ? cx('text-ava-800', selected ? 'bg-white' : 'bg-ava-50') : 'bg-gray-50 text-ink-3',
        )}
      >
        {formatPlanTokens(plan.monthlyTokens)}
      </p>

      {/* 4. Recursos */}
      <ul
        aria-label={`Recursos do ${plan.name}`}
        className="m-0 flex list-none flex-col gap-1.5 border-t border-gray-100 p-0 pt-2.5 text-[12.5px]"
      >
        {PLAN_FEATURES.map((feature) => {
          const included = plan[feature]
          return (
            <li key={feature} className={cx('flex items-center gap-2', included ? 'text-ink' : 'text-ink-3')}>
              {included ? (
                <AdminIcon name="check" className="h-3.5 w-3.5 text-ok" />
              ) : (
                <span aria-hidden="true" className="w-3.5 text-center leading-none">
                  —
                </span>
              )}
              <span>
                {PLAN_FEATURE_LABELS[feature]}
                <span className="sr-only">{included ? ': incluído' : ': não incluído'}</span>
              </span>
            </li>
          )
        })}
        {plan.consulting && (
          <li className="relative z-[1] flex items-center gap-2 font-medium text-ava-800">
            <AdminIcon name="check" className="h-3.5 w-3.5 text-ok" />
            <span>
              {CONSULTING_LABEL}
              <span className="sr-only">: incluído</span>
            </span>
            <InfoTooltip label={CONSULTING_LABEL}>{CONSULTING_TIP}</InfoTooltip>
          </li>
        )}
      </ul>

      {/* 5. Ação (só na página principal) */}
      {mode === 'start' && (
        <div className="self-end">
          <Link
            to={startHref ?? '/register'}
            onClick={handleStart}
            aria-describedby={priceId}
            className={cx(
              'inline-flex min-h-10 w-full items-center justify-center rounded-xl px-3 py-2 text-center text-[13px] leading-tight font-semibold transition-colors',
              'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 pointer-coarse:min-h-11 motion-reduce:transition-none',
              recommended
                ? 'bg-ava-600 text-white shadow-ava hover:bg-ava-700'
                : 'border border-gray-200 bg-white text-gray-800 hover:border-ava-200 hover:bg-ava-50 hover:text-ava-800',
            )}
          >
            {startLabel}
          </Link>
        </div>
      )}
    </li>
  )
}

/**
 * Cartões de planos compartilhados entre a página principal e o wizard do primeiro agente
 * (feature 036, design/pricing/spec.md). No celular viram um carrossel com snap e os controles
 * "Plano anterior" / "Próximo plano"; a partir de md, grade de 3 e de 6 colunas.
 */
const PlanCards = ({
  plans,
  status,
  onRetry,
  cycle,
  mode,
  onStart,
  startHrefOf,
  selectedKey = null,
  onSelect,
  rememberedKey = null,
  labelledBy,
  idPrefix = 'planos',
}: PlanCardsProps) => {
  const listRef = useRef<HTMLUListElement>(null)
  const reduceMotion = usePrefersReducedMotion()
  const [position, setPosition] = useState(0)
  const ready = status === 'ready' && plans != null && plans.length > 0
  const total = ready ? plans.length : 0

  // Wizard: o carrossel abre no cartão selecionado (sem animação e sem rolar a página).
  const selectedIndex = ready && mode === 'select' ? plans.findIndex((plan) => plan.key === selectedKey) : -1
  const scrolledRef = useRef(false)
  useEffect(() => {
    if (scrolledRef.current || selectedIndex < 0) return
    const list = listRef.current
    const item = list?.children[selectedIndex] as HTMLElement | undefined
    if (!list || !item) return
    scrolledRef.current = true
    if (list.scrollWidth <= list.clientWidth) return
    list.scrollLeft += item.getBoundingClientRect().left - list.getBoundingClientRect().left - 20
  }, [selectedIndex])

  const cardStep = () => {
    const first = listRef.current?.querySelector('li')
    return first ? first.getBoundingClientRect().width + CAROUSEL_GAP : 0
  }

  const handleScroll = () => {
    const list = listRef.current
    const step = cardStep()
    if (!list || step <= 0) return
    setPosition(Math.min(total - 1, Math.max(0, Math.round(list.scrollLeft / step))))
  }

  const move = (delta: number) => {
    const step = cardStep()
    listRef.current?.scrollBy({ left: delta * step, behavior: reduceMotion ? 'auto' : 'smooth' })
  }

  if (status === 'error' || (status === 'ready' && !ready)) {
    return (
      <div
        role="alert"
        className="flex flex-wrap items-center gap-3 rounded-2xl border border-err-line bg-err-bg px-4 py-3.5 font-ui text-[13.5px] text-[#8a1a12]"
      >
        <AdminIcon name="alert" className="h-[18px] w-[18px]" />
        <p className="m-0 min-w-0 flex-1">Não foi possível carregar os planos.</p>
        <button
          type="button"
          onClick={onRetry}
          className="inline-flex min-h-10 cursor-pointer items-center gap-1.5 rounded-xl border border-gray-200 bg-white px-3.5 text-[13px] font-medium text-gray-700 hover:bg-gray-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 pointer-coarse:min-h-11"
        >
          <AdminIcon name="refresh" className="h-4 w-4" />
          Tentar de novo
        </button>
      </div>
    )
  }

  if (!ready) {
    return (
      <div className="font-ui">
        <ul aria-busy="true" aria-label="Carregando os planos" className={listClasses('start')}>
          {[0, 1, 2, 3].map((i) => (
            <li
              key={i}
              aria-hidden="true"
              className="row-span-5 grid min-w-0 grid-rows-subgrid gap-y-3 rounded-[14px] border border-gray-200 bg-white p-3.5"
            >
              <SkeletonBlock className="h-5 w-20" />
              <SkeletonBlock className="h-12 w-32" />
              <SkeletonBlock className="h-8 w-full rounded-[9px]" />
              <SkeletonBlock className="h-32 w-full" />
              <SkeletonBlock className="h-10 w-full rounded-xl" />
            </li>
          ))}
        </ul>
        <p className="sr-only" role="status">
          Carregando os planos…
        </p>
      </div>
    )
  }

  const list = (
    <ul
      ref={listRef}
      onScroll={handleScroll}
      aria-label={mode === 'start' ? 'Planos' : undefined}
      className={listClasses(mode)}
    >
      {plans.map((plan) => (
        <PlanCardsItem
          key={plan.key}
          plan={plan}
          cycle={cycle}
          mode={mode}
          idPrefix={idPrefix}
          selected={mode === 'select' && plan.key === selectedKey}
          remembered={rememberedKey != null && plan.key === rememberedKey}
          onStart={onStart}
          startHref={startHrefOf?.(plan.key)}
          onSelect={onSelect}
        />
      ))}
    </ul>
  )

  const shown = Math.min(total - 1, position) + 1

  return (
    <div className="font-ui">
      {mode === 'select' ? (
        <div role="radiogroup" aria-labelledby={labelledBy}>
          {list}
        </div>
      ) : (
        list
      )}

      {/* Navegação do carrossel (só no celular). */}
      <div className="mt-3 flex items-center justify-between gap-3 md:hidden">
        <p className="m-0 text-[12.5px] text-ink-3" aria-live="polite">
          Plano {shown} de {total}
          {shown === 1 ? ' · arraste para ver os outros' : ''}
        </p>
        <div className="flex gap-2">
          <button
            type="button"
            onClick={() => move(-1)}
            disabled={shown <= 1}
            aria-label="Plano anterior"
            className="grid h-11 w-11 cursor-pointer place-items-center rounded-full border border-gray-200 bg-white text-ink-2 hover:bg-gray-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 disabled:cursor-default disabled:opacity-40"
          >
            <AdminIcon name="back" className="h-5 w-5" />
          </button>
          <button
            type="button"
            onClick={() => move(1)}
            disabled={shown >= total}
            aria-label="Próximo plano"
            className="grid h-11 w-11 cursor-pointer place-items-center rounded-full border border-gray-200 bg-white text-ink-2 hover:bg-gray-50 focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600 disabled:cursor-default disabled:opacity-40"
          >
            <AdminIcon name="arrow" className="h-5 w-5" />
          </button>
        </div>
      </div>
    </div>
  )
}

export default PlanCards
