import type {
  AgentAiConfigInfo,
  AgentAiConfigUpdateInfo,
  AiCatalogInfo,
  AiConnectionTestResult,
  ChatBlocksSummaryInfo,
  ChatProtectionInfo,
  ChatProtectionUpdateInfo,
  TokenQuotaInfo,
} from '../types/aiConfig'
import type { Result } from '../types/result'
import type { TokenLotPage } from '../types/tokenLot'
import { AuthService } from './AuthService'

const getApiUrl = () => import.meta.env.VITE_API_URL

const handleResponse = async <T>(response: Response, action: string): Promise<Result<T>> => {
  if (AuthService.handleUnauthorized(response)) {
    console.warn(`[AiConfigService] ${action} — 401 Unauthorized, redirecionando para login`)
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
    console.error(`[AiConfigService] ${action} — HTTP ${response.status}:`, mensagem)
    return { sucesso: false, mensagem, erros: errorBody?.erros || [], dados: null as T }
  }

  return response.json()
}

const jsonHeaders = () => ({ ...AuthService.getAuthHeaders(), 'Content-Type': 'application/json' })

/** Feature 027: catálogo de modelos, configuração de IA do agente, teste de conexão e saldo. */
export const AiConfigService = {
  getCatalog: async (): Promise<Result<AiCatalogInfo>> => {
    const response = await fetch(`${getApiUrl()}/ai/catalog`, { headers: AuthService.getAuthHeaders() })
    return handleResponse(response, 'getCatalog')
  },

  getConfig: async (agentId: number): Promise<Result<AgentAiConfigInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/ai-config`, { headers: AuthService.getAuthHeaders() })
    return handleResponse(response, 'getConfig')
  },

  updateConfig: async (agentId: number, info: AgentAiConfigUpdateInfo): Promise<Result<AgentAiConfigInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/ai-config`, {
      method: 'PUT',
      headers: jsonHeaders(),
      body: JSON.stringify(info),
    })
    return handleResponse(response, 'updateConfig')
  },

  testConnection: async (agentId: number, info: AgentAiConfigUpdateInfo): Promise<Result<AiConnectionTestResult>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/ai-config/test`, {
      method: 'POST',
      headers: jsonHeaders(),
      body: JSON.stringify(info),
    })
    return handleResponse(response, 'testConnection')
  },

  getQuota: async (agentId: number): Promise<Result<TokenQuotaInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/token-quota`, { headers: AuthService.getAuthHeaders() })
    return handleResponse(response, 'getQuota')
  },

  /** Feature 033: lotes de tokens do agente, do mais recente para o mais antigo (`pageSize` de 1 a 50). */
  getTokenLots: async (agentId: number, page: number, pageSize: number): Promise<Result<TokenLotPage>> => {
    const params = new URLSearchParams({ page: String(page), pageSize: String(pageSize) })
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/token-lots?${params}`, {
      headers: AuthService.getAuthHeaders(),
    })
    return handleResponse(response, 'getTokenLots')
  },

  /** Feature 040: teto diário do canal público e o consumo de hoje. */
  getChatProtection: async (agentId: number): Promise<Result<ChatProtectionInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/chat-protection`, { headers: AuthService.getAuthHeaders() })
    return handleResponse(response, 'getChatProtection')
  },

  /** Feature 040/041: estado completo do teto e dos limites (`null` = padrão). Só o dono. */
  updateChatProtection: async (agentId: number, info: ChatProtectionUpdateInfo): Promise<Result<ChatProtectionInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/chat-protection`, {
      method: 'PUT',
      headers: jsonHeaders(),
      body: JSON.stringify(info),
    })
    return handleResponse(response, 'updateChatProtection')
  },

  /** Feature 040: perguntas recusadas hoje e nos últimos `days` dias. */
  getChatBlocks: async (agentId: number, days = 30): Promise<Result<ChatBlocksSummaryInfo>> => {
    const response = await fetch(`${getApiUrl()}/agents/${agentId}/chat-blocks?days=${days}`, { headers: AuthService.getAuthHeaders() })
    return handleResponse(response, 'getChatBlocks')
  },
}
