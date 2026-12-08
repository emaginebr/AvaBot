import { useCallback, useEffect, useState } from 'react'
import { PurchaseService } from '../Services/PurchaseService'
import type { AgentPurchaseInfo, AgentPurchaseListInfo } from '../types/purchase'
import type { Result } from '../types/result'

const DEFAULT_PAGE_SIZE = 20
const PURCHASES_FAILURE = 'Não foi possível carregar as compras'

interface ListState {
  key: string
  items: AgentPurchaseInfo[]
  total: number
  error: string | null
}

interface PageState {
  scope: string | null
  page: number
}

/** Estado devolvido pelos hooks de compras (consumido pelo `PurchaseHistoryTable`). */
export interface PurchaseListState {
  items: AgentPurchaseInfo[]
  total: number
  page: number
  pageSize: number
  setPage: (page: number) => void
  /** Primeira carga da consulta (sem nada para mostrar ainda). */
  loading: boolean
  /** Recarga ou troca de página com a lista anterior na tela. */
  refreshing: boolean
  error: string | null
  reload: () => void
}

/**
 * Lista paginada de compras. `scope` identifica a consulta (agente ou filtro da conta): quando muda,
 * a página volta para 1 e a lista é recarregada. `scope` nulo não consulta nada.
 */
const usePurchaseList = (
  scope: string | null,
  fetchPage: (page: number, pageSize: number) => Promise<Result<AgentPurchaseListInfo>>,
  pageSize: number,
): PurchaseListState => {
  const [pageState, setPageState] = useState<PageState>({ scope, page: 1 })
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<ListState | null>(null)
  const page = pageState.scope === scope ? pageState.page : 1
  const key = `${scope ?? 'none'}|${page}|${pageSize}|${reloadToken}`

  useEffect(() => {
    if (scope == null) return
    let alive = true
    fetchPage(page, pageSize)
      .then((result) => {
        if (!alive) return
        setState(
          result.sucesso && result.dados
            ? { key, items: result.dados.items ?? [], total: result.dados.total ?? 0, error: null }
            : { key, items: [], total: 0, error: result.mensagem || PURCHASES_FAILURE },
        )
      })
      .catch(() => {
        if (alive) setState({ key, items: [], total: 0, error: PURCHASES_FAILURE })
      })
    return () => {
      alive = false
    }
    // A chave já inclui a consulta, a página e a recarga.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const setPage = useCallback((next: number) => setPageState({ scope, page: Math.max(1, next) }), [scope])
  const reload = useCallback(() => setReloadToken((t) => t + 1), [])

  const current = scope != null && state?.key === key ? state : null
  // Troca de página ou recarga da mesma consulta: a lista anterior continua na tela.
  const previous = scope != null && state?.key.startsWith(`${scope}|`) ? state : null
  const shown = current ?? previous

  return {
    items: shown?.items ?? [],
    total: shown?.total ?? 0,
    page,
    pageSize,
    setPage,
    loading: scope != null && !shown,
    refreshing: scope != null && !current && Boolean(previous),
    error: current?.error ?? null,
    reload,
  }
}

/** Compras de um agente (página de plano). */
export const useAgentPurchases = (agentId: number | null, pageSize = DEFAULT_PAGE_SIZE) =>
  usePurchaseList(
    agentId == null ? null : `agent:${agentId}`,
    (page, size) => PurchaseService.listByAgent(agentId ?? 0, page, size),
    pageSize,
  )

/** Compras de todos os agentes do usuário, com filtro opcional por agente (página "Compras"). */
export const usePurchases = (agentId: number | null, pageSize = DEFAULT_PAGE_SIZE) =>
  usePurchaseList(
    `me:${agentId ?? 'all'}`,
    (page, size) => PurchaseService.listMine(agentId, page, size),
    pageSize,
  )
