import { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { toast } from 'sonner'
import PaymentDialog from '../../components/admin/payments/PaymentDialog'
import type { SubscriptionPaymentMode } from '../../components/admin/payments/PaymentDialog'
import SubscriptionCard from '../../components/admin/payments/SubscriptionCard'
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
  annualDiscountOf,
  formatReferencePrice,
  gainedFeatures,
  isRequiresPayment,
  planDirection,
} from '../../components/admin/plans/planFormat'
import Alert from '../../components/admin/ui/Alert'
import { Card, CardHeader } from '../../components/admin/ui/Card'
import PageHeader from '../../components/admin/ui/PageHeader'
import { ErrorState, LoadingState, NoAgentState } from '../../components/admin/ui/States'
import { useConfirm } from '../../components/admin/ui/useConfirm'
import { useAgentPlan } from '../../hooks/useAgentPlan'
import { useSubscription } from '../../hooks/useSubscription'
import { PAYMENT_ERROR_CODES } from '../../types/payment'
import { useAgentStore } from '../../stores/useAgentStore'
import { usePlanStore } from '../../stores/usePlanStore'
import type { AgentInfo } from '../../types/agent'
import type { BillingCycle, PlanActionInfo, PlanInfo, RequiresPaymentInfo } from '../../types/plan'
import { FREE_PLAN_KEY } from '../../types/plan'

const TITLE = 'Plano'
const DESCRIPTION = 'O que o agente pode usar: nome e imagem, canais, Power BI, MCP e tokens do mês.'
const PAYMENT_UNAVAILABLE = 'Pagamento indisponível no momento.'

/** O que o botão de um plano faz, conforme a assinatura atual. */
type PlanAction = 'subscribe' | 'schedule' | 'cancel' | 'change'

const ACTION_LABELS: Record<PlanAction, string> = {
  subscribe: 'Assinar e pagar',
  schedule: 'Agendar troca',
  cancel: 'Cancelar assinatura',
  change: 'Escolher',
}

interface PaymentView {
  mode: SubscriptionPaymentMode
  /** Compra existente (ver pagamento / pagar agora). */
  purchaseId: number | null
  title?: string
}


/** Conteúdo da página, remontado (key) a cada troca de agente. */
const PlanContent = ({ agent }: { agent: AgentInfo }) => {
  const { plan, loading, error, preview, change, reload } = useAgentPlan(agent.agentId)
  const subscriptionState = useSubscription(agent.agentId)
  const catalog = usePlanStore((state) => state.catalog)
  const catalogLoading = usePlanStore((state) => state.loading)
  const catalogError = usePlanStore((state) => state.error)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const [searchParams, setSearchParams] = useSearchParams()
  const [cycle, setCycle] = useState<BillingCycle | null>(null)
  const [busyKey, setBusyKey] = useState<string | null>(null)
  const [purchasesVersion, setPurchasesVersion] = useState(0)
  const [payment, setPayment] = useState<PaymentView | null>(null)
  const [confirm, confirmDialog] = useConfirm()

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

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

  // Diálogo de assinatura pedido pela URL (agente criado num plano pago): só o dono, só deste agente.
  const paramPlanKey = searchParams.get(PLAN_PARAM_SUBSCRIBE)
  const paramCycle = searchParams.get(PLAN_PARAM_CYCLE)
  const paramPayment: PaymentView | null =
    plan.canChange &&
    searchParams.get(PLAN_PARAM_AGENT) === String(agent.agentId) &&
    paramPlanKey &&
    paramPlanKey !== FREE_PLAN_KEY
      ? {
          mode: {
            kind: 'subscription',
            agentId: agent.agentId,
            planKey: paramPlanKey,
            billingCycle: paramCycle === 'annual' ? 'annual' : 'monthly',
            // O agente acabou de nascer no Gratuito: não há recurso a perder.
            confirm: true,
          },
          purchaseId: null,
        }
      : null
  const shownPayment = payment ?? paramPayment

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

  const openSubscription = (planKey: string, billingCycle: BillingCycle) =>
    setPayment({ mode: { kind: 'subscription', agentId: agent.agentId, planKey, billingCycle, confirm: true }, purchaseId: null })

  const closePayment = () => {
    setPayment(null)
    if (searchParams.has(PLAN_PARAM_SUBSCRIBE) || searchParams.has(PLAN_PARAM_AGENT)) {
      const next = new URLSearchParams(searchParams)
      next.delete(PLAN_PARAM_SUBSCRIBE)
      next.delete(PLAN_PARAM_CYCLE)
      next.delete(PLAN_PARAM_AGENT)
      setSearchParams(next, { replace: true })
    }
    // A compra pendente (ou cancelada) aparece no histórico e na assinatura.
    setPurchasesVersion((v) => v + 1)
    subscriptionState.reload()
  }

  const handlePaid = async () => {
    reload()
    subscriptionState.reload()
    setPurchasesVersion((v) => v + 1)
    // As travas (menu, Telegram, WhatsApp, Power BI, MCP) dependem do agente selecionado.
    await loadAgents()
  }

  const handleCancelSubscription = async () => {
    const until = formatDateOnly(renewalDate)
    const ok = await confirm({
      title: 'Cancelar a assinatura?',
      message: `O plano ${plan.planName} continua valendo até ${until}, o fim do período já pago. Depois disso, o agente passa para o Gratuito e as configurações ficam guardadas. Nenhuma nova cobrança será feita.`,
      confirmLabel: 'Cancelar assinatura',
      cancelLabel: 'Manter assinatura',
    })
    if (!ok) return
    setBusyKey(FREE_PLAN_KEY)
    try {
      const result = await subscriptionState.cancel()
      if (result.sucesso) {
        toast.success(`Assinatura cancelada. O plano ${plan.planName} vale até ${until}.`)
        setPurchasesVersion((v) => v + 1)
      } else {
        toast.error(result.mensagem || 'Não foi possível cancelar a assinatura.')
      }
    } finally {
      setBusyKey(null)
    }
  }

  const handleChoose = async (planKey: string) => {
    if (planKey === plan.planKey && viewCycle === plan.billingCycle) return
    const action = actionOf(planKey, viewCycle)
    if (action === 'cancel') {
      await handleCancelSubscription()
      return
    }
    if (action === 'subscribe' && !paymentsEnabled) {
      toast.error(PAYMENT_UNAVAILABLE)
      return
    }

    const target = plans?.find((p) => p.key === planKey)
    const targetName = target?.name ?? planKey
    const sameKey = planKey === plan.planKey
    const cycleWord = CYCLE_LABELS[viewCycle].toLowerCase()
    const renewal = formatDateOnly(renewalDate)

    setBusyKey(planKey)
    try {
      const previewResult = await preview(planKey, viewCycle)
      if (!previewResult.sucesso || !previewResult.dados) {
        toast.error(previewResult.mensagem || 'Não foi possível consultar a troca de plano.')
        return
      }
      const lost = previewResult.dados.lostFeatures ?? []
      const gained = target && currentFeatures ? gainedFeatures(currentFeatures, target) : []
      const hasLosses = lost.length > 0
      const intro =
        action === 'subscribe'
          ? 'A troca vale quando o pagamento for confirmado. Até lá, o plano atual continua.'
          : action === 'schedule'
            ? `A troca vale a partir de ${renewal}, na renovação. Até lá, o plano atual continua e não há cobrança extra.`
            : 'A troca vale na hora.'
      const confirmLabel =
        action === 'subscribe'
          ? 'Assinar e pagar'
          : action === 'schedule'
            ? 'Agendar troca'
            : sameKey
              ? `Mudar para ${cycleWord}`
              : `Trocar para ${targetName}`

      const ok = await confirm({
        title: `${action === 'schedule' ? 'Agendar a troca para' : 'Trocar para'} o plano ${targetName}${sameKey ? ` (${cycleWord})` : ''}?`,
        message: (
          <PlanChangeSummary
            intro={intro}
            lost={lost}
            gained={gained}
            toFree={planKey === FREE_PLAN_KEY}
            fromTokens={plan.plan ? plan.plan.monthlyTokens : null}
            newMonthlyTokens={previewResult.dados.newMonthlyTokens}
            monthlyRemainingAfter={previewResult.dados.monthlyRemainingAfter}
            referencePrice={target ? formatReferencePrice(target, viewCycle) : '—'}
          />
        ),
        confirmLabel,
        tone: hasLosses ? 'danger' : 'primary',
        icon: 'card',
        iconTone: hasLosses ? undefined : 'ava',
      })
      if (!ok) return

      if (action === 'subscribe') {
        // A perda de recursos já foi confirmada acima: o diálogo assina com confirm = true.
        openSubscription(planKey, viewCycle)
        return
      }

      const result = await change(planKey, viewCycle, true)
      if (result.sucesso && result.dados) {
        if (action === 'schedule') {
          const when = result.dados.scheduled?.effectiveAt ?? renewalDate
          toast.success(`Troca agendada: o agente muda para ${targetName} em ${formatDateOnly(when)}.`)
          subscriptionState.reload()
        } else {
          toast.success(`Plano alterado para ${result.dados.planName || targetName}.`)
          await loadAgents()
          // Leitores de tela ouvem o plano novo.
          document.getElementById(CURRENT_PLAN_TITLE_ID)?.focus()
        }
        setCycle(null)
        setPurchasesVersion((v) => v + 1)
      } else if (result.erros.includes(PAYMENT_ERROR_CODES.paymentRequired) || isRequiresPayment(result.dados)) {
        // 402 `payment_required`: a troca exige pagamento (ex.: a assinatura mudou desde que a página
        // abriu). `dados` = { requiresPayment, planKey, billingCycle }.
        const required = result.dados as unknown as RequiresPaymentInfo | null
        openSubscription(required?.planKey || planKey, required?.billingCycle || viewCycle)
      } else {
        toast.error(result.mensagem || 'Não foi possível trocar o plano.')
      }
    } finally {
      setBusyKey(null)
    }
  }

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
            catalog ? <CycleToggle cycle={viewCycle} onChange={setCycle} discount={annualDiscountOf(catalog.plans)} /> : undefined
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
            />
          )}
        </div>
      </Card>

      <SubscriptionCard
        state={subscriptionState}
        plan={plan}
        onOpenPayment={(purchaseId) =>
          setPayment({
            mode: {
              kind: 'subscription',
              agentId: agent.agentId,
              planKey: subscription?.planKey ?? plan.planKey,
              billingCycle: subscription?.billingCycle ?? plan.billingCycle,
            },
            purchaseId,
            title: 'Pagamento da assinatura',
          })
        }
        onSubscribe={() => openSubscription(plan.planKey, plan.billingCycle)}
      />

      {/* Remontado (key) depois de cada troca ou pagamento, para mostrar a compra nova. */}
      <PurchaseHistoryCard key={purchasesVersion} agentId={agent.agentId} />

      {shownPayment && (
        <PaymentDialog
          mode={shownPayment.mode}
          purchaseId={shownPayment.purchaseId}
          isOwner={plan.canChange}
          title={shownPayment.title}
          onClose={closePayment}
          onPaid={handlePaid}
        />
      )}

      {confirmDialog}
    </div>
  )
}

const PlanPage = () => {
  const selectedAgent = useAgentStore((state) => state.selectedAgent)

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
