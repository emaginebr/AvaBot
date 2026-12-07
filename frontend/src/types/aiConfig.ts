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

export interface TokenQuotaInfo {
  /** Falso no modo próprio: os números são só informativos. */
  appliesToAgent: boolean
  periodStart: string
  renewsAt: string
  /** Iguais aos mensais (compatibilidade com a 027). */
  quotaTokens: number
  usedTokens: number
  /** Mensal restante + avulso (feature 028). */
  remainingTokens: number
  blockedMessages: number
  status: TokenQuotaStatus
  /** Feature 028: cota do plano e tokens avulsos, separados. Opcionais até o backend novo subir. */
  monthlyQuotaTokens?: number
  monthlyUsedTokens?: number
  monthlyRemainingTokens?: number
  extraTokens?: number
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

export const SYSTEM_PROMPT_MAX_LENGTH = 20_000
