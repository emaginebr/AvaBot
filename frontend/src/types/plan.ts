/** Feature 028: planos dos agentes (contracts/api.md). */

export type BillingCycle = 'monthly' | 'annual'

export type PlanFeature = 'customBranding' | 'telegram' | 'whatsapp' | 'powerBI' | 'mcp'

export type PlanChangeReason = 'created' | 'changed' | 'migration'

/** O que o plano do agente inclui (`AgentInfo.features`). */
export interface PlanFeatures {
  customBranding: boolean
  telegram: boolean
  whatsapp: boolean
  powerBI: boolean
  mcp: boolean
}

export interface PlanInfo extends PlanFeatures {
  key: string
  name: string
  monthlyPrice: number
  annualDiscountPercent: number
  annualMonthlyPrice: number
  annualTotalPrice: number
  monthlyTokens: number
}

export interface PlanCatalogInfo {
  /** Só os planos ativos, na ordem de exibição. */
  plans: PlanInfo[]
  tokenPacks: number[]
}

export interface AgentPlanHistoryInfo {
  fromPlanKey: string | null
  toPlanKey: string
  billingCycle: BillingCycle
  reason: PlanChangeReason
  changedBy: string | null
  createdAt: string
}

export interface AgentPlanInfo {
  planKey: string
  planName: string
  billingCycle: BillingCycle
  startedAt: string
  renewsAt: string
  /** O usuário é o dono do agente (só ele troca o plano e adiciona tokens). */
  canChange: boolean
  /** Falso quando o plano atual foi retirado do catálogo. */
  planActive: boolean
  history: AgentPlanHistoryInfo[]
}

export interface PlanPreviewInfo {
  lostFeatures: PlanFeature[]
  newMonthlyTokens: number
  monthlyRemainingAfter: number
  isDowngrade: boolean
}

export interface AgentPlanChangeInfo {
  planKey: string
  billingCycle: BillingCycle
  confirm: boolean
}

export interface TokenPackInfo {
  tokens: number
  addedBy: string | null
  createdAt: string
}

export interface TokenPackListInfo {
  packs: TokenPackInfo[]
}

export const FREE_PLAN_KEY = 'free'

/** Nome efetivo do agente quando o plano não permite personalizar. */
export const DEFAULT_AGENT_NAME = 'Ava'

/** Ordem de exibição dos recursos nos cartões e listas. */
export const PLAN_FEATURES: PlanFeature[] = ['customBranding', 'telegram', 'whatsapp', 'powerBI', 'mcp']

/** Rótulo curto (listas, cartões). */
export const PLAN_FEATURE_LABELS: Record<PlanFeature, string> = {
  customBranding: 'Nome e imagem',
  telegram: 'Telegram',
  whatsapp: 'WhatsApp',
  powerBI: 'Power BI',
  mcp: 'MCP',
}

/** Recurso com artigo, para as frases "O plano X não inclui {recurso}." (contracts/api.md). */
export const PLAN_FEATURE_PHRASES: Record<PlanFeature, string> = {
  customBranding: 'a personalização de nome e imagem',
  telegram: 'o Telegram',
  whatsapp: 'o WhatsApp',
  powerBI: 'o Power BI',
  mcp: 'o MCP',
}
