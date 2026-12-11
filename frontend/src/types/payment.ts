/** Feature 032: pagamentos pelo provedor de pagamentos (contracts/api.md). */

import type { BillingCycle, PlanFeature } from './plan'
import type { Result } from './result'

export type PaymentMethod = 'pix' | 'boleto' | 'credit_card'

/** Situação de uma cobrança (`PaymentCheckoutInfo.status`). */
export type PaymentStatus = 'pending' | 'paid' | 'refused' | 'expired' | 'canceled' | 'refunded' | 'review'

/** Situações em que a cobrança não muda mais sozinha (o acompanhamento para). */
export const FINAL_PAYMENT_STATUSES: readonly PaymentStatus[] = ['paid', 'refused', 'expired', 'canceled', 'refunded', 'review']

export const PAYMENT_METHODS: readonly PaymentMethod[] = ['pix', 'boleto', 'credit_card']

export const PAYMENT_METHOD_LABELS: Record<PaymentMethod, string> = {
  pix: 'PIX',
  boleto: 'Boleto',
  credit_card: 'Cartão de crédito',
}

/**
 * Dados do cartão. Só existem no estado local do formulário e no corpo da requisição de
 * pagamento: nunca em store, localStorage, sessionStorage, cookie ou console.
 */
export interface CreditCardInfo {
  holderName: string
  number: string
  /** "05". */
  expiryMonth: string
  /** "2028". */
  expiryYear: string
  ccv: string
}

/** Titular do cartão. CEP, número e telefone não são guardados pelo AvaBot. */
export interface CreditCardHolderInfo {
  name: string
  email: string
  cpfCnpj: string
  postalCode: string
  addressNumber: string
  phone: string
}

/** Corpo de pagamento comum (tokens e assinatura). */
export interface PaymentInfo {
  method: PaymentMethod
  /** Só obrigatório se o usuário ainda não tiver CPF/CNPJ guardado. */
  cpfCnpj?: string | null
  /** Só em `credit_card`. */
  creditCard?: CreditCardInfo
  /** Só em `credit_card`. */
  creditCardHolder?: CreditCardHolderInfo
  /** Feature 034: salva o cartão digitado se a cobrança for aprovada (só em `credit_card`). */
  saveCard?: boolean
  /** Feature 034: cobra no cartão salvo, sem `creditCard` nem `creditCardHolder` e com `saveCard` falso. */
  useSavedCard?: boolean
}

/** Cartão salvo da conta (`GET /me/saved-card`, feature 034). O token nunca chega ao navegador. */
export interface SavedCardInfo {
  /** Em maiúsculas, como vem do provedor ("MASTERCARD"). */
  brand: string | null
  last4: string
  createdAt: string
}

export interface PixDisplayInfo {
  /** PNG em base64 (com ou sem o prefixo `data:`). */
  qrCodeImage: string | null
  /** Código "copia e cola". */
  payload: string | null
  expiresAt: string | null
}

export interface BoletoDisplayInfo {
  identificationField: string | null
  /** Feature 038: há PDF para baixar por `GET /purchases/{id}/boleto` (sem link externo). */
  pdfAvailable: boolean
  /** "2026-12-11". */
  dueDate: string | null
}

export interface CardSummaryInfo {
  brand: string | null
  last4: string | null
  /** Feature 034 (troca de cartão): true salvo, false não salvo, nulo sem pedido de salvar. */
  cardSaved?: boolean | null
  cardSavedMessage?: string | null
}

export interface PaymentCheckoutInfo {
  purchaseId: number
  status: PaymentStatus
  method: PaymentMethod | null
  amount: number
  currency: string
  pix?: PixDisplayInfo | null
  boleto?: BoletoDisplayInfo | null
  card?: CardSummaryInfo | null
  message?: string | null
  /** Feature 034: true salvo, false não salvo (a compra segue), nulo sem pedido de salvar. */
  cardSaved?: boolean | null
  cardSavedMessage?: string | null
}

/** Preço de um pacote de tokens (`GET /plans`, `tokenPackPrices`). */
export interface TokenPackPriceInfo {
  tokens: number
  priceUsd: number
  priceBrl: number
  available: boolean
  unavailableReason: string | null
}

/** Pagamento ligado no ambiente (`GET /plans`, `payments`). */
export interface PaymentsAvailabilityInfo {
  enabled: boolean
  methods: PaymentMethod[]
  minimumChargeBrl: number
}

export interface BillingProfileInfo {
  /** Mascarado ("***.456.789-**") ou nulo. */
  cpfCnpj: string | null
  hasCpfCnpj: boolean
}

export interface BillingProfileUpdateInfo {
  cpfCnpj: string
}

export interface TokenPackPurchaseInfo {
  tokens: number
  payment: PaymentInfo
}

export type SubscriptionStatus = 'none' | 'pending' | 'active' | 'overdue' | 'canceled'

export interface AgentSubscriptionInfo {
  status: SubscriptionStatus
  planKey: string | null
  planName: string | null
  billingCycle: BillingCycle | null
  value: number | null
  method: PaymentMethod | null
  card: CardSummaryInfo | null
  nextDueDate: string | null
  endsAt: string | null
  scheduledPlanKey: string | null
  scheduledPlanName: string | null
  scheduledBillingCycle: BillingCycle | null
  /** Compra pendente da assinatura (primeira cobrança ou renovação a pagar); mesmo id de `GET /purchases/{id}/payment`. */
  pendingPurchaseId: number | null
  /** "2027-01-08": data em que a conta congelou (só com status `overdue`). */
  overdueSince?: string | null
  /** Feature 033: plano vencido sem pagamento (substitui a tolerância `graceEndsAt` da 032). */
  frozen: boolean
  /** Feature 035: renovação paga (downgrade) que aguarda o fim do período: data em que passa a valer. */
  pendingApplyAt?: string | null
  /** Feature 035: nome do plano da renovação paga que aguarda o fim do período. */
  pendingPlanName?: string | null
}

export interface SubscriptionCheckoutInfo {
  planKey: string
  billingCycle: BillingCycle
  /** Confirma a perda de recursos (regra da feature 028). */
  confirm: boolean
  payment: PaymentInfo
}

export interface SubscriptionCardUpdateInfo {
  /** Ausente com `useSavedCard`. */
  creditCard?: CreditCardInfo
  /** Ausente com `useSavedCard`. */
  creditCardHolder?: CreditCardHolderInfo
  /** Feature 034: salva o cartão novo se a troca der certo. */
  saveCard?: boolean
  /** Feature 034: usa o cartão salvo na assinatura. */
  useSavedCard?: boolean
}

/**
 * `dados` do 409 de `POST /agents/{id}/subscription`: erro `subscription_pending` (com
 * `pendingPurchaseId`) ou `plan_change_confirmation_required` (com `lostFeatures`).
 */
export interface SubscriptionConflictInfo {
  pendingPurchaseId: number | null
  lostFeatures: PlanFeature[]
}

/** Códigos em `erros` das respostas de pagamento. */
export const PAYMENT_ERROR_CODES = {
  subscriptionPending: 'subscription_pending',
  confirmationRequired: 'plan_change_confirmation_required',
  paymentRequired: 'payment_required',
  paymentPending: 'payment_pending',
  paymentRefused: 'payment_refused',
  paymentUnavailable: 'payment_unavailable',
  /** Feature 034: não há cartão salvo (ou ele deixou de valer). */
  savedCardUnavailable: 'saved_card_unavailable',
} as const

/** Mensagens fixas da API para o cartão salvo (feature 034); usadas se a resposta vier sem texto. */
export const SAVED_CARD_REFUSED_MESSAGE = 'O cartão salvo foi recusado. Use outro cartão.'
export const SAVED_CARD_UNAVAILABLE_MESSAGE = 'Não há cartão salvo. Use outro cartão.'

/** Resposta de `PUT /agents/{id}/subscription/card`. */
export interface SubscriptionCardResultInfo {
  card: CardSummaryInfo
}

/** Resultado das chamadas de pagamento: o envelope `Result` mais o status HTTP (0 = falha de rede). */
export interface PaymentResult<T> extends Result<T> {
  httpStatus: number
}

export const isFinalPaymentStatus = (status: PaymentStatus) => FINAL_PAYMENT_STATUSES.includes(status)

/** O `dados` de uma resposta (inclusive de erro, como o 409) é um `PaymentCheckoutInfo`? */
export const isPaymentCheckout = (value: unknown): value is PaymentCheckoutInfo =>
  typeof value === 'object' &&
  value !== null &&
  typeof (value as PaymentCheckoutInfo).purchaseId === 'number' &&
  typeof (value as PaymentCheckoutInfo).status === 'string'
