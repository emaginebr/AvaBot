import { useState } from 'react'
import type { SubscriptionState } from '../../../hooks/useSubscription'
import { usePlanStore } from '../../../stores/usePlanStore'
import type { AgentSubscriptionInfo } from '../../../types/payment'
import { PAYMENT_METHOD_LABELS } from '../../../types/payment'
import type { AgentPlanInfo } from '../../../types/plan'
import { FREE_PLAN_KEY } from '../../../types/plan'
import Alert from '../ui/Alert'
import Button, { ButtonLink } from '../ui/Button'
import { Card, CardFooter, CardHeader } from '../ui/Card'
import KeyValueList from '../ui/KeyValueList'
import type { KeyValueItem } from '../ui/KeyValueList'
import { ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'
import type { StatusTone } from '../ui/StatusBadge'
import { CYCLE_LABELS, SUBSCRIPTION_TITLE_ID, formatDate } from '../plans/planFormat'
import { changeCardUrl, checkoutUrl } from './checkout/checkoutParams'
import { formatBrl, formatCardSummary, formatDateOnly } from './paymentFormat'

/** Texto do aviso da troca agendada (dá contexto ao "Desfazer"). */
const SCHEDULED_TEXT_ID = 'plano-assinatura-agendada-texto'

interface SubscriptionCardProps {
  state: SubscriptionState
  plan: AgentPlanInfo
  /** Agente do cartão (monta os links do checkout e da troca de cartão). */
  agentId: number
  /** Feature 035: "Desfazer" a troca agendada (só o dono). True no sucesso. */
  onUndoSchedule?: () => Promise<boolean>
}

const statusBadge = (subscription: AgentSubscriptionInfo): { tone: StatusTone; label: string } => {
  if (subscription.frozen && subscription.status !== 'canceled') return { tone: 'err', label: 'Em atraso' }
  switch (subscription.status) {
    case 'active':
      return { tone: 'ok', label: 'Ativa' }
    case 'pending':
      return { tone: 'warn', label: 'Aguardando pagamento' }
    case 'overdue':
      return { tone: 'err', label: 'Em atraso' }
    case 'canceled':
      return {
        tone: 'idle',
        label: subscription.endsAt ? `Cancelada — vale até ${formatDateOnly(subscription.endsAt)}` : 'Cancelada',
      }
    default:
      return { tone: 'idle', label: 'Sem assinatura' }
  }
}

/**
 * Cartão "Assinatura" da página de plano (feature 032, contracts/ui.md): situação, forma de
 * pagamento, próxima cobrança, troca agendada, atraso e as ações do dono. Pagar, trocar o cartão e,
 * desde a feature 035 (design D7), cancelar levam ao checkout em página. A troca agendada tem
 * "Desfazer", e a renovação paga que aguarda o fim do período aparece no lugar dela (design §6).
 * Membros veem tudo sem as ações.
 */
const SubscriptionCard = ({ state, plan, agentId, onUndoSchedule }: SubscriptionCardProps) => {
  const { subscription, loading, error, reload } = state
  const [undoing, setUndoing] = useState(false)
  const catalog = usePlanStore((s) => s.catalog)
  const isOwner = plan.canChange

  const header = (badge?: { tone: StatusTone; label: string }) => (
    <CardHeader
      titleId={SUBSCRIPTION_TITLE_ID}
      titleFocusable
      icon="refresh"
      title="Assinatura"
      subtitle="Cobrança recorrente do plano do agente."
      actions={badge ? <StatusBadge tone={badge.tone} label={badge.label} /> : undefined}
    />
  )

  if (loading) {
    return (
      <Card as="section" aria-labelledby={SUBSCRIPTION_TITLE_ID}>
        {header()}
        <LoadingState label="Carregando assinatura…" rows={2} rowClassName="h-9" />
      </Card>
    )
  }
  if (!subscription) {
    return (
      <Card as="section" aria-labelledby={SUBSCRIPTION_TITLE_ID}>
        {header()}
        <ErrorState title="Não foi possível carregar a assinatura." description={error ?? undefined} onRetry={reload} />
      </Card>
    )
  }

  const status = subscription.status
  const hasSubscription = status === 'active' || status === 'overdue' || status === 'pending'
  const isPaidPlan = plan.planKey !== FREE_PLAN_KEY && (plan.plan?.monthlyPrice ?? 1) > 0
  const periodEnd = subscription.nextDueDate ?? plan.renewsAt
  const running = status === 'active' || status === 'overdue'

  const items: KeyValueItem[] = []
  if (subscription.planName || subscription.planKey) {
    const cycle = subscription.billingCycle ? ` (${CYCLE_LABELS[subscription.billingCycle].toLowerCase()})` : ''
    items.push({ label: 'Plano', value: `${subscription.planName ?? subscription.planKey}${cycle}` })
  }
  if (subscription.method) {
    items.push({
      label: 'Forma de pagamento',
      value:
        subscription.method === 'credit_card' && subscription.card
          ? formatCardSummary(subscription.card)
          : PAYMENT_METHOD_LABELS[subscription.method],
    })
  }
  if (subscription.nextDueDate && running) {
    items.push({ label: 'Próxima cobrança', value: formatDateOnly(subscription.nextDueDate), numeric: true })
  }
  if (subscription.value != null) {
    items.push({ label: 'Valor', value: formatBrl(subscription.value), numeric: true })
  }

  /** Checkout da compra pendente ("Ver pagamento", "Pagar agora"). */
  const pendingUrl =
    subscription.pendingPurchaseId != null
      ? checkoutUrl({
          compra: subscription.pendingPurchaseId,
          agente: agentId,
          tipo: 'assinatura',
          plano: subscription.planKey ?? plan.planKey,
          ciclo: subscription.billingCycle ?? plan.billingCycle,
          origem: 'plano',
        })
      : null

  const until = formatDateOnly(periodEnd)

  /** Feature 035 (D7): cancelar abre o wizard ("Cancelar plano pago", sem cobrança). */
  const cancelUrl = checkoutUrl({
    tipo: 'assinatura',
    agente: agentId,
    plano: FREE_PLAN_KEY,
    ciclo: subscription.billingCycle ?? plan.billingCycle,
    origem: 'plano',
  })

  // Feature 035 (design §6.2): renovação paga que só vale no fim do período.
  const pendingApplyAt = subscription.pendingApplyAt ?? plan.pendingApplyAt ?? null
  const pendingPlanName = subscription.pendingPlanName ?? plan.pendingPlanName ?? subscription.scheduledPlanName ?? 'novo plano'

  // Feature 035 (design §6.1): troca agendada, com o valor da cobrança do plano novo.
  const scheduledName = subscription.scheduledPlanName ?? subscription.scheduledPlanKey
  const scheduledCycle = subscription.scheduledBillingCycle ?? subscription.billingCycle ?? plan.billingCycle
  const cycleChanges = subscription.scheduledBillingCycle != null && subscription.scheduledBillingCycle !== subscription.billingCycle
  const scheduledLabel = `${scheduledName}${cycleChanges ? ` (${CYCLE_LABELS[scheduledCycle].toLowerCase()})` : ''}`
  const currentLabel = `${subscription.planName ?? plan.planName}${
    cycleChanges && subscription.billingCycle ? ` (${CYCLE_LABELS[subscription.billingCycle].toLowerCase()})` : ''
  }`
  const scheduledPlan = catalog?.plans.find((p) => p.key === subscription.scheduledPlanKey)
  const scheduledPrice = scheduledPlan
    ? scheduledCycle === 'annual'
      ? scheduledPlan.annualTotalPrice
      : scheduledPlan.monthlyPrice
    : null

  const handleUndo = async () => {
    if (!onUndoSchedule || undoing) return
    setUndoing(true)
    try {
      await onUndoSchedule()
    } finally {
      setUndoing(false)
    }
  }

  // Com a conta congelada, o "Pagar agora" fica no banner do topo (um aviso só).
  const showViewPayment = pendingUrl != null && !(status === 'overdue' && subscription.frozen)
  const showChangeCard = subscription.method === 'credit_card' && running
  const hasActions = isOwner && (showViewPayment || running)

  return (
    <Card as="section" aria-labelledby={SUBSCRIPTION_TITLE_ID}>
      {header(statusBadge(subscription))}

      <div className="flex flex-col gap-3.5">
        {/* Feature 033: o atraso não tem mais tolerância; a conta congelada é avisada no banner do topo. */}
        {pendingApplyAt ? (
          <Alert tone="ok" icon="check">
            Pagamento confirmado. O {pendingPlanName} passa a valer em {formatDateOnly(pendingApplyAt)}.
          </Alert>
        ) : (
          subscription.scheduledPlanKey && (
            <Alert
              tone="info"
              icon="clock"
              action={
                isOwner && onUndoSchedule ? (
                  <Button
                    size="sm"
                    variant="secondary"
                    loading={undoing}
                    onClick={() => void handleUndo()}
                    aria-describedby={SCHEDULED_TEXT_ID}
                  >
                    Desfazer
                  </Button>
                ) : undefined
              }
            >
              <span id={SCHEDULED_TEXT_ID}>
                <b className="font-semibold">
                  Muda para {scheduledLabel} em {until}.
                </b>{' '}
                Seu plano continua {currentLabel} até {until}. Depois, a cobrança do {scheduledLabel}
                {scheduledPrice != null ? ` (${formatBrl(scheduledPrice)})` : ''} é gerada e ele passa a valer quando for
                pago.
              </span>
            </Alert>
          )
        )}

        {status === 'canceled' && subscription.endsAt && (
          <Alert tone="info">
            O plano vale até {formatDateOnly(subscription.endsAt)}. Depois, o agente passa para o Gratuito, com as
            configurações guardadas.
          </Alert>
        )}

        {!hasSubscription && status !== 'canceled' && isPaidPlan && (
          <Alert
            tone="warn"
            action={
              isOwner ? (
                <ButtonLink
                  to={checkoutUrl({ tipo: 'assinatura', agente: agentId, plano: plan.planKey, ciclo: plan.billingCycle, origem: 'plano' })}
                  size="sm"
                  variant="primary"
                  icon="card"
                >
                  Assinar
                </ButtonLink>
              ) : undefined
            }
          >
            Seu plano vale até {plan.expiresOn ? formatDateOnly(plan.expiresOn) : formatDate(plan.renewsAt)}. Assine para
            manter.
          </Alert>
        )}

        {!hasSubscription && status !== 'canceled' && !isPaidPlan && (
          <p className="m-0 text-[13px] text-ink-2">O agente está no plano Gratuito, sem cobrança.</p>
        )}

        {items.length > 0 && <KeyValueList items={items} />}

        {status === 'active' && subscription.nextDueDate && (
          <p className="m-0 text-[12.5px] text-ink-2">
            A próxima cobrança vence em {formatDateOnly(subscription.nextDueDate)}. Pagando até essa data, o plano continua
            sem interrupção.
          </p>
        )}

        {!isOwner && hasSubscription && (
          <p className="m-0 text-[12.5px] text-ink-3">Só o dono do agente pode pagar, trocar o cartão ou cancelar.</p>
        )}
      </div>

      {hasActions && (
        <CardFooter>
          {showViewPayment && pendingUrl && (
            <ButtonLink to={pendingUrl} icon="eye">
              Ver pagamento
            </ButtonLink>
          )}
          {showChangeCard && (
            <ButtonLink to={changeCardUrl(agentId)} icon="card">
              Trocar cartão
            </ButtonLink>
          )}
          {running && (
            <ButtonLink to={cancelUrl} variant="dangerGhost">
              Cancelar assinatura
            </ButtonLink>
          )}
        </CardFooter>
      )}
    </Card>
  )
}

export default SubscriptionCard
