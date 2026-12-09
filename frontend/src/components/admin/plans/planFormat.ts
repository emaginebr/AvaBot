import type { AgentInfo } from '../../../types/agent'
import type {
  BillingCycle,
  PlanChangeKind,
  PlanDirection,
  PlanFeature,
  PlanFeatures,
  PlanInfo,
  PlanPreviewInfo,
} from '../../../types/plan'
import { PLAN_FEATURES, PLAN_FEATURE_LABELS } from '../../../types/plan'
import type { AdminIconName } from '../AdminIcon'
import type { StatusTone } from '../ui/StatusBadge'
import { formatBrl, formatDateOnly } from '../payments/paymentFormat'

const moneyFormat = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 0 })
const centsFormat = new Intl.NumberFormat('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 })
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

/**
 * "R$ 4.704" / "R$ 159,20" (feature 036: com centavos, sempre 2 casas; nunca "R$ 159,2").
 * Valor inteiro continua sem casas, como no restante do painel.
 */
export const formatMoney = (value: number) => {
  const hasCents = Math.abs(value - Math.round(value)) >= 0.005
  return `R$ ${(hasCents ? centsFormat : moneyFormat).format(value)}`
}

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
export const CONSULTING_LABEL = 'Personalizado'

/** Rótulo curto da consultoria onde falta espaço (resumo compacto do checkout). */
export const CONSULTING_SHORT_LABEL = 'Personalizado'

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

// ============================================================================================
// Feature 035: tipo da troca (selo, textos e fatos do wizard), design/spec.md §2
// ============================================================================================

/** Selo de cada tipo de troca: o mesmo tom e ícone do histórico de compras (design D1). */
export const CHANGE_KIND_BADGES: Record<PlanChangeKind, { label: string; tone: StatusTone; icon: AdminIconName }> = {
  upgrade: { label: 'Upgrade', tone: 'ok', icon: 'up' },
  to_annual: { label: 'Troca para anual', tone: 'ok', icon: 'refresh' },
  downgrade: { label: 'Downgrade', tone: 'warn', icon: 'down' },
  to_monthly: { label: 'Troca para mensal', tone: 'warn', icon: 'refresh' },
  cancel: { label: 'Cancelar plano pago', tone: 'err', icon: 'x' },
  current: { label: 'Plano atual', tone: 'info', icon: 'check' },
}

const CYCLE_WORDS: Record<BillingCycle, string> = { monthly: 'mensal', annual: 'anual' }

/** Dados de uma troca de plano para os textos do wizard. */
export interface PlanChangeContext {
  preview: PlanPreviewInfo
  targetName: string
  targetCycle: BillingCycle
  currentName: string
  currentCycle: BillingCycle
  /** Fim do período em vigor, usado quando a prévia não traz `effectiveAt`/`nextChargeDate`. */
  periodEnd: string | null
}

/** Troca sem cobrança agora (downgrade, troca para mensal ou cancelamento): wizard de 2 passos (design D4). */
export const isNoChargeChange = (preview: PlanPreviewInfo | null | undefined): boolean =>
  preview != null && !preview.chargeNow && preview.changeKind !== 'current'

/** Os nomes levam o ciclo quando ele muda: "Business anual" → "Business mensal". */
const namesOf = (ctx: PlanChangeContext) => {
  const withCycle = ctx.targetCycle !== ctx.currentCycle
  return {
    current: withCycle ? `${ctx.currentName} ${CYCLE_WORDS[ctx.currentCycle]}` : ctx.currentName,
    target: withCycle ? `${ctx.targetName} ${CYCLE_WORDS[ctx.targetCycle]}` : ctx.targetName,
  }
}

/** Data (dd/mm/aaaa) em que a troca sem cobrança vale: o fim do período em vigor. */
export const planChangeDate = (ctx: PlanChangeContext): string | null => {
  const raw = ctx.preview.effectiveAt ?? ctx.preview.nextChargeDate ?? ctx.periodEnd
  return raw ? formatDateOnly(raw) : null
}

/** Valor das próximas cobranças (o preço cheio do ciclo). */
export const planChangeNextAmount = (preview: PlanPreviewInfo) => preview.nextChargeAmount ?? preview.listAmount

/** Texto do bloco "O que acontece" (design §2.2; D10: sem crédito, não fala em desconto). */
export const planChangeText = (ctx: PlanChangeContext): string => {
  const { preview } = ctx
  const names = namesOf(ctx)
  const date = planChangeDate(ctx) ?? 'o fim do período'
  if (preview.changeKind === 'current') {
    return 'Este já é o plano e o ciclo do agente. Escolha outro plano ou outro ciclo para continuar.'
  }
  if (preview.chargeNow) {
    const target = preview.changeKind === 'to_annual' ? `${ctx.targetName} anual` : names.target
    return preview.prorationCredit > 0
      ? `Cobrança agora, com desconto do que resta do plano atual. O ${target} começa assim que o pagamento for confirmado.`
      : `Cobrança agora. O ${target} começa assim que o pagamento for confirmado.`
  }
  if (preview.changeKind === 'cancel') {
    return `Seu plano continua ${names.current} até ${date}. Depois, o agente passa ao Gratuito.`
  }
  return `Sem cobrança agora. Seu plano continua ${names.current} até ${date}. Depois, a cobrança do ${names.target} (${formatBrl(
    planChangeNextAmount(preview),
  )}) é gerada e ele passa a valer quando for pago.`
}

/** `intro` do `PlanChangeSummary` por caso (design §3.3). */
export const planChangeIntro = (ctx: PlanChangeContext): string => {
  const names = namesOf(ctx)
  const date = planChangeDate(ctx) ?? 'o fim do período'
  if (ctx.preview.chargeNow || ctx.preview.changeKind === 'current') {
    return 'A troca vale quando o pagamento for confirmado. Até lá, o plano atual continua.'
  }
  if (ctx.preview.changeKind === 'cancel') return `O ${names.current} continua até ${date}. Depois, o agente passa ao Gratuito.`
  return `A troca vale quando a cobrança do ${names.target} for paga, a partir de ${date}. Até lá, o ${names.current} continua com todos os recursos e tokens.`
}

/** Rótulo do checkbox de perdas (design §3.3). */
export const planChangeLossLabel = (ctx: PlanChangeContext): string =>
  ctx.preview.changeKind === 'cancel' && !ctx.preview.chargeNow
    ? `Entendi que os recursos marcados em vermelho serão desligados em ${planChangeDate(ctx) ?? 'o fim do período'}.`
    : 'Entendi que os recursos marcados em vermelho serão desligados quando o pagamento for confirmado.'

/** Linha de fatos sob o texto do caso (design §2.2). */
export const planChangeFacts = (ctx: PlanChangeContext): { label: string; value: string }[] => {
  const { preview } = ctx
  if (preview.changeKind === 'current') return []
  if (preview.chargeNow) {
    return [
      { label: 'Cobrança agora', value: formatBrl(preview.totalAmount) },
      { label: 'Vale a partir de', value: 'Confirmação do pagamento' },
    ]
  }
  const date = planChangeDate(ctx)
  const facts = [{ label: 'Cobrança agora', value: formatBrl(0) }]
  if (date) facts.push({ label: 'Vale a partir de', value: date })
  if (preview.changeKind !== 'cancel') facts.push({ label: 'Próxima cobrança', value: formatBrl(planChangeNextAmount(preview)) })
  return facts
}

const listFormat = new Intl.ListFormat('pt-BR', { type: 'conjunction' })

/** "WhatsApp e MCP" (rótulos curtos de `PLAN_FEATURE_LABELS`). */
export const formatFeatureList = (features: PlanFeature[]) => listFormat.format(features.map((f) => PLAN_FEATURE_LABELS[f]))

/**
 * O plano do agente inclui o recurso? Um agente salvo antes da feature 028 (seleção antiga no
 * navegador) ainda não tem `features`; nesse caso não trava no cliente: o servidor decide.
 */
export const agentHasFeature = (agent: AgentInfo | null | undefined, feature: PlanFeature): boolean =>
  agent?.features?.[feature] ?? true
