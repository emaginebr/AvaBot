import { useCallback, useEffect, useState } from 'react'
import { TokenUsageService } from '../Services/TokenUsageService'
import type { TokenUsageSummaryInfo } from '../types/tokenUsage'

interface LoadedState {
  /** Período + recarga a que a resposta pertence. */
  key: string
  data: TokenUsageSummaryInfo | null
  error: string | null
}

const FAILURE_MESSAGE = 'Não foi possível carregar o consumo de tokens'

/**
 * Consumo de tokens do período do dashboard (feature 026). A resposta fica presa à chave
 * (período + recarga), então uma resposta atrasada de outro período nunca aparece.
 */
export const useTokenUsage = (period: number) => {
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<LoadedState | null>(null)
  const key = `${period}|${reloadToken}`

  useEffect(() => {
    let alive = true
    TokenUsageService.getSummary(period)
      .then((result) => {
        if (!alive) return
        setState(
          result.sucesso && result.dados
            ? { key, data: result.dados, error: null }
            : { key, data: null, error: result.mensagem || FAILURE_MESSAGE },
        )
      })
      .catch((err: unknown) => {
        if (!alive) return
        console.error('[useTokenUsage] falha ao carregar o consumo:', err)
        setState({ key, data: null, error: FAILURE_MESSAGE })
      })
    return () => {
      alive = false
    }
    // A chave já inclui o período.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const reload = useCallback(() => setReloadToken((t) => t + 1), [])
  const current = state?.key === key ? state : null

  return {
    data: current?.data ?? null,
    loading: !current,
    error: current?.error ?? null,
    reload,
  }
}
