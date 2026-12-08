import { useCallback, useEffect, useState } from 'react'
import { TokenPackService } from '../Services/TokenPackService'
import type { TokenPackInfo } from '../types/plan'

interface LoadedState {
  key: string
  packs: TokenPackInfo[]
  error: string | null
}

const FAILURE_MESSAGE = 'Não foi possível carregar os pacotes de tokens'

/**
 * Pacotes de tokens avulsos do agente (feature 028): lista e recarga. A compra é paga
 * (feature 032) e passa pelo checkout em página (`/admin/plan/checkout?tipo=tokens`).
 */
export const useTokenPacks = (agentId: number | null) => {
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<LoadedState | null>(null)
  const key = `${agentId ?? 'none'}|${reloadToken}`

  useEffect(() => {
    if (agentId == null) return
    let alive = true
    TokenPackService.list(agentId)
      .then((result) => {
        if (!alive) return
        setState(
          result.sucesso && result.dados
            ? { key, packs: result.dados.packs ?? [], error: null }
            : { key, packs: [], error: result.mensagem || FAILURE_MESSAGE },
        )
      })
      .catch((err: unknown) => {
        if (!alive) return
        console.error('[useTokenPacks] falha ao carregar os pacotes:', err)
        setState({ key, packs: [], error: FAILURE_MESSAGE })
      })
    return () => {
      alive = false
    }
    // A chave já inclui o agente.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const reload = useCallback(() => setReloadToken((t) => t + 1), [])

  const current = agentId != null && state?.key === key ? state : null
  // Durante a recarga (depois de uma compra), a lista anterior do mesmo agente continua na tela.
  const previous = agentId != null && state?.key.startsWith(`${agentId}|`) ? state : null

  return {
    packs: current?.packs ?? previous?.packs ?? [],
    loading: agentId != null && !current && !previous,
    error: current?.error ?? null,
    reload,
  }
}
