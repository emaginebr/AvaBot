/** Feature 032: pagamentos pelo Asaas (contracts/api.md). */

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
  /** PDF do boleto, para baixar. Não é uma página de pagamento. */
  bankSlipUrl: string | null
  /** "2026-12-11". */
  dueDate: string | null
}

export interface CardSummaryInfo {
  brand: string | null
  last4: string | null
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
  /** "2027-01-08": vencimento da cobrança em atraso (só com status `overdue`). */
  overdueSince?: string | null
  /** "2027-01-15": depois dessa data o agente volta ao Gratuito (só com status `overdue`). */
  graceEndsAt?: string | null
}

export interface SubscriptionCheckoutInfo {
  planKey: string
  billingCycle: BillingCycle
  /** Confirma a perda de recursos (regra da feature 028). */
  confirm: boolean
  payment: PaymentInfo
}

export interface SubscriptionCardUpdateInfo {
  creditCard: CreditCardInfo
  creditCardHolder: CreditCardHolderInfo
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
} as const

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
