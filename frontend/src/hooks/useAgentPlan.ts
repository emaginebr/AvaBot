import { useCallback, useEffect, useState } from 'react'
import { PlanService } from '../Services/PlanService'
import type { AgentPlanInfo, BillingCycle, PlanPreviewInfo } from '../types/plan'
import type { Result } from '../types/result'

interface LoadedState {
  key: string
  data: AgentPlanInfo | null
  error: string | null
}

const FAILURE_MESSAGE = 'Não foi possível carregar o plano do agente'

/**
 * Plano do agente com histórico (feature 028), prévia e troca. A resposta fica presa ao agente
 * (troca de agente não mostra o plano do anterior) e `reload` busca de novo.
 */
export const useAgentPlan = (agentId: number | null) => {
  const [reloadToken, setReloadToken] = useState(0)
  const [state, setState] = useState<LoadedState | null>(null)
  const [changing, setChanging] = useState(false)
  const key = `${agentId ?? 'none'}|${reloadToken}`

  useEffect(() => {
    if (agentId == null) return
    let alive = true
    PlanService.getAgentPlan(agentId)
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
        console.error('[useAgentPlan] falha ao carregar o plano:', err)
        setState({ key, data: null, error: FAILURE_MESSAGE })
      })
    return () => {
      alive = false
    }
    // A chave já inclui o agente.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [key])

  const preview = useCallback(
    async (planKey: string, billingCycle?: BillingCycle | null): Promise<Result<PlanPreviewInfo>> => {
      if (agentId == null) return { sucesso: false, mensagem: 'Selecione um agente.', erros: [], dados: null as unknown as PlanPreviewInfo }
      try {
        return await PlanService.previewChange(agentId, planKey, billingCycle)
      } catch {
        return { sucesso: false, mensagem: 'Erro de rede ao consultar a troca de plano.', erros: [], dados: null as unknown as PlanPreviewInfo }
      }
    },
    [agentId],
  )

  /** Troca o plano; em caso de sucesso, o plano e o histórico novos já ficam no estado. */
  const change = useCallback(
    async (planKey: string, billingCycle: BillingCycle, confirm: boolean): Promise<Result<AgentPlanInfo>> => {
      if (agentId == null) return { sucesso: false, mensagem: 'Selecione um agente.', erros: [], dados: null as unknown as AgentPlanInfo }
      setChanging(true)
      try {
        const result = await PlanService.changePlan(agentId, { planKey, billingCycle, confirm })
        if (result.sucesso && result.dados) {
          const data = result.dados
          setState((prev) => (prev ? { ...prev, data } : prev))
        }
        return result
      } catch {
        return { sucesso: false, mensagem: 'Erro de rede ao trocar o plano.', erros: [], dados: null as unknown as AgentPlanInfo }
      } finally {
        setChanging(false)
      }
    },
    [agentId],
  )

  const reload = useCallback(() => setReloadToken((t) => t + 1), [])
  const current = agentId != null && state?.key === key ? state : null

  return {
    plan: current?.data ?? null,
    loading: agentId != null && !current,
    error: current?.error ?? null,
    changing,
    preview,
    change,
    reload,
  }
}
