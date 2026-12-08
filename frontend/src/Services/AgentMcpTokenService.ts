import { AuthService } from './AuthService'
import type {
  AgentFunctionLogPageInfo,
  AgentMcpTokenCreatedInfo,
  AgentMcpTokenInfo,
  AgentMcpTokenInsertInfo,
  AgentMcpTokenListInfo,
} from '../types/mcpToken'
import type { Result } from '../types/result'

const getApiUrl = () => import.meta.env.VITE_API_URL

const failure = <T>(mensagem: string, erros: string[] = []): Result<T> =>
  ({ sucesso: false, mensagem, erros, dados: null as T })

// Nunca registrar o corpo das respostas: o POST traz o valor completo do token.
const parseResult = async <T>(response: Response, action: string): Promise<Result<T>> => {
  if (AuthService.handleUnauthorized(response)) {
    console.warn(`[AgentMcpTokenService] ${action} — 401, redirecionando para login`)
    return failure<T>('Sessão expirada')
  }

  let data: Result<T> | null = null
  try { data = await response.json() } catch { /* não é JSON */ }

  if (!response.ok) {
    const mensagem = data?.mensagem || `Erro ${response.status}: ${response.statusText}`
    console.warn(`[AgentMcpTokenService] ${action} — HTTP ${response.status}: ${mensagem}`)
    return failure<T>(mensagem, data?.erros ?? [])
  }

  if (!data) return failure<T>('Resposta inválida do servidor')
  console.log(`[AgentMcpTokenService] ${action} — OK`)
  return data
}

export const AgentMcpTokenService = {
  /**
   * Endereço do servidor MCP antes de criar um token (o POST devolve o oficial em `serverUrl`).
   * VITE_API_URL vazio ou relativo = mesma origem.
   */
  getServerUrl: (): string => {
    const api = (getApiUrl() ?? '').replace(/\/+$/, '')
    const base = /^https?:\/\//i.test(api) ? api : `${window.location.origin}${api}`
    return `${base}/mcp`
  },

  list: async (agentId: number): Promise<Result<AgentMcpTokenListInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/mcp-tokens`, {
      headers: AuthService.getAuthHeaders(),
    })
    return parseResult<AgentMcpTokenListInfo>(response, 'list')
  },

  create: async (agentId: number, data: AgentMcpTokenInsertInfo): Promise<Result<AgentMcpTokenCreatedInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/mcp-tokens`, {
      method: 'POST',
      headers: AuthService.getAuthHeaders(),
      body: JSON.stringify(data),
    })
    return parseResult<AgentMcpTokenCreatedInfo>(response, 'create')
  },

  revoke: async (agentId: number, tokenId: number): Promise<Result<AgentMcpTokenInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/mcp-tokens/${tokenId}`, {
      method: 'DELETE',
      headers: AuthService.getAuthHeaders(),
    })
    return parseResult<AgentMcpTokenInfo>(response, 'revoke')
  },

  listLogs: async (agentId: number, page: number, pageSize: number): Promise<Result<AgentFunctionLogPageInfo>> => {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/mcp-logs?${params}`, {
      headers: AuthService.getAuthHeaders(),
    })
    return parseResult<AgentFunctionLogPageInfo>(response, 'listLogs')
  },
}
