import { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { toast } from 'sonner'
import AdminIcon from '../../components/admin/AdminIcon'
import CreditCardForm from '../../components/admin/payments/CreditCardForm'
import type { CardSubmitOutcome } from '../../components/admin/payments/CreditCardForm'
import CheckoutLayout from '../../components/admin/payments/checkout/CheckoutLayout'
import OrderSummary from '../../components/admin/payments/checkout/OrderSummary'
import type { OrderSummaryLine } from '../../components/admin/payments/checkout/OrderSummary'
import { CHECKOUT_PARAM_AGENT } from '../../components/admin/payments/checkout/checkoutParams'
import { cardBrandName, formatBrl, formatCardSummary, formatDateOnly } from '../../components/admin/payments/paymentFormat'
import { CYCLE_LABELS } from '../../components/admin/plans/planFormat'
import Alert from '../../components/admin/ui/Alert'
import Button, { ButtonLink } from '../../components/admin/ui/Button'
import { Card, CardFooter, CardHeader } from '../../components/admin/ui/Card'
import PageHeader from '../../components/admin/ui/PageHeader'
import { ErrorState, LoadingState } from '../../components/admin/ui/States'
import { useAgentPlan } from '../../hooks/useAgentPlan'
import { useSubscription } from '../../hooks/useSubscription'
import { useAgentStore } from '../../stores/useAgentStore'
import type { AgentInfo } from '../../types/agent'
import type { CreditCardHolderInfo, CreditCardInfo } from '../../types/payment'

const TITLE = 'Trocar cartão'
const DESCRIPTION = 'O cartão novo vale para as próximas cobranças da assinatura.'
const BACK = { to: '/admin/plan', label: 'Plano' }
const FORM_ID = 'assinatura-cartao-form'
const TITLE_ID = 'assinatura-cartao-titulo'
const REFUSED_MESSAGE = 'Pagamento recusado pelo emissor do cartão. Confira os dados ou use outro cartão.'

const parseAgentId = (value: string | null) => (value && /^\d+$/.test(value) && Number(value) > 0 ? Number(value) : null)

const NoCardSubscription = () => (
  <Alert
    tone="info"
    action={
      <ButtonLink to="/admin/plan" size="sm">
        Voltar para o plano
      </ButtonLink>
    }
  >
    Não há assinatura no cartão para trocar.
  </Alert>
)

/** Formulário e resumo, depois das guardas. */
const ChangeCardContent = ({ agent }: { agent: AgentInfo }) => {
  const navigate = useNavigate()
  const { plan, loading: planLoading, error: planError, reload: reloadPlan } = useAgentPlan(agent.agentId)
  const subscriptionState = useSubscription(agent.agentId)
  const { subscription, updateCard } = subscriptionState
  const [cardError, setCardError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    if (!busy) return
    const handler = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', handler)
    return () => window.removeEventListener('beforeunload', handler)
  }, [busy])

  if (planLoading || subscriptionState.loading) return <LoadingState rows={3} rowClassName="h-16" label="Carregando assinatura…" />
  if (planError || !plan) {
    return <ErrorState title="Não foi possível carregar o plano." description={planError ?? undefined} onRetry={reloadPlan} />
  }
  if (!subscription) {
    return (
      <ErrorState
        title="Não foi possível carregar a assinatura."
        description={subscriptionState.error ?? undefined}
        onRetry={subscriptionState.reload}
      />
    )
  }

  const active = subscription.status === 'active' || subscription.status === 'overdue'
  if (!plan.canChange || !active || subscription.method !== 'credit_card') return <NoCardSubscription />

  /** Os dados do cartão vão do formulário direto para a requisição. */
  const handleCard = async (card: CreditCardInfo, holder: CreditCardHolderInfo): Promise<CardSubmitOutcome> => {
    setCardError(null)
    setBusy(true)
    try {
      const result = await updateCard(card, holder)
      if (result.sucesso) {
        const summary = result.dados?.last4 ? `${cardBrandName(result.dados.brand)} final ${result.dados.last4}` : null
        toast.success(summary ? `Cartão atualizado: ${summary}.` : 'Cartão atualizado.')
        navigate('/admin/plan')
        return 'success'
      }
      if (result.httpStatus === 402) {
        setCardError(REFUSED_MESSAGE)
        return 'refused'
      }
      setCardError(result.httpStatus === 503 ? 'Pagamento indisponível no momento.' : result.mensagem || 'Não foi possível trocar o cartão.')
      return 'failed'
    } finally {
      setBusy(false)
    }
  }

  const planText = `${subscription.planName ?? plan.planName}${
    subscription.billingCycle ? `, ${CYCLE_LABELS[subscription.billingCycle].toLowerCase()}` : ''
  }`
  const currentCard = subscription.card ? formatCardSummary(subscription.card) : 'Cartão'
  const lines: OrderSummaryLine[] = [
    { label: 'Plano', value: planText },
    { label: 'Cartão atual', value: currentCard },
  ]
  if (subscription.nextDueDate) lines.push({ label: 'Próxima cobrança', value: formatDateOnly(subscription.nextDueDate), numeric: true })
  if (subscription.value != null) lines.push({ label: 'Valor', value: formatBrl(subscription.value), numeric: true })

  const compactItem = `${subscription.planName ?? plan.planName} · ${currentCard}`

  return (
    <CheckoutLayout
      summary={{
        full: <OrderSummary variant="full" title="Assinatura" titleId="assinatura-resumo-titulo" lines={lines} />,
        compact: <OrderSummary variant="compact" compactLabel="Assinatura" compactItem={compactItem} lines={lines} />,
      }}
    >
      <Card as="section" aria-labelledby={TITLE_ID}>
        <CardHeader titleId={TITLE_ID} icon="card" title="Cartão novo" />
        {cardError && (
          <Alert tone="err" live className="mb-3.5">
            {cardError}
          </Alert>
        )}
        <p className="m-0 mb-3.5 flex gap-2 text-[12.5px] text-ink-2">
          <AdminIcon name="shield" className="mt-0.5 h-4 w-4 text-ok" />
          <span>Os dados do cartão são enviados com segurança para o processamento e não ficam guardados no AvaBot.</span>
        </p>
        <CreditCardForm idPrefix="assinatura-cartao" formId={FORM_ID} hideSubmit onSubmit={handleCard} />
        <CardFooter>
          <ButtonLink to="/admin/plan" variant="ghost" className="mr-auto max-md:mr-0" aria-disabled={busy || undefined}>
            Cancelar
          </ButtonLink>
          <Button type="submit" form={FORM_ID} variant="primary" size="lg" icon="lock" loading={busy}>
            Salvar cartão
          </Button>
        </CardFooter>
      </Card>
    </CheckoutLayout>
  )
}

/** "Trocar cartão" da assinatura em página própria (design/plan-wizard §7). */
const ChangeCardPage = () => {
  const [searchParams] = useSearchParams()
  const agentId = parseAgentId(searchParams.get(CHECKOUT_PARAM_AGENT))
  const agents = useAgentStore((state) => state.agents)
  const agentsLoading = useAgentStore((state) => state.loading)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const [agentsTried, setAgentsTried] = useState(false)

  const noAgents = agents.length === 0
  useEffect(() => {
    if (!noAgents) return
    let alive = true
    loadAgents().finally(() => {
      if (alive) setAgentsTried(true)
    })
    return () => {
      alive = false
    }
  }, [noAgents, loadAgents])

  const agent = agentId != null ? (agents.find((a) => a.agentId === agentId) ?? null) : null
  const agentsReady = !noAgents || (agentsTried && !agentsLoading)

  return (
    <div className="flex flex-col gap-5">
      <PageHeader backTo={BACK} agentName={agent?.name} title={TITLE} description={DESCRIPTION} />
      {agentId != null && !agentsReady ? (
        <LoadingState rows={3} rowClassName="h-16" label="Carregando assinatura…" />
      ) : agent ? (
        <ChangeCardContent key={agent.agentId} agent={agent} />
      ) : (
        <NoCardSubscription />
      )}
    </div>
  )
}

export default ChangeCardPage
