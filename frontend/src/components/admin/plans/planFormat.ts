import type { AgentInfo } from '../../../types/agent'
import type { BillingCycle, PlanDirection, PlanFeature, PlanFeatures, PlanInfo } from '../../../types/plan'
import { PLAN_FEATURES } from '../../../types/plan'

const moneyFormat = new Intl.NumberFormat('pt-BR', { minimumFractionDigits: 0, maximumFractionDigits: 2 })
const decimalFormat = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 1 })
const integerFormat = new Intl.NumberFormat('pt-BR')

/** Plano com o selo "Recomendado" (decisão de produto; não vem da API). */
export const RECOMMENDED_PLAN_KEY = 'business'

/** Id do título do resumo do plano atual: recebe o foco depois de uma troca de plano. */
export const CURRENT_PLAN_TITLE_ID = 'plano-atual-titulo'

/** id do botão de ação de um plano (o foco volta para ele ao fechar a confirmação inline). */
export const planActionIdOf = (planKey: string) => `plano-${planKey}-acao`

/** id do título do cartão "Assinatura": recebe o foco depois de um agendamento de troca. */
export const SUBSCRIPTION_TITLE_ID = 'plano-assinatura-titulo'

/** "R$ 4.704" / "R$ 392,50". */
export const formatMoney = (value: number) => `R$ ${moneyFormat.format(value)}`

/** "1 milhão", "5 milhões", "1,5 milhão", "500.000". */
export const formatTokenAmount = (tokens: number) => {
  if (tokens >= 1_000_000) {
    const millions = tokens / 1_000_000
    return `${decimalFormat.format(millions)} ${millions < 2 ? 'milhão' : 'milhões'}`
  }
  return integerFormat.format(tokens)
}

/** Feature 033: os tokens do plano valem por períodos de 30 dias a partir do pagamento. */
export const PLAN_TOKENS_PERIOD = 'a cada 30 dias'

/** "1 milhão" / "500 mil" (rótulo de tokens dos planos). */
const formatPlanTokenAmount = (tokens: number) =>
  tokens >= 1_000_000 ? formatTokenAmount(tokens) : `${decimalFormat.format(tokens / 1_000)} mil`

/** "3 milhões de tokens a cada 30 dias", "500 mil tokens a cada 30 dias" ou "Sem tokens incluídos". */
export const formatPlanTokens = (tokens: number) =>
  tokens > 0
    ? `${formatPlanTokenAmount(tokens)}${tokens >= 1_000_000 ? ' de' : ''} tokens ${PLAN_TOKENS_PERIOD}`
    : 'Sem tokens incluídos'

/** Rótulo do bloco de tokens no resumo do plano atual e no checkout. */
export const PLAN_TOKENS_LABEL = 'Tokens a cada 30 dias'

/** Feature 033: item informativo do Max (não é um `PlanFeature`). */
export const CONSULTING_LABEL = 'Consultoria personalizada'

/** Rótulo curto da consultoria onde falta espaço (resumo compacto do checkout). */
export const CONSULTING_SHORT_LABEL = 'Personalizável'

/** Texto da dica da consultoria (contracts/ui.md). */
export const CONSULTING_TIP =
  'Um consultor da AvaBot acompanha a sua conta e adapta o agente às necessidades do seu negócio: configuração, base de conhecimento, integrações e ajustes ao longo do uso.'

/** Economia do anual em reais (0 no Gratuito). */
export const annualSavings = (plan: PlanInfo) => Math.max(0, plan.monthlyPrice * 12 - plan.annualTotalPrice)

export interface PlanPriceParts {
  /** Valor em destaque: "R$ 490" ou "Grátis". */
  main: string
  /** "/mês" (null no Gratuito). */
  unit: string | null
  /** Preço mensal riscado no anual. */
  strike: string | null
  /** "ou R$ 392/mês no anual", "R$ 4.704 por ano" ou "Sem custo". */
  note: string | null
  /** "Economia de R$ 1.176" (só no anual dos planos pagos). */
  savings: string | null
}

/** Partes do preço de um plano no ciclo escolhido (o cartão usa tipografias diferentes em cada uma). */
export const formatPlanPrice = (plan: PlanInfo, cycle: BillingCycle): PlanPriceParts => {
  if (plan.monthlyPrice <= 0) return { main: 'Grátis', unit: null, strike: null, note: 'Sem custo', savings: null }
  if (cycle === 'annual') {
    const savings = annualSavings(plan)
    return {
      main: formatMoney(plan.annualMonthlyPrice),
      unit: '/mês',
      strike: plan.annualMonthlyPrice < plan.monthlyPrice ? formatMoney(plan.monthlyPrice) : null,
      note: `${formatMoney(plan.annualTotalPrice)} por ano`,
      savings: savings > 0 ? `Economia de ${formatMoney(savings)}` : null,
    }
  }
  return {
    main: formatMoney(plan.monthlyPrice),
    unit: '/mês',
    strike: null,
    note: plan.annualMonthlyPrice < plan.monthlyPrice ? `ou ${formatMoney(plan.annualMonthlyPrice)}/mês no anual` : null,
    savings: null,
  }
}

/** Valor de referência por mês no ciclo: "R$ 990/mês", "R$ 792/mês" ou "Grátis". */
export const formatReferencePrice = (plan: PlanInfo, cycle: BillingCycle) => {
  if (plan.monthlyPrice <= 0) return 'Grátis'
  return `${formatMoney(cycle === 'annual' ? plan.annualMonthlyPrice : plan.monthlyPrice)}/mês`
}

/** Desconto do anual exibido no seletor de ciclo (o do primeiro plano pago). */
export const annualDiscountOf = (plans: PlanInfo[]) => plans.find((plan) => plan.monthlyPrice > 0)?.annualDiscountPercent ?? 0

/** Recursos que o destino inclui e o atual não. */
export const gainedFeatures = (from: PlanFeatures, to: PlanFeatures): PlanFeature[] =>
  PLAN_FEATURES.filter((feature) => to[feature] && !from[feature])

/** 'up' | 'down' | null, pela ordem do catálogo (null se a origem for nula ou estiver fora do catálogo). */
export const planDirection = (plans: PlanInfo[] | undefined, fromKey: string | null, toKey: string): PlanDirection | null => {
  if (!plans || !fromKey) return null
  const from = plans.findIndex((plan) => plan.key === fromKey)
  const to = plans.findIndex((plan) => plan.key === toKey)
  if (from < 0 || to < 0 || from === to) return null
  return to > from ? 'up' : 'down'
}

export const CYCLE_LABELS: Record<BillingCycle, string> = { monthly: 'Mensal', annual: 'Anual' }

/**
 * Link antigo da assinatura ao chegar na página de plano (feature 032, T049):
 * `/admin/plan?agente=12&assinar=business&ciclo=monthly`. Hoje redireciona para o checkout em
 * página (`checkoutUrl`, origem `agente-novo`).
 */
export const PLAN_PARAM_AGENT = 'agente'
export const PLAN_PARAM_SUBSCRIBE = 'assinar'
export const PLAN_PARAM_CYCLE = 'ciclo'

/** Feature 032: `dados` de um 402 do `PUT /plan` ou da criação pedindo pagamento. */
export const isRequiresPayment = (value: unknown): boolean =>
  value === true ||
  (typeof value === 'object' && value !== null && (value as { requiresPayment?: unknown }).requiresPayment === true)

/** "07/01/2027". */
export const formatDate = (iso: string) => new Date(iso).toLocaleDateString('pt-BR')

/**
 * O plano do agente inclui o recurso? Um agente salvo antes da feature 028 (seleção antiga no
 * navegador) ainda não tem `features`; nesse caso não trava no cliente: o servidor decide.
 */
export const agentHasFeature = (agent: AgentInfo | null | undefined, feature: PlanFeature): boolean =>
  agent?.features?.[feature] ?? true
