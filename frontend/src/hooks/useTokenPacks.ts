import { useCallback, useEffect, useState } from 'react'
import { TokenPackService } from '../Services/TokenPackService'
import type { TokenQuotaInfo } from '../types/aiConfig'
import type { TokenPackInfo } from '../types/plan'
import type { Result } from '../types/result'

interface LoadedState {
  key: string
  packs: TokenPackInfo[]
  error: string | null
}

const FAILURE_MESSAGE = 'Não foi possível carregar os pacotes de tokens'

/** Pacotes de tokens avulsos do agente (feature 028): lista e compra (só o dono). */
export const useTokenPacks = (agentId: number | null) => {
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<LoadedState | null>(null)
  const [adding, setAdding] = useState<number | null>(null)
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

  /** Adiciona o pacote; no sucesso recarrega a lista e devolve o saldo atualizado. */
  const add = useCallback(
    async (tokens: number): Promise<Result<TokenQuotaInfo>> => {
      if (agentId == null) return { sucesso: false, mensagem: 'Selecione um agente.', erros: [], dados: null as unknown as TokenQuotaInfo }
      setAdding(tokens)
      try {
        const result = await TokenPackService.add(agentId, tokens)
        if (result.sucesso) reload()
        return result
      } catch {
        return { sucesso: false, mensagem: 'Erro de rede ao adicionar tokens.', erros: [], dados: null as unknown as TokenQuotaInfo }
      } finally {
        setAdding(null)
      }
    },
    [agentId, reload],
  )

  const current = agentId != null && state?.key === key ? state : null
  // Durante a recarga (depois de adicionar), a lista anterior do mesmo agente continua na tela.
  const previous = agentId != null && state?.key.startsWith(`${agentId}|`) ? state : null

  return {
    packs: current?.packs ?? previous?.packs ?? [],
    loading: agentId != null && !current && !previous,
    error: current?.error ?? null,
    /** Tamanho do pacote sendo adicionado (null = nenhum). */
    adding,
    add,
    reload,
  }
}
