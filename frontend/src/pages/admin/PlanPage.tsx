import { useEffect, useState } from 'react'
import { Navigate, useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import { toast } from 'sonner'
import SubscriptionCard from '../../components/admin/payments/SubscriptionCard'
import { checkoutUrl } from '../../components/admin/payments/checkout/checkoutParams'
import { formatDateOnly } from '../../components/admin/payments/paymentFormat'
import CurrentPlanCard from '../../components/admin/plans/CurrentPlanCard'
import CycleToggle from '../../components/admin/plans/CycleToggle'
import PlanChangeSummary from '../../components/admin/plans/PlanChangeSummary'
import PlanPicker from '../../components/admin/plans/PlanPicker'
import PurchaseHistoryCard from '../../components/admin/plans/PurchaseHistoryCard'
import {
  CURRENT_PLAN_TITLE_ID,
  CYCLE_LABELS,
  PLAN_PARAM_AGENT,
  PLAN_PARAM_CYCLE,
  PLAN_PARAM_SUBSCRIBE,
  SUBSCRIPTION_TITLE_ID,
  annualDiscountOf,
  formatReferencePrice,
  gainedFeatures,
  isRequiresPayment,
  planActionIdOf,
  planDirection,
} from '../../components/admin/plans/planFormat'
import Alert from '../../components/admin/ui/Alert'
import { Card, CardHeader } from '../../components/admin/ui/Card'
import InlineConfirm from '../../components/admin/ui/InlineConfirm'
import PageHeader from '../../components/admin/ui/PageHeader'
import { ErrorState, LoadingState, NoAgentState } from '../../components/admin/ui/States'
import { useAgentPlan } from '../../hooks/useAgentPlan'
import { useSubscription } from '../../hooks/useSubscription'
import { PAYMENT_ERROR_CODES } from '../../types/payment'
import { useAgentStore } from '../../stores/useAgentStore'
import { usePlanStore } from '../../stores/usePlanStore'
import type { AgentInfo } from '../../types/agent'
import type { BillingCycle, PlanActionInfo, PlanInfo, PlanPreviewInfo, RequiresPaymentInfo } from '../../types/plan'
import { FREE_PLAN_KEY } from '../../types/plan'

const TITLE = 'Plano'
const DESCRIPTION = 'O que o agente pode usar: nome e imagem, canais, Power BI, MCP e tokens a cada 30 dias.'
const PAYMENT_UNAVAILABLE = 'Pagamento indisponível no momento.'
/** Região da confirmação inline da troca (aria-controls do botão do plano). */
const REVIEW_ID = 'plano-confirmar-troca'

/** O que o botão de um plano faz, conforme a assinatura atual. */
type PlanAction = 'subscribe' | 'schedule' | 'cancel' | 'change'

const ACTION_LABELS: Record<PlanAction, string> = {
  subscribe: 'Assinar e pagar',
  schedule: 'Agendar troca',
  cancel: 'Cancelar assinatura',
  change: 'Escolher',
}

/** Troca sem pagamento em revisão na confirmação inline (design/plan-wizard §8.1). */
interface PlanReview {
  action: 'schedule' | 'change' | 'cancel'
  planKey: string
  cycle: BillingCycle
  preview: PlanPreviewInfo | null
}

const focusLater = (id: string) => requestAnimationFrame(() => document.getElementById(id)?.focus())

/** Conteúdo da página, remontado (key) a cada troca de agente. */
const PlanContent = ({ agent }: { agent: AgentInfo }) => {
  const { plan, loading, error, preview, change, reload } = useAgentPlan(agent.agentId)
  const subscriptionState = useSubscription(agent.agentId)
  const catalog = usePlanStore((state) => state.catalog)
  const catalogLoading = usePlanStore((state) => state.loading)
  const catalogError = usePlanStore((state) => state.error)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const navigate = useNavigate()
  const location = useLocation()
  const [cycle, setCycle] = useState<BillingCycle | null>(null)
  const [busyKey, setBusyKey] = useState<string | null>(null)
  const [purchasesVersion, setPurchasesVersion] = useState(0)
  const [review, setReview] = useState<PlanReview | null>(null)

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  // Âncoras vindas do checkout ("Escolher outro plano", "Ver histórico de compras").
  const ready = !loading && plan != null
  useEffect(() => {
    if (!ready || !location.hash) return
    document.getElementById(decodeURIComponent(location.hash.slice(1)))?.scrollIntoView({ block: 'start' })
  }, [ready, location.hash])

  if (loading) return <LoadingState rows={3} rowClassName="h-24" />
  if (error || !plan) return <ErrorState title="Não foi possível carregar o plano." description={error ?? undefined} onRetry={reload} />

  const subscription = subscriptionState.subscription
  const hasSubscription = subscription?.status === 'active' || subscription?.status === 'overdue'
  const paymentsEnabled = Boolean(catalog?.payments?.enabled)
  const plans = catalog?.plans
  const viewCycle = cycle ?? plan.billingCycle
  // Recursos do plano atual: os dados do plano (mesmo retirado) ou, na falta deles, os do agente.
  const currentFeatures = plan.plan ?? plans?.find((p) => p.key === plan.planKey) ?? agent.features ?? null
  const renewalDate = subscription?.nextDueDate ?? plan.renewsAt

  const actionOf = (planKey: string, targetCycle: BillingCycle): PlanAction => {
    if (planKey === FREE_PLAN_KEY) return hasSubscription ? 'cancel' : 'change'
    if (!hasSubscription) return 'subscribe'
    if (planKey === plan.planKey) return targetCycle === 'annual' && plan.billingCycle === 'monthly' ? 'subscribe' : 'schedule'
    return planDirection(plans, plan.planKey, planKey) === 'down' ? 'schedule' : 'subscribe'
  }

  const actionFor = (target: PlanInfo): PlanActionInfo => {
    const action = actionOf(target.key, viewCycle)
    const label =
      target.key === plan.planKey && action !== 'cancel'
        ? action === 'subscribe'
          ? `Mudar para ${CYCLE_LABELS[viewCycle].toLowerCase()} e pagar`
          : `Mudar para ${CYCLE_LABELS[viewCycle].toLowerCase()}`
        : ACTION_LABELS[action]
    return { label, disabledReason: action === 'subscribe' && !paymentsEnabled ? PAYMENT_UNAVAILABLE : null }
  }

  /** Assinatura, upgrade ou mensal → anual: o checkout em página faz o preview e a confirmação. */
  const openCheckout = (planKey: string, billingCycle: BillingCycle) =>
    navigate(checkoutUrl({ tipo: 'assinatura', agente: agent.agentId, plano: planKey, ciclo: billingCycle, origem: 'plano' }))

  const handleChoose = async (planKey: string) => {
    if (planKey === plan.planKey && viewCycle === plan.billingCycle) return
    const action = actionOf(planKey, viewCycle)
    if (action === 'subscribe') {
      if (!paymentsEnabled) {
        toast.error(PAYMENT_UNAVAILABLE)
        return
      }
      openCheckout(planKey, viewCycle)
      return
    }
    if (action === 'cancel') {
      setReview({ action, planKey, cycle: viewCycle, preview: null })
      return
    }

    setBusyKey(planKey)
    try {
      const previewResult = await preview(planKey, viewCycle)
      if (!previewResult.sucesso || !previewResult.dados) {
        toast.error(previewResult.mensagem || 'Não foi possível consultar a troca de plano.')
        return
      }
      setReview({ action, planKey, cycle: viewCycle, preview: previewResult.dados })
    } finally {
      setBusyKey(null)
    }
  }

  const handleCancelSubscription = async () => {
    const until = formatDateOnly(renewalDate)
    setBusyKey(FREE_PLAN_KEY)
    try {
      const result = await subscriptionState.cancel()
      if (result.sucesso) {
        toast.success(`Assinatura cancelada. O plano ${plan.planName} vale até ${until}.`)
        setReview(null)
        setPurchasesVersion((v) => v + 1)
        focusLater(SUBSCRIPTION_TITLE_ID)
      } else {
        toast.error(result.mensagem || 'Não foi possível cancelar a assinatura.')
      }
    } finally {
      setBusyKey(null)
    }
  }

  const confirmReview = async () => {
    if (!review) return
    if (review.action === 'cancel') {
      await handleCancelSubscription()
      return
    }
    const targetName = plans?.find((p) => p.key === review.planKey)?.name ?? review.planKey
    setBusyKey(review.planKey)
    try {
      const result = await change(review.planKey, review.cycle, true)
      if (result.sucesso && result.dados) {
        setReview(null)
        setCycle(null)
        setPurchasesVersion((v) => v + 1)
        if (review.action === 'schedule') {
          const when = result.dados.scheduled?.effectiveAt ?? renewalDate
          toast.success(`Troca agendada: o agente muda para ${targetName} em ${formatDateOnly(when)}.`)
          subscriptionState.reload()
          focusLater(SUBSCRIPTION_TITLE_ID)
        } else {
          toast.success(`Plano alterado para ${result.dados.planName || targetName}.`)
          await loadAgents()
          // Leitores de tela ouvem o plano novo.
          focusLater(CURRENT_PLAN_TITLE_ID)
        }
      } else if (result.erros.includes(PAYMENT_ERROR_CODES.paymentRequired) || isRequiresPayment(result.dados)) {
        // 402 `payment_required`: a troca exige pagamento (ex.: a assinatura mudou desde que a página
        // abriu). `dados` = { requiresPayment, planKey, billingCycle }.
        const required = result.dados as unknown as RequiresPaymentInfo | null
        openCheckout(required?.planKey || review.planKey, required?.billingCycle || review.cycle)
      } else {
        toast.error(result.mensagem || 'Não foi possível trocar o plano.')
      }
    } finally {
      setBusyKey(null)
    }
  }

  // ---------- Confirmação inline ----------

  const renderReview = (current: PlanReview) => {
    const target = plans?.find((p) => p.key === current.planKey)
    const targetName = target?.name ?? current.planKey
    const sameKey = current.planKey === plan.planKey
    const cycleWord = CYCLE_LABELS[current.cycle].toLowerCase()
    const lost = current.preview?.lostFeatures ?? []
    const tone = current.action === 'cancel' || lost.length > 0 ? 'danger' : 'primary'

    if (current.action === 'cancel') {
      return (
        <InlineConfirm
          id={REVIEW_ID}
          title="Cancelar a assinatura?"
          icon="alert"
          tone={tone}
          confirmLabel="Cancelar assinatura"
          cancelLabel="Manter assinatura"
          loading={busyKey != null}
          onConfirm={() => void confirmReview()}
          onCancel={() => setReview(null)}
          returnFocusId={planActionIdOf(current.planKey)}
        >
          O plano {plan.planName} continua valendo até {formatDateOnly(renewalDate)}, o fim do período já pago. Depois disso,
          o agente passa para o Gratuito e as configurações ficam guardadas. Nenhuma nova cobrança será feita.
        </InlineConfirm>
      )
    }

    const schedule = current.action === 'schedule'
    return (
      <InlineConfirm
        id={REVIEW_ID}
        title={`${schedule ? 'Agendar a troca para' : 'Trocar para'} o plano ${targetName}${sameKey ? ` (${cycleWord})` : ''}?`}
        icon={schedule ? 'clock' : 'card'}
        tone={tone}
        confirmLabel={schedule ? 'Agendar troca' : sameKey ? `Mudar para ${cycleWord}` : `Trocar para ${targetName}`}
        loading={busyKey != null}
        onConfirm={() => void confirmReview()}
        onCancel={() => setReview(null)}
        returnFocusId={planActionIdOf(current.planKey)}
      >
        {current.preview && (
          <PlanChangeSummary
            intro={
              schedule
                ? `A troca vale a partir de ${formatDateOnly(renewalDate)}, na renovação. Até lá, o plano atual continua e não há cobrança extra.`
                : 'A troca vale na hora.'
            }
            lost={lost}
            gained={target && currentFeatures ? gainedFeatures(currentFeatures, target) : []}
            toFree={current.planKey === FREE_PLAN_KEY}
            fromTokens={plan.plan ? plan.plan.monthlyTokens : null}
            newMonthlyTokens={current.preview.newMonthlyTokens}
            monthlyRemainingAfter={current.preview.monthlyRemainingAfter}
            referencePrice={target ? formatReferencePrice(target, current.cycle) : '—'}
          />
        )}
      </InlineConfirm>
    )
  }

  const reviewTone: 'primary' | 'danger' =
    review && (review.action === 'cancel' || (review.preview?.lostFeatures.length ?? 0) > 0) ? 'danger' : 'primary'

  return (
    <div className="flex flex-col gap-5">
      <CurrentPlanCard plan={plan} agentFeatures={agent.features ?? null} catalog={plans} />

      <Card as="section" aria-labelledby="plano-trocar-titulo">
        <CardHeader
          titleId="plano-trocar-titulo"
          icon="card"
          title={plan.canChange ? 'Trocar plano' : 'Planos disponíveis'}
          subtitle={
            plan.canChange
              ? 'Compare e escolha. Upgrade vale na confirmação do pagamento; downgrade, na renovação. Recursos que saem do plano são desligados e as configurações ficam guardadas.'
              : 'Compare o que cada plano inclui.'
          }
          actions={
            catalog ? (
              <CycleToggle
                cycle={viewCycle}
                onChange={(next) => {
                  setCycle(next)
                  setReview(null)
                }}
                discount={annualDiscountOf(catalog.plans)}
              />
            ) : undefined
          }
        />
        <div className="flex flex-col gap-3.5">
          {!plan.canChange && (
            <Alert tone="info" icon="lock">
              Só o dono do agente pode trocar o plano. Peça ao dono se este agente precisar de outro plano.
            </Alert>
          )}
          {plan.canChange && catalog && !paymentsEnabled && (
            <Alert tone="warn">{PAYMENT_UNAVAILABLE} Downgrades e cancelamento continuam disponíveis.</Alert>
          )}
          {!plan.planActive && (
            <Alert tone="warn">
              O plano <b className="font-semibold">{plan.planName}</b> não está mais no catálogo, por isso não aparece abaixo.
            </Alert>
          )}
          {catalogLoading && !catalog ? (
            <LoadingState label="Carregando planos…" rows={2} rowClassName="h-28" />
          ) : !catalog ? (
            <ErrorState
              title="Não foi possível carregar os planos."
              description={catalogError ?? undefined}
              onRetry={() => loadCatalog(true)}
            />
          ) : (
            <PlanPicker
              plans={catalog.plans}
              cycle={viewCycle}
              mode={plan.canChange ? 'change' : 'readonly'}
              current={
                plan.planActive && currentFeatures
                  ? { planKey: plan.planKey, billingCycle: plan.billingCycle, features: currentFeatures }
                  : null
              }
              onChoose={handleChoose}
              busyKey={busyKey}
              actionFor={actionFor}
              label="Planos"
              review={review ? { planKey: review.planKey, tone: reviewTone, controlsId: REVIEW_ID } : null}
            />
          )}
          {/* Uma confirmação por vez; abrir outro plano substitui esta. */}
          {review && plan.canChange && <div key={`${review.action}|${review.planKey}|${review.cycle}`}>{renderReview(review)}</div>}
        </div>
      </Card>

      <SubscriptionCard
        state={subscriptionState}
        plan={plan}
        agentId={agent.agentId}
        onCanceled={() => setPurchasesVersion((v) => v + 1)}
      />

      {/* Remontado (key) depois de cada troca ou pagamento, para mostrar a compra nova. */}
      <PurchaseHistoryCard key={purchasesVersion} agentId={agent.agentId} />
    </div>
  )
}

const PlanPage = () => {
  const selectedAgent = useAgentStore((state) => state.selectedAgent)
  const [searchParams] = useSearchParams()

  // Link antigo da criação do agente (`?agente=&assinar=&ciclo=`): segue para o checkout em página.
  const legacyPlanKey = searchParams.get(PLAN_PARAM_SUBSCRIBE)
  const legacyAgentId = Number(searchParams.get(PLAN_PARAM_AGENT))
  if (legacyPlanKey && legacyPlanKey !== FREE_PLAN_KEY && Number.isSafeInteger(legacyAgentId) && legacyAgentId > 0) {
    return (
      <Navigate
        replace
        to={checkoutUrl({
          tipo: 'assinatura',
          agente: legacyAgentId,
          plano: legacyPlanKey,
          ciclo: searchParams.get(PLAN_PARAM_CYCLE) === 'annual' ? 'annual' : 'monthly',
          origem: 'agente-novo',
        })}
      />
    )
  }

  if (!selectedAgent) {
    return (
      <div className="flex flex-col gap-5">
        <PageHeader title={TITLE} description={DESCRIPTION} />
        <NoAgentState purpose="ver e trocar o plano" />
      </div>
    )
  }

  return (
    <div className="flex flex-col gap-5">
      <PageHeader agentName={selectedAgent.name} title={TITLE} description={DESCRIPTION} />
      <PlanContent key={selectedAgent.agentId} agent={selectedAgent} />
    </div>
  )
}

export default PlanPage
