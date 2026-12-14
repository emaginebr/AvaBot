/** Feature 027: "Modelos de IA" (contracts/api.md). Nenhum tipo traz a chave de API. */

export type AiMode = 'avabot' | 'own'
export type AiProvider = 'openai' | 'qwen' | 'claude'
export type AiApiFormat = 'openai' | 'anthropic'

export interface AiCatalogProviderInfo {
  provider: AiProvider
  label: string
  models: string[]
  requiresApiFormat: boolean
  defaultUrls?: Partial<Record<AiApiFormat, string>> | null
}

export interface AiAvaBotModelInfo {
  provider: AiProvider
  providerLabel: string
  model: string
  /** Falso quando falta a chave da AvaBot no ambiente. */
  configured: boolean
}

export interface AiCatalogInfo {
  providers: AiCatalogProviderInfo[]
  avabot: AiAvaBotModelInfo
  defaultSystemPrompt: string
}

export type TokenQuotaStatus = 'ok' | 'low' | 'exhausted'

/** Lote ativo que expira primeiro e o restante dele. */
export interface TokenExpirationInfo {
  /** Instante UTC (ISO 8601). */
  expiresAt: string
  tokens: number
}

/** Próximo lote do plano a liberar (plano anual). */
export interface TokenPlanCreditInfo {
  /** Instante UTC (ISO 8601). */
  startsAt: string
  tokens: number
}

/**
 * Saldo de tokens do agente (feature 033, contracts/api.md): soma dos lotes ativos, cada um com a
 * sua validade. Substitui a cota mensal e o saldo avulso das features 027 e 028.
 */
export interface TokenQuotaInfo {
  /** Falso no modo próprio: os números são só informativos. */
  appliesToAgent: boolean
  /** Restante dos lotes ativos (`planTokens` + `purchasedTokens`). */
  availableTokens: number
  planTokens: number
  purchasedTokens: number
  nextExpiration: TokenExpirationInfo | null
  nextPlanCredit: TokenPlanCreditInfo | null
  /** Tokens de cada período de 30 dias do plano atual (0 no Gratuito e no Basic). */
  planPeriodTokens: number
  frozen: boolean
  status: TokenQuotaStatus
  /** Estatística do mês do calendário (Brasília). */
  monthUsedTokens: number
  blockedMessages: number
}

export interface AgentAiConfigInfo {
  agentId: number
  systemPrompt: string
  mode: AiMode
  provider: AiProvider | null
  model: string | null
  apiFormat: AiApiFormat | null
  baseUrl: string | null
  hasApiKey: boolean
  quota: TokenQuotaInfo
}

export interface AgentAiConfigUpdateInfo {
  systemPrompt?: string | null
  mode: AiMode
  provider?: AiProvider | null
  model?: string | null
  apiFormat?: AiApiFormat | null
  baseUrl?: string | null
  /** Chave nova em texto claro; sai só na requisição. Vazia preserva a salva. */
  apiKey?: string | null
  removeApiKey?: boolean
}

export interface AiConnectionTestResult {
  success: boolean
  message: string
}

/** Feature 040: teto diário do canal público (site, Telegram e WhatsApp) e o consumo de hoje. */
export interface ChatProtectionInfo {
  dailyCapPercent: number
  isDefaultCap: boolean
  defaultCapPercent: number
  dailyCapTokens: number
  todayPublicTokens: number
  capReachedToday: boolean
  canEdit: boolean
}

export interface ChatBlocksPeriodInfo {
  total: number
  byReason: Record<string, number>
  byChannel: Record<string, number>
}

/** Feature 040: perguntas recusadas hoje e nos últimos `days` dias. */
export interface ChatBlocksSummaryInfo {
  days: number
  today: ChatBlocksPeriodInfo
  period: ChatBlocksPeriodInfo
}

export const SYSTEM_PROMPT_MAX_LENGTH = 20_000
