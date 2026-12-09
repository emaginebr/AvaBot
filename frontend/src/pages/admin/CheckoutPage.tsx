import { useCallback, useEffect, useRef, useState } from 'react'
import type { ReactNode } from 'react'
import { Link, useLocation, useNavigate, useNavigationType, useSearchParams } from 'react-router-dom'
import { toast } from 'sonner'
import AdminIcon from '../../components/admin/AdminIcon'
import { applyPendingPreset, clearFirstAgentWizard } from '../../lib/firstAgentWizard'
import { clearSignupPlan } from '../../lib/signupPlan'
import CheckoutConfirmStep from '../../components/admin/payments/checkout/CheckoutConfirmStep'
import CheckoutLayout from '../../components/admin/payments/checkout/CheckoutLayout'
import CheckoutMethodStep from '../../components/admin/payments/checkout/CheckoutMethodStep'
import CheckoutPackStep from '../../components/admin/payments/checkout/CheckoutPackStep'
import CheckoutPayerStep from '../../components/admin/payments/checkout/CheckoutPayerStep'
import CheckoutPaymentStep from '../../components/admin/payments/checkout/CheckoutPaymentStep'
import CheckoutPlanStep from '../../components/admin/payments/checkout/CheckoutPlanStep'
import OrderSummary from '../../components/admin/payments/checkout/OrderSummary'
import type { OrderSummaryLine, OrderSummaryTotal } from '../../components/admin/payments/checkout/OrderSummary'
import {
  CHECKOUT_PATH,
  CHECKOUT_STEPPER_ID,
  CHECKOUT_STEP_TITLE_ID,
  ORIGIN_TARGETS,
  checkoutSearch,
  exchangeNoteOf,
  exchangeRateOf,
  parseCheckoutParams,
} from '../../components/admin/payments/checkout/checkoutParams'
import type { CheckoutParams, CheckoutUrlOptions, CheckoutUrlStep } from '../../components/admin/payments/checkout/checkoutParams'
import { formatBrl, formatCardSummary, formatDateOnly, formatInteger, formatUsd } from '../../components/admin/payments/paymentFormat'
import {
  CHANGE_KIND_BADGES,
  CONSULTING_SHORT_LABEL,
  CONSULTING_TIP,
  CYCLE_LABELS,
  PLAN_TOKENS_LABEL,
  annualDiscountOf,
  formatTokenAmount,
  gainedFeatures,
  isNoChargeChange,
  isRequiresPayment,
  planChangeDate,
  planChangeNextAmount,
} from '../../components/admin/plans/planFormat'
import type { PlanChangeContext } from '../../components/admin/plans/planFormat'
import { purchaseTitleOf } from '../../components/admin/plans/purchaseFormat'
import Alert from '../../components/admin/ui/Alert'
import Button, { ButtonLink } from '../../components/admin/ui/Button'
import InfoTooltip from '../../components/admin/ui/InfoTooltip'
import type { KeyValueItem } from '../../components/admin/ui/KeyValueList'
import PageHeader from '../../components/admin/ui/PageHeader'
import Skeleton from '../../components/admin/ui/Skeleton'
import { ErrorState, LoadingState } from '../../components/admin/ui/States'
import StatusBadge from '../../components/admin/ui/StatusBadge'
import Stepper from '../../components/admin/ui/Stepper'
import type { StepperStep } from '../../components/admin/ui/Stepper'
import { useAgentPlan } from '../../hooks/useAgentPlan'
import { REFUSED_MESSAGE, useCheckout } from '../../hooks/useCheckout'
import type { CheckoutMethodError, CheckoutMode } from '../../hooks/useCheckout'
import { useSavedCard } from '../../hooks/useSavedCard'
import { useSubscription } from '../../hooks/useSubscription'
import { useAgentStore } from '../../stores/useAgentStore'
import { usePlanStore } from '../../stores/usePlanStore'
import type { AgentInfo } from '../../types/agent'
import { PAYMENT_ERROR_CODES, PAYMENT_METHODS, PAYMENT_METHOD_LABELS } from '../../types/payment'
import type { BillingCycle, PlanPreviewInfo } from '../../types/plan'
import { FREE_PLAN_KEY } from '../../types/plan'

const DESCRIPTION = 'Pagamento no próprio painel. Nenhuma página externa é aberta.'
const CYCLE_WORDS: Record<BillingCycle, string> = { monthly: 'mensal', annual: 'anual' }
const PREVIEW_FAILURE = 'Não foi possível consultar a troca de plano.'
/** Feature 035: mínimo de cobrança quando o catálogo não o informa. */
const DEFAULT_MINIMUM_CHARGE = 5

type WizardStep = 'plano' | 'pacote' | 'pagador' | 'forma' | 'confirmar' | 'pagamento'

interface HistoryState {
  /** Quantas entradas do wizard há antes desta (para o "Voltar" do navegador sair do wizard). */
  checkoutDepth?: number
}

const prefersReducedMotion = () => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false

/**
 * Feature 036: cabeçalho compacto da etapa 3 do wizard do primeiro agente (`origem=primeiro-agente`),
 * no lugar do `PageHeader`: "Voltar aos planos", o título e "Agente {nome} · pagamento no próprio painel".
 */
const FirstAgentHeader = ({
  title,
  agentName,
  back,
  backDisabled,
}: {
  title: ReactNode
  agentName?: string
  back: { to: string; label: string }
  backDisabled: boolean
}) => {
  const backClass = 'mb-2 inline-flex min-h-9 items-center gap-1.5 rounded-lg pr-1 text-[13px] font-medium text-ava-700'
  return (
    <div>
      {backDisabled ? (
        <span aria-disabled="true" className={`${backClass} cursor-not-allowed opacity-50`}>
          <AdminIcon name="back" className="h-4 w-4" />
          {back.label}
        </span>
      ) : (
        <Link
          to={back.to}
          className={`${backClass} hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-ava-600`}
        >
          <AdminIcon name="back" className="h-4 w-4" />
          {back.label}
        </Link>
      )}
      <h1 className="m-0 font-brand text-[26px] leading-[1.12] font-semibold tracking-[-0.025em] [overflow-wrap:anywhere] text-ink md:text-[28px]">
        {title}
      </h1>
      <p className="mt-1.5 mb-0 text-sm text-ink-2">
        {agentName ? (
          <>
            Agente <b className="font-semibold text-ink">{agentName}</b> ·{' '}
          </>
        ) : null}
        pagamento no próprio painel, sem abrir outra página.
      </p>
    </div>
  )
}

/** Página com o cabeçalho do checkout (estados de guarda e carregamento). */
const Frame = ({
  title,
  agentName,
  back,
  backDisabled = false,
  firstAgent = false,
  children,
}: {
  title: ReactNode
  agentName?: string
  back: { to: string; label: string }
  backDisabled?: boolean
  /** Feature 036: etapa 3 do wizard do primeiro agente (cabeçalho compacto). */
  firstAgent?: boolean
  children: ReactNode
}) => (
  <div className="flex flex-col gap-5">
    {firstAgent ? (
      <FirstAgentHeader title={title} agentName={agentName} back={back} backDisabled={backDisabled} />
    ) : (
      <PageHeader backTo={back} backDisabled={backDisabled} agentName={agentName} title={title} description={DESCRIPTION} />
    )}
    {children}
  </div>
)

/** Erro de guarda com o botão de volta (spec §2.4). */
const GuardError = ({ title, back }: { title: string; back: { to: string; label: string } }) => (
  <div className="flex flex-col items-center gap-3">
    <ErrorState title={title} className="w-full" />
    <ButtonLink to={back.to} icon="back">
      {back.label}
    </ButtonLink>
  </div>
)

const StepperSkeleton = () => (
  <div className="flex items-center gap-3 rounded-2xl border border-gray-200 bg-white p-4 shadow-card md:px-6" aria-hidden="true">
    {[0, 1, 2, 3].map((i) => (
      <span key={i} className="flex flex-1 items-center gap-3 last:flex-none">
        <Skeleton className="h-8 w-8 rounded-full" />
        {i < 3 && <Skeleton className="h-0.5 flex-1" />}
      </span>
    ))}
  </div>
)

// ============================================================================================
// Wizard (agente válido e selecionado, ou retomada de uma compra)
// ============================================================================================

interface WizardProps {
  agent: AgentInfo
  params: CheckoutParams
}

const CheckoutWizard = ({ agent, params }: WizardProps) => {
  const navigate = useNavigate()
  const location = useLocation()
  const navigationType = useNavigationType()
  const { plan, loading: planLoading, error: planError, preview, change, reload: reloadPlan } = useAgentPlan(agent.agentId)
  const catalog = usePlanStore((state) => state.catalog)
  const catalogError = usePlanStore((state) => state.error)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const loadAgents = useAgentStore((state) => state.loadAgents)

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  const { tipo, planKey, cycle, tokens, purchaseId, origin } = params
  const originTarget = ORIGIN_TARGETS[origin]
  const isTokens = tipo === 'tokens'
  const isSubscription = tipo === 'assinatura'
  const depth = (location.state as HistoryState | null)?.checkoutDepth ?? 0

  // ---------- Catálogo e plano ----------

  const targetPlan = isSubscription ? catalog?.plans.find((p) => p.key === planKey) : undefined
  const packPrice = isTokens && tokens != null ? catalog?.tokenPackPrices?.find((p) => p.tokens === tokens) : undefined
  const packInCatalog = isTokens && tokens != null && Boolean(catalog?.tokenPacks.includes(tokens))
  const paymentsEnabled = Boolean(catalog?.payments?.enabled)
  const availableMethods = paymentsEnabled ? PAYMENT_METHODS.filter((m) => catalog?.payments?.methods?.includes(m)) : []
  const isOwner = Boolean(plan?.canChange)
  const currentFeatures = plan?.plan ?? catalog?.plans.find((p) => p.key === plan?.planKey) ?? agent.features ?? null
  const sameKey = plan != null && planKey === plan.planKey
  const monthlyToAnnual = sameKey && plan?.billingCycle === 'monthly' && cycle === 'annual'
  const planName = targetPlan?.name ?? planKey ?? plan?.planName ?? 'Plano'

  // ---------- Preview da troca (passo 1 da assinatura) ----------

  // Feature 035: o Gratuito também consulta a prévia (cancelar plano pago, sem cobrança).
  const needsPreview = isSubscription && targetPlan != null && isOwner
  const [previewRun, setPreviewRun] = useState(0)
  const previewKey = `${planKey}|${cycle}|${previewRun}`
  const [previewState, setPreviewState] = useState<{ key: string; data: PlanPreviewInfo | null; error: string | null } | null>(null)

  // Só antes da cobrança; depois dela, o preview já consultado continua valendo ("Gerar novo PIX").
  const previewWanted = needsPreview && purchaseId == null
  useEffect(() => {
    if (!previewWanted || !planKey) return
    let alive = true
    preview(planKey, cycle).then((result) => {
      if (!alive) return
      setPreviewState(
        result.sucesso && result.dados
          ? { key: previewKey, data: result.dados, error: null }
          : { key: previewKey, data: null, error: result.mensagem || PREVIEW_FAILURE },
      )
    })
    return () => {
      alive = false
    }
  }, [previewWanted, planKey, cycle, previewKey, preview])

  const currentPreview = previewState?.key === previewKey ? previewState : null
  const lost = currentPreview?.data?.lostFeatures ?? []
  const hasLosses = lost.length > 0

  // Feature 035: o tipo da troca vem da prévia. `chargeNow` decide se há etapa de pagamento.
  const previewData = isSubscription ? (currentPreview?.data ?? null) : null
  const changeKind = previewData?.changeKind ?? null
  const noCharge = isNoChargeChange(previewData)
  const changeContext: PlanChangeContext | null =
    previewData && plan && targetPlan
      ? {
          preview: previewData,
          targetName: targetPlan.name,
          targetCycle: cycle,
          currentName: plan.planName,
          currentCycle: plan.billingCycle,
          periodEnd: plan.expiresOn ?? plan.renewsAt,
        }
      : null
  const changeDate = changeContext ? planChangeDate(changeContext) : null
  const chargePreview = previewData?.chargeNow ? previewData : null
  const kindBadge = previewData ? CHANGE_KIND_BADGES[previewData.changeKind] : null

  // Confirmação de perda de recursos: só em memória, presa ao plano e ao ciclo (trocar o ciclo desmarca).
  const confirmKey = `${planKey}|${cycle}`
  const [confirmedKey, setConfirmedKey] = useState<string | null>(null)
  const confirmed = confirmedKey === confirmKey
  const [confirmationError, setConfirmationError] = useState(false)
  const confirmOk = !hasLosses || confirmed

  // ---------- Navegação ----------

  const baseOptions: CheckoutUrlOptions = {
    tipo,
    agente: agent.agentId,
    plano: isSubscription ? planKey : null,
    ciclo: isSubscription ? cycle : null,
    tokens: isTokens ? tokens : null,
    origem: origin,
  }
  const urlOf = (options: Partial<CheckoutUrlOptions>) => `${CHECKOUT_PATH}?${checkoutSearch({ ...baseOptions, ...options })}`

  /** Troca de passo com `push`: o "Voltar" do navegador volta um passo. */
  const goToStep = (step: CheckoutUrlStep) =>
    navigate(urlOf({ passo: step }), { state: { checkoutDepth: depth + 1 } satisfies HistoryState })

  /** Muda parâmetros sem criar entrada no histórico (ciclo, pacote). */
  const replaceParams = (options: Partial<CheckoutUrlOptions>) =>
    navigate(urlOf({ passo: params.step, ...options }), { replace: true, state: location.state })

  const [charged, setCharged] = useState(false)

  const onPaid = useCallback(() => {
    reloadPlan()
    // As travas (menu, Telegram, WhatsApp, Power BI, MCP) dependem do agente selecionado.
    void loadAgents()
  }, [reloadPlan, loadAgents])

  const mode: CheckoutMode | null =
    isTokens && tokens != null
      ? { kind: 'tokens', agentId: agent.agentId, tokens }
      : isSubscription && planKey
        ? { kind: 'subscription', agentId: agent.agentId, planKey, billingCycle: cycle, confirm: confirmOk }
        : null

  // Feature 034: cartão salvo só para o dono e só antes da cobrança (FR-009).
  const savedCardState = useSavedCard(purchaseId == null && isOwner)

  const checkout = useCheckout({
    mode,
    purchaseId,
    loadBilling: purchaseId == null && isOwner,
    savedCard: savedCardState.card,
    onSavedCardChanged: savedCardState.reload,
    onPurchase: (id) => {
      setCharged(true)
      // A cobrança existe: os passos 1 a 3 travam e a URL passa a ser `?compra=` (replace).
      navigate(urlOf({ compra: id }), { replace: true, state: { checkoutDepth: depth } satisfies HistoryState })
    },
    onConfirmationRequired: () => {
      setConfirmedKey(null)
      setConfirmationError(true)
      // O preview em memória pode estar velho (a API viu perdas): consulta de novo.
      setPreviewRun((r) => r + 1)
      goToStep(isTokens ? 'pacote' : 'plano')
    },
    onPaid,
  })
  const paymentCheckout = checkout.checkout

  // ---------- Passo atual ----------

  const firstStep: 'plano' | 'pacote' = isTokens ? 'pacote' : 'plano'
  const urlStep: WizardStep =
    params.step === firstStep ||
    params.step === 'pagador' ||
    params.step === 'forma' ||
    (isSubscription && params.step === 'confirmar')
      ? params.step
      : firstStep

  let step: WizardStep = urlStep
  if (purchaseId != null) step = 'pagamento'
  else if (step !== firstStep && needsPreview && currentPreview && (currentPreview.error || (hasLosses && !confirmed))) {
    // Recarregou em "forma" sem a confirmação em memória (ou o preview falhou): volta ao passo 1.
    step = firstStep
  } else if (step === 'confirmar' && previewData && !noCharge) {
    // Feature 035: a troca tem cobrança agora (ou é o plano atual): não há confirmação sem pagamento.
    step = firstStep
  } else if ((step === 'pagador' || step === 'forma') && noCharge) step = 'confirmar'
  else if (step === 'forma' && checkout.billingLoaded && !checkout.hasCpfCnpj) step = 'pagador'
  else if (step === 'pagador' && checkout.billingLoaded && checkout.profileHasCpfCnpj) step = 'forma'

  const stepReady =
    step === 'pagamento' ||
    step === firstStep ||
    (step === 'confirmar'
      ? currentPreview != null
      : checkout.billingLoaded &&
        (!needsPreview || currentPreview != null) &&
        // Feature 034: o passo 3 espera o cartão salvo, para não trocar o formulário pelo cartão na frente do usuário.
        (step !== 'forma' || !isOwner || savedCardState.loaded))

  // A URL acompanha o passo resolvido pelas guardas.
  const resolvedUrlStep = step === 'pagamento' ? null : step
  useEffect(() => {
    if (purchaseId != null || !stepReady || resolvedUrlStep == null) return
    if (resolvedUrlStep !== (params.step ?? firstStep)) {
      navigate(`${CHECKOUT_PATH}?${checkoutSearch({ ...baseOptions, passo: resolvedUrlStep })}`, {
        replace: true,
        state: location.state,
      })
    }
    // baseOptions vem dos mesmos parâmetros listados.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [purchaseId, stepReady, resolvedUrlStep, params.step, firstStep, navigate, location.state])

  // Recusa assíncrona do cartão numa compra deste checkout: volta ao passo 3 com o erro.
  const refusedFresh = purchaseId != null && checkout.fresh && paymentCheckout?.status === 'refused'
  useEffect(() => {
    if (!refusedFresh) return
    navigate(`${CHECKOUT_PATH}?${checkoutSearch({ ...baseOptions, passo: 'forma' })}`, {
      replace: true,
      state: { checkoutDepth: depth } satisfies HistoryState,
    })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [refusedFresh])

  // Depois da cobrança, o "Voltar" do navegador sai do wizard (spec §11, item 3).
  useEffect(() => {
    if (navigationType !== 'POP' || !charged || purchaseId != null) return
    const back = depth + 1
    const index = (window.history.state as { idx?: number } | null)?.idx ?? 0
    if (index >= back) navigate(-back)
    else navigate(originTarget.back.to, { replace: true })
  }, [location.key, navigationType, charged, purchaseId, depth, navigate, originTarget.back.to])

  // ---------- Feature 035: troca sem cobrança agora (passo "confirmar") ----------

  const [scheduling, setScheduling] = useState(false)
  const [scheduleError, setScheduleError] = useState<string | null>(null)

  /** Agenda o downgrade (ou a troca para mensal) ou cancela o plano pago: `PUT agents/{id}/plan`, sem pagamento. */
  const confirmNoCharge = async () => {
    if (!planKey || !changeContext || scheduling) return
    const kind = changeContext.preview.changeKind
    const isCancel = kind === 'cancel'
    const failure = isCancel ? 'Não foi possível cancelar o plano.' : 'Não foi possível agendar a troca.'
    setScheduling(true)
    setScheduleError(null)
    try {
      const result = await change(planKey, cycle, true)
      if (result.sucesso && result.dados) {
        if (isCancel) {
          toast.success(`Assinatura cancelada. O plano ${changeContext.currentName} vale até ${changeDate ?? 'o fim do período'}.`)
        } else {
          const when = result.dados.scheduled?.effectiveAt ? formatDateOnly(result.dados.scheduled.effectiveAt) : changeDate
          const target = sameKey ? `${planName} (${CYCLE_WORDS[cycle]})` : planName
          toast.success(`Troca agendada: o agente muda para ${target} em ${when ?? 'o fim do período'}.`)
        }
        navigate('/admin/plan', { replace: true })
        return
      }
      if (result.erros.includes(PAYMENT_ERROR_CODES.confirmationRequired)) {
        // A API viu recursos a desligar que a prévia não mostrou: volta ao passo 1 com a confirmação.
        setConfirmedKey(null)
        setConfirmationError(true)
        setPreviewRun((r) => r + 1)
        goToStep('plano')
        return
      }
      if (result.erros.includes(PAYMENT_ERROR_CODES.paymentRequired) || isRequiresPayment(result.dados)) {
        // A troca passou a exigir pagamento (a assinatura mudou): a prévia nova leva ao fluxo de pagamento.
        setPreviewRun((r) => r + 1)
      }
      setScheduleError(result.mensagem || failure)
    } finally {
      setScheduling(false)
    }
  }

  // Saída com envio em andamento.
  const sending = checkout.busy || scheduling
  useEffect(() => {
    if (!sending) return
    const handler = (event: BeforeUnloadEvent) => event.preventDefault()
    window.addEventListener('beforeunload', handler)
    return () => window.removeEventListener('beforeunload', handler)
  }, [sending])

  // Foco no título do passo e rolagem até as etapas a cada troca (spec §9).
  const methodErrorRef = useRef<CheckoutMethodError | null>(null)
  useEffect(() => {
    methodErrorRef.current = checkout.methodError
  })
  const focusKey = `${step}|${stepReady}|${step === 'pagamento' ? (paymentCheckout?.status ?? 'carregando') : ''}`
  const firstFocusRef = useRef(true)
  useEffect(() => {
    if (firstFocusRef.current) {
      firstFocusRef.current = false
      return
    }
    const stepper = document.getElementById(CHECKOUT_STEPPER_ID)
    if (stepper) {
      const top = stepper.getBoundingClientRect().top + window.scrollY - 16
      if (top < window.scrollY) window.scrollTo({ top, behavior: prefersReducedMotion() ? 'auto' : 'smooth' })
    }
    // Depois de uma recusa do cartão, o foco vai para o número.
    const refused = step === 'forma' && methodErrorRef.current?.message === REFUSED_MESSAGE
    const target = refused ? document.getElementById('checkout-cartao-number') : document.getElementById(CHECKOUT_STEP_TITLE_ID)
    ;(target ?? document.getElementById(CHECKOUT_STEP_TITLE_ID))?.focus({ preventScroll: true })
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [focusKey])

  // Detalhes da assinatura paga ("Próxima cobrança" só se a API devolver).
  const paidSubscription = useSubscription(isSubscription && paymentCheckout?.status === 'paid' ? agent.agentId : null)

  // Feature 036: no wizard do primeiro agente, a imagem pronta escolhida na etapa 1 só é aceita
  // num plano com "Nome e imagem"; com o pagamento confirmado, é gravada agora.
  const paymentPaid = paymentCheckout?.status === 'paid'
  const presetAppliedRef = useRef(false)
  useEffect(() => {
    if (origin !== 'primeiro-agente' || !paymentPaid || presetAppliedRef.current) return
    presetAppliedRef.current = true
    void applyPendingPreset().then(() => loadAgents())
  }, [origin, paymentPaid, loadAgents])

  /** Feature 036: fim do wizard do primeiro agente ("Ir para o painel"). */
  const finishFirstAgent = (status: string | null) => {
    clearSignupPlan()
    clearFirstAgentWizard()
    if (status === 'paid') toast.success(`Tudo pronto! Seu plano ${planName} está ativo.`)
  }

  // ---------- Textos e resumo ----------

  const tokensText = tokens != null ? `${formatInteger(tokens)} tokens` : 'tokens'
  // Feature 036: etapa 3 do wizard do primeiro agente.
  const firstAgent = origin === 'primeiro-agente'
  const title =
    firstAgent && isSubscription
      ? `Pagamento do plano ${planName} (${CYCLE_WORDS[cycle]})`
      : purchaseId != null
      ? tipo == null
        ? 'Pagamento'
        : purchaseTitleOf({ type: isTokens ? 'token_pack' : 'upgrade', tokens, toPlan: planName, fromPlan: null })
      : isTokens
        ? `Comprar ${tokensText}`
        : noCharge && changeKind === 'cancel'
          ? 'Cancelar plano'
          : noCharge && changeKind === 'to_monthly'
            ? `Mudar ${planName} para mensal`
            : noCharge
              ? `Trocar para ${planName} (${CYCLE_WORDS[cycle]})`
              : monthlyToAnnual
                ? `Mudar ${planName} para anual`
                : `Assinar ${planName} (${CYCLE_WORDS[cycle]})`

  const planAmount = targetPlan ? (cycle === 'annual' ? targetPlan.annualTotalPrice : targetPlan.monthlyPrice) : null
  // Feature 035: o total vem da prévia (com o crédito); o servidor recalcula na cobrança.
  const amount =
    paymentCheckout?.amount ?? (isTokens ? (packPrice?.priceBrl ?? null) : chargePreview ? chargePreview.totalAmount : planAmount)

  const summaryLines: OrderSummaryLine[] = []
  if (isSubscription && noCharge && plan) {
    // Feature 035 (design §5.3): "Resumo da troca", sem cobrança agora.
    summaryLines.push({ label: 'Plano atual', value: `${plan.planName} (${CYCLE_WORDS[plan.billingCycle]})` })
    summaryLines.push({
      label: 'Novo plano',
      value: changeKind === 'cancel' ? planName : `${planName} (${CYCLE_WORDS[cycle]})`,
    })
    if (changeDate) summaryLines.push({ label: 'Muda em', value: changeDate, numeric: true })
    if (changeKind !== 'cancel' && previewData) {
      summaryLines.push({
        label: 'Próxima cobrança',
        value: `${formatBrl(planChangeNextAmount(previewData))}${changeDate ? ` em ${changeDate}` : ''}`,
        numeric: true,
      })
    }
  } else if (isSubscription && chargePreview) {
    // Feature 035 (design §4.1): preço cheio, crédito do plano atual e o total a pagar.
    summaryLines.push({ label: `${planName} (${CYCLE_WORDS[cycle]})`, value: formatBrl(chargePreview.listAmount), numeric: true })
    if (chargePreview.prorationCredit > 0) {
      summaryLines.push({
        label: `Crédito do plano atual (${chargePreview.prorationDays} de ${chargePreview.prorationPeriodDays} dias não usados)`,
        value: (
          <>
            <span aria-hidden="true">−&nbsp;</span>
            <span className="sr-only">menos </span>
            {formatBrl(chargePreview.prorationCredit)}
          </>
        ),
        numeric: true,
        tone: 'credit',
      })
    }
    if (targetPlan?.consulting) {
      summaryLines.push({
        label: 'Consultoria',
        value: (
          <span className="inline-flex items-center gap-1">
            {CONSULTING_SHORT_LABEL}
            <InfoTooltip label={CONSULTING_SHORT_LABEL}>{CONSULTING_TIP}</InfoTooltip>
          </span>
        ),
      })
    }
    if (purchaseId == null) summaryLines.push({ label: 'Vale a partir de', value: 'Confirmação do pagamento' })
  } else if (isSubscription) {
    summaryLines.push({ label: 'Plano', value: planName })
    summaryLines.push({ label: 'Ciclo', value: CYCLE_LABELS[cycle] })
    if (targetPlan) {
      summaryLines.push({
        label: PLAN_TOKENS_LABEL,
        value: targetPlan.monthlyTokens > 0 ? formatTokenAmount(targetPlan.monthlyTokens) : 'Sem tokens incluídos',
      })
      if (targetPlan.consulting) {
        summaryLines.push({
          label: 'Consultoria',
          value: (
            <span className="inline-flex items-center gap-1">
              {CONSULTING_SHORT_LABEL}
              <InfoTooltip label={CONSULTING_SHORT_LABEL}>{CONSULTING_TIP}</InfoTooltip>
            </span>
          ),
        })
      }
    }
    if (purchaseId == null) summaryLines.push({ label: 'Vale a partir de', value: 'Confirmação do pagamento' })
  } else if (isTokens) {
    summaryLines.push({ label: 'Pacote', value: tokensText })
    if (packPrice && packPrice.priceUsd > 0) {
      summaryLines.push({ label: 'Preço em dólar', value: formatUsd(packPrice.priceUsd), numeric: true })
      summaryLines.push({ label: 'Cotação', value: formatBrl(exchangeRateOf(packPrice)), numeric: true })
    }
  }
  if (purchaseId != null) summaryLines.push({ label: 'Pedido', value: `#${purchaseId}`, numeric: true })

  const minimumCharge = catalog?.payments?.minimumChargeBrl || DEFAULT_MINIMUM_CHARGE
  const total: OrderSummaryTotal =
    isSubscription && noCharge && previewData
      ? {
          label: 'Cobrança agora',
          amount: 0,
          note: changeKind === 'cancel' ? 'Não há novas cobranças.' : changeDate ? `A cobrança do ${planName} é gerada em ${changeDate}.` : null,
        }
      : isSubscription && chargePreview
        ? {
            label: 'Total a pagar',
            amount,
            note: `As próximas cobranças serão de ${formatBrl(planChangeNextAmount(chargePreview))}${cycle === 'annual' ? ' por ano' : ''}.`,
            minimumNote: chargePreview.minimumApplied ? `O valor mínimo de cobrança é ${formatBrl(minimumCharge)}.` : null,
          }
        : {
            amount,
            unit: isSubscription ? (cycle === 'annual' ? 'por ano' : 'por mês') : null,
            note: isTokens
              ? exchangeNoteOf(packPrice)
              : isSubscription && targetPlan
                ? cycle === 'annual'
                  ? `Equivale a ${formatBrl(targetPlan.annualMonthlyPrice)} por mês`
                  : 'Renova a cada 30 dias até você cancelar.'
                : null,
          }

  const activeMethod =
    checkout.method && availableMethods.includes(checkout.method) ? checkout.method : (availableMethods[0] ?? null)
  const summaryMethod = step === 'pagamento' ? (paymentCheckout?.method ?? null) : step === 'forma' ? activeMethod : null
  const compactItem = isTokens
    ? tokensText
    : isSubscription
      ? [kindBadge?.label, planName, CYCLE_WORDS[cycle]].filter(Boolean).join(' · ')
      : `Pedido #${purchaseId}`
  const summaryLoading = !catalog && purchaseId == null
  const summaryBadge = kindBadge ? <StatusBadge tone={kindBadge.tone} icon={kindBadge.icon} label={kindBadge.label} /> : undefined
  const summaryTitle = noCharge ? 'Resumo da troca' : undefined
  const summary = {
    full: (
      <OrderSummary
        variant="full"
        lines={summaryLines}
        total={total}
        method={summaryMethod}
        card={paymentCheckout?.card}
        loading={summaryLoading}
        title={summaryTitle}
        badge={summaryBadge}
        showPrivacy={!noCharge}
      />
    ),
    compact: (
      <OrderSummary
        variant="compact"
        lines={summaryLines}
        total={total}
        method={summaryMethod}
        card={paymentCheckout?.card}
        loading={summaryLoading}
        compactItem={compactItem}
        badge={summaryBadge}
        showPrivacy={!noCharge}
      />
    ),
  }

  // ---------- Guardas e carregamento ----------

  const frame = (content: ReactNode) => (
    <Frame title={title} agentName={agent.name} back={originTarget.back} backDisabled={sending} firstAgent={firstAgent}>
      {content}
    </Frame>
  )
  const backToPlan = { to: '/admin/plan', label: 'Voltar para o plano' }

  if (planLoading || (!catalog && !catalogError)) {
    return frame(
      <>
        <StepperSkeleton />
        <CheckoutLayout summary={summary}>
          <LoadingState
            rows={3}
            rowClassName="h-16"
            label={purchaseId != null ? 'Consultando o pagamento…' : 'Preparando o pagamento…'}
          />
        </CheckoutLayout>
      </>,
    )
  }
  if (planError || !plan) {
    return frame(<ErrorState title="Não foi possível carregar o plano." description={planError ?? undefined} onRetry={reloadPlan} />)
  }
  if (!catalog) {
    return frame(
      <ErrorState title="Não foi possível carregar os planos." description={catalogError ?? undefined} onRetry={() => loadCatalog(true)} />,
    )
  }
  if (purchaseId == null) {
    if (!isOwner) {
      return frame(
        <Alert
          tone="info"
          icon="lock"
          action={
            <ButtonLink to="/admin/plan" size="sm">
              {backToPlan.label}
            </ButtonLink>
          }
        >
          Só o dono do agente pode pagar, trocar o cartão ou cancelar.
        </Alert>,
      )
    }
    // Feature 035: o Gratuito só entra no wizard para cancelar o plano pago (ou como o plano atual).
    if (
      isSubscription &&
      (!targetPlan || (planKey === FREE_PLAN_KEY && changeKind != null && changeKind !== 'cancel' && changeKind !== 'current'))
    ) {
      return frame(<GuardError title="Este plano não está disponível para assinatura." back={backToPlan} />)
    }
    if (isTokens && !packInCatalog) {
      return frame(<GuardError title="Este pacote não está disponível." back={originTarget.done} />)
    }
  }

  // ---------- Etapas ----------

  const paid = paymentCheckout?.status === 'paid'
  // Feature 035 (design D4): sem cobrança agora, o wizard tem 2 passos (Plano e Confirmar).
  const steps: StepperStep[] = noCharge
    ? [
        { id: 'plano', label: 'Plano', title: 'Plano e ciclo' },
        { id: 'confirmar', label: 'Confirmar', title: changeKind === 'cancel' ? 'Cancelar plano' : 'Confirmar troca' },
      ]
    : [
        { id: firstStep, label: isTokens ? 'Pacote' : 'Plano', title: isTokens ? 'Pacote de tokens' : 'Plano e ciclo' },
        { id: 'pagador', label: 'Pagador', title: 'Dados do pagador', hint: checkout.profileHasCpfCnpj ? 'Já informado' : undefined },
        {
          id: 'forma',
          label: 'Forma de pagamento',
          hint: step === 'pagamento' && paymentCheckout?.method ? PAYMENT_METHOD_LABELS[paymentCheckout.method] : undefined,
        },
        { id: 'pagamento', label: 'Pagamento' },
      ]
  const order: WizardStep[] = noCharge ? ['plano', 'confirmar'] : [firstStep, 'pagador', 'forma', 'pagamento']
  const stepIndex = order.indexOf(step)
  const completed: string[] = order.slice(0, Math.max(0, stepIndex))
  if (!noCharge && checkout.profileHasCpfCnpj && !completed.includes('pagador')) completed.push('pagador')
  if (paid) completed.push('pagamento')
  const navigable = purchaseId != null ? [] : completed.filter((id) => id !== 'pagamento' && (id !== 'pagador' || !checkout.profileHasCpfCnpj))
  const stepTitle = steps[stepIndex]?.title ?? steps[stepIndex]?.label ?? ''

  const stepper = (
    <>
      <div aria-live="polite" className="sr-only">
        {`Passo ${stepIndex + 1} de ${steps.length}: ${stepTitle}`}
      </div>
      <Stepper
        id={CHECKOUT_STEPPER_ID}
        steps={steps}
        current={step}
        completed={completed}
        navigable={navigable}
        onSelect={(id) => goToStep(id as CheckoutUrlStep)}
        disabled={sending}
      />
    </>
  )

  const backFromMethod = () => goToStep(checkout.profileHasCpfCnpj ? firstStep : 'pagador')
  const continueFromFirst = () => {
    setConfirmationError(false)
    if (noCharge) {
      setScheduleError(null)
      goToStep('confirmar')
      return
    }
    // Sem o perfil ainda carregado, vai para "forma": a guarda manda para "pagador" se faltar o CPF/CNPJ.
    goToStep(checkout.billingLoaded && !checkout.hasCpfCnpj ? 'pagador' : 'forma')
  }
  const restart = () => navigate(urlOf({ passo: 'forma' }), { state: { checkoutDepth: depth + 1 } satisfies HistoryState })

  let content: ReactNode
  if (!stepReady) {
    content = <LoadingState rows={3} rowClassName="h-16" label="Preparando o pagamento…" />
  } else if (step === 'plano' && targetPlan) {
    content = (
      <CheckoutPlanStep
        plan={targetPlan}
        cycle={cycle}
        cycleFixed={sameKey}
        discount={annualDiscountOf(catalog.plans)}
        onCycleChange={(next) => replaceParams({ ciclo: next })}
        preview={{
          loading: needsPreview && currentPreview == null,
          error: currentPreview?.error ?? null,
          data: currentPreview?.data ?? null,
          retry: () => setPreviewRun((r) => r + 1),
        }}
        context={changeContext}
        gained={currentFeatures ? gainedFeatures(currentFeatures, targetPlan) : []}
        fromTokens={plan.plan ? plan.plan.monthlyTokens : null}
        confirmed={confirmed}
        onConfirmedChange={(value) => {
          setConfirmedKey(value ? confirmKey : null)
          if (value) setConfirmationError(false)
        }}
        confirmationError={confirmationError}
        newAgent={origin === 'agente-novo'}
        paymentsEnabled={paymentsEnabled}
        cancelTo={originTarget.back.to}
        onContinue={continueFromFirst}
      />
    )
  } else if (step === 'confirmar' && changeContext) {
    content = (
      <CheckoutConfirmStep
        context={changeContext}
        lost={lost}
        fromTokens={plan.plan ? plan.plan.monthlyTokens : null}
        sending={scheduling}
        error={scheduleError}
        onBack={() => goToStep('plano')}
        onConfirm={() => void confirmNoCharge()}
      />
    )
  } else if (step === 'pacote' && tokens != null) {
    content = (
      <CheckoutPackStep
        packs={catalog.tokenPacks}
        priceOf={(t) => catalog.tokenPackPrices?.find((p) => p.tokens === t)}
        tokens={tokens}
        onSelect={(next) => replaceParams({ tokens: next })}
        paymentsEnabled={paymentsEnabled}
        cancelTo={originTarget.back.to}
        onContinue={continueFromFirst}
      />
    )
  } else if (step === 'pagador') {
    content = (
      <CheckoutPayerStep
        value={checkout.payerCpfCnpj}
        onChange={checkout.changePayer}
        error={checkout.payerError}
        saving={checkout.savingPayer}
        onSubmit={async () => {
          if (await checkout.submitPayer()) goToStep('forma')
        }}
        onBack={() => goToStep(firstStep)}
      />
    )
  } else if (step === 'forma') {
    const packBlocked =
      isTokens && packPrice != null && !packPrice.available ? (packPrice.unavailableReason ?? 'Pacote indisponível para pagamento.') : null
    content = (
      <CheckoutMethodStep
        kind={isTokens ? 'tokens' : 'subscription'}
        paymentsEnabled={paymentsEnabled}
        available={availableMethods}
        activeMethod={activeMethod}
        onChoose={checkout.chooseMethod}
        error={checkout.methodError}
        onRetry={() => checkout.retry(activeMethod)}
        blockedReason={packBlocked}
        amount={amount}
        starting={checkout.starting}
        cardBusy={checkout.cardBusy}
        payerCpfCnpj={checkout.payerCpfCnpj}
        onStartCharge={(m) => void checkout.startCharge(m)}
        onSubmitCard={checkout.submitCard}
        onBack={backFromMethod}
        savedCard={savedCardState.card}
        usingSavedCard={checkout.usingSavedCard}
        onUseOtherCard={checkout.chooseOtherCard}
        onUseSavedCard={checkout.chooseSavedCard}
        onPayWithSavedCard={() => void checkout.payWithSavedCard()}
        saveCard={checkout.saveCard}
        onSaveCardChange={checkout.setSaveCard}
      />
    )
  } else {
    const subscriptionInfo = paidSubscription.subscription
    const paidDetails: KeyValueItem[] | null = isSubscription
      ? [
          { label: 'Plano', value: `${planName}, ${CYCLE_WORDS[cycle]}` },
          ...(subscriptionInfo?.nextDueDate
            ? [{ label: 'Próxima cobrança', value: formatDateOnly(subscriptionInfo.nextDueDate), numeric: true }]
            : []),
          ...(paymentCheckout?.method
            ? [
                {
                  label: 'Forma de pagamento',
                  value:
                    paymentCheckout.method === 'credit_card' && paymentCheckout.card
                      ? formatCardSummary(paymentCheckout.card)
                      : PAYMENT_METHOD_LABELS[paymentCheckout.method],
                },
              ]
            : []),
        ]
      : null
    content = (
      <CheckoutPaymentStep
        key={purchaseId ?? 'sem-compra'}
        checkout={checkout}
        isOwner={isOwner}
        canRestart={mode != null && (isTokens ? packInCatalog : targetPlan != null && planKey !== FREE_PLAN_KEY)}
        onRestart={restart}
        done={originTarget.done}
        historyTo={origin === 'compras' ? '/admin/purchases' : '/admin/plan#plano-historico'}
        paidMessage={
          isTokens
            ? `${tokens != null ? formatInteger(tokens) : 'Os'} tokens adicionados ao saldo, válidos por 30 dias.`
            : `O agente agora está no plano ${planName}.`
        }
        paidDetails={paidDetails}
        initialCancelOpen={params.cancelAction}
        onDone={firstAgent ? finishFirstAgent : undefined}
        laterLabel={firstAgent ? originTarget.done.label : undefined}
      />
    )
  }

  return frame(
    <CheckoutLayout stepper={stepper} summary={summary}>
      {content}
    </CheckoutLayout>,
  )
}

// ============================================================================================
// Página: guarda de agente e de dono (spec §2.4)
// ============================================================================================

const CheckoutPage = () => {
  const [searchParams] = useSearchParams()
  const navigate = useNavigate()
  const params = parseCheckoutParams(searchParams)
  const agents = useAgentStore((state) => state.agents)
  const agentsLoading = useAgentStore((state) => state.loading)
  const selectedAgent = useAgentStore((state) => state.selectedAgent)
  const selectAgent = useAgentStore((state) => state.selectAgent)
  const loadAgents = useAgentStore((state) => state.loadAgents)
  const [agentsTried, setAgentsTried] = useState(false)
  const originTarget = ORIGIN_TARGETS[params.origin]
  const backToPlan = { to: '/admin/plan', label: 'Voltar para o plano' }

  // A lista de agentes pode ainda não ter chegado (acesso direto pela URL).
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

  // Agente trocado pelo seletor do menu com o wizard aberto (sem compra): volta para o plano.
  const selectedId = selectedAgent?.agentId ?? null
  const previousSelectedRef = useRef(selectedId)
  useEffect(() => {
    const previous = previousSelectedRef.current
    previousSelectedRef.current = selectedId
    if (params.purchaseId != null || previous === selectedId) return
    if (previous === params.agentId && selectedId !== params.agentId) navigate('/admin/plan', { replace: true })
  }, [selectedId, params.purchaseId, params.agentId, navigate])

  const agent = params.agentId != null ? (agents.find((a) => a.agentId === params.agentId) ?? null) : null
  const agentsReady = !noAgents || (agentsTried && !agentsLoading)

  const guard = (content: ReactNode, agentName?: string) => (
    <Frame title="Pagamento" agentName={agentName} back={originTarget.back} firstAgent={params.origin === 'primeiro-agente'}>
      {content}
    </Frame>
  )

  if (params.agentId == null) return guard(<GuardError title="Pagamento não encontrado." back={backToPlan} />)
  if (!agentsReady) return guard(<LoadingState rows={3} rowClassName="h-16" label="Preparando o pagamento…" />)
  if (!agent) return guard(<GuardError title="Pagamento não encontrado." back={backToPlan} />)
  if (params.purchaseId == null && params.tipo == null) {
    return guard(<GuardError title="Pagamento não encontrado." back={backToPlan} />, agent.name)
  }

  // Sem compra, o wizard não troca o agente sozinho.
  if (params.purchaseId == null && selectedId !== agent.agentId) {
    return guard(
      <Alert
        tone="info"
        action={
          <Button size="sm" variant="primary" onClick={() => selectAgent(agent)}>
            Trocar para {agent.name}
          </Button>
        }
      >
        Este pagamento é do agente <b className="font-semibold">{agent.name}</b>.
      </Alert>,
      selectedAgent?.name,
    )
  }

  return <CheckoutWizard key={`${agent.agentId}|${params.tipo ?? ''}`} agent={agent} params={params} />
}

export default CheckoutPage
