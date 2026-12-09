import type { BillingCycle, PlanActionInfo, PlanFeature, PlanInfo, PlanPickerMode } from '../../../types/plan'
import { PLAN_FEATURE_LABELS, PLAN_FEATURES } from '../../../types/plan'
import AdminIcon from '../AdminIcon'
import Button from '../ui/Button'
import InfoTooltip from '../ui/InfoTooltip'
import { cx } from '../ui/cx'
import { CONSULTING_LABEL, CONSULTING_TIP, formatPlanPrice, formatPlanTokens, planActionIdOf as actionIdOf } from './planFormat'

interface PlanCardProps {
  plan: PlanInfo
  /** Ciclo dos preços exibidos. */
  cycle: BillingCycle
  mode: PlanPickerMode
  /** É o plano atual do agente (change/readonly, plano ativo). */
  isCurrent: boolean
  /** Ciclo do plano atual (para o selo "no mensal"/"no anual" e a troca só de ciclo). */
  currentCycle: BillingCycle | null
  isRecommended: boolean
  /** Recursos novos em relação ao plano atual (change). */
  gained: PlanFeature[]
  /** select: plano marcado. */
  selected?: boolean
  /** select: o grupo está com erro. */
  invalid?: boolean
  /** select: id do erro, somado ao aria-describedby do rádio. */
  describedBy?: string
  /** change: preview ou troca deste plano em andamento. */
  busy?: boolean
  /** change: outro plano está em andamento (botão desabilitado). */
  locked?: boolean
  /** change: rótulo e trava do botão (feature 032). */
  action?: PlanActionInfo | null
  onChoose?: (planKey: string) => void
  /** change: a confirmação inline deste plano está aberta (anel e aria-expanded no botão). */
  review?: { tone: 'primary' | 'danger'; controlsId: string } | null
}

const CYCLE_WORDS: Record<BillingCycle, string> = { monthly: 'mensal', annual: 'anual' }

const TAG = 'inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[11px] leading-normal font-semibold whitespace-nowrap'

/**
 * Cartão de um plano (feature 028, docs/design/PLAN_PAGE_SPEC.md §4.3). As linhas usam subgrid,
 * então selos, nome, preço, tokens, recursos e ação ficam alinhados entre os cartões.
 */
const PlanCard = ({
  plan,
  cycle,
  mode,
  isCurrent,
  currentCycle,
  isRecommended,
  gained,
  selected = false,
  invalid = false,
  describedBy,
  busy = false,
  locked = false,
  action = null,
  onChoose,
  review = null,
}: PlanCardProps) => {
  const actionBlocked = Boolean(action?.disabledReason)
  const price = formatPlanPrice(plan, cycle)
  const priceId = `plano-${plan.key}-preco`
  const nameId = `plano-${plan.key}-nome`
  const hasAction = mode === 'change'
  const otherCycle = isCurrent && currentCycle != null && currentCycle !== cycle
  const highlightTokens = isCurrent || selected

  return (
    <li
      className={cx(
        'relative grid min-w-0 grid-rows-subgrid gap-y-2.5 rounded-[14px] border bg-white p-3.5',
        'transition-[border-color,box-shadow] motion-reduce:transition-none',
        hasAction ? 'row-span-6' : 'row-span-5',
        isCurrent
          ? 'border-ava-500 bg-[linear-gradient(180deg,var(--color-ava-50),#fff_55%)] shadow-[inset_0_0_0_1px_var(--color-ava-500)]'
          : cx(
              invalid ? 'border-err-line' : isRecommended ? 'border-ava-300' : 'border-gray-200',
              'hover:border-ava-200 hover:shadow-card-hover',
            ),
        mode === 'select' &&
          cx(
            'has-checked:border-ava-500 has-checked:bg-ava-50 has-checked:shadow-[inset_0_0_0_1px_var(--color-ava-500)]',
            'has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-ava-600',
          ),
        review && cx('ring-2 ring-offset-2', review.tone === 'danger' ? 'ring-err-line' : 'ring-ava-300'),
      )}
    >
      {mode === 'select' && (
        <>
          <input
            type="radio"
            name="planKey"
            id={`plano-${plan.key}-radio`}
            value={plan.key}
            checked={selected}
            onChange={() => onChoose?.(plan.key)}
            aria-describedby={cx(priceId, describedBy)}
            className="absolute top-3.5 right-3.5 m-0 h-[18px] w-[18px] accent-ava-600 focus-visible:outline-none"
          />
          <label htmlFor={`plano-${plan.key}-radio`} className="absolute inset-0 cursor-pointer rounded-[14px]">
            <span className="sr-only">Plano {plan.name}</span>
          </label>
        </>
      )}

      {/* 1. Selos */}
      <div className={cx('flex min-h-[22px] flex-wrap items-start gap-[5px]', mode === 'select' && 'pr-6')}>
        {isCurrent && (
          <span className={cx(TAG, 'bg-ava-600 text-white')}>
            <AdminIcon name="check" className="h-[11px] w-[11px]" />
            Plano atual
          </span>
        )}
        {otherCycle && currentCycle && <span className={cx(TAG, 'bg-gray-100 text-ink-2')}>no {CYCLE_WORDS[currentCycle]}</span>}
        {isRecommended && (
          <span className={cx(TAG, 'border border-ava-200 bg-white text-ava-700')}>
            <AdminIcon name="spark" className="h-[11px] w-[11px]" />
            Recomendado
          </span>
        )}
      </div>

      {/* 2. Nome */}
      <h3 id={nameId} className="m-0 font-brand text-base leading-tight font-semibold tracking-[-0.01em] text-ink">
        {plan.name}
      </h3>

      {/* 3. Preço */}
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

      {/* 4. Tokens */}
      <p
        className={cx(
          'm-0 self-start rounded-[9px] px-2.5 py-1.5 text-[12.5px] font-medium',
          plan.monthlyTokens > 0
            ? cx('text-ava-800', highlightTokens ? 'bg-white' : 'bg-ava-50')
            : 'bg-gray-50 text-ink-3',
        )}
      >
        {formatPlanTokens(plan.monthlyTokens)}
      </p>

      {/* 5. Recursos */}
      <ul
        aria-label={`Recursos do ${plan.name}`}
        className="m-0 flex list-none flex-col gap-1.5 border-t border-gray-100 p-0 pt-2.5 text-[12.5px]"
      >
        {PLAN_FEATURES.map((feature) => {
          const included = plan[feature]
          const isGain = included && gained.includes(feature)
          return (
            <li
              key={feature}
              className={cx('flex items-center gap-2', included ? 'text-ink' : 'text-ink-3', isGain && 'font-semibold')}
            >
              {included ? (
                <AdminIcon name="check" className="h-3.5 w-3.5 text-ok" />
              ) : (
                <span aria-hidden="true" className="w-3.5 text-center leading-none">
                  —
                </span>
              )}
              <span>
                {PLAN_FEATURE_LABELS[feature]}
                <span className="sr-only">
                  {included ? (isGain ? ': incluído, novo em relação ao plano atual' : ': incluído') : ': não incluído'}
                </span>
              </span>
            </li>
          )
        })}
        {/* Feature 033: informativo, só nos planos com consultoria (o Max). */}
        {plan.consulting && (
          <li className="flex items-center gap-2 font-medium text-ava-800">
            <AdminIcon name="check" className="h-3.5 w-3.5 text-ok" />
            <span>
              {CONSULTING_LABEL}
              <span className="sr-only">: incluído</span>
            </span>
            <InfoTooltip label={CONSULTING_LABEL}>{CONSULTING_TIP}</InfoTooltip>
          </li>
        )}
      </ul>

      {/* 6. Ação (só na troca) */}
      {hasAction && (
        <div className="self-end">
          {isCurrent && !otherCycle ? (
            <p className="m-0 flex min-h-10 items-center justify-center gap-1.5 rounded-xl bg-ava-100 text-[13px] font-medium text-ava-800 pointer-coarse:min-h-11">
              <AdminIcon name="check" className="h-4 w-4" />
              Plano em uso
            </p>
          ) : (
            // O span carrega a dica: botões desabilitados não mostram title em todos os navegadores.
            <span title={action?.disabledReason ?? undefined} className="block">
              {isCurrent ? (
                <Button
                  id={actionIdOf(plan.key)}
                  variant="primary"
                  size="sm"
                  className="w-full"
                  loading={busy}
                  disabled={locked || actionBlocked}
                  aria-describedby={priceId}
                  aria-expanded={review ? true : undefined}
                  aria-controls={review?.controlsId}
                  onClick={() => onChoose?.(plan.key)}
                >
                  {action?.label ?? `Mudar para ${CYCLE_WORDS[cycle]}`}
                </Button>
              ) : (
                <Button
                  id={actionIdOf(plan.key)}
                  variant={isRecommended ? 'primary' : 'secondary'}
                  size="sm"
                  className="w-full"
                  loading={busy}
                  disabled={locked || actionBlocked}
                  aria-label={`${action?.label ?? 'Escolher'}: plano ${plan.name}`}
                  aria-describedby={priceId}
                  aria-expanded={review ? true : undefined}
                  aria-controls={review?.controlsId}
                  onClick={() => onChoose?.(plan.key)}
                >
                  {action?.label ?? 'Escolher'}
                </Button>
              )}
            </span>
          )}
        </div>
      )}
    </li>
  )
}

export default PlanCard
