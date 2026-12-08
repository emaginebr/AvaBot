import { useEffect, useRef, useState } from 'react'
import { toast } from 'sonner'
import { usePaymentStatus } from '../../../hooks/usePaymentStatus'
import { PaymentService } from '../../../Services/PaymentService'
import { usePlanStore } from '../../../stores/usePlanStore'
import type {
  CreditCardHolderInfo,
  CreditCardInfo,
  PaymentCheckoutInfo,
  PaymentInfo,
  PaymentMethod,
  PaymentResult,
  SubscriptionConflictInfo,
} from '../../../types/payment'
import { PAYMENT_ERROR_CODES, PAYMENT_METHODS, PAYMENT_METHOD_LABELS, isPaymentCheckout } from '../../../types/payment'
import type { BillingCycle } from '../../../types/plan'
import AdminIcon from '../AdminIcon'
import Alert from '../ui/Alert'
import Button from '../ui/Button'
import Modal from '../ui/Modal'
import { ErrorState, LoadingState } from '../ui/States'
import Tabs, { TabPanel } from '../ui/Tabs'
import { useConfirm } from '../ui/useConfirm'
import BoletoPanel from './BoletoPanel'
import CpfCnpjField from './CpfCnpjField'
import CreditCardForm from './CreditCardForm'
import type { CardSubmitOutcome } from './CreditCardForm'
import PixPanel from './PixPanel'
import { cardBrandName, formatBrl, formatInteger, formatUsd, isValidCpfCnpj } from './paymentFormat'

/** Compra de um pacote de tokens avulsos. */
export interface TokenPaymentMode {
  kind: 'tokens'
  agentId: number
  tokens: number
}

/** Assinatura (ou upgrade, ou troca de mensal para anual) de um plano pago. */
export interface SubscriptionPaymentMode {
  kind: 'subscription'
  agentId: number
  planKey: string
  billingCycle: BillingCycle
  /** Perda de recursos já confirmada pelo dono (regra da feature 028); sem isso a API responde 409. */
  confirm?: boolean
}

export type PaymentDialogMode = TokenPaymentMode | SubscriptionPaymentMode

interface PaymentDialogProps {
  mode: PaymentDialogMode
  /**
   * Reabre uma compra existente direto no resultado (ex.: "Ver PIX" no histórico). Nesse modo o
   * diálogo só acompanha e cancela: não inicia outra cobrança.
   */
  purchaseId?: number | null
  /** Dono do agente: pode cancelar e gerar um pagamento novo. Membros só acompanham. */
  isOwner?: boolean
  /** Título no lugar do padrão ("Comprar 5.000.000 tokens", "Assinar Business (mensal)"). */
  title?: string
  onClose: () => void
  /** A compra foi paga (atualizar saldo, plano, histórico). Chamado uma vez por compra. */
  onPaid?: (checkout: PaymentCheckoutInfo) => void
  /** Compra nova ou situação nova (atualizar o histórico). */
  onChange?: (checkout: PaymentCheckoutInfo) => void
}

type Step = 'loading' | 'payer' | 'method' | 'result'

const REFUSED_MESSAGE = 'Pagamento recusado pelo emissor do cartão. Confira os dados ou use outra forma de pagamento.'
const UNAVAILABLE_MESSAGE = 'Pagamento indisponível no momento.'
const PAYER_FORM_ID = 'pagamento-pagador'
const CYCLE_WORDS: Record<BillingCycle, string> = { monthly: 'mensal', annual: 'anual' }


/**
 * Diálogo de pagamento (contracts/ui.md): pagador (CPF/CNPJ, se faltar) → forma de pagamento
 * (PIX, boleto ou cartão, no próprio painel) → resultado acompanhado pelo `usePaymentStatus`.
 * Nenhuma página do Asaas é aberta; o único link externo é o PDF do boleto.
 *
 * Os dados do cartão só passam por aqui dentro do `handleCard`, direto do formulário para a
 * requisição: não entram em estado, store, storage nem log.
 */
const PaymentDialog = ({ mode, purchaseId = null, isOwner = true, title, onClose, onPaid, onChange }: PaymentDialogProps) => {
  const catalog = usePlanStore((state) => state.catalog)
  const loadCatalog = usePlanStore((state) => state.loadCatalog)
  const [confirm, confirmDialog] = useConfirm()

  const [step, setStep] = useState<Step>(purchaseId != null ? 'result' : 'loading')
  const [payerCpfCnpj, setPayerCpfCnpj] = useState('')
  const [payerError, setPayerError] = useState<string | undefined>()
  const [savingPayer, setSavingPayer] = useState(false)
  const [method, setMethod] = useState<PaymentMethod | null>(null)
  const [starting, setStarting] = useState<PaymentMethod | null>(null)
  const [cardBusy, setCardBusy] = useState(false)
  const [methodError, setMethodError] = useState<string | null>(null)
  const [activePurchaseId, setActivePurchaseId] = useState<number | null>(purchaseId)
  const [initialCheckout, setInitialCheckout] = useState<PaymentCheckoutInfo | null>(null)
  const [canceling, setCanceling] = useState(false)

  const status = usePaymentStatus(activePurchaseId, initialCheckout)
  const checkout = status.checkout

  useEffect(() => {
    loadCatalog()
  }, [loadCatalog])

  // Compra nova: o CPF/CNPJ só é pedido se a conta ainda não tiver um.
  useEffect(() => {
    if (purchaseId != null) return
    let alive = true
    PaymentService.getBillingProfile().then((result) => {
      if (!alive) return
      setStep(result.sucesso && result.dados?.hasCpfCnpj ? 'method' : 'payer')
    })
    return () => {
      alive = false
    }
  }, [purchaseId])

  // Avisa a página uma vez por situação (e uma vez por compra paga).
  const notifiedRef = useRef<string | null>(null)
  const paidRef = useRef<number | null>(null)
  useEffect(() => {
    if (!checkout) return
    const key = `${checkout.purchaseId}|${checkout.status}`
    if (notifiedRef.current !== key) {
      notifiedRef.current = key
      onChange?.(checkout)
    }
    if (checkout.status === 'paid' && paidRef.current !== checkout.purchaseId) {
      paidRef.current = checkout.purchaseId
      onPaid?.(checkout)
    }
  }, [checkout, onChange, onPaid])

  // ---------- Catálogo: valor e formas disponíveis ----------

  const payments = catalog?.payments
  const paymentsEnabled = Boolean(payments?.enabled)
  const availableMethods = paymentsEnabled ? PAYMENT_METHODS.filter((m) => payments?.methods?.includes(m)) : []
  const activeMethod = method && availableMethods.includes(method) ? method : (availableMethods[0] ?? null)

  const packPrice = mode.kind === 'tokens' ? catalog?.tokenPackPrices?.find((p) => p.tokens === mode.tokens) : undefined
  const plan = mode.kind === 'subscription' ? catalog?.plans.find((p) => p.key === mode.planKey) : undefined
  const planName = plan?.name ?? (mode.kind === 'subscription' ? mode.planKey : '')
  const amount =
    mode.kind === 'tokens'
      ? (packPrice?.priceBrl ?? null)
      : plan
        ? mode.billingCycle === 'annual'
          ? plan.annualTotalPrice
          : plan.monthlyPrice
        : null
  const packUnavailable = mode.kind === 'tokens' && packPrice != null && !packPrice.available

  const dialogTitle =
    title ??
    (mode.kind === 'tokens'
      ? `Comprar ${formatInteger(mode.tokens)} tokens`
      : `Assinar ${planName} (${CYCLE_WORDS[mode.billingCycle]})`)

  const exchangeNote =
    mode.kind === 'tokens' && packPrice && packPrice.priceUsd > 0
      ? `${formatUsd(packPrice.priceUsd)} × cotação ${formatBrl(Math.round((packPrice.priceBrl / packPrice.priceUsd) * 100) / 100)}`
      : null

  const payLabel = (verb: string) => (amount != null ? `${verb} ${formatBrl(amount)}` : verb)

  // ---------- Início do pagamento ----------

  const showResult = (result: PaymentCheckoutInfo) => {
    setInitialCheckout(result)
    setActivePurchaseId(result.purchaseId)
    setMethodError(null)
    setStep('result')
  }

  const showResultById = (id: number) => {
    setInitialCheckout(null)
    setActivePurchaseId(id)
    setMethodError(null)
    setStep('result')
  }

  const sendPayment = (payment: PaymentInfo): Promise<PaymentResult<PaymentCheckoutInfo | SubscriptionConflictInfo>> =>
    mode.kind === 'tokens'
      ? PaymentService.buyTokens(mode.agentId, mode.tokens, payment)
      : PaymentService.subscribe(mode.agentId, mode.planKey, mode.billingCycle, mode.confirm ?? false, payment)

  /** Trata a resposta do início; devolve o que o formulário do cartão deve limpar. */
  const handleStartResult = (result: PaymentResult<PaymentCheckoutInfo | SubscriptionConflictInfo>): CardSubmitOutcome => {
    if (result.sucesso && isPaymentCheckout(result.dados)) {
      if (result.dados.status === 'refused') {
        setMethodError(REFUSED_MESSAGE)
        return 'refused'
      }
      showResult(result.dados)
      return 'success'
    }

    if (result.httpStatus === 409) {
      if (isPaymentCheckout(result.dados)) {
        toast.info('Já existe um pagamento pendente deste pacote. Ele foi reaberto.')
        showResult(result.dados)
        return 'success'
      }
      // Assinatura: `subscription_pending` (reabre a compra pendente) ou
      // `plan_change_confirmation_required` (recursos que seriam desligados).
      const conflict = result.dados as SubscriptionConflictInfo | null
      if (conflict?.pendingPurchaseId != null && !result.erros.includes(PAYMENT_ERROR_CODES.confirmationRequired)) {
        toast.info('Já existe uma assinatura aguardando pagamento. Ela foi reaberta.')
        showResultById(conflict.pendingPurchaseId)
        return 'success'
      }
      setMethodError(
        result.erros.includes(PAYMENT_ERROR_CODES.confirmationRequired) || conflict?.lostFeatures?.length
          ?'Esta troca desliga recursos do agente. Confirme a troca na página de plano antes de pagar.'
          : result.mensagem || 'Não foi possível iniciar o pagamento.',
      )
      return 'failed'
    }

    if (result.httpStatus === 402) {
      setMethodError(REFUSED_MESSAGE)
      return 'refused'
    }
    if (result.httpStatus === 503) {
      setMethodError(UNAVAILABLE_MESSAGE)
      return 'failed'
    }
    setMethodError(result.mensagem || 'Não foi possível iniciar o pagamento.')
    return 'failed'
  }

  const basePayment = (paymentMethod: PaymentMethod): PaymentInfo => ({
    method: paymentMethod,
    ...(payerCpfCnpj ? { cpfCnpj: payerCpfCnpj } : {}),
  })

  /** PIX e boleto: gera a cobrança e vai para o resultado. */
  const startCharge = async (paymentMethod: 'pix' | 'boleto') => {
    if (starting || cardBusy) return
    setMethodError(null)
    setStarting(paymentMethod)
    try {
      const result = await sendPayment(basePayment(paymentMethod))
      if (handleStartResult(result) !== 'success') setStep('method')
    } finally {
      setStarting(null)
    }
  }

  /** Cartão: os dados vão do formulário direto para a requisição. */
  const handleCard = async (card: CreditCardInfo, holder: CreditCardHolderInfo): Promise<CardSubmitOutcome> => {
    setMethodError(null)
    setCardBusy(true)
    try {
      const result = await sendPayment({ ...basePayment('credit_card'), creditCard: card, creditCardHolder: holder })
      return handleStartResult(result)
    } finally {
      setCardBusy(false)
    }
  }

  const handlePayer = async () => {
    if (!isValidCpfCnpj(payerCpfCnpj)) {
      setPayerError('Informe um CPF ou CNPJ válido.')
      return
    }
    setSavingPayer(true)
    try {
      const result = await PaymentService.updateBillingProfile({ cpfCnpj: payerCpfCnpj })
      if (result.sucesso) {
        setPayerError(undefined)
        setStep('method')
      } else {
        setPayerError(result.mensagem || 'Não foi possível guardar o CPF ou CNPJ.')
      }
    } finally {
      setSavingPayer(false)
    }
  }

  const handleCancelPayment = async () => {
    if (!checkout) return
    const ok = await confirm({
      title: 'Cancelar este pagamento?',
      message:
        checkout.method === 'boleto'
          ? 'O boleto deixa de valer e a compra fica como cancelada. Se já pagou, não cancele: a compensação leva até 3 dias úteis.'
          : 'O PIX deixa de valer e a compra fica como cancelada. Se já pagou, aguarde a confirmação.',
      confirmLabel: 'Cancelar pagamento',
      cancelLabel: 'Voltar',
      icon: 'alert',
    })
    if (!ok) return
    setCanceling(true)
    try {
      const result = await PaymentService.cancelPayment(checkout.purchaseId)
      if (result.sucesso && isPaymentCheckout(result.dados)) {
        status.replace(result.dados)
        toast.success('Pagamento cancelado.')
      } else {
        toast.error(result.mensagem || 'Não foi possível cancelar o pagamento.')
        status.refresh()
      }
    } finally {
      setCanceling(false)
    }
  }

  const backToMethods = () => {
    setMethodError(null)
    setStep('method')
  }

  // ---------- Partes da tela ----------

  const summary = (
    <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-1 rounded-xl border border-gray-200 bg-gray-50 px-3.5 py-3">
      <span className="text-[13px] text-ink-2">{mode.kind === 'tokens' ? 'Valor do pacote' : 'Valor da assinatura'}</span>
      <span className="text-right">
        <b className="font-brand text-[18px] font-semibold tabular-nums text-ink">
          {amount != null ? formatBrl(amount) : '—'}
          {mode.kind === 'subscription' && amount != null && (
            <span className="text-[12.5px] font-normal text-ink-3">{mode.billingCycle === 'annual' ? ' por ano' : ' por mês'}</span>
          )}
        </b>
        {exchangeNote && <span className="block text-[12px] text-ink-3">{exchangeNote}</span>}
      </span>
    </div>
  )

  const renderMethodStep = () => {
    if (!paymentsEnabled || availableMethods.length === 0 || !activeMethod) {
      return (
        <>
          {summary}
          <Alert tone="warn">{UNAVAILABLE_MESSAGE}</Alert>
        </>
      )
    }
    const busy = starting != null || cardBusy
    const tabItems = PAYMENT_METHODS.map((m) => ({
      id: m,
      label: PAYMENT_METHOD_LABELS[m],
      disabled: !availableMethods.includes(m) || (busy && m !== activeMethod),
      hint: availableMethods.includes(m) ? undefined : `${PAYMENT_METHOD_LABELS[m]} indisponível no momento.`,
    }))
    const unavailable = PAYMENT_METHODS.filter((m) => !availableMethods.includes(m))

    return (
      <>
        {summary}
        {packUnavailable && <Alert tone="warn">{packPrice?.unavailableReason ?? 'Pacote indisponível para pagamento.'}</Alert>}
        <div>
          <Tabs
            idPrefix="pagamento-forma"
            label="Forma de pagamento"
            items={tabItems}
            value={activeMethod}
            onChange={(m) => {
              setMethod(m)
              setMethodError(null)
            }}
            className="mb-3.5"
          />
          {unavailable.length > 0 && (
            <p className="m-0 -mt-1.5 mb-3 text-[12px] text-ink-3">
              {unavailable.map((m) => PAYMENT_METHOD_LABELS[m]).join(' e ')} indisponível no momento.
            </p>
          )}

          {methodError && (
            <Alert tone="err" live className="mb-3.5">
              {methodError}
            </Alert>
          )}

          <TabPanel idPrefix="pagamento-forma" tabId={activeMethod}>
            {activeMethod === 'pix' && (
              <div className="flex flex-col gap-3">
                <p className="m-0 text-[13px] text-ink-2">
                  O QR Code e o código "copia e cola" aparecem em seguida. A confirmação costuma levar poucos segundos.
                </p>
                <Button
                  variant="primary"
                  size="lg"
                  icon="qr"
                  onClick={() => startCharge('pix')}
                  loading={starting === 'pix'}
                  disabled={busy || packUnavailable}
                >
                  {payLabel('Gerar PIX de')}
                </Button>
              </div>
            )}
            {activeMethod === 'boleto' && (
              <div className="flex flex-col gap-3">
                <p className="m-0 text-[13px] text-ink-2">
                  A linha digitável e o PDF aparecem em seguida. A compensação leva até 3 dias úteis.
                </p>
                <Button
                  variant="primary"
                  size="lg"
                  icon="file"
                  onClick={() => startCharge('boleto')}
                  loading={starting === 'boleto'}
                  disabled={busy || packUnavailable}
                >
                  {payLabel('Gerar boleto de')}
                </Button>
              </div>
            )}
            {activeMethod === 'credit_card' && (
              <CreditCardForm
                idPrefix="pagamento-cartao"
                submitLabel={payLabel('Pagar')}
                defaultHolder={payerCpfCnpj ? { cpfCnpj: payerCpfCnpj } : undefined}
                onSubmit={handleCard}
                disabled={starting != null || packUnavailable}
              />
            )}
          </TabPanel>
        </div>
      </>
    )
  }

  const renderPaid = (paid: PaymentCheckoutInfo) => (
    <div role="status" className="flex flex-col items-center gap-2.5 py-2 text-center">
      <span aria-hidden="true" className="grid h-14 w-14 place-items-center rounded-full bg-ok-bg text-ok">
        <AdminIcon name="check" className="h-7 w-7" />
      </span>
      <b className="font-brand text-[17px] font-semibold text-ink">Pagamento confirmado</b>
      <p className="m-0 text-[13.5px] text-ink-2">
        {mode.kind === 'tokens'
          ? `${formatInteger(mode.tokens)} tokens adicionados ao saldo avulso.`
          : `O agente agora está no plano ${planName}.`}
      </p>
      <p className="m-0 text-[12.5px] text-ink-3">
        {formatBrl(paid.amount, paid.currency)}
        {paid.card?.last4
          ? ` · ${cardBrandName(paid.card.brand)} final ${paid.card.last4}`
          : paid.method
            ? ` · ${PAYMENT_METHOD_LABELS[paid.method]}`
            : ''}
      </p>
    </div>
  )

  const renderResultStep = () => {
    if (!checkout) {
      if (status.error) {
        return <ErrorState title="Não foi possível consultar o pagamento." description={status.error} onRetry={status.refresh} />
      }
      return <LoadingState rows={0} label="Consultando o pagamento…" />
    }

    switch (checkout.status) {
      case 'paid':
        return renderPaid(checkout)
      case 'pending':
        return (
          <>
            {checkout.method === 'pix' && checkout.pix ? (
              <PixPanel pix={checkout.pix} amount={checkout.amount} currency={checkout.currency} />
            ) : checkout.method === 'boleto' && checkout.boleto ? (
              <BoletoPanel boleto={checkout.boleto} amount={checkout.amount} currency={checkout.currency} />
            ) : (
              <Alert tone="info" icon="clock" live>
                Pagamento em processamento. Esta tela atualiza sozinha.
              </Alert>
            )}
            {status.timedOut ? (
              <Alert
                tone="warn"
                action={
                  <Button size="sm" icon="refresh" onClick={status.refresh}>
                    Atualizar
                  </Button>
                }
              >
                A atualização automática parou. Se já pagou, atualize para ver a confirmação.
              </Alert>
            ) : status.error ? (
              <p className="m-0 text-center text-[12px] text-ink-3">Não foi possível atualizar agora. Tentando de novo…</p>
            ) : null}
          </>
        )
      case 'expired':
        return (
          <Alert
            tone="warn"
            live
            action={
              isOwner && purchaseId == null && (checkout.method === 'pix' || checkout.method === 'boleto') ? (
                <Button
                  size="sm"
                  variant="primary"
                  icon="refresh"
                  onClick={() => startCharge(checkout.method as 'pix' | 'boleto')}
                  loading={starting != null}
                >
                  {checkout.method === 'pix' ? 'Gerar novo PIX' : 'Gerar novo boleto'}
                </Button>
              ) : undefined
            }
          >
            {checkout.method === 'boleto' ? 'Este boleto venceu. Gere um novo.' : 'Este PIX expirou. Gere um novo.'}
          </Alert>
        )
      case 'refused':
        return (
          <Alert
            tone="err"
            live
            action={
              isOwner && purchaseId == null ? (
                <Button size="sm" onClick={backToMethods}>
                  Tentar de novo
                </Button>
              ) : undefined
            }
          >
            {REFUSED_MESSAGE}
          </Alert>
        )
      case 'canceled':
        return (
          <Alert
            tone="info"
            live
            action={
              isOwner && purchaseId == null ? (
                <Button size="sm" onClick={backToMethods}>
                  Pagar de novo
                </Button>
              ) : undefined
            }
          >
            Pagamento cancelado. Nada foi cobrado.
          </Alert>
        )
      case 'refunded':
        return (
          <Alert tone="warn" live>
            Pagamento estornado. O que foi liberado por ele foi revertido.
          </Alert>
        )
      case 'review':
        return (
          <Alert tone="warn" live>
            Pagamento em revisão: o valor recebido não confere com a cobrança. A liberação fica suspensa até a conferência.
          </Alert>
        )
      default:
        return null
    }
  }

  // ---------- Rodapé ----------

  const renderFooter = () => {
    if (step === 'payer') {
      return (
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button type="submit" form={PAYER_FORM_ID} variant="primary" loading={savingPayer}>
            Continuar
          </Button>
        </>
      )
    }
    if (step === 'result') {
      const pending = checkout?.status === 'pending'
      return (
        <>
          {pending && isOwner && (checkout?.method === 'pix' || checkout?.method === 'boleto') && (
            <Button variant="dangerGhost" onClick={handleCancelPayment} loading={canceling}>
              Cancelar pagamento
            </Button>
          )}
          <Button variant={pending ? 'secondary' : 'primary'} onClick={onClose} data-autofocus>
            Fechar
          </Button>
        </>
      )
    }
    return (
      <Button onClick={onClose} disabled={cardBusy || starting != null}>
        Cancelar
      </Button>
    )
  }

  const busyClosing = cardBusy || starting != null

  return (
    <>
      <Modal
        title={dialogTitle}
        icon={mode.kind === 'tokens' ? 'spark' : 'card'}
        onClose={busyClosing ? () => undefined : onClose}
        closeOnBackdrop={false}
        showClose={!busyClosing}
        footer={step === 'loading' ? undefined : renderFooter()}
      >
        {step === 'loading' && <LoadingState rows={0} label="Preparando o pagamento…" />}

        {step === 'payer' && (
          <form
            id={PAYER_FORM_ID}
            noValidate
            className="flex flex-col gap-3.5"
            onSubmit={(event) => {
              event.preventDefault()
              event.stopPropagation()
              void handlePayer()
            }}
          >
            {summary}
            <p className="m-0 text-[13px] text-ink-2">
              Para emitir a cobrança, informe o CPF ou CNPJ de quem paga. Ele fica guardado na sua conta para os próximos
              pagamentos.
            </p>
            <CpfCnpjField
              id="pagamento-cpf-cnpj"
              value={payerCpfCnpj}
              onChange={(digits) => {
                setPayerCpfCnpj(digits)
                setPayerError(undefined)
              }}
              error={payerError}
              disabled={savingPayer}
              autoFocus
            />
          </form>
        )}

        {step === 'method' && renderMethodStep()}

        {step === 'result' && renderResultStep()}
      </Modal>
      {confirmDialog}
    </>
  )
}

export default PaymentDialog
