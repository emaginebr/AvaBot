import type { Result } from '../types/result'
import type { TokenUsageSummaryInfo } from '../types/tokenUsage'
import { AuthService } from './AuthService'

const getApiUrl = () => import.meta.env.VITE_API_URL

const handleResponse = async <T>(response: Response, action: string): Promise<Result<T>> => {
  if (AuthService.handleUnauthorized(response)) {
    console.warn(`[TokenUsageService] ${action} — 401 Unauthorized, redirecionando para login`)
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
    console.error(`[TokenUsageService] ${action} — HTTP ${response.status}:`, mensagem)
    return { sucesso: false, mensagem, erros: errorBody?.erros || [], dados: null as T }
  }

  return response.json()
}

export const TokenUsageService = {
  /** Resumo do consumo de tokens dos agentes do usuário (7, 14 ou 30 dias). */
  getSummary: async (days: number): Promise<Result<TokenUsageSummaryInfo>> => {
    const params = new URLSearchParams({ days: String(days) })
    const response = await fetch(`${getApiUrl()}/usage/summary?${params}`, {
      headers: AuthService.getAuthHeaders(),
    })
    return handleResponse(response, 'getSummary')
  },
}
