import type { BillingCycle, PlanInfo } from '../../../types/plan'
import { PLAN_FEATURE_LABELS, PLAN_FEATURES } from '../../../types/plan'
import AdminIcon from '../AdminIcon'
import SegmentedControl from '../ui/SegmentedControl'
import { cx } from '../ui/cx'
import { formatPlanPrice, formatPlanTokens } from './planFormat'

interface PlanCardsProps {
  plans: PlanInfo[]
  cycle: BillingCycle
  onCycleChange: (cycle: BillingCycle) => void
  /** Plano marcado (cadastro: o escolhido; página Plano: o atual no ciclo atual). */
  selectedKey: string | null
  onSelect: (planKey: string) => void
  /** Plano atual do agente: ganha o selo "Atual". */
  currentKey?: string | null
  /** Plano com a ação em andamento (spinner discreto e cartões travados). */
  busyKey?: string | null
  disabled?: boolean
  /** Rótulo do grupo para leitores de tela. */
  label?: string
  /** id do elemento de erro, ligado por aria-describedby. */
  describedBy?: string
  invalid?: boolean
}

/** Cartões de planos com a alternância mensal/anual (feature 028, contracts/ui.md). */
const PlanCards = ({
  plans,
  cycle,
  onCycleChange,
  selectedKey,
  onSelect,
  currentKey = null,
  busyKey = null,
  disabled = false,
  label = 'Planos',
  describedBy,
  invalid = false,
}: PlanCardsProps) => {
  const discount = plans.find((plan) => plan.monthlyPrice > 0)?.annualDiscountPercent ?? 0

  return (
    <div className="flex flex-col gap-3.5">
      <SegmentedControl<BillingCycle>
        label="Ciclo de cobrança"
        value={cycle}
        onChange={onCycleChange}
        className="self-start"
        options={[
          { value: 'monthly', label: 'Mensal' },
          { value: 'annual', label: discount > 0 ? `Anual (${discount}% de desconto)` : 'Anual' },
        ]}
      />

      <div
        role="group"
        aria-label={label}
        aria-describedby={describedBy}
        aria-invalid={invalid || undefined}
        className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-3"
      >
        {plans.map((plan) => {
          const selected = plan.key === selectedKey
          const current = plan.key === currentKey
          const price = formatPlanPrice(plan, cycle)
          return (
            <button
              key={plan.key}
              type="button"
              aria-pressed={selected}
              disabled={disabled || busyKey != null}
              onClick={() => onSelect(plan.key)}
              className={cx(
                'group relative flex min-w-0 cursor-pointer flex-col gap-3 rounded-xl border bg-white p-4 text-left transition-[border-color,box-shadow,background-color] motion-reduce:transition-none',
                'focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600',
                'disabled:cursor-not-allowed disabled:opacity-70',
                selected
                  ? 'border-ava-500 bg-ava-50 shadow-[inset_0_0_0_1px_var(--color-ava-500)]'
                  : invalid
                    ? 'border-err-line hover:border-ava-200'
                    : 'border-gray-200 hover:border-ava-200 hover:shadow-card-hover',
              )}
            >
              <span className="flex items-start justify-between gap-2">
                <span className="min-w-0">
                  <span className="block font-brand text-[16px] leading-tight font-semibold tracking-[-0.01em] text-ink">
                    {plan.name}
                  </span>
                  <span className="mt-1.5 block font-brand text-[19px] leading-tight font-semibold text-ink">
                    {price.main}
                  </span>
                  {price.note && <span className="mt-0.5 block text-[12px] text-ink-3">{price.note}</span>}
                </span>
                <span className="flex flex-none flex-col items-end gap-1.5">
                  {current && (
                    <span className="rounded-full bg-ava-600 px-2 py-[2px] text-[11px] font-semibold text-white">Atual</span>
                  )}
                  <span
                    aria-hidden="true"
                    className={cx(
                      'grid h-5 w-5 place-items-center rounded-full border transition-colors motion-reduce:transition-none',
                      selected ? 'border-ava-600 bg-ava-600 text-white' : 'border-gray-300 bg-white text-transparent',
                    )}
                  >
                    {busyKey === plan.key ? (
                      <span className="h-2 w-2 animate-blink rounded-full bg-current text-white motion-reduce:animate-none" />
                    ) : (
                      <AdminIcon name="check" className="h-3 w-3" />
                    )}
                  </span>
                </span>
              </span>

              <span
                className={cx(
                  'rounded-lg px-2.5 py-1.5 text-[12.5px] font-medium',
                  plan.monthlyTokens > 0 ? 'bg-ava-50 text-ava-800' : 'bg-gray-50 text-ink-3',
                  selected && plan.monthlyTokens > 0 && 'bg-white',
                )}
              >
                {formatPlanTokens(plan.monthlyTokens)}
              </span>

              <ul className="m-0 flex list-none flex-col gap-1.5 p-0 text-[12.5px]">
                {PLAN_FEATURES.map((feature) => {
                  const included = plan[feature]
                  return (
                    <li key={feature} className={cx('flex items-center gap-2', included ? 'text-ink' : 'text-ink-3')}>
                      {included ? (
                        <AdminIcon name="check" className="h-3.5 w-3.5 text-ok" />
                      ) : (
                        <span aria-hidden="true" className="w-3.5 text-center leading-none">—</span>
                      )}
                      <span>
                        {PLAN_FEATURE_LABELS[feature]}
                        <span className="sr-only">{included ? ': incluído' : ': não incluído'}</span>
                      </span>
                    </li>
                  )
                })}
              </ul>
            </button>
          )
        })}
      </div>
    </div>
  )
}

export default PlanCards
