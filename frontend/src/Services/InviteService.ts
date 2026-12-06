import { AuthService } from './AuthService'
import type { AgentInfo } from '../types/agent'
import type { InvitePreviewInfo } from '../types/agentMember'
import type { Result } from '../types/result'

const getApiUrl = () => import.meta.env.VITE_API_URL

const failure = <T>(mensagem: string): Result<T> => ({ sucesso: false, mensagem, erros: [], dados: null as T })

// O token está na URL: nunca registrá-lo no console.
const parseResult = async <T>(response: Response, action: string): Promise<Result<T>> => {
  let data: Result<T> | null = null
  try { data = await response.json() } catch { /* não é JSON */ }

  if (!response.ok) {
    console.warn(`[InviteService] ${action} — HTTP ${response.status}`)
    return failure<T>(data?.mensagem || `Erro ${response.status}: ${response.statusText}`)
  }
  if (!data) return failure<T>('Resposta inválida do servidor')
  return data
}

export const InviteService = {
  /** Resumo público do convite (sem login). Qualquer convite inválido devolve a mesma mensagem. */
  preview: async (token: string): Promise<Result<InvitePreviewInfo>> => {
    const response = await fetch(`${getApiUrl()}/invites/${encodeURIComponent(token)}`)
    return parseResult<InvitePreviewInfo>(response, 'preview')
  },

  /** Aceita com a conta logada, que precisa ter o email convidado. */
  accept: async (token: string): Promise<Result<AgentInfo>> => {
    const response = await fetch(`${getApiUrl()}/invites/${encodeURIComponent(token)}/accept`, {
      method: 'POST',
      headers: AuthService.getAuthHeaders(),
    })
    if (AuthService.handleUnauthorized(response)) return failure<AgentInfo>('Sessão expirada')
    return parseResult<AgentInfo>(response, 'accept')
  },
}
