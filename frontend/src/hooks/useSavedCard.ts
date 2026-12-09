import { useCallback, useEffect, useState } from 'react'
import { PaymentService } from '../Services/PaymentService'
import type { PaymentResult, SavedCardInfo } from '../types/payment'

interface LoadedState {
  run: number
  card: SavedCardInfo | null
  error: string | null
}

const LOAD_FAILURE = 'Não foi possível carregar a forma de pagamento.'
const REMOVE_FAILURE = 'Não foi possível remover o cartão.'

/**
 * Cartão salvo da conta (feature 034): leitura, recarga e remoção. Só a bandeira, o final e a data
 * chegam aqui (o token nunca sai da API); o estado é local à tela, nada vai para store ou storage.
 *
 * @param enabled sem isso (ex.: quem não é dono no checkout), nada é consultado e `card` fica nulo.
 */
export const useSavedCard = (enabled = true) => {
  const [run, setRun] = useState(0)
  const [state, setState] = useState<LoadedState | null>(null)
  const [removing, setRemoving] = useState(false)

  useEffect(() => {
    if (!enabled) return
    let alive = true
    PaymentService.getSavedCard().then((result) => {
      if (!alive) return
      setState(
        result.sucesso
          ? { run, card: result.dados ?? null, error: null }
          : { run, card: null, error: result.mensagem || LOAD_FAILURE },
      )
    })
    return () => {
      alive = false
    }
  }, [enabled, run])

  /** Busca de novo (ex.: o cartão sumiu ou acabou de ser salvo). O cartão anterior fica até a resposta. */
  const reload = useCallback(() => setRun((r) => r + 1), [])

  /** Remove o cartão salvo; no sucesso, o estado já fica vazio. */
  const remove = useCallback(async (): Promise<PaymentResult<null>> => {
    setRemoving(true)
    try {
      const result = await PaymentService.deleteSavedCard()
      if (result.sucesso) setState((prev) => ({ run: prev?.run ?? 0, card: null, error: null }))
      return result.sucesso ? result : { ...result, mensagem: result.mensagem || REMOVE_FAILURE }
    } finally {
      setRemoving(false)
    }
  }, [])

  const current = enabled && state?.run === run ? state : null
  // Na recarga, o cartão anterior continua valendo até a resposta.
  const shown = enabled ? (current ?? state) : null

  return {
    card: shown?.card ?? null,
    /** Primeira carga em andamento. */
    loading: enabled && state == null,
    /** A primeira consulta terminou (com ou sem cartão). */
    loaded: enabled && state != null,
    error: current?.error ?? null,
    removing,
    reload,
    remove,
  }
}

export type SavedCardState = ReturnType<typeof useSavedCard>
