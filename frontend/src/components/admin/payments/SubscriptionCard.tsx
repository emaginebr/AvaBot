import { useState } from 'react'
import { toast } from 'sonner'
import type { SubscriptionState } from '../../../hooks/useSubscription'
import type { AgentSubscriptionInfo } from '../../../types/payment'
import { PAYMENT_METHOD_LABELS } from '../../../types/payment'
import type { AgentPlanInfo } from '../../../types/plan'
import { FREE_PLAN_KEY } from '../../../types/plan'
import Alert from '../ui/Alert'
import Button, { ButtonLink } from '../ui/Button'
import { Card, CardFooter, CardHeader } from '../ui/Card'
import InlineConfirm from '../ui/InlineConfirm'
import KeyValueList from '../ui/KeyValueList'
import type { KeyValueItem } from '../ui/KeyValueList'
import { ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'
import type { StatusTone } from '../ui/StatusBadge'
import { CYCLE_LABELS, SUBSCRIPTION_TITLE_ID, formatDate } from '../plans/planFormat'
import { changeCardUrl, checkoutUrl } from './checkout/checkoutParams'
import { formatBrl, formatCardSummary, formatDateOnly, formatDayMonth } from './paymentFormat'

/**
 * Dias de atraso até o agente voltar ao Gratuito (`Payments:OverdueGraceDays`). Só é usado se a API
 * não trouxer `graceEndsAt`.
 */
const OVERDUE_GRACE_DAYS = 7

const CANCEL_ID = 'plano-assinatura-cancelar'
const CANCEL_OPENER_ID = 'plano-assinatura-cancelar-botao'

/** "Pagamento em atraso desde 08/01. Pague até 15/01 para manter o plano." */
const overdueText = (subscription: AgentSubscriptionInfo) => {
  const since = subscription.overdueSince ?? subscription.nextDueDate
  if (!since) return 'Pagamento em atraso. Pague para manter o plano.'
  const deadline = subscription.graceEndsAt
    ? formatDayMonth(subscription.graceEndsAt)
    : formatDayMonth(since, OVERDUE_GRACE_DAYS)
  return `Pagamento em atraso desde ${formatDayMonth(since)}. Pague até ${deadline} para manter o plano.`
}

interface SubscriptionCardProps {
  state: SubscriptionState
  plan: AgentPlanInfo
  /** Agente do cartão (monta os links do checkout e da troca de cartão). */
  agentId: number
  /** Assinatura cancelada (o histórico ganha a mudança). */
  onCanceled?: () => void
}

const statusBadge = (subscription: AgentSubscriptionInfo): { tone: StatusTone; label: string } => {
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
 * pagamento, próxima cobrança, troca agendada, atraso e as ações do dono. Pagar e trocar o cartão
 * levam ao checkout em página; cancelar abre a confirmação no próprio cartão (design/plan-wizard
 * §8.2). Membros veem tudo sem as ações.
 */
const SubscriptionCard = ({ state, plan, agentId, onCanceled }: SubscriptionCardProps) => {
  const { subscription, loading, error, canceling, reload, cancel } = state
  const [confirmingCancel, setConfirmingCancel] = useState(false)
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

  const handleCancel = async () => {
    const result = await cancel()
    if (result.sucesso) {
      toast.success(`Assinatura cancelada. O plano vale até ${until}.`)
      setConfirmingCancel(false)
      onCanceled?.()
    } else {
      toast.error(result.mensagem || 'Não foi possível cancelar a assinatura.')
    }
  }

  const showViewPayment = pendingUrl != null && status !== 'overdue'
  const showChangeCard = subscription.method === 'credit_card' && running
  const hasActions = isOwner && (showViewPayment || running)

  return (
    <Card as="section" aria-labelledby={SUBSCRIPTION_TITLE_ID}>
      {header(statusBadge(subscription))}

      <div className="flex flex-col gap-3.5">
        {status === 'overdue' && (
          <Alert
            tone="err"
            action={
              isOwner && pendingUrl ? (
                <ButtonLink to={pendingUrl} size="sm" variant="primary">
                  Pagar agora
                </ButtonLink>
              ) : undefined
            }
          >
            {overdueText(subscription)}
          </Alert>
        )}

        {subscription.scheduledPlanKey && (
          <Alert tone="info" icon="clock">
            Muda para {subscription.scheduledPlanName ?? subscription.scheduledPlanKey}
            {subscription.scheduledBillingCycle && subscription.scheduledBillingCycle !== subscription.billingCycle
              ? ` (${CYCLE_LABELS[subscription.scheduledBillingCycle].toLowerCase()})`
              : ''}{' '}
            na renovação de {formatDateOnly(periodEnd)}.
          </Alert>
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
            Seu plano vale até {formatDate(plan.renewsAt)}. Assine para manter.
          </Alert>
        )}

        {!hasSubscription && status !== 'canceled' && !isPaidPlan && (
          <p className="m-0 text-[13px] text-ink-2">O agente está no plano Gratuito, sem cobrança.</p>
        )}

        {items.length > 0 && <KeyValueList items={items} />}

        {!isOwner && hasSubscription && (
          <p className="m-0 text-[12.5px] text-ink-3">Só o dono do agente pode pagar, trocar o cartão ou cancelar.</p>
        )}
      </div>

      {hasActions &&
        (confirmingCancel && running ? (
          <InlineConfirm
            id={CANCEL_ID}
            className="mt-5"
            title="Cancelar a assinatura?"
            icon="alert"
            tone="danger"
            confirmLabel="Cancelar assinatura"
            cancelLabel="Manter assinatura"
            loading={canceling}
            onConfirm={() => void handleCancel()}
            onCancel={() => setConfirmingCancel(false)}
            returnFocusId={CANCEL_OPENER_ID}
          >
            O plano {subscription.planName ?? plan.planName} continua valendo até {until}, o fim do período já pago. Depois
            disso, o agente passa para o Gratuito e as configurações ficam guardadas. Nenhuma nova cobrança será feita.
          </InlineConfirm>
        ) : (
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
              <Button
                id={CANCEL_OPENER_ID}
                variant="dangerGhost"
                onClick={() => setConfirmingCancel(true)}
                aria-expanded={false}
                aria-controls={CANCEL_ID}
              >
                Cancelar assinatura
              </Button>
            )}
          </CardFooter>
        ))}
    </Card>
  )
}

export default SubscriptionCard
