import { useCallback, useEffect, useState } from 'react'
import { PaymentService } from '../Services/PaymentService'
import type { PaymentCheckoutInfo } from '../types/payment'
import { isFinalPaymentStatus } from '../types/payment'

/** Intervalo entre consultas enquanto a compra está pendente (research R8). */
export const PAYMENT_POLL_INTERVAL_MS = 3_000
/** Tempo máximo de acompanhamento automático (research R8). */
export const PAYMENT_POLL_LIMIT_MS = 30 * 60 * 1_000

const FAILURE_MESSAGE = 'Não foi possível consultar o pagamento.'

interface StatusState {
  id: number
  checkout: PaymentCheckoutInfo | null
  error: string | null
  timedOut: boolean
}

/**
 * Acompanha a situação de uma compra: consulta `GET /purchases/{id}/payment` a cada 3 s enquanto
 * ela está `pending`, por até 30 min. Para ao desmontar, ao trocar de compra e ao chegar numa
 * situação final.
 *
 * `initial` (a resposta do checkout) evita a primeira consulta: com ela pendente, o acompanhamento
 * começa 3 s depois; final, nem começa. Sem `initial` (reabrir pelo histórico), consulta na hora.
 */
export const usePaymentStatus = (purchaseId: number | null, initial: PaymentCheckoutInfo | null = null) => {
  const [run, setRun] = useState(0)
  const [state, setState] = useState<StatusState | null>(null)
  const seed = initial && purchaseId != null && initial.purchaseId === purchaseId ? initial : null
  const seedStatus = seed?.status ?? null

  useEffect(() => {
    if (purchaseId == null) return
    let alive = true
    let timer: ReturnType<typeof setTimeout> | undefined
    const deadline = Date.now() + PAYMENT_POLL_LIMIT_MS

    const schedule = () => {
      timer = setTimeout(() => {
        if (!alive) return
        if (Date.now() >= deadline) {
          setState((prev) =>
            prev?.id === purchaseId ? { ...prev, timedOut: true } : { id: purchaseId, checkout: null, error: null, timedOut: true },
          )
          return
        }
        void poll()
      }, PAYMENT_POLL_INTERVAL_MS)
    }

    const poll = async () => {
      const result = await PaymentService.getPayment(purchaseId)
      if (!alive) return
      if (result.sucesso && result.dados) {
        const checkout = result.dados
        setState({ id: purchaseId, checkout, error: null, timedOut: false })
        if (!isFinalPaymentStatus(checkout.status)) schedule()
        return
      }
      setState((prev) => ({
        id: purchaseId,
        checkout: prev?.id === purchaseId ? prev.checkout : null,
        error: result.mensagem || FAILURE_MESSAGE,
        timedOut: false,
      }))
      // Falha de rede, 429 ou 5xx: tenta de novo. 403/404: para.
      if (result.httpStatus === 0 || result.httpStatus === 429 || result.httpStatus >= 500) schedule()
    }

    // Recarga manual (run > 0) ou sem checkout inicial: consulta na hora.
    if (seedStatus == null || run > 0) void poll()
    else if (!isFinalPaymentStatus(seedStatus)) schedule()

    return () => {
      alive = false
      clearTimeout(timer)
    }
  }, [purchaseId, seedStatus, run])

  /** Recomeça o acompanhamento (depois do limite de 30 min ou de um erro). */
  const refresh = useCallback(() => setRun((r) => r + 1), [])

  /** Troca a situação exibida por uma resposta já obtida (ex.: a do cancelamento). */
  const replace = useCallback((checkout: PaymentCheckoutInfo) => {
    setState({ id: checkout.purchaseId, checkout, error: null, timedOut: false })
  }, [])

  const current = purchaseId != null && state?.id === purchaseId ? state : null
  const checkout = current?.checkout ?? seed

  return {
    checkout,
    loading: purchaseId != null && !checkout && !current?.error,
    error: current?.error ?? null,
    /** O acompanhamento automático parou (30 min) com a compra ainda pendente. */
    timedOut: Boolean(current?.timedOut) && checkout?.status === 'pending',
    refresh,
    replace,
  }
}
