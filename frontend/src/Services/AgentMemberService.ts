import { AuthService } from './AuthService'
import type { AgentInviteInfo, AgentMemberInfo } from '../types/agentMember'
import type { Result } from '../types/result'

const getApiUrl = () => import.meta.env.VITE_API_URL

const failure = <T>(mensagem: string, erros: string[] = []): Result<T> =>
  ({ sucesso: false, mensagem, erros, dados: null as T })

// Nunca registrar o corpo das respostas: os convites trazem o token do link.
const parseResult = async <T>(response: Response, action: string): Promise<Result<T>> => {
  if (AuthService.handleUnauthorized(response)) {
    console.warn(`[AgentMemberService] ${action} — 401, redirecionando para login`)
    return failure<T>('Sessão expirada')
  }

  let data: Result<T> | null = null
  try { data = await response.json() } catch { /* não é JSON */ }

  if (!response.ok) {
    const mensagem = data?.mensagem || `Erro ${response.status}: ${response.statusText}`
    console.warn(`[AgentMemberService] ${action} — HTTP ${response.status}: ${mensagem}`)
    return failure<T>(mensagem, data?.erros ?? [])
  }

  if (!data) return failure<T>('Resposta inválida do servidor')
  console.log(`[AgentMemberService] ${action} — OK`)
  return data
}

/** Link que o membro copia e envia para a pessoa convidada. */
export const inviteLink = (token: string): string => `${window.location.origin}/convite/${token}`

export const AgentMemberService = {
  listMembers: async (agentId: number): Promise<Result<AgentMemberInfo[]>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/members`, {
      headers: AuthService.getAuthHeaders(),
    })
    return parseResult<AgentMemberInfo[]>(response, 'listMembers')
  },

  removeMember: async (agentId: number, userId: number): Promise<Result<null>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/members/${userId}`, {
      method: 'DELETE',
      headers: AuthService.getAuthHeaders(),
    })
    return parseResult<null>(response, 'removeMember')
  },

  leave: async (agentId: number): Promise<Result<null>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/members/me`, {
      method: 'DELETE',
      headers: AuthService.getAuthHeaders(),
    })
    return parseResult<null>(response, 'leave')
  },

  listInvites: async (agentId: number): Promise<Result<AgentInviteInfo[]>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/invites`, {
      headers: AuthService.getAuthHeaders(),
    })
    return parseResult<AgentInviteInfo[]>(response, 'listInvites')
  },

  createInvite: async (agentId: number, email: string): Promise<Result<AgentInviteInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/invites`, {
      method: 'POST',
      headers: AuthService.getAuthHeaders(),
      body: JSON.stringify({ email }),
    })
    return parseResult<AgentInviteInfo>(response, 'createInvite')
  },

  cancelInvite: async (agentId: number, inviteId: number): Promise<Result<null>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/invites/${inviteId}`, {
      method: 'DELETE',
      headers: AuthService.getAuthHeaders(),
    })
    return parseResult<null>(response, 'cancelInvite')
  },
}
