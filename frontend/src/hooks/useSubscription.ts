import { useCallback, useEffect, useState } from 'react'
import { PaymentService } from '../Services/PaymentService'
import type {
  AgentSubscriptionInfo,
  CardSummaryInfo,
  CreditCardHolderInfo,
  CreditCardInfo,
  PaymentResult,
} from '../types/payment'

interface LoadedState {
  key: string
  data: AgentSubscriptionInfo | null
  error: string | null
}

const FAILURE_MESSAGE = 'Não foi possível carregar a assinatura'

/**
 * Assinatura do plano do agente (feature 032): leitura (membros), cancelamento e troca de cartão
 * (dono). A resposta fica presa ao agente e `reload` busca de novo. Os dados do cartão só passam
 * pelos argumentos de `updateCard`, nunca pelo estado.
 */
export const useSubscription = (agentId: number | null) => {
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<LoadedState | null>(null)
  const [canceling, setCanceling] = useState(false)
  const key = `${agentId ?? 'none'}|${reloadToken}`

  useEffect(() => {
    if (agentId == null) return
    let alive = true
    PaymentService.getSubscription(agentId).then((result) => {
      if (!alive) return
      setState(
        result.sucesso && result.dados
          ? { key, data: result.dados, error: null }
          : { key, data: null, error: result.mensagem || FAILURE_MESSAGE },
      )
    })
    return () => {
      alive = false
    }
    // A chave já inclui o agente.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const reload = useCallback(() => setReloadToken((t) => t + 1), [])

  /** Cancela; o plano continua até `endsAt`. No sucesso, a assinatura nova já fica no estado. */
  const cancel = useCallback(async (): Promise<PaymentResult<AgentSubscriptionInfo>> => {
    if (agentId == null) {
      return { sucesso: false, mensagem: 'Selecione um agente.', erros: [], dados: null as unknown as AgentSubscriptionInfo, httpStatus: 0 }
    }
    setCanceling(true)
    try {
      const result = await PaymentService.cancelSubscription(agentId)
      if (result.sucesso && result.dados) {
        const data = result.dados
        setState((prev) => (prev ? { ...prev, data } : prev))
      }
      return result
    } finally {
      setCanceling(false)
    }
  }, [agentId])

  /** Troca o cartão das próximas cobranças; recarrega a assinatura no sucesso. */
  const updateCard = useCallback(
    async (creditCard: CreditCardInfo, creditCardHolder: CreditCardHolderInfo): Promise<PaymentResult<CardSummaryInfo>> => {
      if (agentId == null) {
        return { sucesso: false, mensagem: 'Selecione um agente.', erros: [], dados: null as unknown as CardSummaryInfo, httpStatus: 0 }
      }
      const result = await PaymentService.updateSubscriptionCard(agentId, { creditCard, creditCardHolder })
      if (result.sucesso) reload()
      return result
    },
    [agentId, reload],
  )

  const current = agentId != null && state?.key === key ? state : null
  // Na recarga, a assinatura anterior do mesmo agente continua na tela.
  const previous = agentId != null && state?.key.startsWith(`${agentId}|`) ? state : null
  const shown = current ?? previous

  return {
    subscription: shown?.data ?? null,
    loading: agentId != null && !shown,
    error: current?.error ?? null,
    canceling,
    reload,
    cancel,
    updateCard,
  }
}

export type SubscriptionState = ReturnType<typeof useSubscription>
