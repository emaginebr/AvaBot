/** Features 031 e 032: histórico de compras de planos e tokens (contracts/api.md). */

import type { CardSummaryInfo, PaymentMethod, PaymentStatus } from './payment'
import type { BillingCycle } from './plan'

export type PurchaseType = 'upgrade' | 'downgrade' | 'cycle_change' | 'token_pack' | 'renewal'

/** `not_charged` nas compras antigas (feature 031); as demais vêm da cobrança (feature 032). */
export type PurchasePaymentStatus = 'not_charged' | PaymentStatus

export interface AgentPurchaseInfo {
  agentPurchaseId: number
  agentId: number
  agentName: string
  type: PurchaseType
  /** Nome do plano de origem (troca de plano); nulo nos tokens. */
  fromPlan: string | null
  /** Nome do plano de destino (troca de plano); nulo nos tokens. */
  toPlan: string | null
  billingCycle: BillingCycle | null
  /** Quantidade de tokens avulsos; nulo nas trocas de plano. */
  tokens: number | null
  /** Valor de referência; nulo quando não há preço (tokens avulsos, carga inicial). */
  amount: number | null
  currency: string
  paymentStatus: PurchasePaymentStatus
  /** Forma de pagamento; nulo nas compras sem cobrança. */
  paymentMethod?: PaymentMethod | null
  /** Bandeira e final do cartão; nulo fora do cartão. */
  card?: CardSummaryInfo | null
  /** Feature 034: paga com o cartão salvo (o texto da forma de pagamento não muda). */
  paidWithSavedCard?: boolean
  /** Vencimento do PIX ou do boleto. */
  dueDate?: string | null
  paidAt?: string | null
  /** PIX ou boleto pendente: dá para reabrir o pagamento. */
  canReopen?: boolean
  /** Compra pendente e quem pergunta é o dono. */
  canCancel?: boolean
  /** Feature 035: preço cheio do plano; preenchido só quando houve crédito proporcional (> 0). */
  listAmount?: number | null
  /** Feature 035: crédito dos dias não usados do plano anterior; preenchido só quando > 0. */
  prorationCredit?: number | null
  /** Feature 035: renovação paga que só vale no fim do período em vigor (downgrade); nulo nos demais casos. */
  scheduledApplyAt?: string | null
  /** Nome de quem fez; nulo se a conta foi removida. */
  createdBy: string | null
  createdAt: string
}

export interface AgentPurchaseListInfo {
  items: AgentPurchaseInfo[]
  page: number
  pageSize: number
  total: number
}
