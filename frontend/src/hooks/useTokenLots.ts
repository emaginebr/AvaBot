import { useCallback, useEffect, useState } from 'react'
import { AiConfigService } from '../Services/AiConfigService'
import type { TokenLotInfo } from '../types/tokenLot'

const DEFAULT_PAGE_SIZE = 20
const LOTS_FAILURE = 'Não foi possível carregar os lotes de tokens'

interface LoadedState {
  key: string
  /** Agente da consulta: a lista anterior só continua na tela para o mesmo agente. */
  agentId: number
  items: TokenLotInfo[]
  total: number
  /** Página dos itens exibidos (numa falha, a página anterior continua na tela). */
  page: number
  error: string | null
}

interface PageState {
  agentId: number | null
  page: number
}

/** Estado devolvido pelo `useTokenLots` (consumido pelo `TokenLotsTable`). */
export interface TokenLotListState {
  items: TokenLotInfo[]
  total: number
  /** Página exibida. */
  page: number
  pageSize: number
  setPage: (page: number) => void
  /** Primeira carga (sem nada para mostrar ainda). */
  loading: boolean
  /** Troca de página ou recarga com a lista anterior na tela. */
  refreshing: boolean
  error: string | null
  reload: () => void
}

/**
 * Lotes de tokens do agente (feature 033), paginados. Trocar de agente volta para a página 1; numa
 * falha ao trocar de página, a página anterior continua na tela com o erro.
 */
export const useTokenLots = (agentId: number | null, pageSize = DEFAULT_PAGE_SIZE): TokenLotListState => {
  const [pageState, setPageState] = useState<PageState>({ agentId, page: 1 })
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<LoadedState | null>(null)
  const requestedPage = pageState.agentId === agentId ? pageState.page : 1
  const key = `${agentId ?? 'none'}|${requestedPage}|${pageSize}|${reloadToken}`

  useEffect(() => {
    if (agentId == null) return
    let alive = true
    const fail = (message: string) =>
      setState((prev) =>
        prev && prev.agentId === agentId && prev.items.length > 0
          ? { ...prev, key, error: message }
          : { key, agentId, items: [], total: 0, page: requestedPage, error: message },
      )

    AiConfigService.getTokenLots(agentId, requestedPage, pageSize)
      .then((result) => {
        if (!alive) return
        if (result.sucesso && result.dados) {
          setState({
            key,
            agentId,
            items: result.dados.items ?? [],
            total: result.dados.total ?? 0,
            page: requestedPage,
            error: null,
          })
        } else {
          fail(result.mensagem || LOTS_FAILURE)
        }
      })
      .catch((err: unknown) => {
        if (!alive) return
        console.error('[useTokenLots] falha ao carregar os lotes:', err)
        fail(LOTS_FAILURE)
      })
    return () => {
      alive = false
    }
    // A chave já inclui o agente, a página e a recarga.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const setPage = useCallback((next: number) => setPageState({ agentId, page: Math.max(1, next) }), [agentId])
  const reload = useCallback(() => setReloadToken((t) => t + 1), [])

  const current = agentId != null && state?.key === key ? state : null
  // Troca de página ou recarga do mesmo agente: a lista anterior continua na tela.
  const previous = agentId != null && state?.agentId === agentId ? state : null
  const shown = current ?? previous

  return {
    items: shown?.items ?? [],
    total: shown?.total ?? 0,
    page: shown?.page ?? requestedPage,
    pageSize,
    setPage,
    loading: agentId != null && !shown,
    refreshing: agentId != null && !current && Boolean(previous),
    error: current?.error ?? null,
    reload,
  }
}
