import type { BillingCycle, PlanActionInfo, PlanFeatures, PlanInfo, PlanPickerMode } from '../../../types/plan'
import AdminIcon from '../AdminIcon'
import PlanCard from './PlanCard'
import { RECOMMENDED_PLAN_KEY, gainedFeatures } from './planFormat'

interface PlanPickerCurrent {
  planKey: string
  billingCycle: BillingCycle
  features: PlanFeatures
}

interface PlanPickerProps {
  plans: PlanInfo[]
  cycle: BillingCycle
  mode: PlanPickerMode
  /** change/readonly: plano e ciclo atuais do agente (null se o plano foi retirado). */
  current?: PlanPickerCurrent | null
  /** select: plano marcado; change: ignorado. */
  selectedKey?: string | null
  /** select: muda a seleção; change: pede a troca (abre o preview e a confirmação). */
  onChoose?: (planKey: string) => void
  /** change: plano com o preview ou a troca em andamento. */
  busyKey?: string | null
  /** "Planos" | "Escolha o plano do agente". */
  label: string
  /** select: id do erro. */
  describedBy?: string
  /** select: nenhum plano escolhido ao salvar. */
  invalid?: boolean
  /** change: rótulo e trava do botão de cada plano (feature 032); sem isso, "Escolher". */
  actionFor?: (plan: PlanInfo) => PlanActionInfo | null
  /** change: plano com a confirmação inline aberta (design/plan-wizard §8.1). */
  review?: { planKey: string; tone: 'primary' | 'danger'; controlsId: string } | null
}

/**
 * Comparação dos planos (feature 028, docs/design/PLAN_PAGE_SPEC.md §4.3): troca na página Plano,
 * escolha com rádios nativos no cadastro do agente ou só leitura para membros.
 * A grade usa container query: a largura útil depende da sidebar, não da viewport.
 */
const PlanPicker = ({
  plans,
  cycle,
  mode,
  current = null,
  selectedKey = null,
  onChoose,
  busyKey = null,
  label,
  describedBy,
  invalid = false,
  actionFor,
  review = null,
}: PlanPickerProps) => {
  const list = (
    <div className="@container">
      <ul
        aria-label={mode === 'select' ? undefined : label}
        className="m-0 grid list-none grid-cols-1 gap-2.5 p-0 @xl:grid-cols-2 @3xl:grid-cols-3 @4xl:grid-cols-6"
      >
        {plans.map((plan) => {
          const isCurrent = mode !== 'select' && current != null && plan.key === current.planKey
          const isRecommended = plan.key === RECOMMENDED_PLAN_KEY && !isCurrent
          return (
            <PlanCard
              key={plan.key}
              plan={plan}
              cycle={cycle}
              mode={mode}
              isCurrent={isCurrent}
              currentCycle={isCurrent && current ? current.billingCycle : null}
              isRecommended={isRecommended}
              gained={mode === 'change' && current && !isCurrent ? gainedFeatures(current.features, plan) : []}
              selected={mode === 'select' && plan.key === selectedKey}
              invalid={mode === 'select' && invalid}
              describedBy={mode === 'select' ? describedBy : undefined}
              busy={busyKey === plan.key}
              locked={busyKey != null && busyKey !== plan.key}
              action={mode === 'change' ? (actionFor?.(plan) ?? null) : null}
              onChoose={onChoose}
              review={mode === 'change' && review?.planKey === plan.key ? { tone: review.tone, controlsId: review.controlsId } : null}
            />
          )
        })}
      </ul>
    </div>
  )

  if (mode === 'select') {
    return (
      <fieldset className="m-0 min-w-0 border-0 p-0">
        <legend className="sr-only">{label}</legend>
        {list}
      </fieldset>
    )
  }

  return (
    <div>
      {list}
      <div className="mt-3.5 flex flex-wrap gap-x-4 gap-y-2 text-[12.5px] text-ink-3">
        <span className="inline-flex items-center gap-1.5">
          <AdminIcon name="check" className="h-3.5 w-3.5 text-ok" />
          incluído
        </span>
        <span className="inline-flex items-center gap-1.5">
          <span aria-hidden="true" className="w-3.5 text-center">
            —
          </span>
          não incluído
        </span>
        <span className="inline-flex items-center gap-1.5">
          <AdminIcon name="info" className="h-3.5 w-3.5" />
          Tokens comprados ficam em Tokens de IA e não mudam com a troca de plano. Upgrade vale na confirmação do
          pagamento; downgrade, na renovação.
        </span>
      </div>
    </div>
  )
}

export default PlanPicker
