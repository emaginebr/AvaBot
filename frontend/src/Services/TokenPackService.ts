import type { TokenPackListInfo } from '../types/plan'
import type { Result } from '../types/result'
import { AuthService } from './AuthService'

const getApiUrl = () => import.meta.env.VITE_API_URL

const handleResponse = async <T>(response: Response, action: string): Promise<Result<T>> => {
  if (AuthService.handleUnauthorized(response)) {
    console.warn(`[TokenPackService] ${action} — 401 Unauthorized, redirecionando para login`)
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
    console.error(`[TokenPackService] ${action} — HTTP ${response.status}:`, mensagem, errorBody?.erros)
    return { sucesso: false, mensagem, erros: errorBody?.erros || [], dados: null as T }
  }

  return response.json()
}

/** Feature 028: pacotes de tokens avulsos do agente (lista). */
export const TokenPackService = {
  /** Mais recentes primeiro, até 50. */
  list: async (agentId: number): Promise<Result<TokenPackListInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/token-packs`, { headers: AuthService.getAuthHeaders() })
    return handleResponse(response, 'list')
  },

  // A compra (POST /agents/{id}/token-packs com pagamento) fica no PaymentService (feature 032).
}
