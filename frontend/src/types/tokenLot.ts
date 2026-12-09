/** Feature 033: lotes de tokens com validade (`GET agents/{id}/token-lots`, contracts/api.md). */

export type TokenLotSource = 'plan' | 'purchase'

export type TokenLotStatus = 'active' | 'exhausted' | 'expired' | 'refunded' | 'replaced'

/** Em cada lote, `tokensGranted = tokensUsed + tokensRemaining + tokensExpired + tokensRevoked`. */
export interface TokenLotInfo {
  lotId: number
  source: TokenLotSource
  /** Nome do plano nos lotes `plan`; nulo nas compras. */
  planName: string | null
  tokensGranted: number
  tokensUsed: number
  tokensRemaining: number
  tokensExpired: number
  tokensRevoked: number
  /** Instante UTC (ISO 8601). */
  startsAt: string
  /** Instante UTC (ISO 8601). */
  expiresAt: string
  status: TokenLotStatus
  /** Ativo e vence em até 7 dias. */
  expiringSoon: boolean
  agentPurchaseId: number | null
}

export interface TokenLotPage {
  items: TokenLotInfo[]
  page: number
  pageSize: number
  total: number
}
