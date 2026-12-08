import { useState } from 'react'
import { toast } from 'sonner'
import type { SubscriptionState } from '../../../hooks/useSubscription'
import type { AgentSubscriptionInfo, CreditCardHolderInfo, CreditCardInfo } from '../../../types/payment'
import { PAYMENT_METHOD_LABELS } from '../../../types/payment'
import type { AgentPlanInfo } from '../../../types/plan'
import { FREE_PLAN_KEY } from '../../../types/plan'
import Alert from '../ui/Alert'
import Button from '../ui/Button'
import { Card, CardFooter, CardHeader } from '../ui/Card'
import KeyValueList from '../ui/KeyValueList'
import type { KeyValueItem } from '../ui/KeyValueList'
import Modal from '../ui/Modal'
import { ErrorState, LoadingState } from '../ui/States'
import StatusBadge from '../ui/StatusBadge'
import type { StatusTone } from '../ui/StatusBadge'
import { useConfirm } from '../ui/useConfirm'
import { CYCLE_LABELS, formatDate } from '../plans/planFormat'
import CreditCardForm from './CreditCardForm'
import type { CardSubmitOutcome } from './CreditCardForm'
import { formatBrl, formatCardSummary, formatDateOnly, formatDayMonth } from './paymentFormat'

/**
 * Dias de atraso até o agente voltar ao Gratuito (`Payments:OverdueGraceDays`). Só é usado se a API
 * não trouxer `graceEndsAt`.
 */
const OVERDUE_GRACE_DAYS = 7

/** "Pagamento em atraso desde 08/01. Pague até 15/01 para manter o plano." */
const overdueText = (subscription: AgentSubscriptionInfo) => {
  const since = subscription.overdueSince ?? subscription.nextDueDate
  if (!since) return 'Pagamento em atraso. Pague para manter o plano.'
  const deadline = subscription.graceEndsAt
    ? formatDayMonth(subscription.graceEndsAt)
    : formatDayMonth(since, OVERDUE_GRACE_DAYS)
  return `Pagamento em atraso desde ${formatDayMonth(since)}. Pague até ${deadline} para manter o plano.`
}
const REFUSED_MESSAGE = 'Pagamento recusado pelo emissor do cartão. Confira os dados ou use outro cartão.'

interface SubscriptionCardProps {
  state: SubscriptionState
  plan: AgentPlanInfo
  /** Abre o diálogo de pagamento de uma compra pendente ("Ver pagamento", "Pagar agora"). */
  onOpenPayment: (purchaseId: number) => void
  /** Abre o diálogo de assinatura do plano atual (agente antigo sem assinatura). */
  onSubscribe: () => void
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
 * pagamento, próxima cobrança, troca agendada, atraso e as ações do dono (trocar cartão, cancelar,
 * ver pagamento, assinar). Membros veem tudo sem as ações.
 */
const SubscriptionCard = ({ state, plan, onOpenPayment, onSubscribe }: SubscriptionCardProps) => {
  const { subscription, loading, error, canceling, reload, cancel, updateCard } = state
  const [confirm, confirmDialog] = useConfirm()
  const [changingCard, setChangingCard] = useState(false)
  const [cardError, setCardError] = useState<string | null>(null)
  const isOwner = plan.canChange

  const header = (badge?: { tone: StatusTone; label: string }) => (
    <CardHeader
      titleId="plano-assinatura-titulo"
      icon="refresh"
      title="Assinatura"
      subtitle="Cobrança recorrente do plano do agente."
      actions={badge ? <StatusBadge tone={badge.tone} label={badge.label} /> : undefined}
    />
  )

  if (loading) {
    return (
      <Card as="section" aria-labelledby="plano-assinatura-titulo">
        {header()}
        <LoadingState label="Carregando assinatura…" rows={2} rowClassName="h-9" />
      </Card>
    )
  }
  if (!subscription) {
    return (
      <Card as="section" aria-labelledby="plano-assinatura-titulo">
        {header()}
        <ErrorState title="Não foi possível carregar a assinatura." description={error ?? undefined} onRetry={reload} />
      </Card>
    )
  }

  const status = subscription.status
  const hasSubscription = status === 'active' || status === 'overdue' || status === 'pending'
  const isPaidPlan = plan.planKey !== FREE_PLAN_KEY && (plan.plan?.monthlyPrice ?? 1) > 0
  const periodEnd = subscription.nextDueDate ?? plan.renewsAt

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
  if (subscription.nextDueDate && (status === 'active' || status === 'overdue')) {
    items.push({ label: 'Próxima cobrança', value: formatDateOnly(subscription.nextDueDate), numeric: true })
  }
  if (subscription.value != null) {
    items.push({ label: 'Valor', value: formatBrl(subscription.value), numeric: true })
  }

  const handleCancel = async () => {
    const until = formatDateOnly(periodEnd)
    const ok = await confirm({
      title: 'Cancelar a assinatura?',
      message: `O plano ${subscription.planName ?? plan.planName} continua valendo até ${until}, o fim do período já pago. Depois disso, o agente passa para o Gratuito e as configurações ficam guardadas. Nenhuma nova cobrança será feita.`,
      confirmLabel: 'Cancelar assinatura',
      cancelLabel: 'Manter assinatura',
    })
    if (!ok) return
    const result = await cancel()
    if (result.sucesso) toast.success(`Assinatura cancelada. O plano vale até ${until}.`)
    else toast.error(result.mensagem || 'Não foi possível cancelar a assinatura.')
  }

  /** Os dados do cartão vão do formulário direto para a requisição. */
  const handleCard = async (card: CreditCardInfo, holder: CreditCardHolderInfo): Promise<CardSubmitOutcome> => {
    setCardError(null)
    const result = await updateCard(card, holder)
    if (result.sucesso) {
      toast.success(result.dados ? `Cartão atualizado: ${formatCardSummary(result.dados)}.` : 'Cartão atualizado.')
      setChangingCard(false)
      return 'success'
    }
    if (result.httpStatus === 402) {
      setCardError(REFUSED_MESSAGE)
      return 'refused'
    }
    setCardError(result.httpStatus === 503 ? 'Pagamento indisponível no momento.' : result.mensagem || 'Não foi possível trocar o cartão.')
    return 'failed'
  }

  const actions = isOwner ? (
    <>
      {subscription.pendingPurchaseId != null && status !== 'overdue' && (
        <Button icon="eye" onClick={() => onOpenPayment(subscription.pendingPurchaseId as number)}>
          Ver pagamento
        </Button>
      )}
      {subscription.method === 'credit_card' && (status === 'active' || status === 'overdue') && (
        <Button
          icon="card"
          onClick={() => {
            setCardError(null)
            setChangingCard(true)
          }}
        >
          Trocar cartão
        </Button>
      )}
      {(status === 'active' || status === 'overdue') && (
        <Button variant="dangerGhost" onClick={handleCancel} loading={canceling}>
          Cancelar assinatura
        </Button>
      )}
    </>
  ) : null

  const hasActions =
    isOwner &&
    ((subscription.pendingPurchaseId != null && status !== 'overdue') || status === 'active' || status === 'overdue')

  return (
    <Card as="section" aria-labelledby="plano-assinatura-titulo">
      {header(statusBadge(subscription))}

      <div className="flex flex-col gap-3.5">
        {status === 'overdue' && (
          <Alert
            tone="err"
            action={
              isOwner && subscription.pendingPurchaseId != null ? (
                <Button size="sm" variant="primary" onClick={() => onOpenPayment(subscription.pendingPurchaseId as number)}>
                  Pagar agora
                </Button>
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
                <Button size="sm" variant="primary" icon="card" onClick={onSubscribe}>
                  Assinar
                </Button>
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

      {hasActions && <CardFooter>{actions}</CardFooter>}

      {changingCard && (
        <Modal
          title="Trocar cartão"
          description="O cartão novo vale para as próximas cobranças da assinatura."
          icon="card"
          onClose={() => setChangingCard(false)}
          closeOnBackdrop={false}
        >
          {cardError && (
            <Alert tone="err" live>
              {cardError}
            </Alert>
          )}
          <CreditCardForm idPrefix="assinatura-cartao" submitLabel="Salvar cartão" onSubmit={handleCard} />
        </Modal>
      )}
      {confirmDialog}
    </Card>
  )
}

export default SubscriptionCard
