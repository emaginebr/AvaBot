/** Situação de um token MCP do agente (feature 029). */
export type AgentMcpTokenStatus = 'active' | 'revoked'

/** Origem de uma chamada de função: token MCP de um assistente ou chat do painel. */
export type AgentFunctionSource = 'token' | 'panel'

export interface AgentMcpTokenInfo {
  agentMcpTokenId: number
  name: string
  /** Primeiros caracteres do valor, depois de `avabot_agt_` (o valor completo nunca volta). */
  tokenPrefix: string
  createdBy: string | null
  createdAt: string
  lastUsedAt: string | null
  status: AgentMcpTokenStatus
  revokedAt: string | null
}

export interface AgentMcpTokenListInfo {
  /** Ativos primeiro, depois revogados (até 50). */
  tokens: AgentMcpTokenInfo[]
  activeCount: number
  maxActive: number
}

/** Resposta do POST: o item mais o valor completo e o endereço do servidor, só nesta resposta. */
export interface AgentMcpTokenCreatedInfo extends AgentMcpTokenInfo {
  token: string
  serverUrl: string
}

export interface AgentMcpTokenInsertInfo {
  name: string
}

export interface AgentFunctionLogInfo {
  functionName: string
  source: AgentFunctionSource
  /** Nome do token (source = token) ou da pessoa (source = panel). */
  author: string | null
  success: boolean
  errorMessage: string | null
  createdAt: string
}

export interface AgentFunctionLogPageInfo {
  items: AgentFunctionLogInfo[]
  page: number
  pageSize: number
  total: number
}

/** Prefixo dos tokens de agente. */
export const AGENT_MCP_TOKEN_PREFIX = 'avabot_agt_'
