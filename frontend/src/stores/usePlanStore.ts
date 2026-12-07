import { create } from 'zustand'
import { PlanService } from '../Services/PlanService'
import type { PlanCatalogInfo, PlanFeature, PlanInfo } from '../types/plan'

interface PlanStoreState {
  catalog: PlanCatalogInfo | null
  loading: boolean
  error: string | null
  /** Carrega o catálogo uma vez; `force` recarrega. */
  loadCatalog: (force?: boolean) => Promise<void>
}

const FAILURE_MESSAGE = 'Não foi possível carregar os planos'

/** Catálogo de planos (feature 028): igual para todos os agentes, carregado uma vez. */
export const usePlanStore = create<PlanStoreState>((set, get) => ({
  catalog: null,
  loading: false,
  error: null,

  loadCatalog: async (force = false) => {
    const { catalog, loading } = get()
    if (loading || (catalog && !force)) return
    set({ loading: true, error: null })
    try {
      const result = await PlanService.getCatalog()
      if (result.sucesso && result.dados) set({ catalog: result.dados, loading: false })
      else set({ error: result.mensagem || FAILURE_MESSAGE, loading: false })
    } catch (err) {
      console.error('[usePlanStore] loadCatalog — exceção:', err)
      set({ error: FAILURE_MESSAGE, loading: false })
    }
  },
}))

/** Primeiro plano ativo, na ordem do catálogo, que inclui o recurso. */
export const minimumPlanFor = (plans: PlanInfo[], feature: PlanFeature): PlanInfo | null =>
  plans.find((plan) => plan[feature]) ?? null

/** Nome do plano pela chave (planos retirados não estão no catálogo: cai na própria chave). */
export const planNameOf = (plans: PlanInfo[] | undefined, key: string | null): string => {
  if (!key) return '—'
  return plans?.find((plan) => plan.key === key)?.name ?? key
}
