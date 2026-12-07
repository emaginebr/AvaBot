/** Consumo de tokens do dashboard (feature 026). Espelha os DTOs de GET /usage/summary. */

export interface TokenUsageTotalInfo {
  inputTokens: number
  outputTokens: number
  totalTokens: number
  requests: number
}

export interface TokenUsageDayInfo {
  /** yyyy-MM-dd, dia de Brasília. */
  date: string
  inputTokens: number
  outputTokens: number
  totalTokens: number
  requests: number
}

export interface TokenUsageAgentInfo {
  agentId: number
  agentName: string
  totalTokens: number
  /** Fração do total do período (0–1). */
  share: number
}

export interface TokenUsageTypeInfo {
  /** chat | searchRewrite | agentTest | knowledgeIngestion (tipos novos podem surgir). */
  type: string
  totalTokens: number
  share: number
}

export interface TokenUsageSummaryInfo {
  days: number
  from: string
  to: string
  total: TokenUsageTotalInfo
  previousTotalTokens: number
  /** Variação sobre o período anterior (0,12 = +12%); null sem consumo anterior. */
  changeRatio: number | null
  daily: TokenUsageDayInfo[]
  byAgent: TokenUsageAgentInfo[]
  byType: TokenUsageTypeInfo[]
}
