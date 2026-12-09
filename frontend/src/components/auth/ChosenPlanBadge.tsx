import { Link } from 'react-router-dom'
import { CYCLE_LABELS } from '../admin/plans/planFormat'
import type { BillingCycle } from '../../types/plan'
import { SparkIcon } from './AuthIcons'

interface ChosenPlanBadgeProps {
  planName: string
  cycle: BillingCycle
}

/**
 * Plano escolhido na página principal, mostrado no cadastro (feature 036). Avisa que a contratação
 * só acontece depois de criar o agente; "Trocar" volta aos preços.
 */
const ChosenPlanBadge = ({ planName, cycle }: ChosenPlanBadgeProps) => (
  <div className="mb-5 flex items-center gap-2.5 rounded-xl border border-ava-200 bg-ava-50 px-3 py-2.5">
    <span aria-hidden="true" className="grid h-8 w-8 flex-none place-items-center rounded-lg bg-ava-600 text-white">
      <SparkIcon className="h-4 w-4" />
    </span>
    <p className="m-0 min-w-0 flex-1 text-[13px] leading-snug text-ava-900">
      Plano escolhido: <b className="font-semibold">{planName}</b>{' '}
      <span className="text-ink-3">· {CYCLE_LABELS[cycle].toLowerCase()}</span>
      <br />
      <span className="text-[12px] text-ink-3">Você contrata depois de criar o agente.</span>
    </p>
    <Link
      to="/#precos"
      className="inline-flex min-h-11 items-center rounded-md px-1 text-[12.5px] font-medium text-ava-700 underline-offset-2 hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600"
    >
      Trocar<span className="sr-only"> o plano</span>
    </Link>
  </div>
)

export default ChosenPlanBadge
