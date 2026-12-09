import type { BillingCycle, PlanFeature, PlanInfo, PlanPreviewInfo } from '../../../../types/plan'
import CycleToggle from '../../plans/CycleToggle'
import PlanChangeSummary from '../../plans/PlanChangeSummary'
import {
  CONSULTING_SHORT_LABEL,
  CONSULTING_TIP,
  CYCLE_LABELS,
  formatPlanPrice,
  formatPlanTokens,
  formatReferencePrice,
} from '../../plans/planFormat'
import Alert from '../../ui/Alert'
import InfoTooltip from '../../ui/InfoTooltip'
import Button, { ButtonLink } from '../../ui/Button'
import { Card, CardFooter, CardHeader } from '../../ui/Card'
import Checkbox from '../../ui/Checkbox'
import { ErrorState, LoadingState } from '../../ui/States'
import StatusBadge from '../../ui/StatusBadge'
import { CHECKOUT_STEP_TITLE_ID } from './checkoutParams'
import { PAYMENT_UNAVAILABLE_MESSAGE } from '../../../../hooks/useCheckout'

interface CheckoutPlanStepProps {
  plan: PlanInfo
  cycle: BillingCycle
  /** O destino é o plano atual (troca só de ciclo ou assinatura do plano em uso): ciclo fixo. */
  cycleFixed: boolean
  discount: number
  onCycleChange: (cycle: BillingCycle) => void
  preview: { loading: boolean; error: string | null; data: PlanPreviewInfo | null; retry: () => void }
  gained: PlanFeature[]
  fromTokens: number | null
  confirmed: boolean
  onConfirmedChange: (value: boolean) => void
  /** O 409 `plan_change_confirmation_required` devolveu o fluxo para cá. */
  confirmationError: boolean
  newAgent: boolean
  paymentsEnabled: boolean
  cancelTo: string
  onContinue: () => void
}

const LOST_ID = 'checkout-perdas'

/** Passo 1 da assinatura: "Plano e ciclo" (design/plan-wizard §5.1). */
const CheckoutPlanStep = ({
  plan,
  cycle,
  cycleFixed,
  discount,
  onCycleChange,
  preview,
  gained,
  fromTokens,
  confirmed,
  onConfirmedChange,
  confirmationError,
  newAgent,
  paymentsEnabled,
  cancelTo,
  onContinue,
}: CheckoutPlanStepProps) => {
  const price = formatPlanPrice(plan, cycle)
  const lost = preview.data?.lostFeatures ?? []
  const hasLosses = lost.length > 0
  const canContinue = paymentsEnabled && !preview.loading && !preview.error && preview.data != null && (!hasLosses || confirmed)

  return (
    <Card as="section" aria-labelledby={CHECKOUT_STEP_TITLE_ID}>
      <CardHeader
        titleId={CHECKOUT_STEP_TITLE_ID}
        titleFocusable
        icon="card"
        title="Plano e ciclo"
        subtitle="Confira o que muda no agente antes de pagar."
        actions={
          cycleFixed ? (
            <StatusBadge tone="info" icon="refresh" label={CYCLE_LABELS[cycle]} />
          ) : (
            <CycleToggle cycle={cycle} onChange={onCycleChange} discount={discount} />
          )
        }
      />

      <div className="flex flex-col gap-3.5">
        {newAgent && (
          <Alert tone="ok" icon="check">
            Agente criado no plano Gratuito. Assine o plano escolhido para liberar os recursos.
          </Alert>
        )}
        {confirmationError && (
          <Alert tone="err" live>
            Esta troca desliga recursos do agente. Confirme abaixo para continuar.
          </Alert>
        )}
        {!paymentsEnabled && <Alert tone="warn">{PAYMENT_UNAVAILABLE_MESSAGE}</Alert>}

        <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-ava-500 bg-ava-50 p-3.5 shadow-[inset_0_0_0_1px_var(--color-ava-500)]">
          <div className="min-w-0">
            <p className="m-0 text-[12px] font-medium text-ava-700">Plano escolhido</p>
            <h3 className="m-0 font-brand text-base leading-tight font-semibold tracking-[-0.01em] text-ink">{plan.name}</h3>
            <p className="m-0 mt-1 flex flex-wrap items-baseline gap-x-1.5">
              <strong className="font-brand text-[22px] leading-[1.1] font-semibold tracking-[-0.02em] tabular-nums text-ink">
                {price.main}
              </strong>
              {price.unit && <span className="text-[12.5px] text-ink-3">{price.unit}</span>}
              {price.note && <span className="text-xs text-ink-3">· {price.note}</span>}
            </p>
            {price.savings && (
              <span className="mt-1 inline-block rounded-md bg-ok-bg px-1.5 py-px text-[11.5px] font-medium text-ok">{price.savings}</span>
            )}
            <div className="mt-1.5 flex flex-wrap items-center gap-1.5">
              <p className="m-0 w-fit rounded-[9px] bg-white px-2.5 py-1 text-[12.5px] font-medium text-ava-800">
                {formatPlanTokens(plan.monthlyTokens)}
              </p>
              {plan.consulting && (
                <p className="m-0 inline-flex items-center gap-1 rounded-[9px] bg-white py-1 pr-1 pl-2.5 text-[12.5px] font-medium text-ava-800">
                  {CONSULTING_SHORT_LABEL}
                  <InfoTooltip label={CONSULTING_SHORT_LABEL}>{CONSULTING_TIP}</InfoTooltip>
                </p>
              )}
            </div>
          </div>
          <ButtonLink to="/admin/plan#plano-trocar-titulo" variant="ghost" size="sm">
            Escolher outro plano
          </ButtonLink>
        </div>

        <div>
          <h3 className="m-0 text-sm font-semibold text-ink">O que muda</h3>
          <div className="mt-1.5 text-[13px]">
            {preview.loading ? (
              <LoadingState rows={2} rowClassName="h-20" label="Consultando a troca…" />
            ) : preview.error || !preview.data ? (
              <ErrorState
                title="Não foi possível consultar a troca de plano."
                description={preview.error ?? undefined}
                onRetry={preview.retry}
              />
            ) : (
              <PlanChangeSummary
                intro="A troca vale quando o pagamento for confirmado. Até lá, o plano atual continua."
                lost={lost}
                gained={gained}
                toFree={false}
                fromTokens={fromTokens}
                newMonthlyTokens={preview.data.newMonthlyTokens}
                monthlyRemainingAfter={preview.data.monthlyRemainingAfter}
                referencePrice={formatReferencePrice(plan, cycle)}
                lostId={LOST_ID}
              />
            )}
          </div>
        </div>

        {hasLosses && !preview.loading && (
          <Checkbox
            label="Entendi que os recursos marcados em vermelho serão desligados quando o pagamento for confirmado."
            checked={confirmed}
            onChange={(event) => onConfirmedChange(event.target.checked)}
            aria-describedby={LOST_ID}
            className="py-2"
          />
        )}
      </div>

      <CardFooter>
        <ButtonLink to={cancelTo} variant="ghost" className="mr-auto max-md:mr-0">
          Cancelar
        </ButtonLink>
        <Button variant="primary" size="lg" onClick={onContinue} disabled={!canContinue}>
          Continuar
        </Button>
      </CardFooter>
    </Card>
  )
}

export default CheckoutPlanStep
