import { minimumPlanFor } from '../../../stores/usePlanStore'
import type { AgentPlanInfo, PlanFeatures, PlanInfo } from '../../../types/plan'
import { PLAN_FEATURE_LABELS, PLAN_FEATURES } from '../../../types/plan'
import AdminIcon from '../AdminIcon'
import Alert from '../ui/Alert'
import { Card } from '../ui/Card'
import { formatDateOnly } from '../payments/paymentFormat'
import StatusBadge from '../ui/StatusBadge'
import { cx } from '../ui/cx'
import {
  CURRENT_PLAN_TITLE_ID,
  CYCLE_LABELS,
  PLAN_TOKENS_LABEL,
  formatDate,
  formatReferencePrice,
  formatTokenAmount,
} from './planFormat'

interface CurrentPlanCardProps {
  plan: AgentPlanInfo
  /** `agent.features`: usado quando a API não traz os dados do plano (`plan.plan` nulo). */
  agentFeatures: PlanFeatures | null
  /** Catálogo ativo (para "a partir do {plano}"); undefined enquanto carrega. */
  catalog: PlanInfo[] | undefined
}

const SECTION_TITLE = 'm-0 text-xs font-semibold tracking-[0.06em] text-ink-3 uppercase'

/** Resumo do plano atual (docs/design/PLAN_PAGE_SPEC.md §4.1). */
const CurrentPlanCard = ({ plan, agentFeatures, catalog }: CurrentPlanCardProps) => {
  const info = plan.plan
  const features: PlanFeatures | null = info ?? agentFeatures
  const included = features ? PLAN_FEATURES.filter((feature) => features[feature]) : []
  const excluded = features ? PLAN_FEATURES.filter((feature) => !features[feature]) : []
  const tokens = info ? (info.monthlyTokens > 0 ? formatTokenAmount(info.monthlyTokens) : 'Nenhum') : '—'

  return (
    <Card
      as="section"
      aria-labelledby={CURRENT_PLAN_TITLE_ID}
      className="grid grid-cols-1 overflow-hidden p-0! md:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)]"
    >
      <div className="relative overflow-hidden bg-[linear-gradient(135deg,var(--color-ava-600),var(--color-ava-900))] px-[22px] pt-[22px] pb-5 text-white">
        <span aria-hidden="true" className="absolute -right-20 -bottom-28 h-64 w-64 rounded-full bg-white/[0.07]" />
        <div className="relative">
          <p className="m-0 text-[11px] font-semibold tracking-[0.08em] text-white/70 uppercase">Plano atual</p>
          <div className="mt-1 flex flex-wrap items-center gap-2.5">
            <h2
              id={CURRENT_PLAN_TITLE_ID}
              tabIndex={-1}
              className="m-0 font-brand text-[30px] leading-[1.1] font-semibold tracking-[-0.02em] [overflow-wrap:anywhere] focus:outline-none"
            >
              {plan.planName}
            </h2>
            <span className="rounded-full bg-white/15 px-2.5 py-[3px] text-xs font-medium">
              {CYCLE_LABELS[plan.billingCycle] ?? plan.billingCycle}
            </span>
            {!plan.planActive && <StatusBadge tone="warn" label="Plano retirado" />}
          </div>

          {info && (
            <p className="m-0 mt-3.5 flex flex-wrap items-baseline gap-1.5">
              <strong className="font-brand text-[22px] font-semibold tabular-nums">
                {formatReferencePrice(info, plan.billingCycle)}
              </strong>
              {info.monthlyPrice > 0 && <span className="text-[13px] text-white/80">valor de referência</span>}
            </p>
          )}

          <dl className="m-0 mt-[18px] grid grid-cols-2 gap-2.5 sm:grid-cols-3">
            <div className="rounded-xl border border-white/15 bg-white/10 px-3 py-[9px]">
              <dt className="text-[11.5px] text-white/70">Desde</dt>
              <dd className="m-0 mt-0.5 font-ui-mono text-sm font-semibold tabular-nums">{formatDate(plan.startedAt)}</dd>
            </div>
            <div
              className={cx(
                'rounded-xl border bg-white/10 px-3 py-[9px]',
                plan.frozen ? 'border-err-line/60' : 'border-white/15',
              )}
            >
              <dt className="text-[11.5px] text-white/70">Vence em</dt>
              <dd className="m-0 mt-0.5 flex flex-wrap items-center gap-1.5">
                <span className="font-ui-mono text-sm font-semibold tabular-nums">
                  {plan.expiresOn ? formatDateOnly(plan.expiresOn) : '—'}
                </span>
                {plan.frozen && (
                  <span className="rounded-full bg-err-bg px-2 py-px text-[11px] font-semibold text-err">Vencido</span>
                )}
              </dd>
            </div>
            <div className="col-span-2 rounded-xl border border-white/15 bg-white/10 px-3 py-[9px] sm:col-span-1">
              <dt className="text-[11.5px] text-white/70">{PLAN_TOKENS_LABEL}</dt>
              <dd className="m-0 mt-0.5 text-sm font-semibold">{tokens}</dd>
            </div>
          </dl>
        </div>
      </div>

      <div className="flex flex-col gap-3.5 px-[22px] py-5">
        {included.length > 0 && (
          <div>
            <h3 className={SECTION_TITLE}>Inclui</h3>
            <ul className="m-0 mt-2 flex list-none flex-wrap gap-1.5 p-0">
              {included.map((feature) => (
                <li
                  key={feature}
                  className="inline-flex items-center gap-1.5 rounded-full border border-[#b6e3cf] bg-ok-bg px-2.5 py-1 text-[12.5px] text-[#075a3f]"
                >
                  <AdminIcon name="check" className="h-[13px] w-[13px]" />
                  {PLAN_FEATURE_LABELS[feature]}
                </li>
              ))}
            </ul>
          </div>
        )}

        {excluded.length > 0 && (
          <div>
            <h3 className={SECTION_TITLE}>Não inclui</h3>
            <ul className="m-0 mt-2 flex list-none flex-wrap gap-1.5 p-0">
              {excluded.map((feature) => {
                const minimum = catalog ? minimumPlanFor(catalog, feature) : null
                return (
                  <li
                    key={feature}
                    className="inline-flex items-center gap-1.5 rounded-full border border-dashed border-gray-200 bg-white px-2.5 py-1 text-[12.5px] text-ink-3"
                  >
                    <AdminIcon name="lock" className="h-[13px] w-[13px]" />
                    {PLAN_FEATURE_LABELS[feature]}
                    {minimum && <small className="text-[11.5px]">· a partir do {minimum.name}</small>}
                  </li>
                )
              })}
            </ul>
          </div>
        )}

        {!plan.planActive && (
          <Alert tone="warn">
            Este plano foi retirado do catálogo. O agente continua com as regras dele, mas ao trocar não será possível voltar
            para ele.
          </Alert>
        )}

        <p className="m-0 mt-auto flex items-start gap-2.5 rounded-xl border border-gray-100 bg-gray-50 px-3 py-[11px] text-[12.5px] text-ink-2">
          <AdminIcon name="info" className="mt-px h-4 w-4 text-ava-700" />
          <span>
            <b className="font-semibold text-ink">Planos pagos são cobrados por assinatura.</b> Um upgrade vale quando o
            pagamento é confirmado; um downgrade, na próxima renovação.
          </span>
        </p>
      </div>
    </Card>
  )
}

export default CurrentPlanCard
