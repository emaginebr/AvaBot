import type { AgentInfo } from '../../../types/agent'
import type { BillingCycle, PlanFeature, PlanInfo } from '../../../types/plan'

const moneyFormat = new Intl.NumberFormat('pt-BR', { minimumFractionDigits: 0, maximumFractionDigits: 2 })
const decimalFormat = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 1 })
const integerFormat = new Intl.NumberFormat('pt-BR')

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

/** "1 milhão de tokens/mês" ou "Sem tokens incluídos". */
export const formatPlanTokens = (tokens: number) =>
  tokens > 0 ? `${formatTokenAmount(tokens)}${tokens >= 1_000_000 ? ' de' : ''} tokens/mês` : 'Sem tokens incluídos'

/** Preço principal e complemento (cobrança anual) de um plano no ciclo escolhido. */
export const formatPlanPrice = (plan: PlanInfo, cycle: BillingCycle): { main: string; note: string | null } => {
  if (plan.monthlyPrice <= 0) return { main: 'Grátis', note: null }
  if (cycle === 'annual') {
    return {
      main: `${formatMoney(plan.annualMonthlyPrice)}/mês`,
      note: `cobrado ${formatMoney(plan.annualTotalPrice)}/ano`,
    }
  }
  return { main: `${formatMoney(plan.monthlyPrice)}/mês`, note: null }
}

export const CYCLE_LABELS: Record<BillingCycle, string> = { monthly: 'Mensal', annual: 'Anual' }

/** "07/01/2027". */
export const formatDate = (iso: string) => new Date(iso).toLocaleDateString('pt-BR')

/**
 * O plano do agente inclui o recurso? Um agente salvo antes da feature 028 (seleção antiga no
 * navegador) ainda não tem `features`; nesse caso não trava no cliente: o servidor decide.
 */
export const agentHasFeature = (agent: AgentInfo | null | undefined, feature: PlanFeature): boolean =>
  agent?.features?.[feature] ?? true
