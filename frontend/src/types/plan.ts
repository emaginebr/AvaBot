/** Feature 028: planos dos agentes (contracts/api.md). */

import type { PaymentsAvailabilityInfo, TokenPackPriceInfo } from './payment'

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
  /** Tokens de cada período de 30 dias (o nome do campo ficou da feature 028). */
  monthlyTokens: number
  /**
   * Feature 033: consultoria personalizada (só no Max). Informativo: não é um `PlanFeature`, não
   * entra em `lostFeatures` nem trava recursos.
   */
  consulting: boolean
}

export interface PlanCatalogInfo {
  /** Só os planos ativos, na ordem de exibição. */
  plans: PlanInfo[]
  tokenPacks: number[]
  /** Feature 032: preço de cada pacote (ausente numa API anterior à feature). */
  tokenPackPrices?: TokenPackPriceInfo[]
  /** Feature 032: pagamento ligado no ambiente (ausente = desligado). */
  payments?: PaymentsAvailabilityInfo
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
  /**
   * Dados do plano atual (mesmo formato de `GET /plans`), presentes mesmo quando o plano foi
   * retirado; `null` só se a chave sumiu da configuração.
   */
  plan: PlanInfo | null
  history: AgentPlanHistoryInfo[]
  /** Feature 032: troca agendada para a próxima renovação (downgrade pago ou anual → mensal); nula sem agendamento. */
  scheduled?: AgentPlanScheduledInfo | null
  /** Feature 033: "2027-01-08", vencimento do período pago em vigor (data de Brasília); nulo no Gratuito. */
  expiresOn: string | null
  /** Feature 033: plano pago vencido sem pagamento (agente pausado em todos os canais). */
  frozen: boolean
  /** Feature 033: compra em aberto para o "Pagar agora" da conta congelada. */
  pendingPurchaseId: number | null
}

export interface AgentPlanScheduledInfo {
  planKey: string
  planName: string
  billingCycle: BillingCycle
  /** Data em que a troca vale (a renovação). */
  effectiveAt: string
}

/**
 * Feature 032: plano pago pedido sem pagamento. É o `dados` do 402 do `PUT /agents/{id}/plan`
 * (erro `payment_required`) e o campo `requiresPayment` da resposta da criação do agente
 * (que nasce no Gratuito).
 */
export interface RequiresPaymentInfo {
  requiresPayment: boolean
  planKey: string
  billingCycle: BillingCycle
}

/** Uso do seletor de planos: troca (página Plano), escolha (cadastro) ou só leitura (membro). */
export type PlanPickerMode = 'change' | 'select' | 'readonly'

/** Feature 032: ação do botão de um plano na troca ("Assinar e pagar", "Agendar troca"...). */
export interface PlanActionInfo {
  label: string
  /** Botão desabilitado com este motivo na dica (ex.: pagamento desligado). */
  disabledReason?: string | null
}

/** Direção de uma troca de plano, pela ordem do catálogo. */
export type PlanDirection = 'up' | 'down'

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
