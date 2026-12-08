import { AuthService } from './AuthService'
import type { AgentPurchaseListInfo } from '../types/purchase'
import type { Result } from '../types/result'

const getApiUrl = () => import.meta.env.VITE_API_URL

const failure = <T>(mensagem: string, erros: string[] = []): Result<T> =>
  ({ sucesso: false, mensagem, erros, dados: null as T })

const parseResult = async <T>(response: Response, action: string): Promise<Result<T>> => {
  if (AuthService.handleUnauthorized(response)) {
    console.warn(`[PurchaseService] ${action} — 401, redirecionando para login`)
    return failure<T>('Sessão expirada')
  }

  let data: Result<T> | null = null
  try { data = await response.json() } catch { /* não é JSON */ }

  if (!response.ok) {
    const mensagem = data?.mensagem || `Erro ${response.status}: ${response.statusText}`
    console.warn(`[PurchaseService] ${action} — HTTP ${response.status}: ${mensagem}`)
    return failure<T>(mensagem, data?.erros ?? [])
  }

  if (!data) return failure<T>('Resposta inválida do servidor')
  console.log(`[PurchaseService] ${action} — OK`)
  return data
}

export const PurchaseService = {
  /** Compras de um agente (membros do agente). */
  listByAgent: async (agentId: number, page: number, pageSize: number): Promise<Result<AgentPurchaseListInfo>> => {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/purchases?${params}`, {
      headers: AuthService.getAuthHeaders(),
    })
    return parseResult<AgentPurchaseListInfo>(response, 'listByAgent')
  },

  /** Compras de todos os agentes de que o usuário é membro; `agentId` filtra um deles. */
  listMine: async (agentId: number | null, page: number, pageSize: number): Promise<Result<AgentPurchaseListInfo>> => {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
    if (agentId != null) params.set('agentId', String(agentId))
    const response = await fetch(`${getApiUrl()}/me/purchases?${params}`, {
      headers: AuthService.getAuthHeaders(),
    })
    return parseResult<AgentPurchaseListInfo>(response, 'listMine')
  },
}
