/** Feature 031: histórico de compras de planos e tokens (contracts/api.md). */

import type { BillingCycle } from './plan'

export type PurchaseType = 'upgrade' | 'downgrade' | 'cycle_change' | 'token_pack'

export type PurchasePaymentStatus = 'not_charged'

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
