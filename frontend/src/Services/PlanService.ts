import type {
  AgentPlanChangeInfo,
  AgentPlanInfo,
  BillingCycle,
  PlanCatalogInfo,
  PlanPreviewInfo,
} from '../types/plan'
import type { Result } from '../types/result'
import { AuthService } from './AuthService'

const getApiUrl = () => import.meta.env.VITE_API_URL

/**
 * Envelope `Result`. Nos erros, `dados` é preservado: o 409 da troca traz `lostFeatures` e o 403
 * de recurso fora do plano traz `feature`/`currentPlan`/`requiredPlan` (contracts/api.md).
 */
const handleResponse = async <T>(response: Response, action: string): Promise<Result<T>> => {
  if (AuthService.handleUnauthorized(response)) {
    console.warn(`[PlanService] ${action} — 401 Unauthorized, redirecionando para login`)
    return { sucesso: false, mensagem: 'Sessão expirada', erros: [], dados: null as T }
  }

  if (!response.ok) {
    let errorBody: Result<T> | null = null
    try {
      errorBody = await response.json()
    } catch {
      // response não é JSON
    }
    const mensagem = errorBody?.mensagem || `Erro ${response.status}: ${response.statusText}`
    console.error(`[PlanService] ${action} — HTTP ${response.status}:`, mensagem, errorBody?.erros)
    return { sucesso: false, mensagem, erros: errorBody?.erros || [], dados: (errorBody?.dados ?? null) as T }
  }

  return response.json()
}

/** Feature 028: catálogo de planos, plano do agente e troca. */
export const PlanService = {
  /** Catálogo dos planos ativos (rota anônima). */
  getCatalog: async (): Promise<Result<PlanCatalogInfo>> => {
    const response = await fetch(`${getApiUrl()}/plans`, { headers: AuthService.getAuthHeaders() })
    return handleResponse(response, 'getCatalog')
  },

  getAgentPlan: async (agentId: number): Promise<Result<AgentPlanInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/plan`, { headers: AuthService.getAuthHeaders() })
    return handleResponse(response, 'getAgentPlan')
  },

  /**
   * O que a troca faria, sem trocar (só o dono). Feature 035: devolve também o tipo da troca
   * (`changeKind`), o crédito proporcional e o total. Sem `billingCycle`, a API usa o ciclo atual.
   */
  previewChange: async (agentId: number, planKey: string, billingCycle?: BillingCycle | null): Promise<Result<PlanPreviewInfo>> => {
    const params = new URLSearchParams({ planKey })
    if (billingCycle) params.set('billingCycle', billingCycle)
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/plan/preview?${params}`, {
      headers: AuthService.getAuthHeaders(),
    })
    return handleResponse(response, 'previewChange')
  },

  /** 409 com `dados.lostFeatures` quando há perdas e `confirm` é falso. */
  changePlan: async (agentId: number, info: AgentPlanChangeInfo): Promise<Result<AgentPlanInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/plan`, {
      method: 'PUT',
      headers: AuthService.getAuthHeaders(),
      body: JSON.stringify(info),
    })
    return handleResponse(response, 'changePlan')
  },
}
