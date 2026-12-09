import { useCallback, useEffect, useState } from 'react'
import { AiConfigService } from '../Services/AiConfigService'
import type { TokenQuotaInfo } from '../types/aiConfig'

interface LoadedState {
  key: string
  data: TokenQuotaInfo | null
  error: string | null
}

const FAILURE_MESSAGE = 'Não foi possível carregar o saldo de tokens'

/**
 * Saldo de tokens do agente (features 027 e 033): soma dos lotes ativos, próxima expiração e
 * consumo do mês. Resposta presa ao agente + recarga.
 */
export const useTokenQuota = (agentId: number | null) => {
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<LoadedState | null>(null)
  const key = `${agentId ?? 'none'}|${reloadToken}`

  useEffect(() => {
    if (agentId == null) return
    let alive = true
    AiConfigService.getQuota(agentId)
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
        console.error('[useTokenQuota] falha ao carregar o saldo:', err)
        setState({ key, data: null, error: FAILURE_MESSAGE })
      })
    return () => {
      alive = false
    }
    // A chave já inclui o agente.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const reload = useCallback(() => setReloadToken((t) => t + 1), [])
  const current = agentId != null && state?.key === key ? state : null

  return {
    data: current?.data ?? null,
    loading: agentId != null && !current,
    error: current?.error ?? null,
    reload,
  }
}
