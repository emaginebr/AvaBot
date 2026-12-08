import { useCallback, useEffect, useState } from 'react'
import { AgentMcpTokenService } from '../Services/AgentMcpTokenService'
import type {
  AgentFunctionLogInfo,
  AgentMcpTokenCreatedInfo,
  AgentMcpTokenInfo,
  AgentMcpTokenListInfo,
} from '../types/mcpToken'
import type { Result } from '../types/result'

/** Limite de tokens ativos por agente usado enquanto a lista não chega. */
const DEFAULT_MAX_ACTIVE = 10
const TOKENS_FAILURE = 'Não foi possível carregar os tokens'
const LOGS_FAILURE = 'Não foi possível carregar o registro de uso'
const NETWORK_FAILURE = 'Erro ao conectar com o servidor'

const networkFailure = <T>(): Result<T> => ({ sucesso: false, mensagem: NETWORK_FAILURE, erros: [], dados: null as T })

interface TokensState {
  key: string
  list: AgentMcpTokenListInfo | null
  error: string | null
}

/**
 * Tokens MCP do agente (feature 029): lista, criação e revogação. O valor completo do token só
 * existe no Result devolvido por `create`; nunca entra no estado deste hook.
 */
export const useAgentMcpTokens = (agentId: number | null) => {
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<TokensState | null>(null)
  const [creating, setCreating] = useState(false)
  const [revokingId, setRevokingId] = useState<number | null>(null)
  const key = `${agentId ?? 'none'}|${reloadToken}`

  useEffect(() => {
    if (agentId == null) return
    let alive = true
    AgentMcpTokenService.list(agentId)
      .then((result) => {
        if (!alive) return
        setState(
          result.sucesso && result.dados
            ? { key, list: result.dados, error: null }
            : { key, list: null, error: result.mensagem || TOKENS_FAILURE },
        )
      })
      .catch(() => {
        if (alive) setState({ key, list: null, error: TOKENS_FAILURE })
      })
    return () => {
      alive = false
    }
    // A chave já inclui o agente e a recarga.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const reload = useCallback(() => setReloadToken((t) => t + 1), [])

  const create = useCallback(
    async (name: string): Promise<Result<AgentMcpTokenCreatedInfo>> => {
      if (agentId == null) return networkFailure<AgentMcpTokenCreatedInfo>()
      setCreating(true)
      try {
        const result = await AgentMcpTokenService.create(agentId, { name })
        if (result.sucesso) reload()
        return result
      } catch {
        return networkFailure<AgentMcpTokenCreatedInfo>()
      } finally {
        setCreating(false)
      }
    },
    [agentId, reload],
  )

  const revoke = useCallback(
    async (tokenId: number): Promise<Result<AgentMcpTokenInfo>> => {
      if (agentId == null) return networkFailure<AgentMcpTokenInfo>()
      setRevokingId(tokenId)
      try {
        const result = await AgentMcpTokenService.revoke(agentId, tokenId)
        if (result.sucesso) reload()
        return result
      } catch {
        return networkFailure<AgentMcpTokenInfo>()
      } finally {
        setRevokingId(null)
      }
    },
    [agentId, reload],
  )

  const current = agentId != null && state?.key === key ? state : null
  // Durante a recarga (depois de criar ou revogar), a lista anterior do mesmo agente continua na tela.
  const previous = agentId != null && state?.key.startsWith(`${agentId}|`) ? state : null
  const list = current?.list ?? previous?.list ?? null

  return {
    tokens: list?.tokens ?? [],
    activeCount: list?.activeCount ?? 0,
    maxActive: list?.maxActive ?? DEFAULT_MAX_ACTIVE,
    loading: agentId != null && !current && !previous,
    error: current?.error ?? null,
    creating,
    revokingId,
    create,
    revoke,
    reload,
  }
}

interface LogsState {
  key: string
  items: AgentFunctionLogInfo[]
  total: number
  error: string | null
}

/** Registro de uso das funções do agente (tokens e chat do painel), paginado. */
export const useAgentMcpLogs = (agentId: number | null, pageSize = 20) => {
  const [page, setPage] = useState(1)
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<LogsState | null>(null)
  const key = `${agentId ?? 'none'}|${page}|${pageSize}|${reloadToken}`

  useEffect(() => {
    if (agentId == null) return
    let alive = true
    AgentMcpTokenService.listLogs(agentId, page, pageSize)
      .then((result) => {
        if (!alive) return
        setState(
          result.sucesso && result.dados
            ? { key, items: result.dados.items ?? [], total: result.dados.total ?? 0, error: null }
            : { key, items: [], total: 0, error: result.mensagem || LOGS_FAILURE },
        )
      })
      .catch(() => {
        if (alive) setState({ key, items: [], total: 0, error: LOGS_FAILURE })
      })
    return () => {
      alive = false
    }
    // A chave já inclui agente, página e recarga.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const reload = useCallback(() => setReloadToken((t) => t + 1), [])

  const current = agentId != null && state?.key === key ? state : null
  const previous = agentId != null && state?.key.startsWith(`${agentId}|`) ? state : null
  const shown = current ?? previous

  return {
    items: shown?.items ?? [],
    total: shown?.total ?? 0,
    page,
    pageSize,
    setPage,
    /** Primeira carga do agente (sem nada para mostrar ainda). */
    loading: agentId != null && !shown,
    /** Recarga ou troca de página com a lista anterior na tela. */
    refreshing: agentId != null && !current && Boolean(previous),
    error: current?.error ?? null,
    reload,
  }
}
