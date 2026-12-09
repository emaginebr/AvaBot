import { useCallback, useEffect, useRef, useState } from 'react'
import { toast } from 'sonner'
import type { CardSubmitOutcome } from '../components/admin/payments/CreditCardForm'
import { isValidCpfCnpj } from '../components/admin/payments/paymentFormat'
import { PaymentService } from '../Services/PaymentService'
import type {
  CreditCardHolderInfo,
  CreditCardInfo,
  PaymentCheckoutInfo,
  PaymentInfo,
  PaymentMethod,
  PaymentResult,
  SavedCardInfo,
  SubscriptionConflictInfo,
} from '../types/payment'
import {
  PAYMENT_ERROR_CODES,
  SAVED_CARD_REFUSED_MESSAGE,
  SAVED_CARD_UNAVAILABLE_MESSAGE,
  isPaymentCheckout,
} from '../types/payment'
import type { BillingCycle } from '../types/plan'
import { usePaymentStatus } from './usePaymentStatus'

export const REFUSED_MESSAGE = 'Pagamento recusado pelo emissor do cartão. Confira os dados ou use outra forma de pagamento.'
export const PAYMENT_UNAVAILABLE_MESSAGE = 'Pagamento indisponível no momento.'
const START_FAILURE = 'Não foi possível iniciar o pagamento.'

/** Compra de um pacote de tokens avulsos. */
export interface TokenCheckoutMode {
  kind: 'tokens'
  agentId: number
  tokens: number
}

/** Assinatura (ou upgrade, ou troca de mensal para anual) de um plano pago. */
export interface SubscriptionCheckoutMode {
  kind: 'subscription'
  agentId: number
  planKey: string
  billingCycle: BillingCycle
  /** Perda de recursos confirmada no passo 1 (regra da feature 028); sem isso a API responde 409. */
  confirm: boolean
}

export type CheckoutMode = TokenCheckoutMode | SubscriptionCheckoutMode

export interface CheckoutMethodError {
  message: string
  /** 503: mostra "Tentar de novo". */
  retry: boolean
  /** Feature 034: o cartão salvo foi recusado ou sumiu; o formulário abre com o foco no número. */
  focusCardNumber?: boolean
}

interface UseCheckoutOptions {
  /** Null numa retomada sem o tipo da compra: só acompanha e cancela. */
  mode: CheckoutMode | null
  /** Compra exibida no passo 4 (`?compra=` da URL). */
  purchaseId: number | null
  /** Carrega o perfil de cobrança (só antes da cobrança existir). */
  loadBilling: boolean
  /** Cobrança criada ou reaberta (409): a página grava `?compra=` com `replace`. */
  onPurchase: (purchaseId: number) => void
  /** 409 `plan_change_confirmation_required`: a página volta ao passo 1. */
  onConfirmationRequired: () => void
  /** A compra foi paga. Chamado uma vez por compra. */
  onPaid?: (checkout: PaymentCheckoutInfo) => void
  /** Feature 034: cartão salvo da conta (só bandeira e final); nulo sem cartão ou para quem não é dono. */
  savedCard?: SavedCardInfo | null
  /** Feature 034: o cartão salvo mudou (foi salvo agora ou deixou de existir): a página o recarrega. */
  onSavedCardChanged?: () => void
}

/** Toast do resultado de "Salvar este cartão" (feature 034, design §4.7). */
export const notifyCardSaved = (info: { cardSaved?: boolean | null; cardSavedMessage?: string | null } | null | undefined) => {
  if (!info || info.cardSaved == null) return
  if (info.cardSaved) toast.success(info.cardSavedMessage || 'Cartão salvo para as próximas compras.')
  else toast.warning(info.cardSavedMessage || 'Não foi possível salvar o cartão. A compra foi concluída normalmente.')
}

/**
 * Lógica do checkout em página (feature 032, design/plan-wizard §8.5): pagador, início da cobrança
 * (PIX, boleto, cartão), 402/409/503, cancelamento e acompanhamento pelo `usePaymentStatus`
 * (consulta a cada 3 s enquanto pendente).
 *
 * Os dados do cartão só passam por `submitCard`, direto do formulário para a requisição: não entram
 * em estado, store, storage, URL nem log.
 */
export const useCheckout = ({
  mode,
  purchaseId,
  loadBilling,
  onPurchase,
  onConfirmationRequired,
  onPaid,
  savedCard = null,
  onSavedCardChanged,
}: UseCheckoutOptions) => {
  const [billing, setBilling] = useState<{ hasCpfCnpj: boolean } | null>(null)
  const [payerCpfCnpj, setPayerCpfCnpj] = useState('')
  const [payerError, setPayerError] = useState<string | undefined>()
  const [savingPayer, setSavingPayer] = useState(false)
  const [payerSaved, setPayerSaved] = useState(false)
  const [method, setMethod] = useState<PaymentMethod | null>(null)
  const [starting, setStarting] = useState<PaymentMethod | null>(null)
  const [cardBusy, setCardBusy] = useState(false)
  const [methodError, setMethodError] = useState<CheckoutMethodError | null>(null)
  const [initialCheckout, setInitialCheckout] = useState<PaymentCheckoutInfo | null>(null)
  /** Compras criadas (ou reabertas pelo 409) neste checkout: "fluxo novo", não retomada. */
  const [createdIds, setCreatedIds] = useState<number[]>([])
  const [notice, setNotice] = useState<{ purchaseId: number; message: string } | null>(null)
  const [canceling, setCanceling] = useState(false)
  const [refusedSeen, setRefusedSeen] = useState<number | null>(null)
  /** Feature 034: com cartão salvo, o formulário de outro cartão está aberto. */
  const [useOtherCard, setUseOtherCard] = useState(false)
  /** Feature 034: caixa "Salvar este cartão…" (desmarcada a cada abertura do formulário e na recusa). */
  const [saveCard, setSaveCard] = useState(false)
  // Trava síncrona contra duplo envio (o estado só muda no próximo render).
  const startingRef = useRef(false)

  /** Cartão salvo selecionado (há cartão e o formulário de outro cartão não está aberto). */
  const usingSavedCard = savedCard != null && !useOtherCard

  const status = usePaymentStatus(purchaseId, initialCheckout)
  const checkout = status.checkout

  // O CPF/CNPJ só é pedido se a conta ainda não tiver um.
  useEffect(() => {
    if (!loadBilling) return
    let alive = true
    PaymentService.getBillingProfile().then((result) => {
      if (!alive) return
      setBilling({ hasCpfCnpj: Boolean(result.sucesso && result.dados?.hasCpfCnpj) })
    })
    return () => {
      alive = false
    }
  }, [loadBilling])

  // Avisa a página uma vez por compra paga.
  const paidRef = useRef<number | null>(null)
  useEffect(() => {
    if (checkout?.status === 'paid' && paidRef.current !== checkout.purchaseId) {
      paidRef.current = checkout.purchaseId
      onPaid?.(checkout)
    }
  }, [checkout, onPaid])

  const fresh = purchaseId != null && createdIds.includes(purchaseId)

  // Recusa assíncrona do cartão numa compra deste checkout: o passo 3 volta com o erro de recusa
  // (a página troca o passo). Ajuste de estado durante o render, guardado pela compra.
  if (fresh && checkout?.status === 'refused' && checkout.purchaseId === purchaseId && refusedSeen !== purchaseId) {
    setRefusedSeen(purchaseId)
    setMethodError({ message: REFUSED_MESSAGE, retry: false })
  }

  // ---------- Início do pagamento ----------

  const remember = (id: number) => setCreatedIds((prev) => (prev.includes(id) ? prev : [...prev, id]))

  const showResult = (result: PaymentCheckoutInfo, message: string | null = null) => {
    setInitialCheckout(result)
    remember(result.purchaseId)
    setNotice(message ? { purchaseId: result.purchaseId, message } : null)
    setMethodError(null)
    onPurchase(result.purchaseId)
  }

  const showResultById = (id: number, message: string) => {
    setInitialCheckout(null)
    remember(id)
    setNotice({ purchaseId: id, message })
    setMethodError(null)
    onPurchase(id)
  }

  const sendPayment = (payment: PaymentInfo): Promise<PaymentResult<PaymentCheckoutInfo | SubscriptionConflictInfo>> | null => {
    if (!mode) return null
    return mode.kind === 'tokens'
      ? PaymentService.buyTokens(mode.agentId, mode.tokens, payment)
      : PaymentService.subscribe(mode.agentId, mode.planKey, mode.billingCycle, mode.confirm, payment)
  }

  /** Trata a resposta do início; devolve o que o formulário do cartão deve limpar. */
  const handleStartResult = (
    result: PaymentResult<PaymentCheckoutInfo | SubscriptionConflictInfo>,
    usedSavedCard = false,
  ): CardSubmitOutcome => {
    /**
     * Recusa no cartão. Com o cartão salvo: abre o formulário de outro cartão com o alerta (o cartão
     * continua salvo). Em qualquer recusa, a caixa "Salvar" fica desmarcada.
     */
    const refuse = (message: string | null): CardSubmitOutcome => {
      setSaveCard(false)
      if (usedSavedCard) {
        setUseOtherCard(true)
        setMethodError({ message: message || SAVED_CARD_REFUSED_MESSAGE, retry: false, focusCardNumber: true })
      } else {
        setMethodError({ message: REFUSED_MESSAGE, retry: false })
      }
      return 'refused'
    }

    if (result.sucesso && isPaymentCheckout(result.dados)) {
      if (result.dados.status === 'refused') return refuse(null)
      notifyCardSaved(result.dados)
      if (result.dados.cardSaved) onSavedCardChanged?.()
      showResult(result.dados)
      return 'success'
    }

    // Feature 034: o cartão salvo sumiu (removido em outra aba ou ligado a outro cliente).
    if (result.httpStatus === 400 && result.erros.includes(PAYMENT_ERROR_CODES.savedCardUnavailable)) {
      setSaveCard(false)
      setUseOtherCard(true)
      setMethodError({ message: result.mensagem || SAVED_CARD_UNAVAILABLE_MESSAGE, retry: false, focusCardNumber: true })
      onSavedCardChanged?.()
      return 'failed'
    }

    if (result.httpStatus === 409) {
      if (isPaymentCheckout(result.dados)) {
        showResult(result.dados, 'Já existe um pagamento pendente deste pacote. Ele foi reaberto.')
        return 'success'
      }
      // Assinatura: `subscription_pending` (reabre a compra pendente) ou
      // `plan_change_confirmation_required` (recursos que seriam desligados).
      const conflict = result.dados as SubscriptionConflictInfo | null
      const needsConfirmation = result.erros.includes(PAYMENT_ERROR_CODES.confirmationRequired)
      if (conflict?.pendingPurchaseId != null && !needsConfirmation) {
        showResultById(conflict.pendingPurchaseId, 'Já existe uma assinatura aguardando pagamento. Ela foi reaberta.')
        return 'success'
      }
      if (needsConfirmation || conflict?.lostFeatures?.length) {
        setMethodError(null)
        onConfirmationRequired()
        return 'failed'
      }
      setMethodError({ message: result.mensagem || START_FAILURE, retry: false })
      return 'failed'
    }

    if (result.httpStatus === 402) return refuse(usedSavedCard ? result.mensagem : null)
    if (result.httpStatus === 503) {
      setMethodError({ message: PAYMENT_UNAVAILABLE_MESSAGE, retry: true })
      return 'failed'
    }
    setMethodError({ message: result.mensagem || START_FAILURE, retry: false })
    return 'failed'
  }

  const basePayment = (paymentMethod: PaymentMethod): PaymentInfo => ({
    method: paymentMethod,
    ...(payerCpfCnpj ? { cpfCnpj: payerCpfCnpj } : {}),
  })

  /** PIX e boleto: gera a cobrança e vai para o passo 4. Também é o "Gerar novo PIX/boleto". */
  const startCharge = async (paymentMethod: 'pix' | 'boleto') => {
    if (!mode || startingRef.current || cardBusy) return
    startingRef.current = true
    setMethodError(null)
    setStarting(paymentMethod)
    try {
      const request = sendPayment(basePayment(paymentMethod))
      if (request) handleStartResult(await request)
    } finally {
      startingRef.current = false
      setStarting(null)
    }
  }

  /** Cartão: os dados vão do formulário direto para a requisição. */
  const submitCard = async (card: CreditCardInfo, holder: CreditCardHolderInfo): Promise<CardSubmitOutcome> => {
    if (!mode || startingRef.current) return 'failed'
    startingRef.current = true
    setMethodError(null)
    setCardBusy(true)
    try {
      const request = sendPayment({ ...basePayment('credit_card'), creditCard: card, creditCardHolder: holder, saveCard })
      return request ? handleStartResult(await request) : 'failed'
    } finally {
      startingRef.current = false
      setCardBusy(false)
    }
  }

  /**
   * Feature 034: cobra no cartão salvo (sem dados de cartão nem de titular). A trava síncrona impede a
   * segunda cobrança num clique duplo, antes de o botão ficar desabilitado.
   */
  const payWithSavedCard = async () => {
    if (!mode || !savedCard || startingRef.current) return
    startingRef.current = true
    setMethodError(null)
    setCardBusy(true)
    try {
      const request = sendPayment({ ...basePayment('credit_card'), useSavedCard: true, saveCard: false })
      if (request) handleStartResult(await request, true)
    } finally {
      startingRef.current = false
      setCardBusy(false)
    }
  }

  /** "Usar outro cartão": abre o formulário com a caixa "Salvar" desmarcada. */
  const chooseOtherCard = () => {
    setSaveCard(false)
    setUseOtherCard(true)
  }

  /** "Usar o cartão salvo": fecha o formulário e limpa o alerta. */
  const chooseSavedCard = () => {
    setUseOtherCard(false)
    setSaveCard(false)
    setMethodError(null)
  }

  /** "Tentar de novo" do 503: PIX e boleto geram de novo; no cartão, o usuário reenvia o formulário. */
  const retry = (activeMethod: PaymentMethod | null) => {
    if (activeMethod === 'pix' || activeMethod === 'boleto') void startCharge(activeMethod)
    else setMethodError(null)
  }

  // ---------- Pagador ----------

  const changePayer = (digits: string) => {
    setPayerCpfCnpj(digits)
    setPayerError(undefined)
  }

  /** Grava o CPF/CNPJ no perfil; true quando pode seguir para a forma de pagamento. */
  const submitPayer = async (): Promise<boolean> => {
    if (!isValidCpfCnpj(payerCpfCnpj)) {
      setPayerError('Informe um CPF ou CNPJ válido.')
      return false
    }
    setSavingPayer(true)
    try {
      const result = await PaymentService.updateBillingProfile({ cpfCnpj: payerCpfCnpj })
      if (result.sucesso) {
        setPayerError(undefined)
        setPayerSaved(true)
        return true
      }
      setPayerError(result.mensagem || 'Não foi possível guardar o CPF ou CNPJ.')
      return false
    } finally {
      setSavingPayer(false)
    }
  }

  // ---------- Forma e cancelamento ----------

  const chooseMethod = (next: PaymentMethod) => {
    setMethod(next)
    setMethodError(null)
  }

  const clearMethodError = useCallback(() => setMethodError(null), [])

  /** Cancela a cobrança pendente (só o dono). True no sucesso. */
  const cancelPayment = async (): Promise<boolean> => {
    if (!checkout) return false
    setCanceling(true)
    try {
      const result = await PaymentService.cancelPayment(checkout.purchaseId)
      if (result.sucesso && isPaymentCheckout(result.dados)) {
        status.replace(result.dados)
        toast.success('Pagamento cancelado.')
        return true
      }
      toast.error(result.mensagem || 'Não foi possível cancelar o pagamento.')
      status.refresh()
      return false
    } finally {
      setCanceling(false)
    }
  }

  return {
    billingLoaded: billing != null,
    /** O perfil já tinha CPF/CNPJ (passo "Pagador" pulado, "Já informado"). */
    profileHasCpfCnpj: billing?.hasCpfCnpj ?? false,
    /** Pode emitir a cobrança: o perfil tinha ou acabou de receber o CPF/CNPJ. */
    hasCpfCnpj: (billing?.hasCpfCnpj ?? false) || payerSaved,
    payerCpfCnpj,
    changePayer,
    payerError,
    savingPayer,
    submitPayer,
    method,
    chooseMethod,
    starting,
    cardBusy,
    busy: starting != null || cardBusy,
    methodError,
    clearMethodError,
    startCharge,
    submitCard,
    retry,
    /** Feature 034: cartão salvo selecionado (sem formulário nem dados do titular). */
    usingSavedCard,
    payWithSavedCard,
    chooseOtherCard,
    chooseSavedCard,
    saveCard,
    setSaveCard,
    status,
    checkout,
    /** A compra exibida foi criada neste checkout (e não aberta pela URL). */
    fresh,
    /** Aviso do 409 (compra reaberta), só para a compra exibida. */
    notice: notice && notice.purchaseId === purchaseId ? notice.message : null,
    canceling,
    cancelPayment,
  }
}

export type CheckoutState = ReturnType<typeof useCheckout>
